#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Linq;
using HumanGhost.Data.Definitions;
using HumanGhost.Data.Storage;
using HumanGhost.Gameplay.Adapters;
using HumanGhost.Gameplay.Presentation;
using UnityEngine;
using UnityEngine.InputSystem;
#if UNITY_EDITOR
using UnityEngine.SceneManagement;
#endif

namespace HumanGhost.Gameplay.Preview
{
    // 개발 시험 창(F8)·피드백 QA·어그로 시험·H키와 편집기 전용 더미·테스트 이동을 소유합니다. 출시 빌드에는 포함되지 않습니다.
    // 시험 가능 여부·씬 이동·오류 보고는 조립자가 넘긴 콜백으로만 묻습니다.
    internal sealed partial class EditorTestInstaller : IDisposable
    {
        private enum BossTestCommand { None, Travel, Kill, Expose, Stop, Pattern }
        private readonly int _windowId;
        private readonly IReadOnlyDataCatalog _catalog;
        private readonly StageRoles _stageRoles;
        private readonly GameProgressState _progress;
        private readonly int _stageId;
        private readonly PlayerRuntime _player;
        private readonly BossRuntime _boss;
        private readonly bool _bossActive;
        private readonly PreviewBossDriver _bossDriver;
        private readonly IReadOnlyList<PreviewMonsterDriver> _monsterDrivers;
        private readonly PreviewFollowCamera _followCamera;
        private readonly Func<bool> _canUseTests;
        private readonly Action<int, string> _goToStage;
        private readonly Func<int, string> _arrivalAnchor;
        private readonly Action<Exception> _reportError;
        private bool _installed;
        private BossTestCommand _bossTestCommand;
        private int _bossTestPattern;
        private bool _bossTestOpen, _bossTestCursor;
        private string _bossTestStatus = "";
        private string _feedbackQaReport = "";
        // [정수화 미적용 이유] IMGUI(GUI.Window) 창 위치·크기입니다. 에디터 시험 화면 표시용입니다.
        private Rect _bossTestRect = new Rect(20, 40, 560, 620);
        // [정수화 미적용 이유] IMGUI 스크롤 위치(GUI API)입니다.
        private Vector2 _bossTestScroll;
        private GUIStyle _bossTestWindowStyle, _bossTestButtonStyle, _bossTestLabelStyle, _bossTestToggleStyle;

        // canUseTests: 조립자 상태(저장·로딩·모달·대화 등)로 시험 명령을 받을 수 있는지. bossDriver·followCamera는 없을 수 있습니다.
        public EditorTestInstaller(int windowId, IReadOnlyDataCatalog catalog, StageRoles stageRoles, GameProgressState progress, int stageId,
            PlayerRuntime player, BossRuntime boss, bool bossActive, PreviewBossDriver bossDriver, IReadOnlyList<PreviewMonsterDriver> monsterDrivers,
            PreviewFollowCamera followCamera, Func<bool> canUseTests, Action<int, string> goToStage, Func<int, string> arrivalAnchor,
            Action<Exception> reportError
#if UNITY_EDITOR
            // 편집기 전용: 이동 조건·일시정지 닫기·더미 원본·맵 범위·배치 축척과 바닥 조회·더미 드라이버 생성·소리·명중 연출·해체 취소·상호작용 갱신·소속 씬.
            , Func<bool> canTravel, Action closePause, StageContentSet content, PreviewStage stage, float worldUnitsPerTile
            , Func<Vector2, PreviewCollision> collisionFor, Func<MonsterRuntime, PreviewMonsterDriver> createDummyDriver, GameAudio audio
            , Action<HitOutcome, SpriteRenderer, Vector3, int> showHit, Action<SpatialRuntime> cancelExecution, Action refreshInteraction, Scene scene
#endif
            )
        {
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _stageRoles = stageRoles ?? throw new ArgumentNullException(nameof(stageRoles));
            _progress = progress ?? throw new ArgumentNullException(nameof(progress));
            _player = player != null && player.Actor != null ? player : throw new ArgumentException("초기화된 플레이어를 연결해 주세요.", nameof(player));
            _boss = boss != null ? boss : throw new ArgumentNullException(nameof(boss));
            _monsterDrivers = monsterDrivers ?? throw new ArgumentNullException(nameof(monsterDrivers));
            _canUseTests = canUseTests ?? throw new ArgumentNullException(nameof(canUseTests));
            _goToStage = goToStage ?? throw new ArgumentNullException(nameof(goToStage));
            _arrivalAnchor = arrivalAnchor ?? throw new ArgumentNullException(nameof(arrivalAnchor));
            _reportError = reportError ?? throw new ArgumentNullException(nameof(reportError));
            _windowId = windowId; _stageId = stageId; _bossActive = bossActive; _bossDriver = bossDriver; _followCamera = followCamera;
#if UNITY_EDITOR
            _canTravel = canTravel ?? throw new ArgumentNullException(nameof(canTravel));
            _closePause = closePause ?? throw new ArgumentNullException(nameof(closePause));
            _collisionFor = collisionFor ?? throw new ArgumentNullException(nameof(collisionFor));
            _createDummyDriver = createDummyDriver ?? throw new ArgumentNullException(nameof(createDummyDriver));
            _showHit = showHit ?? throw new ArgumentNullException(nameof(showHit));
            _cancelExecution = cancelExecution ?? throw new ArgumentNullException(nameof(cancelExecution));
            _refreshInteraction = refreshInteraction ?? throw new ArgumentNullException(nameof(refreshInteraction));
            _content = content; _stage = stage; _worldUnitsPerTile = worldUnitsPerTile; _audio = audio; _scene = scene;
#endif
        }

