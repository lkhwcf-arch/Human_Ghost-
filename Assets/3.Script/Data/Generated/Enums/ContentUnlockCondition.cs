// 시트에서 자동 생성합니다. 매 배포 갱신하므로 직접 수정하지 마세요.
namespace HumanGhost.Data.Definitions
{
    public enum ContentUnlockCondition
    {
        None = 0,
        StageCleared = 1,
    }
    public static class ContentUnlockConditionKeys
    {
        public static ContentUnlockCondition Parse(string key)
        {
            switch (key)
            {
                case "NONE": return ContentUnlockCondition.None;
                case "STAGE_CLEARED": return ContentUnlockCondition.StageCleared;
                default: throw new System.InvalidOperationException("열거형 입력 키를 해석하지 못했습니다: " + key);
            }
        }
    }
}
