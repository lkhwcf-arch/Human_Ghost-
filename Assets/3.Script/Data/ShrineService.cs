// 최초 생성 데이터 정의입니다. 기존 파일은 자동 갱신하지 않으므로 시트 구조 변경 시 함께 수정하세요.
namespace HumanGhost.Data.Definitions
{
    public sealed class ShrineService
    {
        public int ID { get; }
        public string Kind { get; }
        public int CostResourceID { get; }
        public int Cost { get; }
        public int EffectSetID { get; }
        public int ConditionSetID { get; }
        public int ResetCost { get; }
        public int RefundRate { get; }
        public ShrineService(int id, string kind, int costResourceID, int cost, int effectSetID, int conditionSetID, int resetCost, int refundRate)
        {
            ID = id;
            Kind = kind;
            CostResourceID = costResourceID;
            Cost = cost;
            EffectSetID = effectSetID;
            ConditionSetID = conditionSetID;
            ResetCost = resetCost;
            RefundRate = refundRate;
        }
    }
}
