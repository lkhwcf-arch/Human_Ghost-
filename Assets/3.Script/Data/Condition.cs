// 최초 생성 데이터 정의입니다. 기존 파일은 자동 갱신하지 않으므로 시트 구조 변경 시 함께 수정하세요.
namespace HumanGhost.Data.Definitions
{
    public sealed class Condition
    {
        public int ID { get; }
        public int SetID { get; }
        public string Type { get; }
        public int TargetID { get; }
        public string Compare { get; }
        public int Value { get; }
        public Condition(int id, int setID, string type, int targetID, string compare, int value)
        {
            ID = id;
            SetID = setID;
            Type = type;
            TargetID = targetID;
            Compare = compare;
            Value = value;
        }
    }
}
