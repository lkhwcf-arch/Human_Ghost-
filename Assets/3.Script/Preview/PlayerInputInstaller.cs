using System;
using HumanGhost.Gameplay.Adapters;

namespace HumanGhost.Gameplay.Preview
{
    // 플레이어 입력을 이동·상호작용 명령에 연결하고 그 수명을 소유합니다. 잠금 조건은 조립자가 모아 ApplyLock으로 넘깁니다.
    internal sealed class PlayerInputInstaller : IDisposable
    {
        private readonly PlayerLocomotionInput _input;
        private readonly PreviewPlayerMotion _motion;
        private readonly PlayerActor _actor;
        private readonly PlayerInteractor _interactor;
        private SubscriptionScope _scope;

        // interactor는 없을 수 있습니다(없으면 상호작용 입력이 매달리기 잡기로 동작).
        public PlayerInputInstaller(PlayerLocomotionInput input, PreviewPlayerMotion motion, PlayerActor actor, PlayerInteractor interactor)
        {
            _input = input != null ? input : throw new ArgumentNullException(nameof(input));
            _motion = motion ?? throw new ArgumentNullException(nameof(motion));
            _actor = actor ?? throw new ArgumentNullException(nameof(actor));
            _interactor = interactor;
        }

        public bool IsInstalled => _scope != null;

        public void Install()
        {
            if (_scope != null) throw new InvalidOperationException("플레이어 입력이 이미 연결됐습니다.");
            _scope = SubscriptionScope.Open(Connect);
        }

        private void Connect(SubscriptionScope scope)
        {
            PlayerLocomotionInput input = _input;
            PreviewPlayerMotion motion = _motion;
            PlayerActor actor = _actor;
            Action jump = scope.Guard(motion.StartJump);
            Action rejected = scope.Guard(motion.OnJumpRejected);
            Action interact = scope.Guard(OnInteract);
            Action<int> vertical = scope.Guard<int>(OnVertical);
            Action<int, int, int> move = (direction, distance, duration) => { if (!scope.IsDisposed) motion.StartRoll(direction, distance, duration); };
            scope.Add(() => input.TryDropThrough = null); input.TryDropThrough = motion.TryDropThrough;
            scope.Add(() => input.JumpAccepted -= jump); input.JumpAccepted += jump;
            scope.Add(() => input.JumpRejected -= rejected); input.JumpRejected += rejected;
            scope.Add(() => input.InteractPressed -= interact); input.InteractPressed += interact;
            scope.Add(() => input.VerticalPressed -= vertical); input.VerticalPressed += vertical;
            scope.Add(() => actor.RollRequested -= move); actor.RollRequested += move;
            scope.Add(() => actor.SkillStarted -= move); actor.SkillStarted += move;
        }

        private void OnInteract() { if (_interactor != null) _interactor.Press(); else _motion.TryGrab(); }

        // 수직 입력으로 사다리와 턱을 조작합니다. 맵 상호작용은 Interact 입력이 담당합니다.
        private void OnVertical(int direction)
        {
            if (_motion.TryUseLadder(direction)) return;
            if (_motion.IsHanging) _motion.OnVerticalPressed(direction);
        }

        // 조립자가 모은 잠금 조건을 적용합니다. 연결 전·해제 뒤에는 잠긴 상태를 유지합니다.
        public void ApplyLock(bool locked)
        {
            if (_scope == null) return;
            _motion.DiscardBufferedInput();
            _input.DiscardBufferedInput();
            _input.SetLocked(locked);
        }

        // 암전 중 입력은 받지 않습니다(O09). 수직 입력은 매 프레임 이동에 넘깁니다.
        public void Step()
        {
            if (_scope == null) return;
            if (_input.enabled == PreviewScreenFade.IsActive) _input.enabled = !PreviewScreenFade.IsActive;
            _motion.SetVerticalInput(_input.VerticalDirection);
        }

        public void Dispose()
        {
            SubscriptionScope scope = _scope;
            if (scope == null) return;
            _scope = null;
            SubscriptionScope.Cleanup(scope.Dispose, () => { if (_input != null) _input.SetLocked(true); });
        }
    }
}
