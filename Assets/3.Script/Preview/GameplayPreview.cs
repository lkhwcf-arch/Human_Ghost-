using System;
using System.Linq;
using HumanGhost.Data.Definitions;
using HumanGhost.Data.Infrastructure;
using HumanGhost.Data.Storage;
using HumanGhost.Gameplay.Adapters;
using HumanGhost.Gameplay.Presentation;
using UnityEngine;

namespace HumanGhost.Gameplay.Preview
{
    // 임시 육안 확인 장면 전용. 운영 물리·카메라·스폰/해체 종료 정책을 결정하지 않습니다.
    public sealed partial class GameplayPreview : MonoBehaviour, IModalInputTarget, ISaveGameRuntime
    {
        [SerializeField, InspectorName("데이터 초기화")] private GameDataInitializer _data = null;
        [SerializeField, InspectorName("플레이어 런타임")] private PlayerRuntime _player = null;
        [SerializeField, InspectorName("보스 런타임")] private BossRuntime _boss = null;
        [SerializeField, InspectorName("일반몹 데이터 수신")] private MonsterRuntime[] _monsters = Array.Empty<MonsterRuntime>();
        [SerializeField, InspectorName("플레이어 이름표")] private TextMesh _playerLabel = null;
        [SerializeField, InspectorName("보스 이름표")] private TextMesh _bossLabel = null;
        [SerializeField, InspectorName("플레이어 사각형")] private SpriteRenderer _playerBody = null;
        [SerializeField, InspectorName("보스 사각형")] private SpriteRenderer _bossBody = null;
        [SerializeField, InspectorName("임시 공격 범위")] private SpriteRenderer _attackWindow = null;
        // [정수화 미적용 이유] 정수 좌표(IntegerPosition)와 Unity 월드 좌표를 오가는 변환 계수(Inspector 타일당 화면 거리)입니다. 좌표 상태는 정수입니다.
        [Header("임시 표시 설정 (운영 수치 아님)")]
        [SerializeField, InspectorName("타일당 화면 거리"), Min(0.01f)] private float _worldUnitsPerTile = 1f;
        [SerializeField, InspectorName("임시 점프 시간 (ms)"), Min(1)] private int _jumpMilliseconds = 800;
        [SerializeField, InspectorName("화면 이동 한계 (좌우, tile_x100)"), Min(100)] private int _stageHalfWidthUnits = 900;
        [SerializeField, InspectorName("임시 해체 거리 (tile_x100)"), Min(0)] private int _executionRangeUnits = 175;
        [SerializeField, InspectorName("시작 시 스태미나 최대로")] private bool _startWithFullStamina = true;
        [SerializeField, InspectorName("시작 스태미나"), Min(0)] private int _initialStamina = 0;
        [SerializeField, InspectorName("해체 확인 후 체세 회복")] private bool _restorePoiseAfterPreviewExecution = true;
        [SerializeField, InspectorName("플레이어 체력 표시 연결")] private HealthDisplayHost _healthDisplay = null;
        [SerializeField, InspectorName("체력 표시 프리팹 목록")] private HealthDisplayPrefabs _healthPrefabs = null;
        [SerializeField, InspectorName("체력 표시 앵커 묶음")] private Transform _healthAnchorRoot = null;
        [SerializeField, InspectorName("결박 가르기 Skill ID"), Min(1)] private int _skillId = 7001;
        [SerializeField, InspectorName("약초 Buff ID"), Min(1)] private int _herbBuffId = 14001;
        [SerializeField, InspectorName("사망 뒤 재시작 사용")] private bool _restartOnDeath = true;
        [Header("상호작용 (K15)")]
        [SerializeField, InspectorName("상호작용")] private PlayerInteractor _interactor = null;
        [SerializeField, InspectorName("텍스트박스")] private TextboxScreen _textbox = null;
        [SerializeField, InspectorName("로딩 화면 프리팹")] private LoadingScreen _loadingPrefab = null;
        [Header("피드백·HUD·일시정지 (없으면 끔)")]
        [SerializeField] private GameSpeedController _speed = null;
        [SerializeField] private PreviewFollowCamera _followCamera = null;
        [SerializeField] private GameAudio _audio = null;
        [SerializeField] private HudScreen _hud = null;
        [SerializeField] private PauseMenuHost _pause = null;
        [SerializeField] private PreviewParallax _parallax = null;
        [SerializeField, InspectorName("피드백 글자 프리팹")] private TextMesh _feedbackTextPrefab = null;
        [SerializeField, InspectorName("보스 게이지 표시")] private bool _showBossGauge = true;
        [SerializeField, InspectorName("Stage ID (리소스 목록이 없을 때)")] private int _stageId = 8001;
        [Header("JSON 스테이지 조립 (없으면 씬 배치 사용)")]
        [SerializeField, InspectorName("스테이지 리소스 목록")] private StageContentSet _content = null;
        // [정수화 미적용 이유] 맵 프리팹을 놓는 Transform 기준 위치입니다. 배치 후 캐릭터 좌표는 정수로 관리합니다.
        [SerializeField, InspectorName("맵 기준 위치")] private Vector3 _mapOrigin = new Vector3(-10f, -2.2f, 0f);
        [SerializeField, InspectorName("타이틀 씬")] private string _titleScene = "Title";
        [Header("맵 이동 (맵이 없는 장면은 끔)")]
        [SerializeField, InspectorName("맵 충돌 사용")] private bool _useMapCollision = false;
        // [정수화 미적용 이유] 플레이어 충돌 상자 절반 크기입니다. 플레이어 충돌 상자·이동은 float Physics2D 계약(비탈 보류, 2026-11-17)을 유지하므로 이 경계에서 실수로 둡니다.
        [SerializeField, InspectorName("플레이어 충돌 절반 크기")] private Vector2 _playerHalfSize = new Vector2(0.3f, 0.65f);
        [SerializeField, InspectorName("맵 표식 묶음 (모서리·낙하 구역)")] private Transform _hangEdgeRoot = null;
        [SerializeField, InspectorName("몹·보스 이동 왼쪽 한계 (tile_x100)")] private int _combatMinUnits = -900;
        [SerializeField, InspectorName("몹·보스 이동 오른쪽 한계 (tile_x100)")] private int _combatMaxUnits = 900;
        private PreviewBossDriver _bossDriver;
        // 장면 내 양수 개체 ID(데이터 ID와 별개). 일반몹은 _firstMonsterTargetId부터 순번. 운영 스폰은 스폰 담당이 할당합니다.
        private const int _playerTargetId = 1;
        private const int _bossTargetId = 2;
        private const int _firstMonsterTargetId = 3;
        private PlayerLocomotionInput _input;
        private PlayerActor _actor;
        // [정수화 미적용 이유] 맵 충돌을 쓰지 않는 장면의 평지 높이입니다(PreviewCollision float 계약). 플레이어 충돌 상자·이동은 float Physics2D 계약(비탈 보류, 2026-11-17)을 유지하므로 이 경계에서 실수로 둡니다.
        private float _groundY;
        private PreviewPlayerMotion _motion;
        private bool _subscribed;
        private int _facing = 1;
        private Color _playerColor;
        private PreviewMonsterDriver[] _monsterDrivers = Array.Empty<PreviewMonsterDriver>();
        private PreviewDeathRestart _deathRestart;
        [SerializeField] private SpriteClipEffect _parryImpactPrefab = null;
        [SerializeField] private SpriteClipEffect _hitImpactPrefab = null;
        [SerializeField] private SpriteClipEffect _rollDustPrefab = null;
        // 기능별 설치자입니다. 이 조립자는 생성 순서·필수 연결 실패 전달·종료 순서만 정하고, 각 설치자가 자기 구독·객체를 정리합니다.
        private PlayerInputInstaller _playerInput;
        private CombatFeedbackInstaller _combatFeedback;
        private EnemyViewInstaller _enemyView;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private EditorTestInstaller _editorTests;
#endif
        // 플레이어 확인용 이름표·색만 담당합니다. 보스 표시는 EnemyViewInstaller가 소유합니다.
        private readonly PreviewPresentation _presentation = new PreviewPresentation();
        private SubscriptionScope _interactionScope;
        private PreviewStageExit _exit;
        private PreviewStage _stage;
        private PreviewBindGates _gates;
        private Transform _markersRoot;
        private Transform _savePoint;
        private bool _bossActive = true;
        private IReadOnlyDataCatalog _catalog;
        private CombatPresence _combat;
        // 현재 맵의 평상·전투 배경음악 Sound ID(Stage.BGM_Normal·BGM_Battle)입니다.
        private int? _normalMusic, _battleMusic;
        private int _lastHealth;
        private bool _bossHitThisFrame;
        private const int _combatHoldMilliseconds = 3000;
        // 맵 좌우 벽 두께(tile_x100)입니다. 보스 이동 한계와 카메라 추적 범위가 같은 기준으로 벽 안쪽 면을 씁니다.
        private const int _mapWallThicknessUnits = 100;
        // 카메라 최저 높이를 맵 기준점 위로 올리는 보정(tile_x100)입니다. 카메라 표시에만 씁니다.
        private const int _cameraMinHeightUnits = 400;
        private PreviewPlayerSprite _playerSprite;
        private SpatialRuntime _executingRuntime;
        private int _executionRemainingMilliseconds;
        private MillisecondClock _gameClock, _realClock;
        private int _gameElapsedMilliseconds, _realElapsedMilliseconds;

        private bool _modalBlocked;
        private bool _stageNamePending;

        public void SetModalBlocked(bool blocked)
        {
            _modalBlocked = blocked;
            BlockShrine(blocked);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (_manualSaveHost != null) _manualSaveHost.SetModalBlocked(blocked);
#endif
            _motion?.DiscardBufferedInput();
            _input?.SetModalBlocked(blocked);
            if (_pause != null) _pause.SetModalBlocked(blocked);
            RefreshDialogueSkipHint();
        }