        public bool IsInstalled => _installed;
        private PlayerActor Actor => _player.Actor;

        // 시험 기능은 요청 때 객체를 만들므로 설치 시 구독할 것이 없습니다. 만든 창·더미는 Dispose에서 모두 정리합니다.
        public void Install()
        {
            if (_installed) throw new InvalidOperationException("개발 시험 도구가 이미 연결됐습니다.");
            _installed = true;
        }

        public void Dispose()
        {
            if (!_installed) return;
            _installed = false;
            SubscriptionScope.Cleanup(CloseBossTests
#if UNITY_EDITOR
                , ClearEditorHitDummy, ClearEditorExecutionDummies
#endif
                );
        }

        public void StepBossTests()
        {
            if (!_installed) return;
            if (Keyboard.current != null && Keyboard.current.f8Key.wasPressedThisFrame)
            {
                if (!_bossTestOpen) { _bossTestCursor = Cursor.visible; _bossTestOpen = true; Cursor.visible = true; }
                else CloseBossTests();
            }
            StepPresentationTests();
            BossTestCommand command = _bossTestCommand;
            _bossTestCommand = BossTestCommand.None;
            if (command == BossTestCommand.None || !_canUseTests()) return;
            try
            {
                if (command == BossTestCommand.Travel)
                {
                    if (_progress.HasDefeatedBoss(_stageRoles.FirstBossStage)) { _bossTestStatus = "이미 처치한 진행입니다. 새 게임으로 시험해 주세요."; return; }
                    string arrival = _arrivalAnchor(_stageRoles.FirstBossStage);
                    CloseBossTests(); _goToStage(_stageRoles.FirstBossStage, arrival); return;
                }
                if (!_bossActive || _boss == null || _boss.Actor == null || _boss.Actor.IsDead) return;
                if ((command == BossTestCommand.Stop || command == BossTestCommand.Pattern) && _bossDriver == null) return;
                if (command == BossTestCommand.Stop)
                { _bossDriver.AutomaticPatterns = !_bossDriver.AutomaticPatterns; _boss.Combat.Release(); return; }
                if (command == BossTestCommand.Pattern)
                {
                    _bossDriver.AutomaticPatterns = false; _boss.Combat.Release();
                    _bossTestStatus = _boss.TryStartPattern(_bossTestPattern) ? "선택한 패턴을 실행합니다." : "현재 노출·무적 상태에서는 패턴을 시작할 수 없습니다.";
                }
                else
                {
                    _boss.Combat?.Release();
                    _bossTestStatus = _boss.Actor.ReceiveHit(command == BossTestCommand.Kill ? _boss.Actor.Health : 0,
                        command == BossTestCommand.Expose ? _boss.Actor.Poise : 0) ? "시험 요청을 적용했습니다." : "현재 상태에서 요청이 거부됐습니다.";
                }
            }
            catch (Exception error) { _bossTestStatus = error.Message; _reportError(error); }
        }

