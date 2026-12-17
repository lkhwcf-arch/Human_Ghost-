// 최초 생성 데이터 정의입니다. 기존 파일은 자동 갱신하지 않으므로 시트 구조 변경 시 함께 수정하세요.
namespace HumanGhost.Data.Definitions
{
    public sealed class DeathRule
    {
        public int ID { get; }
        public string Kind { get; }
        public int ConditionSetID { get; }
        public string RespawnPoint { get; }
        public int RestoreEffectSetID { get; }
        public bool RespawnMonsters { get; }
        public bool ContentEnabled { get; }
        public DeathRule(int id, string kind, int conditionSetID, string respawnPoint, int restoreEffectSetID, bool respawnMonsters, bool contentEnabled)
        {
            ID = id;
            Kind = kind;
            ConditionSetID = conditionSetID;
            RespawnPoint = respawnPoint;
            RestoreEffectSetID = restoreEffectSetID;
            RespawnMonsters = respawnMonsters;
            ContentEnabled = contentEnabled;
        }
    }
}
