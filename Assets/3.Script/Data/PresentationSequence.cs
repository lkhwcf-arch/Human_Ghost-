using System;
using System.Collections.Generic;
using System.Linq;

namespace HumanGhost.Data.Definitions
{
    // 배포 검사를 통과한 연출 시간표(presentation/{SequenceID}.json)의 정의입니다. 재생 상태와 재생 규칙은 포함하지 않습니다.
    // 수명: 데이터 초기화 때 한 번 만들어 DataCatalog가 보유하고, 카탈로그를 버리면 함께 해제됩니다. 바뀌지 않으므로 재생기는 참조만 하고 복사하지 않습니다.
    public sealed class PresentationSequence
    {
        public int SequenceID { get; }
        public bool CanSkip { get; }
        public IReadOnlyList<PresentationTrack> Tracks { get; }

        public PresentationSequence(int sequenceID, bool canSkip, IEnumerable<PresentationTrack> tracks)
        {
            SequenceID = sequenceID;
            CanSkip = canSkip;
            Tracks = Array.AsReadOnly(tracks.ToArray());
        }
    }

    // 트랙 하나입니다. 그 트랙 종류에 없는 칸은 숫자 0, 문자 null, 참거짓 false입니다.
    // 시간은 ms, Scale·Size·Screen Strength는 만분율, Shake Strength·PaddingUnits는 tile_x100인 정수입니다.
    public sealed class PresentationTrack
    {
        public string Type { get; }
        public string Action { get; }
        public int StartMs { get; }
        public int InMs { get; }
        public int HoldMs { get; }
        public int OutMs { get; }
        public int DurationMs { get; }
        public string Target { get; }
        public string TargetA { get; }
        public string TargetB { get; }
        // null이면 재생기가 Linear로 처리합니다.
        public string Ease { get; }
        public string Direction { get; }
        public bool Follow { get; }
        public int Scale { get; }
        public int MinScale { get; }
        public int MaxScale { get; }
        public int PaddingUnits { get; }
        public int Size { get; }
        public int Strength { get; }
        public int ColorID { get; }
        public int MaskID { get; }
        public int VfxID { get; }
        public int SoundID { get; }
        public int TextID { get; }

        public PresentationTrack(string type, string action, int startMs, int inMs, int holdMs, int outMs, int durationMs,
            string target, string targetA, string targetB, string ease, string direction, bool follow,
            int scale, int minScale, int maxScale, int paddingUnits, int size, int strength,
            int colorID, int maskID, int vfxID, int soundID, int textID)
        {
            Type = type; Action = action;
            StartMs = startMs; InMs = inMs; HoldMs = holdMs; OutMs = outMs; DurationMs = durationMs;
            Target = target; TargetA = targetA; TargetB = targetB; Ease = ease; Direction = direction; Follow = follow;
            Scale = scale; MinScale = minScale; MaxScale = maxScale; PaddingUnits = paddingUnits; Size = size; Strength = strength;
            ColorID = colorID; MaskID = maskID; VfxID = vfxID; SoundID = soundID; TextID = textID;
        }
    }
}