        public bool IsReady => _subscribed;

        // 방 환경음(루프)입니다. 출구 효과음은 떠나는 쪽에서 출구를 쓸 때 냅니다(PlayExitSound).
        private void StartStageAmbience()
        {
            if (_audio == null) return;
            _audio.PlayAmbience(_catalog.GetTable<Stage>().Get(_stageId).AmbienceSoundID);
        }

        // 출구를 쓰는 순간(떠나는 쪽) StageExit.SoundID를 냅니다(11/19, 장부방 문소리 등). 어떤 출구가 소리를 내는지는 데이터가 정합니다.
        // 로딩 화면 최소 표시(2초) 뒤에 씬이 바뀌므로 짧은 효과음은 끊기지 않습니다.
        private void PlayExitSound(StageExit route)
        {
            if (route.SoundID.HasValue && _audio != null) _audio.Play(route.SoundID.Value);
        }
        // StageExit.EnterAction 값 중 걸어 들어가기 연출입니다(배포 검사 AllowedValues와 같음).
        private const string _walkInEnterAction = "WALK_IN";

        public PlayerRuntime Player => _player;
        public BossRuntime Boss => _boss;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // 개발 시험 명령을 받을 수 있는 조립자 상태입니다. 시험 도구 본문은 EditorTestInstaller가 소유합니다.
        private bool CanUseBossTest => _subscribed && !_modalBlocked && !_saveLocked && !_leaving && !LoadingScreen.IsActive
            && _actor != null && !_actor.IsDead && _actor.CurrentState != StateKey.Execute
            && (_textbox == null || !_textbox.IsOpen) && (_pause == null || !_pause.IsOpen);
        public string CaptureFeedbackQa() => _editorTests != null ? _editorTests.CaptureFeedbackQa() : "";
        private void OnGUI() => _editorTests?.DrawGui();
        private void InstallEditorTests(IReadOnlyDataCatalog catalog)
        {
            var tests = new EditorTestInstaller(GetInstanceID(), catalog, _stageRoles, _progress, _stageId, _player, _boss, _bossActive, _bossDriver,
                _monsterDrivers, _followCamera, () => CanUseBossTest, GoToStage, GetUniqueArrivalAnchor, ReportCutsceneError
#if UNITY_EDITOR
                , () => CanEditorTravel, CloseEditorPause, _content, _stage, _worldUnitsPerTile
                , half => new PreviewCollision(_useMapCollision, _groundY - _playerHalfSize.y + half.y, half)
                , dummy => new PreviewMonsterDriver(dummy, _player, _playerBody, _attackWindow, _firstMonsterTargetId + _monsterDrivers.Length,
                    _playerTargetId, _worldUnitsPerTile)
                , _audio, (outcome, target, position, direction) => _combatFeedback?.ShowHit(outcome, target, position, direction)
                , CancelExecutionOf, RequestInteractionRefresh, gameObject.scene
#endif
                );
            tests.Install();
            if (_presentationPlayer != null) tests.ConnectPresentation(_presentationPlayer);
            _editorTests = tests;
        }
#endif
#if UNITY_EDITOR
        // 기존 편집기 메뉴(PreviewHitDummyMenu·PreviewStageTravelMenu·OnggwiPreviewMenu·MonsterAggroGizmos) 호환 창구입니다.
        // 출시 빌드 미리보기에서는 이동·더미 생성 테스트 메뉴를 모두 막습니다.
        public bool CanEditorTravel => TestFeatureGate.IsEnabled && Application.isPlaying && isActiveAndEnabled && _subscribed &&
            !_modalBlocked && !_saveLocked && !_leaving && !LoadingScreen.IsActive && !_actor.IsDead &&
            _saveFlow != null && _saveFlow.IsPlayable && !_saveFlow.IsBusy &&
            (_textbox == null || !_textbox.IsOpen);
        public bool CanEditorSpawnHitDummy => _editorTests != null && _editorTests.CanEditorSpawnHitDummy;
        public bool HasEditorHitDummy => _editorTests != null && _editorTests.HasEditorHitDummy;
        public bool HasEditorExecutionDummies => _editorTests != null && _editorTests.HasEditorExecutionDummies;
        public void SpawnEditorHitDummy() => _editorTests?.SpawnEditorHitDummy();
        public void ClearEditorHitDummy() => _editorTests?.ClearEditorHitDummy();
        // 잘못된 ID는 준비 상태와 무관하게 먼저 거부합니다(기존 공개 계약). 준비 전·해제 뒤 올바른 ID는 아무것도 하지 않습니다.
        public void SpawnEditorExecutionDummy(int monsterId)
        {
            if (monsterId != 3001 && monsterId != 3002) throw new ArgumentOutOfRangeException(nameof(monsterId));
            _editorTests?.SpawnEditorExecutionDummy(monsterId);
        }
        public void ClearEditorExecutionDummies() => _editorTests?.ClearEditorExecutionDummies();
        public void TravelToTestRoom(bool boss) => _editorTests?.TravelToTestRoom(boss);
        public void TravelToStageEntrance(int stageId) => _editorTests?.TravelToStageEntrance(stageId);
        public static bool ShowAggroGizmos
        {
            get => EditorTestInstaller.ShowAggroGizmos;
            set => EditorTestInstaller.ShowAggroGizmos = value;
        }
        // 에디터 메뉴를 누르면 게임 창이 포커스를 잃어 일시정지가 열리므로, 이동 조건에서 빼고 이동 직전에 닫습니다.
        private void CloseEditorPause() => _pause?.CloseIfOpen();
        // 시험 더미를 지우기 전에 그 더미를 해체 중이면 해체를 취소합니다.
        private void CancelExecutionOf(SpatialRuntime runtime)
        {
            if (runtime == null || _executingRuntime != runtime) return;
            _executingRuntime = null; _executionRemainingMilliseconds = 0; _actor?.CancelExecution();
        }
#endif

        private void OnEnable()
        {
            // 판정 범위는 유지하고 테스트용 색상 표시만 빌드 종류에 따라 차단합니다.
            if (_attackWindow != null)
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                _attackWindow.forceRenderingOff = !TestFeatureGate.IsEnabled;
#else
                _attackWindow.forceRenderingOff = true;
#endif
            }
            _input = _player != null ? _player.GetComponent<PlayerLocomotionInput>() : null;
            _input?.SetLocked(true);
            if (_data == null || _player == null || _boss == null || _playerLabel == null ||
                _bossLabel == null || _playerBody == null || _bossBody == null || _attackWindow == null || _input == null)
            {
                Debug.LogError("임시 확인 장면의 데이터·프리팹·표시 참조를 연결하세요.", this);
                GameSaveContext.Current?.CompleteScene(false);
                enabled = false;
                return;
            }
            // 데이터 준비 구독은 이번 활성 수명에만 유효합니다. 발행자가 호출 목록을 미리 복사하므로(DataReadyNotification)
            // 해제 뒤 이미 복사된 처리기도 Guard로 막습니다. 즉시 호출 전에 소유를 기록해 재진입 해제가 이 수명을 놓치지 않게 합니다.
            var dataScope = new SubscriptionScope();
            _dataScope = dataScope;
            GameDataInitializer data = _data;
            Action<IReadOnlyDataCatalog> ready = dataScope.Guard<IReadOnlyDataCatalog>(OnDataReady);
            dataScope.Add(() => data.Initialized -= ready);
            data.Initialized += ready;
            if (data.Data != null) ready(data.Data);
        }

        private GameProgressState _progress;
        private SubscriptionScope _dataScope;

