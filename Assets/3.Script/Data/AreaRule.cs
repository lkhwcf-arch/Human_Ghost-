// 최초 생성 데이터 정의입니다. 기존 파일은 자동 갱신하지 않으므로 시트 구조 변경 시 함께 수정하세요.
namespace HumanGhost.Data.Definitions
{
    public sealed class AreaRule
    {
        public int ID { get; }
        public int StageID { get; }
        public string AreaAnchorName { get; }
        public int EnterConditionSetID { get; }
        public int BlockedTextID { get; }
        public int HazardEffectSetID { get; }
        public int IntervalMs { get; }
        public int ExemptConditionSetID { get; }
        public bool ContentEnabled { get; }
        public AreaRule(int id, int stageID, string areaAnchorName, int enterConditionSetID, int blockedTextID, int hazardEffectSetID, int intervalMs, int exemptConditionSetID, bool contentEnabled)
        {
            ID = id;
            StageID = stageID;
            AreaAnchorName = areaAnchorName;
            EnterConditionSetID = enterConditionSetID;
            BlockedTextID = blockedTextID;
            HazardEffectSetID = hazardEffectSetID;
            IntervalMs = intervalMs;
            ExemptConditionSetID = exemptConditionSetID;
            ContentEnabled = contentEnabled;
        }
    }
}
