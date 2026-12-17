// 최초 생성 데이터 정의입니다. 기존 파일은 자동 갱신하지 않으므로 시트 구조 변경 시 함께 수정하세요.
namespace HumanGhost.Data.Definitions
{
    public sealed class ShrineGrowth
    {
        public int ID { get; }
        public string StatKey { get; }
        public int MaxStep { get; }
        public int CostBase { get; }
        public int CostRateUp { get; }
        public int ModifierSetID { get; }
        public bool ContentEnabled { get; }
        public ShrineGrowth(int id, string statKey, int maxStep, int costBase, int costRateUp, int modifierSetID, bool contentEnabled)
        {
            ID = id;
            StatKey = statKey;
            MaxStep = maxStep;
            CostBase = costBase;
            CostRateUp = costRateUp;
            ModifierSetID = modifierSetID;
            ContentEnabled = contentEnabled;
        }
    }
}
