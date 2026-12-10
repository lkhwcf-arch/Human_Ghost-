// 최초 생성 데이터 정의입니다. 기존 파일은 자동 갱신하지 않으므로 시트 구조 변경 시 함께 수정하세요.
namespace HumanGhost.Data.Definitions
{
    public sealed class Effect
    {
        public int ID { get; }
        public int SetID { get; }
        public string Type { get; }
        public string Op { get; }
        public string Side { get; }
        public int TargetID { get; }
        public string Direction { get; }
        public int Value { get; }
        public string BonusStat { get; }
        public int DurationMs { get; }
        public int IntervalMs { get; }
        public string StackRule { get; }
        public Effect(int id, int setID, string type, string op, string side, int targetID, string direction, int value, string bonusStat, int durationMs, int intervalMs, string stackRule)
        {
            ID = id;
            SetID = setID;
            Type = type;
            Op = op;
            Side = side;
            TargetID = targetID;
            Direction = direction;
            Value = value;
            BonusStat = bonusStat;
            DurationMs = durationMs;
            IntervalMs = intervalMs;
            StackRule = stackRule;
        }
    }
}