        // 조립자의 OnGUI에서 부릅니다.
        public void DrawGui()
        {
            if (!_installed || !_bossTestOpen || !TestFeatureGate.IsEnabled) return;
            if (_bossTestWindowStyle == null)
            {
                // 시험 화면의 표시 크기입니다. 게임 규칙·콘텐츠 데이터와 무관합니다.
                _bossTestWindowStyle = new GUIStyle(GUI.skin.window) { fontSize = 22, padding = new RectOffset(16, 16, 38, 16) };
                _bossTestButtonStyle = new GUIStyle(GUI.skin.button) { fontSize = 20, fixedHeight = 48, wordWrap = true };
                _bossTestLabelStyle = new GUIStyle(GUI.skin.label) { fontSize = 18, wordWrap = true };
                _bossTestToggleStyle = new GUIStyle(GUI.skin.toggle) { fontSize = 18, wordWrap = true };
            }
            Matrix4x4 previousMatrix = GUI.matrix;
            bool previousEnabled = GUI.enabled;
            try
            {
                float scale = Mathf.Max(0.1f, Screen.height / 720f);
                float width = Screen.width / scale, height = Screen.height / scale;
                _bossTestRect.width = Mathf.Min(560, width);
                _bossTestRect.height = Mathf.Min(620, height);
                _bossTestRect.x = Mathf.Clamp(_bossTestRect.x, 0, Mathf.Max(0, width - _bossTestRect.width));
                _bossTestRect.y = Mathf.Clamp(_bossTestRect.y, 0, Mathf.Max(0, height - _bossTestRect.height));
                GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
                _bossTestRect = GUILayout.Window(_windowId, _bossTestRect, DrawBossTests, "개발 시험 · F8 닫기", _bossTestWindowStyle);
            }
            finally { GUI.matrix = previousMatrix; GUI.enabled = previousEnabled; }
        }

        private void DrawBossTests(int id)
        {
            bool canUse = _canUseTests();
            _bossTestScroll = GUILayout.BeginScrollView(_bossTestScroll);
            GUILayout.Label("시험 조작은 임시 진행을 변경합니다. 저장하면 기록될 수 있습니다.", _bossTestLabelStyle);
            if (GUILayout.Button("피드백 QA 진단 갱신", _bossTestButtonStyle)) _feedbackQaReport = CaptureFeedbackQa();
            if (GUILayout.Button("QA 진단 기록 복사", _bossTestButtonStyle))
            { _feedbackQaReport = CaptureFeedbackQa(); GUIUtility.systemCopyBuffer = _feedbackQaReport; }
            if (!string.IsNullOrEmpty(_feedbackQaReport)) GUILayout.Label(_feedbackQaReport, _bossTestLabelStyle);
            DrawAggroTests();
            DrawPresentationTests(canUse);
            GUI.enabled = canUse;
            if (GUILayout.Button("보스방으로 바로 이동", _bossTestButtonStyle)) _bossTestCommand = BossTestCommand.Travel;
            GUI.enabled = canUse && _bossActive && _boss != null && _boss.Actor != null && !_boss.Actor.IsDead;
            if (GUILayout.Button("보스 처치 · 엔딩 흐름 확인", _bossTestButtonStyle)) _bossTestCommand = BossTestCommand.Kill;
            if (GUILayout.Button("체세 붕괴 · 해체 확인", _bossTestButtonStyle)) _bossTestCommand = BossTestCommand.Expose;
            if (_bossDriver != null && _boss != null && _boss.Combat != null)
            {
                if (GUILayout.Button("패턴 자동 선택: " + (_bossDriver.AutomaticPatterns ? "켜짐" : "꺼짐"), _bossTestButtonStyle)) _bossTestCommand = BossTestCommand.Stop;
                for (int i = 0; i < _boss.Combat.PatternCount; i++)
                    if (GUILayout.Button("패턴 " + (i + 1) + " 실행 · " + _boss.Combat.GetPattern(i).Key, _bossTestButtonStyle))
                    { _bossTestPattern = i; _bossTestCommand = BossTestCommand.Pattern; }
            }
            GUI.enabled = true;
            GUILayout.Label(_bossTestStatus, _bossTestLabelStyle);
            GUILayout.EndScrollView();
            GUI.DragWindow(new Rect(0, 0, _bossTestRect.width, 32));
        }

