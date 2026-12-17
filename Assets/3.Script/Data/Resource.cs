// 최초 생성 데이터 정의입니다. 기존 파일은 자동 갱신하지 않으므로 시트 구조 변경 시 함께 수정하세요.
namespace HumanGhost.Data.Definitions
{
    public sealed class Resource
    {
        public int ID { get; }
        public string Kind { get; }
        public int StartAmount { get; }
        public int MaxAmount { get; }
        public string DeathRule { get; }
        public bool Visible { get; }
        public Resource(int id, string kind, int startAmount, int maxAmount, string deathRule, bool visible)
        {
            ID = id;
            Kind = kind;
            StartAmount = startAmount;
            MaxAmount = maxAmount;
            DeathRule = deathRule;
            Visible = visible;
        }
    }
}
