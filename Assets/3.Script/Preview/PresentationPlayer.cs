using System;
using System.Collections.Generic;
using HumanGhost.Data.Definitions;
using HumanGhost.Data.Storage;
using HumanGhost.Gameplay.Adapters;
using HumanGhost.Gameplay.Presentation;
using UnityEngine;

namespace HumanGhost.Gameplay.Preview
{
    // 연출 재생기입니다. 사건(SourceKind, SourceID)을 받아 PresentationCue 데이터로 행 하나를 고르고, 단순 연출은 바로, 시간표 연출은 프레임마다 재생합니다.
    // 무엇을·언제·얼마나·잠글지·스킵할지는 전부 기획 데이터(PresentationCue 행, 시간표 JSON, 번호 표, ConditionSet)가 정하고 이 클래스는 실행만 합니다.
    //
    // 겹침 규칙: 잠금 연출(LOCKED) 중 새 시간표 요청은 거절합니다(설계 11.2 확정). OVERLAY 진행 중에는 새 행의 Priority가 같거나 높을 때만 바꿉니다.
    // 단순 연출(SequenceID 0)은 진행 중인 시간표와 상관없이 바로 재생합니다.
    // 실패 격리: 재생 중 오류는 여기서 기록·정리하고 게임 진행(보상·저장)에 영향을 주지 않습니다. 잠금·화면·카메라는 어떻게 끝나든 되돌립니다.
    //
    // 수명: 조립자(GameplayPreview)가 맵 준비 때 만들고 ReleaseLifetime에서 Dispose합니다.
    // 화면(PresentationScreen)과 스킵 입력(SkipKeyInput)은 이 객체가 소유합니다. 표·카메라·소리는 빌려 쓰며 해제하지 않습니다.
    // 메모리: 색·조건·대리자는 생성자에서 한 번 만들고, 프레임마다 할당하지 않습니다. "이미 봄" 기록은 방을 넘어 남는 GameProgressState가 소유합니다(저장 연결은 남은 작업).
    internal sealed class PresentationPlayer : IDisposable
    {
        public enum Result { Completed, Skipped, Cancelled, Failed }

        private readonly IReadOnlyList<PresentationCue> _cues;
        private readonly IReadOnlyDataTable<PresentationSequence> _sequences;
        private readonly Dictionary<int, Color32> _colors = new Dictionary<int, Color32>();
        private readonly PresentationConditions _conditions;
        private readonly LanguageTextSource _language;
        private readonly PreviewFollowCamera _camera;
        private readonly GameAudio _audio;
        private readonly PlayerRuntime _player;
        private readonly Action<bool> _setLocked;
        private readonly Func<bool> _canStartLocked;
        private readonly PresentationScreen _screen;
        private readonly GameProgressState _progress;
        private readonly HashSet<int> _warned = new HashSet<int>();
        private readonly System.Random _random = new System.Random();
        private readonly Func<int, bool> _conditionMet;
        private readonly Func<int, int> _nextRandom;
        private readonly Func<int, string> _readText;
        private bool _disposed;

        // 진행 중인 시간표 연출 상태입니다. 시간은 멈추지 않는 정수 ms입니다(조립자의 _realElapsedMilliseconds).
        private PresentationCue _cue;
        private PresentationSequence _sequence;
        private bool _locked, _started, _skipRequested;
        private int _length, _elapsed;
        private SkipKeyInput _skip;
        // [정수화 미적용 이유] 사건이 난 곳의 Unity 월드 위치(카메라 비추기 대상 표시)입니다. 판정·상태에 쓰지 않습니다.
        private Vector3 _source;

        public bool IsPlaying => _sequence != null;
        public bool IsLocked => _sequence != null && _locked;
        // 개발 시험 창 표시용 마지막 결과입니다. 문자열은 재생 시작·끝에만 만듭니다.
        public string LastStatus { get; private set; } = "";
        public IReadOnlyList<PresentationCue> Cues => _cues;

