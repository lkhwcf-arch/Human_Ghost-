using System;
using System.Collections.Generic;
using HumanGhost.Data.Definitions;
using UnityEngine;

namespace HumanGhost.Gameplay.Preview
{
    // CSV StateKey에 연결한 클립을 표시합니다. 재생은 판정·상태 전환을 변경하지 않습니다.
    public abstract class PreviewStateSprite : MonoBehaviour
    {
        [Serializable]
        private sealed class StateFrame
        {
            [SerializeField] private StateKey _state = StateKey.Idle;
            [SerializeField] private Sprite _sprite = null;
            public StateKey State => _state;
            public Sprite Sprite => _sprite;
        }
        [SerializeField, InspectorName("표시 렌더러")] private SpriteRenderer _renderer = null;
        [SerializeField, InspectorName("기본 프레임")] private Sprite _fallback = null;
        [SerializeField, InspectorName("상태별 프레임")] private StateFrame[] _frames = Array.Empty<StateFrame>();
        [Serializable]
        private sealed class AttackFrames
        {
            [SerializeField, Min(0)] private int _hit = 0;
            [SerializeField, Min(0)] private int _first = 0;
            [SerializeField, Min(0)] private int _contact = 1;
            [SerializeField, Min(0)] private int _recovery = 2;
            [SerializeField, Min(0)] private int _end = 3;
            public int Hit => _hit;
            public int First => _first;
            public int Contact => _contact;
            public int Recovery => _recovery;
            public int End => _end;
        }
        [Serializable]
        private sealed class StateAnimation
        {
            [SerializeField] private StateKey _state = StateKey.Idle;
            [SerializeField] private AnimationClip _clip = null;
            public StateKey State => _state;
            public AnimationClip Clip => _clip;
            [SerializeField, InspectorName("타격별 표시 프레임 (0부터, 끝 미포함)")]
            private AttackFrames[] _hitFrames = Array.Empty<AttackFrames>();
            // 직렬화 원본 배열은 내보내지 않고 해당 타격 하나만 찾아 줍니다. 공격 중 매 프레임 부르므로 새 객체를 만들지 않습니다.
            public AttackFrames FindHit(int hit)
            {
                foreach (AttackFrames frames in _hitFrames) if (frames != null && frames.Hit == hit) return frames;
                return null;
            }
        }
        [SerializeField, InspectorName("상태 애니메이션")] private StateAnimation[] _animations = Array.Empty<StateAnimation>();
        [Serializable]
        private sealed class GroundContact
        {
            [SerializeField] private Sprite _sprite = null;
            // [정수화 미적용 이유] 원화 발 위치 맞춤용 Transform·스프라이트 표시 보정값입니다.
            [SerializeField] private float _bottom = 0f;
            public Sprite Sprite => _sprite;
            // [정수화 미적용 이유] 원화 발 위치 맞춤용 Transform·스프라이트 표시 보정값입니다.
            public float Bottom => _bottom;
        }
        // 미리 구운 알파 실루엣입니다. 게임 중에는 텍스처를 읽거나 장면을 검색하지 않습니다.
        [SerializeField] private GroundContact[] _groundContacts = Array.Empty<GroundContact>();
        // [정수화 미적용 이유] 스프라이트 실루엣의 로컬 바닥 높이 캐시(표시 정렬)입니다. 판정에 쓰지 않습니다.
        private readonly Dictionary<Sprite, float> _contactBottoms = new Dictionary<Sprite, float>();
        // [정수화 미적용 이유] 원화 발 위치 맞춤용 Transform·스프라이트 표시 보정값입니다.
        private float _contactOffset;
        private AnimationClip _animation;
        // 마지막으로 샘플링한 시각과 그 결과 그림입니다. 둘 다 그대로면 다시 샘플링하지 않습니다(시체·히트스톱).
        // [정수화 미적용 이유] SampleAnimation에 넘긴 초를 같은 값인지 비교하는 표시 캐시입니다. 판정·상태에 쓰지 않습니다.
        private float _sampledTime;
        private Sprite _sampledSprite;
        private long _elapsedMilliseconds;
        private MillisecondClock _animationClock;
        // [정수화 미적용 이유] 원화 발 위치 맞춤용 Transform·스프라이트 표시 보정값입니다.
        private float _feetY;
        private StateKey _state;
        private bool _hasState;
        private Sprite _selected;
        private readonly Dictionary<StateKey, StateAnimation> _clipsByState = new Dictionary<StateKey, StateAnimation>();
        private readonly Dictionary<StateKey, Sprite> _framesByState = new Dictionary<StateKey, Sprite>();
        private bool _lookupReady;
        protected virtual void OnValidate() => _lookupReady = false;
        private void PrepareLookup()
        {
            if (_lookupReady) return;
            _clipsByState.Clear(); _framesByState.Clear(); _contactBottoms.Clear();
            foreach (var entry in _groundContacts)
                if (entry != null && entry.Sprite != null) _contactBottoms[entry.Sprite] = entry.Bottom;
            foreach (var entry in _animations)
                if (entry != null && entry.Clip != null && !_clipsByState.ContainsKey(entry.State)) _clipsByState.Add(entry.State, entry);
            foreach (var entry in _frames)
                if (entry != null && entry.Sprite != null && !_framesByState.ContainsKey(entry.State)) _framesByState.Add(entry.State, entry.Sprite);
            _lookupReady = true;
        }
        // 해체 클립 길이(정수 ms)입니다. AnimationClip.length(초)는 여기서 한 번만 정수 ms로 바꿉니다.
        public int ExecutionMilliseconds => MillisecondClock.ToMilliseconds(SelectAnimation(StateKey.Execute)?.length ?? 0f);
        protected AnimationClip CurrentAnimation => _animation;
        // [정수화 미적용 이유] AnimationClip 샘플링 시각(초)입니다. 정수 ms 경과에서 계산하며 누적하지 않습니다.
        protected float AnimationTime { get; private set; }
        protected void RestartAnimation() => _hasState = false;
        protected SpriteRenderer Renderer => _renderer;
        protected Sprite Fallback => _fallback;
        protected abstract bool TryGetState(out StateKey state);
        protected virtual bool AlignFeet => true;
        // [정수화 미적용 이유] Unity 프레임 초를 넘기는 경계이며 MillisecondClock.AdvanceSigned로 정수 ms로 바꿔 누적합니다.
        protected virtual float AnimationDelta => Time.deltaTime;
        // 상태 그림을 맞출 규칙 지속 시간(정수 ms)입니다. 0이면 클립 자체 길이로 재생합니다.
        protected virtual int DurationMilliseconds(StateKey state) => 0;
        protected virtual bool TryGetAnimationTime(StateKey state, AnimationClip animation, out float time) { time = 0f; return false; }
        protected bool TryMapAttackTime(StateKey state, AnimationClip animation, int hitIndex, AttackSpec attack, int elapsed, bool holding, out float time)
        {
            PrepareLookup();
            AttackFrames frames = _clipsByState.TryGetValue(state, out var entry) && entry.Clip == animation ? entry.FindHit(hitIndex) : null;
            if (frames == null) { time = 0f; return false; }
            double frame = holding ? frames.Recovery - 1 : AttackAnimationTiming.FrameAt(attack, elapsed,
                frames.First, frames.Contact, frames.Recovery, frames.End);
            time = (float)(frame / animation.frameRate);
            return true;
        }
        protected virtual AnimationClip SelectAnimation(StateKey state)
        {
            PrepareLookup();
            return _clipsByState.TryGetValue(state, out var entry) ? entry.Clip : null;
        }

