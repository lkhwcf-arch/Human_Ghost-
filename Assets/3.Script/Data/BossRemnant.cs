// 최초 생성 데이터 정의입니다. 기존 파일은 자동 갱신하지 않으므로 시트 구조 변경 시 함께 수정하세요.
namespace HumanGhost.Data.Definitions
{
    public sealed class BossRemnant
    {
        public int ID { get; }
        public int StageID { get; }
        public string AnchorName { get; }
        public int BossUnitID { get; }
        public int AppearConditionSetID { get; }
        public int PromptTextID { get; }
        public int EffectSetID { get; }
        public string MapIconKey { get; }
        public bool ContentEnabled { get; }
        public BossRemnant(int id, int stageID, string anchorName, int bossUnitID, int appearConditionSetID, int promptTextID, int effectSetID, string mapIconKey, bool contentEnabled)
        {
            ID = id;
            StageID = stageID;
            AnchorName = anchorName;
            BossUnitID = bossUnitID;
            AppearConditionSetID = appearConditionSetID;
            PromptTextID = promptTextID;
            EffectSetID = effectSetID;
            MapIconKey = mapIconKey;
            ContentEnabled = contentEnabled;
        }
    }
}
