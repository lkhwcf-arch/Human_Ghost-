// 최초 생성 데이터 정의입니다. 기존 파일은 자동 갱신하지 않으므로 시트 구조 변경 시 함께 수정하세요.
namespace HumanGhost.Data.Definitions
{
    public sealed class DialogueChoice
    {
        public int ID { get; }
        public int DialogueID { get; }
        public int Order { get; }
        public int TextID { get; }
        public int ShowConditionSetID { get; }
        public int EffectSetID { get; }
        public int NextDialogueID { get; }
        public DialogueChoice(int id, int dialogueID, int order, int textID, int showConditionSetID, int effectSetID, int nextDialogueID)
        {
            ID = id;
            DialogueID = dialogueID;
            Order = order;
            TextID = textID;
            ShowConditionSetID = showConditionSetID;
            EffectSetID = effectSetID;
            NextDialogueID = nextDialogueID;
        }
    }
}
