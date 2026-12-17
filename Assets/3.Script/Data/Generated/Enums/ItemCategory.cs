// 시트에서 자동 생성합니다. 매 배포 갱신하므로 직접 수정하지 마세요.
namespace HumanGhost.Data.Definitions
{
    public enum ItemCategory
    {
        Currency = 0,
        Consumable = 1,
        Equipment = 2,
        Quest = 3,
        BossItem = 4,
    }
    public static class ItemCategoryKeys
    {
        public static ItemCategory Parse(string key)
        {
            switch (key)
            {
                case "CURRENCY": return ItemCategory.Currency;
                case "CONSUMABLE": return ItemCategory.Consumable;
                case "EQUIPMENT": return ItemCategory.Equipment;
                case "QUEST": return ItemCategory.Quest;
                case "BOSS_ITEM": return ItemCategory.BossItem;
                default: throw new System.InvalidOperationException("열거형 입력 키를 해석하지 못했습니다: " + key);
            }
        }
    }
}