        private void OnDataReady(IReadOnlyDataCatalog catalog)
        {
            // 파괴·비활성 조립자는 준비를 시작하지 않습니다(복사된 오래된 통지 방어). 중복 준비는 _subscribed가 막습니다.
            if (this == null || !isActiveAndEnabled || _subscribed) return;
            try
            {
                if (_player.Actor == null)
                {
                    _groundY = _player.transform.position.y;
                    Player definition = catalog.GetTable<Player>().Get(2001);
                    int stamina = _startWithFullStamina ? definition.StaminaMax : _initialStamina;
                    // 이 장면의 사각형은 표시용 바닥 높이에 놓여 있습니다.
                    _player.Initialize(catalog, stamina, true);
                }
                _player.ConfigureSpatialScale(_worldUnitsPerTile);
                _boss.ConfigureSpatialScale(_worldUnitsPerTile);
                _leaving = false;
                _catalog = catalog;
                _stageRoles = new StageRoles(catalog.GetTable<Stage>().All);
                _progress = GameSaveContext.Current?.Progress ?? new GameProgressState();
                ImportEntryProgress();
                BuildStage(catalog);
                if (_boss.Actor == null) _boss.Initialize(catalog);
                DisposeMonsterDrivers();
                _monsterDrivers = new PreviewMonsterDriver[_monsters.Length];
                for (int i = 0; i < _monsters.Length; i++)
                {
                    MonsterRuntime monster = _monsters[i];
                    if (monster == null) throw new InvalidOperationException("일반몹 데이터 수신 참조를 연결하세요.");
                    if (!monster.IsInitialized) monster.Initialize(catalog);
                    _monsterDrivers[i] = new PreviewMonsterDriver(monster, _player, _playerBody, _attackWindow,
                        _firstMonsterTargetId + i, _playerTargetId, _worldUnitsPerTile, ApplyMonsterHitEffects, CanStartMonsterAttack);
                    _monsterDrivers[i].UseLedgeProtection(() => _motion?.ProtectedLedge);
                }
                _bossDriver?.Dispose();
                _bossDriver = !_bossActive || _boss.Combat == null ? null : new PreviewBossDriver(_boss, _player, _bossBody, _playerBody,
                    _worldUnitsPerTile);
                _bossSprite = _boss.GetComponent<PreviewBossSprite>();
                _actor = _player.Actor;
                _actor.ApplyLevel(_progress.Rewards.CurrentLevel);
                if (_motion == null) _motion = new PreviewPlayerMotion(_player, _groundY, _useMapCollision, _playerHalfSize, GetMarkers(),
                    _actor.Definition.JumpHeight, _jumpMilliseconds,
                    key => _combatFeedback?.PlayPlayerSound(key), _stageRoles.IsBoss(_stageId) ? _stage?.MapRoot : null);
                _input.SetModalBlocked(_modalBlocked);
                // 1) 입력: 이동·구르기를 먼저 구독해 전투 연출(구르기 먼지)보다 앞서 실행되게 합니다.
                var playerInput = new PlayerInputInstaller(_input, _motion, _actor, _interactor);
                playerInput.Install();
                _playerInput = playerInput;
                ConnectInteraction(catalog);
                MoveToArrival();
                // 걷기 표시는 장부방만, 나머지 전투 스테이지는 달리기 표시입니다.
                _playerSprite = _player.GetComponentInChildren<PreviewPlayerSprite>(true);
                _playerSprite?.SetLedgeBody(_playerHalfSize);
                _playerSprite?.SetNonCombatArea(_stageRoles.IsLedger(_stageId));
                ConnectCutsceneData();
                ConnectBossPhaseData();
                ConnectStageObjects(catalog);
                ConnectGalimgilArrivals();
                if (_savePoint != null) _savePoint.GetComponent<ShrineInteract>().SetActive(_progress.HasActiveShrine(_stageId));
                ConnectGameLayer(catalog);
                ConnectDialogues();
                _player.EnableSkill(catalog.GetTable<Skill>().Get(_skillId), new ContentAccess(_progress.Progress.IsCleared));
                _player.EnableHerbs(catalog.GetTable<Buff>().Get(_herbBuffId));
                _actor.ApplyUpgrades(_progress.Upgrades);
                RestoreCarriedVitals();
                // 2) 전투 연출·소리: 이동·체력 복원 뒤에 연결해 복원을 피격 소리로 내지 않습니다.
                // 플레이어 소리 수신 부품은 플레이어에 남는 부품(애니메이션 이벤트 수신자)이라 조립자가 준비해 주입하고, 설치자는 연결만 소유합니다.
                PlayerAnimationAudio playerAudio = null;
                if (_audio != null)
                {
                    playerAudio = _player.GetComponent<PlayerAnimationAudio>();
                    if (playerAudio == null) playerAudio = _player.gameObject.AddComponent<PlayerAnimationAudio>();
                }
                var combatFeedback = new CombatFeedbackInstaller(_speed, _followCamera, _audio, _hitImpactPrefab, _parryImpactPrefab, _rollDustPrefab,
                    _player, _playerBody, _playerSprite, playerAudio, _boss, _monsters, _monsterDrivers, _bossDriver);
                combatFeedback.Install();
                _combatFeedback = combatFeedback;
                // 연출 재생기: 카메라·소리를 빌려 쓰므로 전투 연출 뒤, 시험 도구보다 먼저 만듭니다.
                InstallPresentationPlayer(catalog);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                // 3) 개발 시험 도구(출시 빌드 제외).
                InstallEditorTests(catalog);
#endif
                _deathRestart = _restartOnDeath ? new PreviewDeathRestart(gameObject.scene.name,
                    () => _saveSession == null || _saveSession.IsSaving, () => GameSaveContext.Current.RestartFromSave()) : null;
                // 판정 창이 한 프레임 안에 열리고 닫혀도 열리는 순간 한 번은 접촉을 확인합니다.
                _actor.AttackWindowChanged += OnPlayerAttackWindowChanged;
                _subscribed = true;
                if (_healthDisplay != null) _healthDisplay.Connect(catalog, _healthPrefabs, _actor, _healthAnchorRoot);
                _playerColor = _playerBody.color;
                RefreshLabels();
                SetPlayable(false);
                ConnectProgress();
                _boss.gameObject.SetActive(_bossActive);
                ConnectFields(catalog);
                _stage?.Activate();
                SettleArrival();
                ApplyWalkableSpans();
                // 4) 적 표시: 필드 그림·월드 안내까지 MapRoot에 붙은 뒤 막대 순서를 정합니다(같은 호출 안이라 첫 프레임 전입니다).
                var enemyView = new EnemyViewInstaller(_monsters, _playerBody, _stage?.MapRoot, _stageId, _boss, _bossActive, _bossLabel, _bossBody,
                    _player, _followCamera, _audio, _bossDriver);
                enemyView.Install();
                _enemyView = enemyView;
                enemyView.Refresh();
                ConnectSaves();
                _stageNamePending = _textbox != null;
            }
            catch (Exception error)
            {
                GameSaveContext.Current?.CompleteScene(false);
                try
                {
                    if (_shrineModalBinding != null) _shrineModalBinding.Report(error, this, "맵 준비 실패");
                    else Debug.LogException(error, this);
                }
                finally
                {
                    // 준비 도중 조립자가 이미 꺼졌으면 enabled=false가 OnDisable을 다시 부르지 않으므로,
                    // 그 사이 만든 설치자·구독이 남지 않게 같은 정리를 직접 수행합니다(정리는 반복 호출에 안전).
                    bool active = isActiveAndEnabled;
                    enabled = false;
                    if (!active) ReleaseLifetime();
                }
            }
        }

        private void OnDisable() => ReleaseLifetime();

        private void ReleaseLifetime()
        {
            // 새 명령을 먼저 막고, 한 종료 실패에도 나머지 소유 수명을 모두 정리합니다.
            _subscribed = false;
            _stageNamePending = false;
            // 공통 Cleanup은 요청 순서대로 모두 정리한 뒤 실패를 함께 전달합니다.
            var actions = new System.Collections.Generic.List<Action>();
            // 데이터 준비 통지를 가장 먼저 끊습니다. 이후 정리 중 발생하는 통지·복사된 오래된 처리기가 준비를 다시 시작하지 못합니다.
            actions.Add(() => { var dataScope = _dataScope; _dataScope = null; dataScope?.Dispose(); });
            // 설치자는 서로 독립이며 각자 자기 구독·객체를 정리합니다. 여기서는 순서만 정합니다.
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            actions.Add(() => { var tests = _editorTests; _editorTests = null; tests?.Dispose(); });
#endif
            actions.Add(DisconnectFields);
            actions.Add(() => { var feedback = _combatFeedback; _combatFeedback = null; feedback?.Dispose(); });
            actions.Add(() => { var view = _enemyView; _enemyView = null; view?.Dispose(); });
            actions.Add(DisconnectDialogues);
            actions.Add(DisconnectBossPhase);
            actions.Add(_bossPhaseDialogues.Clear);
            actions.Add(DisconnectPresentation);
            actions.Add(DisconnectCutscenes);
            actions.Add(() => { var restart = _deathRestart; _deathRestart = null; restart?.Dispose(); });
            actions.Add(_presentation.Reset);
            actions.Add(DisconnectSaves);
            // 초기화 도중 실패해도 이미 연결한 소비자는 반드시 해제합니다.
            actions.Add(() => _motion?.StopClimbing());
            actions.Add(() => { var input = _playerInput; _playerInput = null; input?.Dispose(); });
            actions.Add(() => { if (_actor != null) _actor.AttackWindowChanged -= OnPlayerAttackWindowChanged; });
            actions.Add(DisconnectInteraction);
            actions.Add(() => { _executingRuntime = null; _actor?.CancelExecution(); });
            actions.Add(DisconnectGameLayer);
            actions.Add(() => { var driver = _bossDriver; _bossDriver = null; driver?.Dispose(); });
            actions.Add(() => { if (_healthDisplay != null) _healthDisplay.Disconnect(); });
            actions.Add(DisposeMonsterDrivers);
            actions.Add(() => { if (_actor != null && _actor.IsHanging) _actor.EndHang(); });
            actions.Add(() => _motion = null);
            actions.Add(() => { var gates = _gates; _gates = null; gates?.Dispose(); });
            actions.Add(() => { var exit = _exit; _exit = null; exit?.Dispose(); });
            actions.Add(() => { var stage = _stage; _stage = null; _savePoint = null; stage?.Dispose(); });
            actions.Add(() => { if (_attackWindow != null) _attackWindow.enabled = false; });
            actions.Add(() => { if (_input != null) _input.SetLocked(true); });
            try { SubscriptionScope.Cleanup(actions.ToArray()); }
            catch (Exception error) { Debug.LogException(error, this); }
        }

        private Transform[] GetMarkers()
        {
            if (_markersRoot == null) return Array.Empty<Transform>();
            var edges = new Transform[_markersRoot.childCount];
            for (int i = 0; i < edges.Length; i++) edges[i] = _markersRoot.GetChild(i);
            return edges;
        }

        private void DisposeMonsterDrivers()
        {
            var drivers = _monsterDrivers;
            _monsterDrivers = Array.Empty<PreviewMonsterDriver>();
            var cleanup = new SubscriptionScope();
            foreach (PreviewMonsterDriver driver in drivers) if (driver != null) cleanup.Add(driver.Dispose);
            cleanup.Dispose();
        }

        private void OnPlayerAttackWindowChanged(bool active)
        {
            if (_subscribed && active && _player != null && _player.isActiveAndEnabled) CheckPlayerHits();
        }

