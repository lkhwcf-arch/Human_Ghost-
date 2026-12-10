// 최초 생성 데이터 정의입니다. 기존 파일은 자동 갱신하지 않으므로 시트 구조 변경 시 함께 수정하세요.
namespace HumanGhost.Data.Definitions
{
    public sealed class BloodMemory
    {
        public int ID { get; }
        public int StageID { get; }
        public string AnchorName { get; }
        public string Color { get; }
        public int NameTextID { get; }
        public int PromptTextID { get; }
        public int DialogueID { get; }
        public int CutsceneID { get; }
        public int AppearConditionSetID { get; }
        public int UseConditionSetID { get; }
        public int LockedTextID { get; }
        public int ResultTextID { get; }
        public int EffectSetID { get; }
        public string Repeat { get; }
        public bool ContentEnabled { get; }
        public BloodMemory(int id, int stageID, string anchorName, string color, int nameTextID, int promptTextID, int dialogueID, int cutsceneID, int appearConditionSetID, int useConditionSetID, int lockedTextID, int resultTextID, int effectSetID, string repeat, bool contentEnabled)
        {
            ID = id;
            StageID = stageID;
            AnchorName = anchorName;
            Color = color;
            NameTextID = nameTextID;
            PromptTextID = promptTextID;
            DialogueID = dialogueID;
            CutsceneID = cutsceneID;
            AppearConditionSetID = appearConditionSetID;
            UseConditionSetID = useConditionSetID;
            LockedTextID = lockedTextID;
            ResultTextID = resultTextID;
            EffectSetID = effectSetID;
            Repeat = repeat;
            ContentEnabled = contentEnabled;
        }
    }
}