        public string CaptureFeedbackQa()
        {
            var report = new System.Text.StringBuilder();
            report.AppendLine("인귀 1116 피드백 QA · " + DateTimeOffset.Now.ToString("O"));
            report.AppendLine("맵 " + _stageId + " | 일반몹 " + _monsterDrivers.Count + " | 보스 추적 " + (_bossDriver?.IsEngaged ?? false));
            PlayerActor actor = Actor;
            if (actor != null)
            {
                report.AppendLine("플레이어 " + actor.CurrentState + " | 접지 " + actor.Locomotion.IsGrounded +
                    " | 매달림 " + actor.IsHanging + " | 턱 보호 " + actor.IsTraversalProtected + " | 무적 " + actor.IsInvulnerable);
                report.AppendLine("HP " + actor.Health + "/" + actor.MaxHealth + " | 약초 " + actor.HerbCount + "/" + actor.HerbCapacity);
            }
            if (_followCamera != null) report.AppendLine("카메라 크기 " + _followCamera.BaseSize.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
            if (_progress.Rewards != null)
                report.AppendLine("혼 " + _progress.Rewards.Wallet.GetBalance(MonsterRewards.SoulCurrencyId) +
                    " | 엽전 " + _progress.Rewards.Wallet.GetBalance(MonsterRewards.CoinCurrencyId));
            foreach (var driver in _monsterDrivers) report.AppendLine(driver.ReadFeedbackQa());
            return report.ToString();
        }

        private void CloseBossTests()
        {
            ClearAggroTests();
            if (_bossTestOpen) Cursor.visible = _bossTestCursor;
            _bossTestOpen = false; _bossTestCommand = BossTestCommand.None;
        }

        // H: 보스 기본 피해를 플레이어에게 줍니다(조립자가 차단 상태를 확인한 뒤 부름).
        public void HandleHotkeys()
        {
            if (!_installed) return;
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || !TestFeatureGate.IsEnabled) return;
            if (keyboard.hKey.wasPressedThisFrame)
                { if (_bossActive) Actor.ReceiveHit(CombatMath.Damage(_boss.Actor.Definition, Actor.CombatStats, 0, false)); }
        }

#if UNITY_EDITOR
        private readonly Func<bool> _canTravel;
        private readonly Action _closePause;
        private readonly StageContentSet _content;
        private readonly PreviewStage _stage;
        // [정수화 미적용 이유] 더미 배치용 타일당 월드 거리(Transform 경계)입니다. 판정·상태에 쓰지 않습니다.
        private readonly float _worldUnitsPerTile;
        // [정수화 미적용 이유] 더미 절반 크기(월드)로 바닥 조회용 PreviewCollision(float Physics2D 계약)을 만드는 콜백입니다.
        private readonly Func<Vector2, PreviewCollision> _collisionFor;
        private readonly Func<MonsterRuntime, PreviewMonsterDriver> _createDummyDriver;
        private readonly GameAudio _audio;
        // [정수화 미적용 이유] 시험 대상 명중 연출 콜백입니다. 위치는 Transform 표시 위치입니다.
        private readonly Action<HitOutcome, SpriteRenderer, Vector3, int> _showHit;
        private readonly Action<SpatialRuntime> _cancelExecution;
        private readonly Action _refreshInteraction;
        private readonly Scene _scene;

        // 출시 빌드 미리보기에서는 이동·더미 생성 테스트 메뉴를 모두 막습니다(조건은 조립자의 CanEditorTravel).
        public void TravelToTestRoom(bool boss)
        {
            if (!_installed || !_canTravel()) return;
            _closePause();
            int targetStage = boss ? _stageRoles.FirstBossStage : _stageRoles.LedgerStage;
            _goToStage(targetStage, _arrivalAnchor(targetStage));
        }

        // 정방향 입구로 이동합니다. 도착 앵커가 여러 개인 스테이지(예: 갈림길)도 데이터로 하나를 고릅니다.
        public void TravelToStageEntrance(int stageId)
        {
            if (!_installed || !_canTravel()) return;
            string anchor = GetForwardArrivalAnchor(stageId);
            _closePause();
            _goToStage(stageId, anchor);
        }

        // Stage.NextStage로 이 스테이지를 가리키는 앞 스테이지의 출구 도착 앵커를 씁니다. 앵커 이름을 코드에 두지 않습니다.
        private string GetForwardArrivalAnchor(int stageId)
        {
            int[] previous = _catalog.GetTable<Stage>().All.Where(stage => stage.NextStage == stageId).Select(stage => stage.ID).ToArray();
            string[] arrivals = _catalog.GetTable<StageExit>().All
                .Where(row => row.ContentEnabled && row.TargetStageID == stageId && Array.IndexOf(previous, row.StageID) >= 0)
                .Select(row => row.ArrivalAnchorName).Distinct().ToArray();
            if (arrivals.Length != 1 || string.IsNullOrWhiteSpace(arrivals[0]))
                throw new InvalidOperationException("정방향 입구를 하나로 정할 수 없습니다. Stage.NextStage와 StageExit 연결을 확인해 주세요. Stage: " + stageId);
            return arrivals[0];
        }

        private static void DestroyOwned(GameObject target)
        {
            if (target == null) return;
            target.SetActive(false);
            if (Application.isPlaying) UnityEngine.Object.Destroy(target);
            else UnityEngine.Object.DestroyImmediate(target);
        }
#endif
    }
}
#endif
