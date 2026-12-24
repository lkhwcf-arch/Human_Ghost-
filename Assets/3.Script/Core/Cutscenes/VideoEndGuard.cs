using System;

namespace HumanGhost.Gameplay
{
    // 디코더가 끝을 알리지 않을 때의 대비책입니다. 영상 중간의 멈춤·반복·일시정지는 영상을 끝내지 않습니다.
    public sealed class VideoEndGuard
    {
        private const int _holdMilliseconds = 150;
        private int _lastFrameMilliseconds;
        public void Reset() => _lastFrameMilliseconds = 0;
        public bool Step(bool prepared, bool paused, bool looping, bool atLastFrame, int elapsedMilliseconds)
        {
            if (elapsedMilliseconds < 0) throw new ArgumentOutOfRangeException(nameof(elapsedMilliseconds));
            bool lastFrame = prepared && !paused && !looping && atLastFrame;
            if (!lastFrame) { Reset(); return false; }
            _lastFrameMilliseconds += Math.Min(elapsedMilliseconds, _holdMilliseconds - _lastFrameMilliseconds);
            return _lastFrameMilliseconds == _holdMilliseconds;
        }
    }
}
