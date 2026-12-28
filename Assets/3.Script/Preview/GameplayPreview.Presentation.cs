using HumanGhost.Data.Definitions;
using HumanGhost.Data.Storage;
using HumanGhost.Gameplay.Adapters;
using HumanGhost.Gameplay.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace HumanGhost.Gameplay.Preview
{
    // 연출 재생기(PresentationPlayer) 연결입니다. 조립자는 재생기를 만들고·프레임마다 진행시키고·해제하며, 잠금 연출의 잠금 조정자 역할을 합니다.
    // 어떤 연출을 언제 재생할지는 데이터가 정합니다. 게임 사건은 아래 두 묶음에서 보내고, 개발 시험 창(F8)의 "연출 시험"에서도 재생할 수 있습니다.
    public sealed partial class GameplayPreview
    {
        private PresentationPlayer _presentationPlayer;
        private bool _presentationLocked;
        // 게임 속도 정지 소유자 표식입니다. 보스 2페이즈·저장의 정지와 따로 세어 서로 풀지 않게 합니다.
        private readonly object _presentationPauseOwner = new object();

        // 맵 준비 중 전투 연출 설치 뒤에 부릅니다. 문구 글꼴은 텍스트박스와 같은 글꼴을 씁니다(씬 수정 없이 한글 글꼴 재사용).
        private void InstallPresentationPlayer(IReadOnlyDataCatalog catalog)
        {
            Text label = _textbox != null ? _textbox.GetComponentInChildren<Text>(true) : null;
            if (label == null || label.font == null)
            {
                // 텍스트박스가 없는 확인 장면에서는 재생기를 두지 않습니다. 사건을 보내는 쪽은 재생기가 없으면 아무것도 하지 않습니다.
                Debug.LogWarning("텍스트박스 글꼴이 없어 연출 재생기를 연결하지 않았습니다.", this);
                return;
            }
            _presentationPlayer = new PresentationPlayer(catalog, _progress, _followCamera, _audio, _player, label.font, SetPresentationLocked, CanStartLockedPresentation);
        }

        // 잠금 연출 공통 규칙(설계 10.5): 조작 잠금, 플레이어 피해 없음, 게임 시간 정지(적·함정·투사체 정지). 끝나면 모두 되돌립니다.
        private void SetPresentationLocked(bool locked)
        {
            if (_presentationLocked == locked) return;
            _presentationLocked = locked;
            RefreshDamageBlock();
            if (_speed != null) _speed.State.SetPauseOwner(_presentationPauseOwner, locked);
            if (_input != null && _actor != null) SetGameInputLocked(locked);
        }

        // 다른 잠금·화면 소유자가 있을 때는 잠금 연출을 시작하지 않습니다(겹침 거절). 사망 연출을 위해 사망 여부는 보지 않습니다.
        private bool CanStartLockedPresentation() => _subscribed && !_modalBlocked && !_saveLocked && !_leaving && !LoadingScreen.IsActive
            && !_bossPhaseRunning && !_shrineRising && _walkInRoute == null && !PreviewScreenFade.IsActive
            && (_textbox == null || !_textbox.IsOpen) && (_pause == null || !_pause.IsOpen);

        // ---- 게임 사건 → 연출 재생기(설계 10.7 3단계, 12/24 첫 연결) ----
        // 사건은 종류·대상 ID·위치만 보냅니다. 어떤 연출을 재생할지, 재생할지 말지는 PresentationCue 데이터가 정합니다(맞는 행이 없으면 아무것도 안 함).

        // 이 방에 들어온 뒤 보스 등장 사건을 보냈는지입니다. 조립자는 방(씬)마다 새로 만들어지므로 방에 들어올 때마다 다시 보냅니다.
        private bool _bossEncounterSent;
        // 관문 열림 통지 대리자입니다. 프레임마다 새로 만들지 않도록 처음 한 번 만들어 둡니다.
        private System.Action<Vector3> _onGateOpened;

        // 보스가 이 방에서 처음 플레이어를 쫓기 시작할 때 한 번 보냅니다. 대상 ID는 보스의 UnitStat ID라 새 보스도 코드 수정 없이 연결됩니다.
        // 대화·저장·로딩 등 다른 화면 소유자가 있는 동안은 보내지 않고 기다렸다가, 끝나면 보냅니다(잠금 연출이 거절되어 사라지지 않게).
        private void StepBossEncounterPresentation()
        {
            if (_bossEncounterSent || _presentationPlayer == null || _bossDriver == null || !_bossDriver.IsEngaged) return;
            if (!_bossActive || _boss.Actor == null || _boss.Actor.IsDead || !CanStartLockedPresentation()) return;
            _bossEncounterSent = true;
            _presentationPlayer.TryPlay(PresentationEventKind.BossEncounterStarted, _boss.Actor.Definition.ID, _boss.transform.position);
        }

        private void OnGateOpenedPresentation(Vector3 position) => _presentationPlayer?.TryPlay(PresentationEventKind.GateOpened, 0, position);

        private void SendShrineRestPresentation()
        {
            if (_presentationPlayer != null && _player != null) _presentationPlayer.TryPlay(PresentationEventKind.ShrineRest, 0, _player.transform.position);
        }

        // ---- 전투 사건(12/24 연결) ----
        // 처치·해체는 보상 확정 뒤 한 번 보냅니다. 해체로 쓰러뜨리면 UNIT_EXECUTED만 보냅니다(사건 하나에 연출 하나).
        private void SendMonsterDefeatPresentation(MonsterActor actor, MonsterRuntime runtime)
        {
            if (_presentationPlayer == null || actor == null) return;
            Vector3 position = runtime != null ? runtime.transform.position : _player.transform.position;
            _presentationPlayer.TryPlay(actor.WasExecuted ? PresentationEventKind.UnitExecuted : PresentationEventKind.UnitDefeated,
                actor.Definition.ID, position);
        }

        // 페이즈 전환이 시작될 때 StepBossPhase가 부릅니다. 대상 ID는 새로 들어간 BossState ID입니다.
        private void SendBossPhasePresentation()
        {
            _presentationPlayer?.TryPlay(PresentationEventKind.BossPhaseChanged, _boss.Actor.Phase.ID, _boss.transform.position);
        }

        // 지난 프레임 상태와 비교해 "바뀐 순간"에 한 번만 보냅니다. 전투 코어·이동 코드를 바꾸지 않고 상태만 읽습니다.
        private bool _playerDeathSent, _playerLanding, _bossDefeatSent, _bossExecuting;

        // 조립자 LateUpdate에서 연출 진행 바로 뒤에 부릅니다.
        private void StepCombatPresentationEvents()
        {
            if (_presentationPlayer == null || !_subscribed || _actor == null) return;
            // 사망: 몬스터에 의한 사망과 낙사를 나누지 않습니다(12/24 확정). 방(씬)마다 한 번입니다.
            // 대화·저장 등으로 잠금 연출을 시작할 수 없는 동안은 보냈다고 표시하지 않고 기다립니다(거절되어 사라지지 않게).
            bool canSend = CanStartLockedPresentation() && !_presentationPlayer.IsLocked;
            if (_actor.IsDead && !_playerDeathSent && canSend)
            {
                _playerDeathSent = true;
                _presentationPlayer.TryPlay(PresentationEventKind.PlayerDied, 0, _player.transform.position);
            }
            // 세게 착지: 데이터의 LandFallHeight를 넘어 착지 동작(Land)이 시작된 순간입니다.
            bool landing = _actor.CurrentState == StateKey.Land;
            if (landing && !_playerLanding) _presentationPlayer.TryPlay(PresentationEventKind.PlayerLandedHard, 0, _player.transform.position);
            _playerLanding = landing;
            // 보스 처치: 해체 중(Execute)이던 보스가 쓰러지면 해체, 아니면 처치입니다. 대상 ID는 보스 UnitStat ID입니다.
            if (_bossActive && _boss.Actor != null && !_bossDefeatSent)
            {
                // 해체 여부는 살아 있는 동안만 갱신합니다. 기다리는 사이 바뀌면 해체가 처치로 잘못 나갑니다.
                if (!_boss.Actor.IsDead) _bossExecuting = _boss.Actor.CurrentState == StateKey.Execute;
                else if (canSend)
                {
                    _bossDefeatSent = true;
                    _presentationPlayer.TryPlay(_bossExecuting ? PresentationEventKind.UnitExecuted : PresentationEventKind.UnitDefeated,
                        _boss.Actor.Definition.ID, _boss.transform.position);
                }
            }
        }

        // ReleaseLifetime에서 부릅니다. Dispose가 진행 중 연출을 취소하고 잠금·화면·카메라를 되돌립니다.
        private void DisconnectPresentation()
        {
            PresentationPlayer player = _presentationPlayer;
            _presentationPlayer = null;
            try { player?.Dispose(); }
            finally { SetPresentationLocked(false); }
        }
    }
}
