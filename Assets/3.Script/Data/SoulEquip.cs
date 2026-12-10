// 최초 생성 데이터 정의입니다. 기존 파일은 자동 갱신하지 않으므로 시트 구조 변경 시 함께 수정하세요.
namespace HumanGhost.Data.Definitions
{
    public sealed class SoulEquip
    {
        public int ID { get; }
        public int ItemID { get; }
        public int SlotCost { get; }
        public int EquipConditionSetID { get; }
        public int UnequipConditionSetID { get; }
        public int LockedTextID { get; }
        public int ModifierSetID { get; }
        public int RuleSetID { get; }
        public int AbilityID { get; }
        public bool ContentEnabled { get; }
        public SoulEquip(int id, int itemID, int slotCost, int equipConditionSetID, int unequipConditionSetID, int lockedTextID, int modifierSetID, int ruleSetID, int abilityID, bool contentEnabled)
        {
            ID = id;
            ItemID = itemID;
            SlotCost = slotCost;
            EquipConditionSetID = equipConditionSetID;
            UnequipConditionSetID = unequipConditionSetID;
            LockedTextID = lockedTextID;
            ModifierSetID = modifierSetID;
            RuleSetID = ruleSetID;
            AbilityID = abilityID;
            ContentEnabled = contentEnabled;
        }
    }
}
