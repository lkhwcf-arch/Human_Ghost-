using UnityEngine;
using UnityEngine.SceneManagement;

namespace HumanGhost.Gameplay.Preview
{
    // 사망하면 암전 뒤 씬을 다시 읽습니다. 진행·위치는 이어하기와 같은 경로로 마지막 저장에서 복원합니다.
    internal sealed class PreviewDeathRestart : System.IDisposable
    {
        // 1500ms를 어두워짐·검은 화면·밝아짐으로 나눕니다. Dead 애니 원본 전까지 보여 줄 시간은 개발 값입니다.
        private const int _deathAnimationMilliseconds = 600;
        private const int _fadeStepMilliseconds = 500;
        private readonly string _scene;
        private int _deadMilliseconds;
        private MillisecondClock _clock;
        private bool _restarting;
        private readonly SubscriptionScope _lifetime = new SubscriptionScope();

        private readonly System.Func<bool> _isSaving;
        private readonly System.Action _restore;
        public PreviewDeathRestart(string scene, System.Func<bool> isSaving, System.Action restore)
        {
            _scene = scene;
            _isSaving = isSaving ?? throw new System.ArgumentNullException(nameof(isSaving));
            _restore = restore ?? throw new System.ArgumentNullException(nameof(restore));
        }

        public void Step(PlayerActor actor, float seconds)
        {
            if (_lifetime.IsDisposed || _restarting || !actor.IsDead || PreviewScreenFade.IsActive) return;
            _deadMilliseconds += System.Math.Min(_clock.AdvanceFrame(seconds), _deathAnimationMilliseconds - _deadMilliseconds);
            if (_deadMilliseconds < _deathAnimationMilliseconds) return;
            // 쓰는 중인 저장이 끝난 뒤 돌아갑니다. 진행과 위치가 서로 다른 저장에서 복원되지 않게 합니다.
            if (_isSaving()) return;
            _restarting = true;
            string scene = _scene;
            PreviewScreenFade.Run(_fadeStepMilliseconds, _fadeStepMilliseconds, _fadeStepMilliseconds, _lifetime.Guard(() =>
            {
                _restore();
                SceneManager.LoadScene(scene);
            }));
        }

        public void Dispose() => _lifetime.Dispose();
    }
}