        protected virtual void Awake()
        {
            if (_renderer != null && _fallback != null)
                _feetY = _renderer.transform.localPosition.y + PreviewPresentation.VisibleBottom(_fallback) * _renderer.transform.localScale.y;
        }
        protected virtual void OnEnable() => _hasState = false;
        protected virtual void UpdateFacing() { }
        // 확인 씬이 게임과 같은 접지 기준을 쓰도록 공개합니다.
        public float GroundContactOf(Sprite sprite) => ContactBottom(sprite);
        protected float ContactBottom(Sprite sprite)
        {
            PrepareLookup();
            return _contactBottoms.TryGetValue(sprite, out float bottom) ? bottom : PreviewPresentation.VisibleBottom(sprite);
        }
        protected bool GroundCurrentFrame(SpriteRenderer ground, float verticalOffset = 0f)
        {
            PrepareLookup();
            if (ground == null || _renderer == null || _renderer.sprite == null ||
                !_contactBottoms.TryGetValue(_renderer.sprite, out float bottom)) return false;
            float visible = _renderer.transform.TransformPoint(new Vector3(0f, bottom, 0f)).y;
            _contactOffset = ground.bounds.min.y + verticalOffset - visible;
            _renderer.transform.position += Vector3.up * _contactOffset;
            return true;
        }
        protected virtual Sprite SelectFrame(StateKey state) => FindFrame(state) ?? _fallback;