        // 테스트 전용 공격 판정 배율입니다(길이·높이, 기본 1, Play마다 1). 플레이어 쪽 끝은 고정하고 길이는 앞으로만 늘립니다.
        // 배율 한계(분모 10000): 0.25배~3배.
        public const int MinAttackRate = 2500, MaxAttackRate = 30000;
        private static int _attackLengthRate = 10000, _attackHeightRate = 10000;
        // [정수화 미적용 이유] 공격 판정창 스프라이트의 Transform 배율·가장자리 표시값입니다. Inspector 공급값은 분모 10000 정수이고, 판정은 Unity Bounds 교차(기존 계약)로 합니다.
        public static float AttackLengthScale => _attackLengthRate / 10000f;
        public static float AttackHeightScale => _attackHeightRate / 10000f;
        private Vector3 _attackBaseScale;
        private bool _attackBaseKnown;
        // 기존 기준: 중심 0.95, 기본 길이의 절반만큼 플레이어 쪽 끝.
        // [정수화 미적용 이유] 공격 판정창 스프라이트의 Transform 배율·가장자리 표시값입니다. Inspector 공급값은 분모 10000 정수이고, 판정은 Unity Bounds 교차(기존 계약)로 합니다.
        private float AttackNearEdge => 0.95f - _attackBaseScale.x * 0.5f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetAttackScale() => _attackLengthRate = _attackHeightRate = 10000;

        public static void SetTestAttackScale(float length, float height)
        {
            if (float.IsNaN(length) || float.IsInfinity(length) || float.IsNaN(height) || float.IsInfinity(height))
                throw new ArgumentOutOfRangeException(nameof(length), "시험 공격 배율은 유한한 값이어야 합니다.");
            // 편집기 슬라이더(실수) 입력을 받는 순간 분모 10000 정수로 바꾼 뒤 정수로 제한합니다.
            _attackLengthRate = Mathf.RoundToInt(Mathf.Clamp(length * 10000f, MinAttackRate, MaxAttackRate));
            _attackHeightRate = Mathf.RoundToInt(Mathf.Clamp(height * 10000f, MinAttackRate, MaxAttackRate));
        }

        // 월드 기준 현재 판정 크기입니다(테스트 창 표시용).
        // [정수화 미적용 이유] 공격 판정창 스프라이트의 월드 크기(Bounds 표시·판정 경계)입니다.
        public Vector2 AttackWindowWorldSize => _attackWindow != null && _attackWindow.sprite != null
            ? Vector2.Scale(_attackWindow.sprite.bounds.size, _attackWindow.transform.lossyScale) : Vector2.zero;

        private void ApplyAttackWindowSize()
        {
            if (!_attackBaseKnown) { _attackBaseScale = _attackWindow.transform.localScale; _attackBaseKnown = true; }
            _attackWindow.transform.localScale = new Vector3(_attackBaseScale.x * AttackLengthScale, _attackBaseScale.y * AttackHeightScale, _attackBaseScale.z);
        }

        private PreviewBossSprite _bossSprite;

        // A4: 플레이어 공격이 맞는 보스 범위입니다. 몸체 사각형의 가로·바닥은 그대로 두고 위쪽만 지금 보이는 그림 꼭대기까지 늘립니다.
        // 보스 배치·이동·보스 공격 판정은 계속 _bossBody만 씁니다.
        private Bounds BossHurtBounds()
        {
            Bounds hurt = _bossBody.bounds;
            float top = _bossSprite != null ? _bossSprite.VisibleTop() : float.NegativeInfinity;
            if (top > hurt.max.y) hurt.SetMinMax(hurt.min, new Vector3(hurt.max.x, top, hurt.max.z));
            return hurt;
        }

        // 임시 판정: 공격 범위 사각형과 보스/일반몹 사각형 겹침. 창 열림 순간과 매 프레임 호출하며 중복은 창 등록이 막습니다.
        private void CheckPlayerHits()
        {
            _facing = _actor.Facing;
            ApplyAttackWindowSize();
            _attackWindow.transform.localPosition = new Vector3(_facing * (AttackNearEdge + _attackWindow.transform.localScale.x * 0.5f), 0f, 0.1f);
#if UNITY_EDITOR
            _editorTests?.CheckEditorHitDummy();
#endif
            if (!_actor.IsAttackActive) return;
            // 판정·피해는 여기서 확정하고, 확정 결과만 전투 연출에 넘깁니다.
            if (_bossActive && _attackWindow.bounds.Intersects(BossHurtBounds()))
            {
                HitOutcome bossOutcome = _actor.TryHitBoss(_bossTargetId, _boss.Actor, _player.HitRandom);
                _combatFeedback?.ShowBossHit(bossOutcome, _boss.transform.position, _actor.Facing);
            }
            foreach (PreviewMonsterDriver monster in _monsterDrivers)
            {
                HitOutcome outcome = monster.CheckPlayerHit();
                _combatFeedback?.ShowHit(outcome, monster.Sprite, monster.Position, _actor.Facing, monster.HitImpact);
            }
        }

        private void OnAdvance() { if (!_leaving && !LoadingScreen.IsActive && (_pause == null || !_pause.IsOpen)) _textbox.Advance(); }
        private void OnTextboxChanged(bool open) => SetGameInputLocked(open);

        private bool _loadingLocked;
        private void RefreshDialogueSkipHint()
        {
            if (_textbox != null) _textbox.BlockSkipHint(_modalBlocked || _saveLocked || _leaving || LoadingScreen.IsActive ||
                _actor == null || _actor.IsDead || (_pause != null && _pause.IsOpen));
        }
        private void SetGameInputLocked(bool locked)
        {
            _loadingLocked = LoadingScreen.IsActive;
            // 잠금 조건은 여러 소유자의 상태를 모은 것이라 조립자가 계산하고, 적용은 입력 설치자가 맡습니다.
            _playerInput?.ApplyLock(locked || _shrineRising || _walkInRoute != null || _bossPhaseRunning || _presentationLocked || _loadingLocked || _saveLocked || _leaving || _actor.IsDead || (_textbox != null && _textbox.IsOpen) || (_pause != null && _pause.IsOpen));
            _fields?.SetReady(!_loadingLocked && !_saveLocked && !_leaving);
            RefreshDialogueSkipHint();
        }
        private void OnPlayerHealthChanged(int health) { if (_textbox != null) _textbox.Close(); }

        private void ConnectInteraction(IReadOnlyDataCatalog catalog)
        {
            if (_interactor == null || _textbox == null) return;
            DisconnectInteraction();
            _interactionScope = new SubscriptionScope();
            TextboxScreen textbox = _textbox;
            PlayerActor actor = _actor;
            SubscriptionScope scope = _interactionScope;
            textbox.ConnectSkipHint(new LanguageTextSource(catalog), LanguageSettings.Current);
            scope.Add(textbox.DisconnectSkipHint);
            RefreshDialogueSkipHint();
            // 대사 넘기기는 키 배치(A·B)와 무관하게 Enter 하나로 통일합니다(1116 유저테스트: B 배치에서 표시 X와 실제 J 불일치).
            // 기존 Enter 입력(SkipKeyInput)을 재사용하고 동작은 이전 공격 키와 같은 Advance(출력 완료 → 다음 줄, 암전 닫기)입니다.
            var advanceKey = new SkipKeyInput(
                () => !scope.IsDisposed && !_modalBlocked && !_saveLocked && textbox != null && textbox.IsOpen,
                scope.Guard(OnAdvance));
            scope.Add(advanceKey.Dispose);
            Action<bool> openChanged = scope.Guard<bool>(OnTextboxChanged);
            Action<int> playerHealthChanged = scope.Guard<int>(OnPlayerHealthChanged);
            Action refresh = scope.Guard(RequestInteractionRefresh);
            Action<StateKey> stateChanged = scope.Guard<StateKey>(OnInteractionStateChanged);
            Action<int> monsterHealthChanged = scope.Guard<int>(OnInteractionHealthChanged);
            scope.Add(() => textbox.OpenChanged -= openChanged); textbox.OpenChanged += openChanged;
            scope.Add(() => actor.HealthChanged -= playerHealthChanged); actor.HealthChanged += playerHealthChanged;
            var context = new InteractionContext(_player, _textbox, _progress.Progress, catalog, GoToStage);
            _interactor.Connect(context, () => _motion.CanGrab, _motion.TryGrab, CanExecute, TryExecute);
            if (_bossActive)
            {
                BossRuntime boss = _boss;
                scope.Add(() => boss.PositionChanged -= refresh); boss.PositionChanged += refresh;
                scope.Add(() => boss.Actor.States.Changed -= stateChanged); boss.Actor.States.Changed += stateChanged;
            }
            foreach (MonsterRuntime runtime in _monsters)
            {
                MonsterActor monster = runtime.Actor;
                scope.Add(() => monster.HealthChanged -= monsterHealthChanged); monster.HealthChanged += monsterHealthChanged;
                scope.Add(() => monster.States.Changed -= stateChanged); monster.States.Changed += stateChanged;
                scope.Add(() => runtime.SpatialChanged -= refresh); runtime.SpatialChanged += refresh;
            }
        }
        private void RequestInteractionRefresh() { if (_interactor != null) _interactor.RequestRefresh(); }
        private void OnInteractionStateChanged(StateKey state) => RequestInteractionRefresh();
        private void OnInteractionHealthChanged(int health) => RequestInteractionRefresh();

        private bool _leaving;
        // 맵 역할(Stage.Role) 해석입니다. 데이터를 받을 때 한 번 만듭니다.
        private StageRoles _stageRoles;

        private void GoToStage(int stageId, string anchor)
        {
            if (_modalBlocked || _saveLocked || _leaving || LoadingScreen.IsActive || _loadingPrefab == null) return;
            var access = new ContentAccess(_progress.Progress.IsCleared);
            if (access.Evaluate(_catalog.GetTable<Stage>().Get(stageId)) != ContentAccessResult.Allowed) return;
            // 로딩 준비 실패 시 기존 임시 상태와 입력을 먼저 망가뜨리지 않습니다.
            try { Instantiate(_loadingPrefab).Begin(gameObject.scene.name, _catalog, GameSaveContext.Current?.BeginScene(), fallbackScene: _titleScene); }
            catch (Exception error) { Debug.LogException(error, this); return; }
            _leaving = true;
            _progress.Travel(stageId, anchor, _actor.Health, _actor.HerbCount);
            SetGameInputLocked(true);
            Cursor.visible = false;
        }

