using HumanGhost.Data.Storage;
using HumanGhost.Gameplay.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace HumanGhost.Gameplay.Preview
{
    // 연출 재생기(PresentationPlayer) 연결입니다. 조립자는 재생기를 만들고·프레임마다 진행시키고·해제하며, 잠금 연출의 잠금 조정자 역할을 합니다.
    // 어떤 연출을 언제 재생할지는 데이터가 정합니다. 지금은 게임 사건을 아직 보내지 않으며 개발 시험 창(F8)의 "연출 시험"에서만 재생합니다(설계 9장 3단계 전).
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
                // 텍스트박스가 없는 확인 장면에서는 재생기를 두지 않습니다. 게임 사건 연결(3단계) 때 필수 연결로 바꿉니다.
                Debug.LogWarning("텍스트박스 글꼴이 없어 연출 재생기를 연결하지 않았습니다.", this);
                return;
            }
            _presentationPlayer = new PresentationPlayer(catalog, _followCamera, _audio, _player, label.font, SetPresentationLocked, CanStartLockedPresentation);
        }

        // 잠금 연출 공통 규칙(설계 10.5): 조작 잠금, 플레이어 피해 없음, 게임 시간 정지(적·함정·투사체 정지). 끝나면 모두 되돌립니다.
        private void SetPresentationLocked(bool locked)
        {
            if (_presentationLocked == locked) return;
            _presentationLocked = locked;
            _actor?.SetCutsceneDamageBlocked(locked);
            if (_speed != null) _speed.State.SetPauseOwner(_presentationPauseOwner, locked);
            if (_input != null && _actor != null) SetGameInputLocked(locked);
        }

        // 다른 잠금·화면 소유자가 있을 때는 잠금 연출을 시작하지 않습니다(겹침 거절). 사망 연출을 위해 사망 여부는 보지 않습니다.
        private bool CanStartLockedPresentation() => _subscribed && !_modalBlocked && !_saveLocked && !_leaving && !LoadingScreen.IsActive
            && !_bossPhaseRunning && !_shrineRising && _walkInRoute == null && !PreviewScreenFade.IsActive
            && (_textbox == null || !_textbox.IsOpen) && (_pause == null || !_pause.IsOpen);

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
