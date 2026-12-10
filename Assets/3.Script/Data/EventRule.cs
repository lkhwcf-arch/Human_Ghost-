// 최초 생성 데이터 정의입니다. 기존 파일은 자동 갱신하지 않으므로 시트 구조 변경 시 함께 수정하세요.
namespace HumanGhost.Data.Definitions
{
    public sealed class EventRule
    {
        public int ID { get; }
        public string Trigger { get; }
        public int TargetID { get; }
        public int ConditionSetID { get; }
        public int EffectSetID { get; }
        public string Repeat { get; }
        public int IntervalMs { get; }
        public bool ContentEnabled { get; }
        public EventRule(int id, string trigger, int targetID, int conditionSetID, int effectSetID, string repeat, int intervalMs, bool contentEnabled)
        {
            ID = id;
            Trigger = trigger;
            TargetID = targetID;
            ConditionSetID = conditionSetID;
            EffectSetID = effectSetID;
            Repeat = repeat;
            IntervalMs = intervalMs;
            ContentEnabled = contentEnabled;
        }
    }
}
