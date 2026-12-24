// 최초 생성 데이터 정의입니다. 기존 파일은 자동 갱신하지 않으므로 시트 구조 변경 시 함께 수정하세요.
namespace HumanGhost.Data.Definitions
{
    public sealed class PresentationCue
    {
        public int ID { get; }
        public string SourceKind { get; }
        public int SourceID { get; }
        public int ConditionSetID { get; }
        public int SequenceID { get; }
        public int VfxID { get; }
        public int SoundID { get; }
        public int ShakeStrength { get; }
        public int ShakeMs { get; }
        public int Priority { get; }
        public int Weight { get; }
        public string PlayMode { get; }
        public PresentationCue(int id, string sourceKind, int sourceID, int conditionSetID, int sequenceID, int vfxID, int soundID, int shakeStrength, int shakeMs, int priority, int weight, string playMode)
        {
            ID = id;
            SourceKind = sourceKind;
            SourceID = sourceID;
            ConditionSetID = conditionSetID;
            SequenceID = sequenceID;
            VfxID = vfxID;
            SoundID = soundID;
            ShakeStrength = shakeStrength;
            ShakeMs = shakeMs;
            Priority = priority;
            Weight = weight;
            PlayMode = playMode;
        }
    }
}