        // setLocked: 잠금 연출 시작(true)·끝(false)을 조립자(잠금 조정자)에 알립니다. 조작·피해·적 정지를 조립자가 적용합니다.
        // canStartLocked: 지금 잠금 연출을 시작해도 되는지(저장·로딩·대화·다른 잠금 중이 아닌지) 조립자가 답합니다.
        // progress: 재생기는 방마다 새로 만들어지므로 "이미 봄" 기록은 빌려 쓰는 진행 상태에 남깁니다.
        public PresentationPlayer(IReadOnlyDataCatalog catalog, GameProgressState progress, PreviewFollowCamera camera, GameAudio audio, PlayerRuntime player, Font font,
            Action<bool> setLocked, Func<bool> canStartLocked)
        {
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));
            _progress = progress ?? throw new ArgumentNullException(nameof(progress));
            _player = player != null ? player : throw new ArgumentNullException(nameof(player));
            _setLocked = setLocked ?? throw new ArgumentNullException(nameof(setLocked));
            _canStartLocked = canStartLocked ?? throw new ArgumentNullException(nameof(canStartLocked));
            _camera = camera; _audio = audio;
            _cues = catalog.GetTable<PresentationCue>().All;
            _sequences = catalog.GetTable<PresentationSequence>();
            IReadOnlyList<PresentationColor> colors = catalog.GetTable<PresentationColor>().All;
            for (int i = 0; i < colors.Count; i++)
                _colors.Add(colors[i].ID, new Color32((byte)colors[i].R, (byte)colors[i].G, (byte)colors[i].B, (byte)colors[i].A));
            _conditions = new PresentationConditions(catalog.GetTable<ConditionSet>().All, catalog.GetTable<Condition>().All,
                (type, target) => type == "PRESENTATION_SEEN" ? progress.HasViewedPresentation(target) ? 1 : 0 : (int?)null);
            _language = new LanguageTextSource(catalog);
            _conditionMet = _conditions.IsMet;
            _nextRandom = _random.Next;
            _readText = _language.Read;
            _screen = new PresentationScreen(font);
        }

        // 사건 하나를 재생합니다. 고른 행의 ID를 돌려주고, 행이 없거나 거절되면 0입니다.
        // sourcePosition: 사건이 난 곳(Target "Source"). 예외는 여기서 기록하고 0을 돌려줍니다.
        public int TryPlay(string sourceKind, int sourceId, Vector3 sourcePosition)
        {
            if (_disposed) return 0;
            try
            {
                PresentationCue cue = PresentationCueSelector.Select(_cues, sourceKind, sourceId, _conditionMet, _nextRandom);
                if (cue == null) { LastStatus = sourceKind + " · " + sourceId + ": 맞는 연출 행 없음"; return 0; }
                if (cue.SequenceID == 0) { PlaySimple(cue); LastStatus = "행 " + cue.ID + " 단순 연출 재생"; return cue.ID; }
                bool locked = IsLockedMode(cue.PlayMode);
                if (_sequence != null)
                {
                    if (_locked) { LastStatus = "행 " + cue.ID + " 거절: 잠금 연출 " + _sequence.SequenceID + " 진행 중"; return 0; }
                    if (cue.Priority < _cue.Priority) { LastStatus = "행 " + cue.ID + " 거절: 진행 중 연출의 Priority가 더 높음"; return 0; }
                    Finish(Result.Cancelled);
                }
                if (locked && !_canStartLocked()) { LastStatus = "행 " + cue.ID + " 거절: 지금은 잠금 연출을 시작할 수 없음"; return 0; }
                Start(cue, _sequences.Get(cue.SequenceID), locked, sourcePosition);
                LastStatus = "행 " + cue.ID + " → 시간표 " + cue.SequenceID + (locked ? " (잠금" + (_sequence.CanSkip ? ", Enter 스킵)" : ")") : " (겹쳐 재생)");
                return cue.ID;
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                LastStatus = "재생 실패: " + error.Message;
                FinishAfterFailure();
                return 0;
            }
        }

        private static bool IsLockedMode(string playMode)
        {
            switch (playMode)
            {
                case "LOCKED": return true;
                case "OVERLAY": return false;
                default: throw new InvalidOperationException("알 수 없는 PlayMode입니다: " + playMode);
            }
        }

        private void PlaySimple(PresentationCue cue)
        {
            if (cue.SoundID > 0 && _audio != null) _audio.Play(cue.SoundID);
            if (cue.ShakeStrength > 0 && _camera != null) _camera.ShakeStrongest(ToWorld(cue.ShakeStrength), cue.ShakeMs);
            if (cue.VfxID > 0) WarnOnce(cue.ID, "행 " + cue.ID + "의 이펙트(VfxID)는 아직 재생하지 않습니다. 소리·흔들림만 재생합니다.");
        }

        private void Start(PresentationCue cue, PresentationSequence sequence, bool locked, Vector3 source)
        {
            _cue = cue; _sequence = sequence; _locked = locked; _source = source;
            _length = PresentationTimeline.Length(sequence);
            _elapsed = 0; _started = false; _skipRequested = false;
            WarnUnsupported(sequence);
            if (!locked) return;
            _setLocked(true);
            // 스킵 입력은 이 잠금 연출 동안만 둡니다. 끝날 때 Finish에서 해제합니다.
            if (sequence.CanSkip) _skip = new SkipKeyInput(() => IsLocked, () => _skipRequested = true);
        }

        // 조립자의 LateUpdate에서 멈추지 않는 정수 ms로 부릅니다.
        public void Step(int realMilliseconds)
        {
            if (_disposed || _sequence == null) return;
            try
            {
                if (_skipRequested) { Finish(Result.Skipped); return; }
                // 첫 호출은 0ms 시점을 그립니다(StartMs 0 트랙 실행). 이후는 경과 시간만큼 나아갑니다.
                int previous = _started ? _elapsed : -1;
                int now = _started ? Math.Min(_length, _elapsed + Math.Max(0, realMilliseconds)) : 0;
                _started = true; _elapsed = now;
                Apply(previous, now);
                if (now >= _length) Finish(Result.Completed);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                LastStatus = "재생 실패: " + error.Message;
                FinishAfterFailure();
            }
        }

        // 이번 시점의 모든 트랙 값을 모아 화면·카메라에 한 번씩 넘깁니다. 같은 층 트랙이 겹치면 가장 센 값을 씁니다.
        private void Apply(int previous, int now)
        {
            IReadOnlyList<PresentationTrack> tracks = _sequence.Tracks;
            Color32 tint = default, fade = default, flash = default;
            int letterbox = 0, focusWeight = 0, zoom = PresentationTimeline.Full, textId = 0;
            Vector3 focus = Vector3.zero;
            for (int i = 0; i < tracks.Count; i++)
            {
                PresentationTrack track = tracks[i];
                switch (track.Type)
                {
                    case "Sound":
                        if (PresentationTimeline.StartsWithin(track, previous, now) && _audio != null) _audio.Play(track.SoundID);
                        break;
                    case "Text":
                        if (textId == 0 && PresentationTimeline.IsActive(track, now)) textId = track.TextID;
                        break;
                    case "Screen":
                        int strength = track.Action == "Flash" ? PresentationTimeline.Decay(track, now) : PresentationTimeline.Envelope(track, now);
                        if (strength == 0 || !_colors.TryGetValue(track.ColorID, out Color32 color)) break;
                        color.a = (byte)PresentationTimeline.Scale(PresentationTimeline.Scale(color.a, track.Strength), strength);
                        if (track.Action == "Tint") { if (color.a > tint.a) tint = color; }
                        else if (track.Action == "Fade") { if (color.a > fade.a) fade = color; }
                        else if (track.Action == "Flash") { if (color.a > flash.a) flash = color; }
                        break;
                    case "Camera":
                        if (track.Action == "Shake")
                        {
                            if (PresentationTimeline.StartsWithin(track, previous, now) && _camera != null)
                                _camera.ShakeStrongest(ToWorld(track.Strength), track.DurationMs);
                            break;
                        }
                        int weight = PresentationTimeline.Envelope(track, now);
                        if (track.Action == "Letterbox") letterbox = Math.Max(letterbox, PresentationTimeline.Scale(track.Size, weight));
                        else if (track.Action == "Focus" || track.Action == "Zoom")
                        {
                            if (weight > focusWeight) { focusWeight = weight; focus = TargetPosition(track.Target); }
                            if (track.Action == "Zoom") zoom = PresentationTimeline.Blend(PresentationTimeline.Full, track.Scale, weight);
                        }
                        break;
                }
            }
            _screen.SetTint(tint); _screen.SetFade(fade); _screen.SetFlash(flash);
            _screen.SetLetterbox(letterbox);
            _screen.SetText(textId, _readText);
            if (_camera != null) _camera.SetPresentation(focus, focusWeight, zoom);
        }

        private Vector3 TargetPosition(string target)
        {
            switch (target)
            {
                case "Source": return _source;
                case "Player": return _player.transform.position;
                default: throw new InvalidOperationException("알 수 없는 Target 값입니다: " + target);
            }
        }

        // 흔들림 세기(tile_x100)를 Unity 월드 거리로 바꿉니다. 카메라에 넘기는 순간에만 실수가 됩니다.
        private float ToWorld(int tileX100) => _player.ToWorld(IntegerPosition.FromData(tileX100));

        // 아직 그리지 않는 트랙(함께 담기·먹 번짐·이펙트·마스크)은 시간표마다 한 번만 알립니다. 나머지 트랙은 그대로 재생합니다.
        private void WarnUnsupported(PresentationSequence sequence)
        {
            IReadOnlyList<PresentationTrack> tracks = sequence.Tracks;
            for (int i = 0; i < tracks.Count; i++)
            {
                PresentationTrack track = tracks[i];
                bool unsupported = track.Type == "Vfx" || track.Action == "Frame" || track.Action == "InkSpread" || track.MaskID > 0;
                if (unsupported) { WarnOnce(sequence.SequenceID, "시간표 " + sequence.SequenceID + "에 아직 그리지 않는 트랙이 있습니다(Frame·InkSpread·Vfx·Mask). 그 트랙만 건너뜁니다."); return; }
            }
        }

        private void WarnOnce(int id, string message) { if (_warned.Add(id)) Debug.LogWarning(message); }

        // 어떻게 끝나든 스킵 입력·화면·카메라·잠금을 모두 되돌립니다. 한 정리가 실패해도 나머지를 계속합니다.
        // 완료·스킵만 "이미 봄"으로 기록합니다(설계 11.2). 취소·실패는 기록하지 않습니다.
        private void Finish(Result result)
        {
            PresentationSequence sequence = _sequence;
            if (sequence == null) return;
            bool locked = _locked;
            _sequence = null; _cue = null; _locked = false; _skipRequested = false;
            if (result == Result.Completed || result == Result.Skipped) _progress.MarkPresentationViewed(sequence.SequenceID);
            SkipKeyInput skip = _skip;
            _skip = null;
            SubscriptionScope.Cleanup(
                () => skip?.Dispose(),
                _screen.Clear,
                () => _camera?.ClearPresentation(),
                () => { if (locked) _setLocked(false); });
            if (result != Result.Failed) LastStatus = "시간표 " + sequence.SequenceID + " " + Describe(result);
        }

        // 실패 뒤 정리입니다. 정리 중 오류도 기록만 하고 조립자의 프레임 진행(LateUpdate)으로 넘기지 않습니다.
        private void FinishAfterFailure()
        {
            try { Finish(Result.Failed); }
            catch (Exception error) { Debug.LogException(error); }
        }

        private static string Describe(Result result)
        {
            switch (result)
            {
                case Result.Completed: return "완료";
                case Result.Skipped: return "스킵";
                case Result.Cancelled: return "취소(다른 연출로 바뀜)";
                default: return "실패";
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { Finish(Result.Cancelled); }
            finally { _screen.Dispose(); }
        }
    }
}