        protected Sprite FindFrame(StateKey state)
        {
            PrepareLookup();
            return _framesByState.TryGetValue(state, out var sprite) ? sprite : null;
        }

        protected virtual void LateUpdate()
        {
            if (_renderer == null) return;
            // 원래 자세를 샘플링하기 전에 이 컴포넌트가 앞서 더한 표시 보정만 되돌립니다.
            if (_contactOffset != 0f) _renderer.transform.position -= Vector3.up * _contactOffset;
            _contactOffset = 0f;
            if (!TryGetState(out StateKey state)) return;
            AnimationClip animation = SelectAnimation(state);
            bool changed = !_hasState || state != _state || animation != _animation;
            if (changed)
            {
                _hasState = true; _state = state; _animation = animation; _elapsedMilliseconds = 0; _animationClock = default;
                _selected = SelectFrame(state);
            }
            if (_animation != null)
            {
                float time;
                if (!TryGetAnimationTime(state, _animation, out time))
                {
                    int duration = DurationMilliseconds(state);
                    // [정수화 미적용 이유] AnimationClip.SampleAnimation은 클립 안 시각을 초(float)로만 받습니다.
                    // 경과·지속 시간은 정수 ms로 유지하고 넘기는 순간에만 초로 바꿉니다. 판정·상태에 쓰지 않습니다.
                    time = duration > 0 ? (float)((double)_elapsedMilliseconds / duration * _animation.length) : _elapsedMilliseconds / 1000f;
                    time = _animation.isLooping && duration <= 0 ? Mathf.Repeat(time, _animation.length) : Mathf.Min(time, _animation.length);
                }
                AnimationTime = time;
                // 다른 코드가 그림을 바꿨으면 결과가 달라지므로 다시 샘플링합니다.
                if (changed || time != _sampledTime || _renderer.sprite != _sampledSprite)
                {
                    _animation.SampleAnimation(_renderer.gameObject, time);
                    _sampledTime = time; _sampledSprite = _renderer.sprite;
                }
            }
            else if (_selected != null && _renderer.sprite != _selected) _renderer.sprite = _selected;
            // 셀 내부의 동작을 보존합니다. 프레임마다 발을 강제로 당겨 구르기·사망을 흔들지 않습니다.
            if (changed && AlignFeet && _fallback != null && _renderer.sprite != null)
            {
                Vector3 position = _renderer.transform.localPosition;
                position.y = _feetY - PreviewPresentation.VisibleBottom(_renderer.sprite) * _renderer.transform.localScale.y;
                _renderer.transform.localPosition = position;
            }
            float delta = AnimationDelta;
            _elapsedMilliseconds = checked(_elapsedMilliseconds + _animationClock.AdvanceSigned(delta));
            UpdateFacing();
        }
    }
}
