// 최초 생성 데이터 정의입니다. 기존 파일은 자동 갱신하지 않으므로 시트 구조 변경 시 함께 수정하세요.
namespace HumanGhost.Data.Definitions
{
    public sealed class ItemDeco
    {
        public int ID { get; }
        public int ModifierSetID { get; }
        public int RuleSetID { get; }
        public int ConditionSetID { get; }
        public ItemDeco(int id, int modifierSetID, int ruleSetID, int conditionSetID)
        {
            ID = id;
            ModifierSetID = modifierSetID;
            RuleSetID = ruleSetID;
            ConditionSetID = conditionSetID;
        }
    }
}