        // 데이터 출구로 이동합니다. 이동이 실제로 시작된 경우에만 경로 선택을 기록합니다.
        private void TravelExit(StageExit route)
        {
            if (route.ExitAction == _finishDemoExit) { FinishDemo(); return; }
            // 출구 데이터가 걸어 들어가기(EnterAction WALK_IN)를 정한 경우만 입장 그림을 끝까지 보여 준 뒤 이동합니다. 그동안 입력을 잠급니다.
            if (_walkInRoute == null && route.EnterAction == _walkInEnterAction && _playerSprite != null)
            {
                int duration = _playerSprite.BeginWalkIn();
                if (duration > 0) { _walkInRoute = route; _walkInRemainingMilliseconds = duration; SetGameInputLocked(true); RefreshInteractPrompt(); PlayExitSound(route); return; }
            }
            bool wasLeaving = _leaving;
            TravelExitNow(route);
            if (!wasLeaving && _leaving) PlayExitSound(route);
        }

        private StageExit _walkInRoute;
        private int _walkInRemainingMilliseconds;
        private void StepWalkIn()
        {
            if (_walkInRoute == null) return;
            if (!_subscribed || _actor.IsDead) { CancelWalkIn(); return; }
            _walkInRemainingMilliseconds = Math.Max(0, _walkInRemainingMilliseconds - _gameElapsedMilliseconds);
            if (_walkInRemainingMilliseconds > 0) return;
            StageExit route = _walkInRoute; _walkInRoute = null;
            TravelExitNow(route);
            // 이동이 시작되지 않았으면(모달 등으로 거부) 그림과 입력을 되돌립니다.
            if (!_leaving) CancelWalkIn();
        }
        private void CancelWalkIn()
        {
            _walkInRoute = null; _walkInRemainingMilliseconds = 0;
            if (_playerSprite != null) _playerSprite.EndWalkIn();
            if (_subscribed) SetGameInputLocked(false);
            RefreshInteractPrompt();
        }
        // 입장 중에는 문 안내(F 들어가기)를 숨깁니다. 안내는 통지 때만 다시 그리므로 직접 요청합니다.
        private void RefreshInteractPrompt() { if (_interactor != null) _interactor.RequestRefresh(); }

        private void TravelExitNow(StageExit route)
        {
            bool wasLeaving = _leaving;
            GoToStage(route.TargetStageID, route.ArrivalAnchorName);
            if (!wasLeaving && _leaving) RecordRouteChoice(route);
        }

        // 맵을 옮겨도 HP·약초는 회복되지 않습니다. 표시 연결 전이라 피격 연출도 나가지 않게 기준값을 맞춥니다.
        private void RestoreCarriedVitals()
        {
            if (_progress.CarriedHealth is int health)
            {
                RestorePlayerVitals(health, _progress.CarriedHerbs);
            }
            else if (_actor.HasHerbs)
                RestorePlayerVitals(_actor.Health, _actor.HerbCapacity);
            _progress.ClearCarriedVitals();
        }

        // 복원을 피해로 표시하지 않도록 표시 기준을 먼저 맞춥니다.
        private void RestorePlayerVitals(int health, int herbs)
        {
            _lastHealth = Math.Min(health, _actor.MaxHealth);
            _actor.RestoreVitals(health, herbs);
        }

        // 리소스 목록이 있으면 현재 스테이지의 맵·플랫폼·몬스터를 JSON으로 조립합니다.
        private void BuildStage(IReadOnlyDataCatalog catalog)
        {
            _markersRoot = _hangEdgeRoot;
            if (_content == null) return;
            _stageId = _progress.CurrentStage != 0 ? _progress.CurrentStage : _stageRoles.VillageStage;
            _stage = new PreviewStage(_content, _stageId, catalog, _mapOrigin, _progress);
            _markersRoot = _stage.Markers;
            _monsters = _stage.Monsters.ToArray();
            _showBossGauge = _stageRoles.IsBoss(_stageId);
            _bossActive = _showBossGauge && !_progress.HasDefeatedBoss(_stageId);
            if (_bossActive)
            {
                Transform spawn = new SpawnAnchors(_markersRoot).Get("Boss_Spawn");
                // Unity 경계: 앵커 위치·몸 절반 높이는 읽는 즉시 정수로 바꿔 보스 위치를 정합니다.
                long half = _boss.ToInteger(_bossBody.transform.lossyScale.y * 0.5f);
                _boss.SetPosition(new IntegerPosition(_boss.ToInteger(spawn.position.x), checked(_boss.ToInteger(spawn.position.y) + half)));
            }
            _boss.gameObject.SetActive(false);
            if (_interactor != null) _interactor.SetTargetRoot(_stage.MapRoot);
            // 몬스터 걷는 구간이 관문에서 끊기도록 먼저 만듭니다.
            _gates = new PreviewBindGates(_markersRoot, _stageId, catalog, _progress);
        }


        private bool CanStartMonsterAttack()
        {
            if (_actor == null || _actor.BoundBy != null || _actor.CurrentState == StateKey.Stun || _motion?.IsInKnockback == true)
                return false;
            int attacking = 0;
            foreach (var driver in _monsterDrivers)
                if (driver?.HasAttack == true && ++attacking >= 2) return false;
            return true;
        }

        // 각 몬스터가 선 바닥의 끊기지 않은 구간을 찾습니다. 탐사 규칙은 PreviewWalkableSpanScanner가 소유하고 여기서는 결과만 연결합니다(S05).
        private void ApplyWalkableSpans()
        {
            if (_stage == null) return;
            var scanner = new PreviewWalkableSpanScanner(_worldUnitsPerTile);
            for (int i = 0; i < _monsters.Length; i++)
            {
                MonsterRuntime runtime = _monsters[i];
                SpriteRenderer body = _monsterDrivers[i].Body;
                // Unity 경계: 그림 크기만 정수로 바꾸고 이후 발 위치·탐사는 정수 좌표로 진행합니다.
                long half = SpatialRuntime.ToInteger(body.transform.lossyScale.y, _worldUnitsPerTile) / 2;
                long halfWidth = SpatialRuntime.ToInteger(body.bounds.extents.x, _worldUnitsPerTile);
                IntegerPosition position = runtime.Position;
                long feetX = position.X, feetY = checked(position.Y - half);
                long drop = scanner.FindFloorDrop(feetX, feetY);
                if (drop == 0) drop = -scanner.FindFloorRise(feetX, feetY);
                if (drop != 0) { runtime.SetPosition(new IntegerPosition(position.X, checked(position.Y - drop))); feetY -= drop; }
                scanner.FindSpan(feetX, feetY, half, halfWidth, true, out long min, out long max);
#if UNITY_EDITOR
                if (_verifyWalkableSpans) VerifyWalkableSpan(scanner, runtime.name, feetX, feetY, half, halfWidth, min, max);
#endif
                _monsterDrivers[i].UseWalkableSpan(min, max);
            }
#if UNITY_EDITOR
            if (_verifyWalkableSpans) ReportWalkableSpanVerification();
#endif
            if (_stageRoles.IsVillage(_stageId))
            StartMapControlsView.AddTo(_stage.MapRoot, _markersRoot, _feedbackTextPrefab, _catalog, _player);
            WorldGuideLabels.AddTo(_stage.MapRoot, _feedbackTextPrefab, _catalog, _content.GetStage(_stageId).WorldTexts);
        }

#if UNITY_EDITOR
        // 편집기 비교 모드: 지름길과 기존 경로의 구간 결과·물리 조회 수·시간을 같은 지형에서 대조합니다. 출시 빌드에는 포함되지 않습니다.
        [SerializeField, InspectorName("보행 구간 지름길 비교 (편집기)")] private bool _verifyWalkableSpans = false;
        private long _verifyFastQueries, _verifyLegacyQueries, _verifyFastTicks, _verifyLegacyTicks;
        private int _verifyMonsters, _verifyMismatches;

        private void VerifyWalkableSpan(PreviewWalkableSpanScanner scanner, string monster, long feetX, long feetY, long half, long halfWidth,
            long min, long max)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            long start = scanner.QueryCount;
            scanner.FindSpan(feetX, feetY, half, halfWidth, true, out long fastMin, out long fastMax);
            _verifyFastTicks += watch.ElapsedTicks; _verifyFastQueries += scanner.QueryCount - start;
            watch.Restart(); start = scanner.QueryCount;
            scanner.FindSpan(feetX, feetY, half, halfWidth, false, out long legacyMin, out long legacyMax);
            _verifyLegacyTicks += watch.ElapsedTicks; _verifyLegacyQueries += scanner.QueryCount - start;
            _verifyMonsters++;
            if (fastMin == legacyMin && fastMax == legacyMax && fastMin == min && fastMax == max) return;
            _verifyMismatches++;
            Debug.LogError($"보행 구간 지름길 결과가 기존과 다릅니다: {monster} 지름길 {fastMin}~{fastMax}, 기존 {legacyMin}~{legacyMax}", this);
        }

        private void ReportWalkableSpanVerification()
        {
            double frequency = System.Diagnostics.Stopwatch.Frequency / 1000.0;
            Debug.Log($"보행 구간 비교(스테이지 {_stageId}): 몬스터 {_verifyMonsters}, 불일치 {_verifyMismatches}, " +
                $"물리 조회 지름길 {_verifyFastQueries} / 기존 {_verifyLegacyQueries}, " +
                $"시간 지름길 {_verifyFastTicks / frequency:F2}ms / 기존 {_verifyLegacyTicks / frequency:F2}ms", this);
            _verifyFastQueries = _verifyLegacyQueries = _verifyFastTicks = _verifyLegacyTicks = 0;
            _verifyMonsters = _verifyMismatches = 0;
        }
