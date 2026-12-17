// 최초 생성 데이터 정의입니다. 기존 파일은 자동 갱신하지 않으므로 시트 구조 변경 시 함께 수정하세요.
namespace HumanGhost.Data.Definitions
{
    public sealed class DeathRuleLoss
    {
        public int ID { get; }
        public int DeathRuleID { get; }
        public int CurrencyID { get; }
        public int LossRate { get; }
        public DeathRuleLoss(int id, int deathRuleID, int currencyID, int lossRate)
        {
            ID = id;
            DeathRuleID = deathRuleID;
            CurrencyID = currencyID;
            LossRate = lossRate;
        }
    }
}
