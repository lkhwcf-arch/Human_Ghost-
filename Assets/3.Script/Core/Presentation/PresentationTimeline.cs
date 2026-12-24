using System;
using System.Collections.Generic;
using HumanGhost.Data.Definitions;

namespace HumanGhost.Gameplay
{
    // 연출 시간표(PresentationSequence)의 시간 계산입니다. 모든 값은 정수 ms와 만분율(0~10000)이며 실수를 쓰지 않습니다.
    // 재생기는 이 값을 Unity 화면·카메라에 넘기는 순간에만 실수로 바꿉니다(정수화 원칙).
    public static class PresentationTimeline
    {
        public const int Full = 10000;

        // 트랙 끝 = StartMs + (InMs + HoldMs + OutMs | DurationMs | 0). 배포 검사의 길이 계산과 같습니다.
        public static int End(PresentationTrack track)
        {
            if (track == null) throw new ArgumentNullException(nameof(track));
            return checked(track.StartMs + track.InMs + track.HoldMs + track.OutMs + track.DurationMs);
        }

        // 전체 길이 = 트랙 끝의 최댓값입니다.
        public static int Length(PresentationSequence sequence)
        {
            if (sequence == null) throw new ArgumentNullException(nameof(sequence));
            int length = 0;
            IReadOnlyList<PresentationTrack> tracks = sequence.Tracks;
            for (int i = 0; i < tracks.Count; i++) length = Math.Max(length, End(tracks[i]));
            return length;
        }

        // 한 번만 실행하는 트랙(Sound·Shake 등)이 이번 프레임 구간 (previous, now]에서 시작하는지 봅니다.
        // 첫 프레임은 previous를 -1로 넘겨 StartMs 0인 트랙도 실행되게 합니다.
        public static bool StartsWithin(PresentationTrack track, int previous, int now)
        {
            if (track == null) throw new ArgumentNullException(nameof(track));
            return previous < track.StartMs && track.StartMs <= now;
        }

        // Duration 트랙이 지금 켜져 있는지 봅니다(StartMs 이상, 끝 미만).
        public static bool IsActive(PresentationTrack track, int now)
        {
            if (track == null) throw new ArgumentNullException(nameof(track));
            return now >= track.StartMs && now < End(track);
        }

        // Interval 트랙(InMs·HoldMs·OutMs)의 세기 0~10000입니다. 들어올 때 0→10000, 유지 10000, 나갈 때 10000→0, 구간 밖 0.
        // Ease(Linear·In·Out·InOut, 없으면 Linear)는 들어오고 나가는 구간에만 적용합니다.
        public static int Envelope(PresentationTrack track, int now)
        {
            if (track == null) throw new ArgumentNullException(nameof(track));
            int elapsed = now - track.StartMs;
            if (elapsed < 0) return 0;
            if (elapsed < track.InMs) return Ease(Ratio(elapsed, track.InMs), track.Ease);
            elapsed -= track.InMs;
            if (elapsed < track.HoldMs) return Full;
            elapsed -= track.HoldMs;
            if (elapsed < track.OutMs) return Full - Ease(Ratio(elapsed, track.OutMs), track.Ease);
            return 0;
        }

        // Duration 트랙이 시작 때 10000에서 끝날 때 0으로 줄어드는 세기입니다(Flash).
        public static int Decay(PresentationTrack track, int now)
        {
            if (!IsActive(track, now) || track.DurationMs <= 0) return 0;
            return Full - Ratio(now - track.StartMs, track.DurationMs);
        }

        // 기준 값에 세기(0~10000)를 곱합니다. 결과는 0~value입니다.
        public static int Scale(int value, int strength) => (int)((long)value * strength / Full);

        // from에서 to로 세기만큼 옮긴 값입니다(배율 10000 → Scale 등).
        public static int Blend(int from, int to, int strength) => from + (int)((long)(to - from) * strength / Full);

        public static int Ease(int ratio, string ease)
        {
            if (ratio < 0 || ratio > Full) throw new ArgumentOutOfRangeException(nameof(ratio));
            switch (ease)
            {
                case null:
                case "Linear": return ratio;
                case "In": return (int)((long)ratio * ratio / Full);
                case "Out": { long rest = Full - ratio; return Full - (int)(rest * rest / Full); }
                // 3r² - 2r³를 만분율로 계산합니다(양 끝 0·10000, 가운데 5000).
                case "InOut": return (int)((long)ratio * ratio * (3L * Full - 2L * ratio) / ((long)Full * Full));
                default: throw new ArgumentException("알 수 없는 Ease 값입니다: " + ease, nameof(ease));
            }
        }

        private static int Ratio(int elapsed, int duration) => duration <= 0 ? Full : (int)((long)elapsed * Full / duration);
    }
}
