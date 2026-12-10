// 최초 생성 데이터 정의입니다. 기존 파일은 자동 갱신하지 않으므로 시트 구조 변경 시 함께 수정하세요.
namespace HumanGhost.Data.Definitions
{
    public sealed class ConditionSet
    {
        public int ID { get; }
        public string Logic { get; }
        public ConditionSet(int id, string logic)
        {
            ID = id;
            Logic = logic;
        }
    }
}