#endif

        // 맵 표식에 상호작용·관문·출구를 붙입니다. 표식 이름은 맵 프리팹 기준입니다.
        private void ConnectStageObjects(IReadOnlyDataCatalog catalog)
        {
            _ledger = null;
            if (_stage == null) return;
            foreach (Transform marker in _markersRoot)
            {
                if (marker.name == "Myeongbu")
                {
                    // 조사 완료 단위가 Stage이므로 한 맵에 명부 하나만 허용합니다. 대화·해금 연결은 ConnectDialogues에서 합니다.
                    if (_ledger != null) throw new InvalidOperationException("한 맵에 명부(Myeongbu) 표식은 하나만 둘 수 있습니다.");
                    _ledger = AddTarget<LedgerInteract>(marker);
                }
                else if (marker.name == "Seonangdang")
                {
                    ShrineInteract shrine = AddTarget<ShrineInteract>(marker);
                    shrine.Connect(OpenShrine);
                    _savePoint = shrine.transform;
                }
            }
            var routes = catalog.GetTable<StageExit>().All.Where(row => row.StageID == _stageId && row.ContentEnabled).ToArray();
            var anchors = new SpawnAnchors(_markersRoot);
            foreach (StageExit route in routes)
                if (route.TriggerType == "Interact")
                {
                    StageExit definition = route;
                    AddTarget<StageDoor>(anchors.Get(route.AnchorName)).Configure(route.TargetStageID,
                        route.ArrivalAnchorName, () => CanUseExit(definition), route.PromptTextID, () => TravelExit(definition));
                }
            if (_interactor != null) _interactor.SetTargetRoot(_stage.MapRoot);
            _exit?.Dispose();
            _exit = new PreviewStageExit(_player, _stage.Area, routes, anchors, CanUseExit,
                TravelExit,
                id => { if (_textbox != null) _textbox.ShowObjective(new LanguageTextSource(catalog).Read(id)); });
            if (_followCamera != null)
            {
                // 2026-11-11 사용자 확정: 보스방도 필드와 같은 확대 추적 구도를 씁니다(기존 L09_1 고정 구도 대체).
                // Unity 경계: 정수 보정값은 카메라에 넘기는 순간에만 월드 거리로 바꿉니다.
                float wallThicknessWorld = SpatialRuntime.ToWorld(IntegerPosition.FromData(_mapWallThicknessUnits), _worldUnitsPerTile);
                float cameraMinHeightWorld = SpatialRuntime.ToWorld(IntegerPosition.FromData(_cameraMinHeightUnits), _worldUnitsPerTile);
                _followCamera.SetArea(_stage.Area.min.x + wallThicknessWorld, _stage.Area.max.x - wallThicknessWorld,
                    _stage.MapRoot.position.y + cameraMinHeightWorld, _stage.CameraSize);
                _followCamera.LookEnabled = !_stageRoles.IsLedger(_stageId);
            }
        }

        private T AddTarget<T>(Transform marker) where T : Component
        {
            var holder = new GameObject(marker.name + "_Target");
            holder.transform.SetParent(_stage.Interactables, false);
            holder.transform.position = marker.position + Vector3.up * _playerHalfSize.y;
            return holder.AddComponent<T>();
        }

        private int RemainingMonsters()
        {
            int remaining = 0;
            foreach (PreviewMonsterDriver monster in _monsterDrivers) if (!monster.IsDead) remaining++;
            return remaining;
        }

        // 시연 마무리 출구는 엔딩 영상을 본 뒤에만 열립니다. 그 전에는 출구의 BlockedTextID 안내를 씁니다.
        private const string _finishDemoExit = "FinishDemo";
        private bool CanUseExit(StageExit route) => _walkInRoute == null && (route.ExitAction == _finishDemoExit ? CanFinishDemo()
            : new ContentAccess(_progress.Progress.IsCleared).Evaluate(_catalog.GetTable<Stage>().Get(route.TargetStageID)) == ContentAccessResult.Allowed);

        // 잡몹을 다 잡은 맵을 기록합니다. 맵 1은 명부, 보스방은 보스 처치가 기준이라 제외합니다.
        // 처치한 보스는 다시 나오지 않습니다. 처치를 기록한 뒤 바로 저장하므로 사망하거나 다시 켜도 같습니다(2026-12-28).
        private void StepStageClear()
        {
            if (_bossActive && _boss.Actor.IsDead && !_progress.HasDefeatedBoss(_stageId))
            {
                _progress.MarkBossDefeated(_stageId);
                _progressSavePending = true;
            }
            TryStartEnding();
            if (_stage != null && _stageRoles.IsField(_stageId) && RemainingMonsters() == 0)
                _progress.Progress.Clear(_stageId);
        }

        // 위치 변경 때만 접촉을 확인합니다. 재접촉 자동 저장과 명시적인 휴식 요청은 구분합니다.
        private void StepSavePoint()
        {
            if (!_shrineCheckPending || _savePoint == null || _actor.IsDead || _saveFlow == null || !_saveFlow.IsPlayable || _saveFlow.IsBusy) return;
            _shrineCheckPending = false;
            SaveSnapshot saved = GameSaveContext.Current?.Session.CurrentSnapshot;
            if (saved != null && saved.UsedSavePoints.Contains(_stageId)) return;
            if (!IntegerDistance.TryWithinRadius(_player.Position, _player.FromWorld(_savePoint.position), IntegerPosition.UnitsPerTile, out _))
            { _savePointFailed = false; return; }
            // 실패한 자리에서 움직일 때마다 다시 쓰지 않습니다. 벗어났다 다시 닿거나 E키로 재시도합니다.
            if (_savePointFailed) return;
            SaveAtPoint(false);
        }

        private void DisconnectInteraction()
        {
            _interactionScope?.Dispose(); _interactionScope = null;
            if (_interactor != null) _interactor.Disconnect();
        }

        private IExecutionTarget FindExecutionTarget(out SpatialRuntime runtime)
        {
            runtime = null;
            if (_actor == null || !_actor.Locomotion.IsGrounded || !_actor.Locomotion.CanMove) return null;
            IExecutionTarget target = null;
            IntegerSquaredDistance? nearest = null;
            if (_bossActive) ConsiderExecution(_boss, _boss.Actor, ref runtime, ref target, ref nearest);
            foreach (MonsterRuntime monster in _monsters)
                ConsiderExecution(monster, monster.Actor, ref runtime, ref target, ref nearest);
#if UNITY_EDITOR
            if (_editorTests != null)
                foreach (MonsterRuntime dummy in _editorTests.ExecutionDummies)
                    if (dummy != null) ConsiderExecution(dummy, dummy.Actor, ref runtime, ref target, ref nearest);
#endif
            return target;
        }

        private void ConsiderExecution(SpatialRuntime candidate, IExecutionTarget actor, ref SpatialRuntime runtime,
            ref IExecutionTarget target, ref IntegerSquaredDistance? nearest)
        {
            if (candidate == null || !candidate.isActiveAndEnabled || actor == null || !actor.IsExposed) return;
            IntegerPosition own = _player.Position, position = candidate.Position;
            if (_actor.Facing > 0 ? position.X < own.X : position.X > own.X) return;
            if (!IntegerDistance.TryWithinRadius(position, own, IntegerPosition.FromData(CombatTuning.Get(CombatTuning.Field.ExecutionRange, _executionRangeUnits)), out var distance)
                || nearest.HasValue && distance.CompareTo(nearest.Value) >= 0) return;
            SpriteRenderer body = candidate.GetComponentInChildren<SpriteRenderer>(true);
            if (body == null || body.bounds.min.y > _playerBody.bounds.max.y || body.bounds.max.y < _playerBody.bounds.min.y) return;
            runtime = candidate; target = actor; nearest = distance;
        }

        private bool CanExecute() => FindExecutionTarget(out _) != null;
        private bool TryExecute()
        {
            IExecutionTarget target = FindExecutionTarget(out SpatialRuntime runtime);
            if (target == null) return false;
            var victimSprite = runtime is MonsterRuntime ? runtime.GetComponentInChildren<PreviewMonsterSprite>(true) : null;
            _playerSprite?.SetExecutionAnimation(victimSprite?.PlayerExecution);
            int duration = _playerSprite != null ? _playerSprite.ExecutionMilliseconds : 0;
            if (duration <= 0) throw new InvalidOperationException("플레이어 해체 애니메이션을 연결해 주세요.");
            if (runtime is MonsterRuntime)
            {
                int victimDuration = victimSprite?.ExecutionMilliseconds ?? 0;
                if (victimDuration <= 0) throw new InvalidOperationException("일반몹 해체 애니메이션을 연결해 주세요.");
                duration = Math.Max(duration, victimDuration);
            }
            if (!_actor.TryExecute(target, true)) return false;
            _executingRuntime = runtime;
            _executionRemainingMilliseconds = duration;
            _combatFeedback?.ShowExecute();
            return true;
        }

        private void ConnectGameLayer(IReadOnlyDataCatalog catalog)
        {
            GameSettings settings = GameSettingsStore.Load();
            if (_audio != null) _audio.ConnectTable(catalog, _data.Assets != null ? _data.Assets.PresentationClips : null);
            if (_audio != null) _audio.Apply(settings);
            if (_followCamera != null) _followCamera.ShakeEnabled = settings.CameraShake;
            // 맵 배경음악은 Stage.BGM_Normal·BGM_Battle의 Sound ID가 정합니다(11/20 문자열 키에서 변경).
            Stage stage = catalog.GetTable<Stage>().Get(_stageId);
            _normalMusic = stage.BGM_Normal; _battleMusic = stage.BGM_Battle;
            StartStageAmbience();
            _combat = new CombatPresence(_combatHoldMilliseconds);
            PlayStageMusic();
            _lastHealth = _actor.Health;
            if (_bossDriver != null)
            {
                _bossDriver.PlayerHit += OnBossHitPlayer;
                _bossDriver.HitResolving += OnBossHitResolving;
            }
            if (_hud != null)
            {
                CanvasGroup healthGroup = null;
                if (_healthAnchorRoot != null)
                {
                    Canvas canvas = _healthAnchorRoot.GetComponentInParent<Canvas>();
                    if (canvas == null) throw new InvalidOperationException("체력 표시 앵커의 부모 Canvas가 없습니다.");
                    healthGroup = canvas.GetComponent<CanvasGroup>();
                    if (healthGroup == null) healthGroup = canvas.gameObject.AddComponent<CanvasGroup>();
                }
                _hud.Connect(_actor, _boss.Actor, LanguageTextSource.Select(catalog.GetTable<Language>().Get(BossNameTextId(catalog))), _boss.Actor.Poise, _showBossGauge && _bossActive, healthGroup);
                _hud.ConnectText(new LanguageTextSource(catalog));
                _hud.ConnectWallet(_progress.Rewards.Wallet);
                _hud.SetSkillName(LanguageTextSource.Select(catalog.GetTable<Language>().Get(catalog.GetTable<Skill>().Get(_skillId).TextID)));
                _actor.StaminaRefused += _hud.FlashStamina;
            }
            _actor.HealthChanged += OnGameLayerHealthChanged;
            if (_parallax != null && _stage != null) _parallax.Connect(catalog, _stageId, _stage.MapRoot, _worldUnitsPerTile, FindParallaxCameraOrigin(catalog));
            if (_pause != null) _pause.Connect(catalog, _speed, _audio, settings, CanPause, SetGameInputLocked, ReturnToTitle, OnSettingsChanged);
        }

        // 보스 이름은 UnitStat 데이터가 정합니다.
        private int BossNameTextId(IReadOnlyDataCatalog catalog) => catalog.GetTable<UnitStat>().Get(_boss.Actor.Definition.ID).TextID;

        private void DisconnectGameLayer()
        {
            // 구독은 먼저 끊습니다. 메뉴 표시 종료 실패가 전투 구독을 남기지 않습니다.
            if (_bossDriver != null)
            {
                _bossDriver.PlayerHit -= OnBossHitPlayer;
                _bossDriver.HitResolving -= OnBossHitResolving;
            }
            if (_actor != null)
            {
                _actor.HealthChanged -= OnGameLayerHealthChanged;
                if (_hud != null) _actor.StaminaRefused -= _hud.FlashStamina;
            }
            SubscriptionScope.Cleanup(
                () => { if (_parallax != null) _parallax.Disconnect(); },
                () => { if (_pause != null) _pause.Disconnect(); },
                () => { if (_hud != null) _hud.Disconnect(); });
        }

        private void OnBossHitResolving(bool active) => _bossHitThisFrame = active;
        private void OnBossHitPlayer()
        {
            var combat = _boss.Combat; var reaction = combat.CurrentReaction;
            if (reaction == null || reaction.KnockbackDistance == 0) return;
            int direction = combat.CurrentPattern.Kind == BossPatternKind.CrawlCharge ? combat.Facing : Math.Sign(checked(_player.Position.X - _boss.Position.X));
            if (direction == 0) direction = combat.Facing;
            _motion.StartKnockback(direction, ResolveFieldKnockbackDistance(_player, reaction.KnockbackDistance), reaction.KnockbackTime);
        }
        private void OnGameLayerHealthChanged(int health)
        {
            if (health >= _lastHealth) { _lastHealth = health; return; }
            _lastHealth = health;
            _combat?.Engage();
            _combatFeedback?.ShowPlayerDamaged(_bossHitThisFrame, _bossHitThisFrame && (_boss.Combat.CurrentReaction?.DownTime ?? 0) > 0);
            _bossHitThisFrame = false;
            if (_hud != null) _hud.FlashDamage();
        }

        // 사망·암전·해체·결박 가르기 중에는 열지 않습니다(O04·O04_1). 텍스트박스가 열려 있어도 열 수 있습니다.
        private bool CanPause() => !_shrineRising && !_bossPhaseRunning && !_presentationLocked && !(_bossActive && _boss.Actor.IsTransitioning) && (!_saveLocked || _saveFailed) && !_modalBlocked && !_leaving && !LoadingScreen.IsActive && _actor != null && !_actor.IsDead && !PreviewScreenFade.IsActive && _actor.CurrentState != StateKey.Execute && _actor.CurrentState != StateKey.Skill1;

        private void ReturnToTitle()
        {
            if (_leaving || LoadingScreen.IsActive) return;
            if (_loadingPrefab == null) throw new InvalidOperationException("타이틀 복귀에 사용할 씬 이동 화면이 연결되지 않았습니다.");
            Instantiate(_loadingPrefab).BeginFade(_titleScene);
            _leaving = true;
            SetGameInputLocked(true);
        }

        private void OnSettingsChanged(GameSettings value)
        {
            LanguageSettings.Apply(value.Language);
            if (_textbox != null) _textbox.ConnectSkipHint(new LanguageTextSource(_catalog), value.Language);
            if (_catalog != null)
            {
                var text = new LanguageTextSource(_catalog);
                if (_hud != null)
                {
                    _hud.SetBossName(text.Read(BossNameTextId(_catalog)));
                    _hud.SetSkillName(text.Read(_catalog.GetTable<Skill>().Get(_skillId).TextID));
                }
            }
            if (_audio != null) _audio.Apply(value);
            if (_followCamera != null) _followCamera.ShakeEnabled = value.CameraShake;
        }

        // 빈 배경음 칸은 "음악 없음"입니다. 평상↔전투 전환에서 이전 음악이 남지 않도록 끕니다. 키 존재는 ResourceConnectionChecks가 검사합니다.
        // 전투 중이고 BGM_Battle이 있으면 전투 곡, 아니면 평상 곡입니다(전투 칸이 비면 평상 유지).
        // 보스방에서는 현재 페이즈의 BossState.Music이 있으면 그 곡으로 바꿉니다. 보스가 죽거나 이미 처치한 방은 음악을 끕니다.
        private void PlayStageMusic()
        {
            if (_audio == null || _combat == null) return;
            int? music = _combat.InCombat && _battleMusic.HasValue ? _battleMusic : _normalMusic;
            if (_showBossGauge) music = _bossActive && !_boss.Actor.IsDead ? _boss.Actor.Phase.Music ?? music : null;
            _audio.PlayMusic(music);
        }

        private void StepGameLayer()
        {
            if (_combat == null) return;
            bool engaged = _bossDriver != null && _bossDriver.IsEngaged;
            // IsEngaged는 부작용 없는 조회 속성이므로 하나라도 참이면 나머지를 볼 필요가 없습니다.
            for (int i = 0; !engaged && i < _monsterDrivers.Length; i++) engaged = _monsterDrivers[i].IsEngaged;
            if (engaged) _combat.Engage();
            _combat.Tick(_realElapsedMilliseconds);
            PlayStageMusic();
            if (_hud != null)
            {
                _hud.SetBright(_combat.InCombat && (_textbox == null || !_textbox.IsOpen));
                _hud.SetVisible(!PreviewScreenFade.IsActive);
            }
            _exit?.Step();
            _stage?.StepAmbushes(_player);
            StepStageClear();
            StepSavePoint();
            _gates?.Step(_actor, _attackWindow.bounds, _playerBody.bounds, ShowGateHint, _onGateOpened ??= OnGateOpenedPresentation);
            StepBossEncounterPresentation();
            _combatFeedback?.Step(Time.unscaledDeltaTime);
        }

        // 관문 안내는 UI_Lang(Notice.BindGate) 문구에 결박 가르기(스킬) 키 이름을 넣습니다. 키 배치를 바꾸면 바뀐 키를 보여 줍니다(S02).
        private const int _bindGateNoticeUiId = 52004;

        private void ShowGateHint()
        {
            if (_textbox == null) return;
            string key = KeyboardControls.ReadActionKey("Skill", id => LanguageTextSource.SelectUi(_catalog, id));
            _textbox.ShowObjective(string.Format(LanguageTextSource.SelectUi(_catalog, _bindGateNoticeUiId), key));
        }

        private void MoveToArrival()
        {
            string anchor = _progress.ArrivalAnchor;
            if (_markersRoot == null)
            {
                if (!string.IsNullOrEmpty(anchor)) throw new InvalidOperationException("요청한 도착 앵커를 찾을 표식 묶음이 없습니다: " + anchor);
                return;
            }
            if (string.IsNullOrEmpty(anchor))
            {
                if (_stage == null) return;
                // 장부방은 PlayerStart 없이 문 앞 표식만 둡니다.
                if (_stageRoles.IsLedger(_stageId))
                {
                    anchor = GetUniqueArrivalAnchor(_stageId);
                }
                else anchor = "PlayerStart";
            }
            // 명시한 도착 앵커가 잘못되면 시작점으로 대체하지 않고 진입 실패로 전달합니다.
            var anchors = new SpawnAnchors(_markersRoot);
            Vector3 point = anchors.Get(anchor).position;
            _player.SetPosition(new Vector3(point.x, point.y + _playerHalfSize.y, _player.transform.position.z));
            _progress.TakeArrival();
        }

        // 배경 시차 기준 카메라 위치: 정방향으로 처음 들어오는 자리(앞 스테이지 출구의 도착 앵커, 없으면 PlayerStart)에 섰을 때의 구도입니다.
        // 도착 지점(되돌아온 문·오른쪽 끝)과 무관하게 배경 배치가 같도록 합니다. 기준 표식이 없으면 연결 순간 카메라를 씁니다.
        private Vector3? FindParallaxCameraOrigin(IReadOnlyDataCatalog catalog)
        {
            if (_followCamera == null || _markersRoot == null) return null;
            int[] previous = catalog.GetTable<Stage>().All.Where(stage => stage.NextStage == _stageId).Select(stage => stage.ID).ToArray();
            string[] arrivals = catalog.GetTable<StageExit>().All
                .Where(row => row.ContentEnabled && row.TargetStageID == _stageId && Array.IndexOf(previous, row.StageID) >= 0)
                .Select(row => row.ArrivalAnchorName).Distinct().ToArray();
            Transform marker = _markersRoot.Find(arrivals.Length == 1 && !string.IsNullOrWhiteSpace(arrivals[0]) ? arrivals[0] : "PlayerStart");
            if (marker == null) return null;
            return _followCamera.GoalFor(marker.position + Vector3.up * _playerHalfSize.y, 1);
        }

        // 도착 표식이 발판 판정 윗면보다 조금 낮으면(발판 판정 윗면을 그림에 맞춰 올린 경우) 발이 판정 안에 묻혀 통과 발판으로 떨어집니다.
        // 스테이지(발판 충돌체)를 켠 직후 발 위 0.5칸 안에 판정 윗면이 있으면 그 윗면에 발을 맞춥니다.
        private const int _arrivalFloorSearchUnits = 50;
        private void SettleArrival()
        {
            if (_stage == null || _player == null) return;
            Vector3 position = _player.transform.position;
            float feet = position.y - _playerHalfSize.y;
            float floor = FindArrivalFloor(new Vector3(position.x, feet, position.z));
            if (floor > feet) _player.SetPosition(new Vector3(position.x, floor + _playerHalfSize.y, position.z));
        }
        private float FindArrivalFloor(Vector3 point)
        {
            Physics2D.SyncTransforms();
            float reach = SpatialRuntime.ToWorld(IntegerPosition.FromData(_arrivalFloorSearchUnits), _worldUnitsPerTile);
            float feet = point.y;
            foreach (RaycastHit2D hit in Physics2D.RaycastAll(new Vector2(point.x, point.y + reach), Vector2.down, reach))
            {
                if (hit.collider.isTrigger || hit.fraction <= 0f || hit.collider.GetComponentInParent<PlayerRuntime>() != null || hit.collider.GetComponentInParent<MonsterRuntime>() != null) continue;
                if (hit.point.y > feet) feet = hit.point.y;
            }
            return feet;
        }

        private string GetUniqueArrivalAnchor(int stageId)
        {
            string[] arrivals = _catalog.GetTable<StageExit>().All
                .Where(row => row.TargetStageID == stageId && row.ContentEnabled)
                .Select(row => row.ArrivalAnchorName).Distinct().ToArray();
            if (arrivals.Length != 1 || string.IsNullOrWhiteSpace(arrivals[0]))
                throw new InvalidOperationException("도착 앵커를 하나로 결정할 수 없습니다. StageExit 연결을 확인하고 여러 도착 지점은 이동 요청에 명시해 주세요. Stage ID: " + stageId);
            return arrivals[0];
        }

        private void LateUpdate()
        {
            _gameElapsedMilliseconds = _gameClock.AdvanceFrame(Time.deltaTime);
            _realElapsedMilliseconds = _realClock.AdvanceFrame(Time.unscaledDeltaTime);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (_subscribed && TestFeatureGate.IsEnabled) _editorTests?.StepBossTests();
#endif
            // 연출은 게임 시간 정지(잠금 연출·일시정지)와 상관없이 멈추지 않는 시간으로 진행합니다.
            _presentationPlayer?.Step(_realElapsedMilliseconds);
            StepCombatPresentationEvents();
            if (_actor != null && _actor.CurrentState == StateKey.Execute) StepExecution(0);
            FlushMonsterRewards();
            ApplyPendingProgress();
            _combatFeedback?.StepParry(Time.unscaledDeltaTime);
            // 도착 준비 후에도 로딩 화면이 닫힐 때까지 이동·출구 판정을 재개하지 않습니다.
            if (_subscribed && _loadingLocked != LoadingScreen.IsActive) SetGameInputLocked(false);
            StepShrineClose();
            StepWalkIn();
            StepDialogues();
            StepLedger();
            StepFirstNotices();
            StepProgressSave();
            StepViewedHistory();
            StepCutsceneFlow();
            // 보스 페이즈 전환·사망은 전투 갱신이 멈춘 연출 중에도 곡에 바로 반영합니다.
            if (_subscribed && _bossActive) PlayStageMusic();
            if (StepBossPhase()) return;
            if (_modalBlocked || _saveLocked || _leaving || LoadingScreen.IsActive || !_subscribed || !_player.isActiveAndEnabled || (_bossActive && !_boss.isActiveAndEnabled)) return;
            if (_stageNamePending && CanPause() && (_textbox == null || !_textbox.IsOpen))
            {
                _stageNamePending = false;
                try { _textbox.ShowStageName(LanguageTextSource.Select(_catalog.GetTable<Language>().Get(_catalog.GetTable<Stage>().Get(_stageId).TextID))); }
                catch (Exception error) { Debug.LogException(error, this); }
            }
            _facing = _actor.Facing;
            // 사망 연출이 재생 중이면 재시작(암전·다시 읽기)을 연출이 끝날 때까지 미룹니다.
            if (_presentationPlayer == null || !_presentationPlayer.IsPlaying) _deathRestart?.Step(_actor, Time.deltaTime);
            StepExecution(_gameElapsedMilliseconds);
            // 몹 이동 한계는 Inspector tile_x100 정수에서 바로 정수 좌표로 바꿉니다.
            long stageHalfWidth = IntegerPosition.FromData(_stageHalfWidthUnits);
            long combatMin = _useMapCollision ? IntegerPosition.FromData(_combatMinUnits) : -stageHalfWidth;
            long combatMax = _useMapCollision ? IntegerPosition.FromData(_combatMaxUnits) : stageHalfWidth;
            // [정수화 미적용 이유] 플레이어 이동(2026-11-17 비탈 보류)과 보스 구동(S11 보스 담당 이관)은 기존 float 경계 계약을 유지합니다.
            // 정수 한계는 이 두 호출에 넘기는 순간에만 월드 좌표로 바꿉니다. 맵 범위(Area)는 Collider 관측값입니다.
            float stageHalfWidthWorld = SpatialRuntime.ToWorld(stageHalfWidth, _worldUnitsPerTile);
            // 출구가 잠겨 있어도 맵 밖으로 나가 떨어지지 않게 맵 끝에서 막습니다.
            float moveMin = _stage != null ? _stage.Area.min.x + _playerHalfSize.x : _useMapCollision ? float.NegativeInfinity : -stageHalfWidthWorld;
            float moveMax = _stage != null ? _stage.Area.max.x - _playerHalfSize.x : _useMapCollision ? float.PositiveInfinity : stageHalfWidthWorld;
            // 암전 중 입력 차단(O09)과 수직 입력 전달은 입력 설치자가 맡습니다.
            _playerInput?.Step();
            _motion.Move(Time.deltaTime, moveMin, moveMax);
            _attackWindow.enabled = _actor.IsAttackActive;
            // 몬스터 이동 후 플레이어 판정을 확인합니다(기존 순서 유지).
            foreach (PreviewMonsterDriver monster in _monsterDrivers)
            {
                if (!monster.NeedsStep) continue;
                // 몬스터 하나의 오류가 보스·판정·출구·저장까지 멈추지 않게 개체 단위로 끊고 처음 한 번만 기록합니다.
                try { monster.Step(Time.deltaTime, combatMin, combatMax); }
                catch (Exception error)
                {
                    if (monster.FailureReported) continue;
                    monster.FailureReported = true;
                    Debug.LogException(error, this);
                }
            }
            // 보스는 고정 한계 대신 실제 맵 범위에서 막습니다. 고정 한계는 맵1 기준이라 보스방 돌진이 벽을 지나쳤습니다.
            // 보스방 좌우 벽 두께(카메라 범위와 같은 _mapWallThicknessUnits)를 빼 벽 안쪽 면에서 멈추고 벽 충돌을 알립니다.
            // Unity 경계: 맵 범위(월드)만 정수로 바꾸고 벽 두께는 정수끼리 계산합니다(S11).
            long wallThickness = IntegerPosition.FromData(_mapWallThicknessUnits);
            _bossDriver?.Step(Time.deltaTime, _stage != null ? SpatialRuntime.ToInteger(_stage.Area.min.x, _worldUnitsPerTile) + wallThickness : combatMin,
                _stage != null ? SpatialRuntime.ToInteger(_stage.Area.max.x, _worldUnitsPerTile) - wallThickness : combatMax);
            StepFields();
            CheckPlayerHits();
            FlushMonsterRewards();
            ApplyPendingProgress();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _editorTests?.HandleHotkeys();
#endif
            RefreshLabels();
            StepGameLayer();
        }

        // 해체는 양쪽 클립이 끝날 때까지 유지합니다. 일시정지·히트스톱 동안은 흐르지 않습니다.
        private void StepExecution(int milliseconds)
        {
            // 해체 중 피격(시험 해체 무적 시간)으로 끊겼으면 코어가 대상을 이미 풀었으므로 타이머만 정리합니다.
            if (_actor.CurrentState != StateKey.Execute) { _executingRuntime = null; _executionRemainingMilliseconds = 0; return; }
            if (_player == null || !_player.isActiveAndEnabled || _executingRuntime == null || !_executingRuntime.isActiveAndEnabled)
            { _actor.CancelExecution(); _executingRuntime = null; return; }
            _executionRemainingMilliseconds -= milliseconds;
            if (_executionRemainingMilliseconds <= 0)
            { _actor.CompleteExecution(_restorePoiseAfterPreviewExecution); _executingRuntime = null; }
        }

        private void RefreshLabels()
        {
            _presentation.RefreshPlayer(_actor, _playerLabel, _playerBody, _playerColor);
            _enemyView?.Refresh();
        }

        // 상태 식별자와 동작은 유지하고 화면 표시만 번역합니다.
        internal static string GetStateLabel(StateKey state) => PreviewPresentation.GetStateLabel(state);
    }
}
