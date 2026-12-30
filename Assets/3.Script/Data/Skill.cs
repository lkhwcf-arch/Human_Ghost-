// 자동 생성 파일입니다. 원본 시트를 수정한 뒤 다시 배포하세요.
namespace HumanGhost.Data.Definitions
{
    public sealed class Skill
    {
        public int ID { get; }
        public int TextID { get; }
        public int WeaponID { get; }
        public int StateID { get; }
        public int Damage { get; }
        public int PoiseDamage { get; }
        public int Cooldown { get; }
        public string UnlockType { get; }
        public string Effect { get; }
        public bool ContentEnabled { get; }
        public int UnlockConditionType { get; }
        public int UnlockTargetID { get; }
        public int UnlockRequiredValue { get; }
        // 처음 얻었을 때 한 번 띄울 안내 문구와 그 안내의 그림 키(CUT_BIND, 11/19 추가)입니다.
        public int? FirstNoticeTextID { get; }
        public string NoticeIcon { get; }
        // R4.2의 분류 정의입니다. 실행 연결은 전투 개선 뒤에 진행합니다.
        public string Kind { get; }
        public string Category { get; }
        // 스킬 동작의 준비·판정·후딜(ms)과 동작 중 앞으로 나아가는 거리(tile_x100, 12/30 설정 에셋에서 이전)입니다.
        public int Windup { get; }
        public int Active { get; }
        public int Recovery { get; }
        public int Distance { get; }
        public Skill(int id, int textID, int weaponID, int stateID, int damage, int poiseDamage, int cooldown, string unlockType, string effect, bool contentEnabled, int unlockConditionType, int unlockTargetID, int unlockRequiredValue, int? firstNoticeTextID = null, string noticeIcon = "", string kind = "ACTIVE", string category = "DAMAGE", int windup = 0, int active = 0, int recovery = 0, int distance = 0)
        {
            ID = id;
            TextID = textID;
            WeaponID = weaponID;
            StateID = stateID;
            Damage = damage;
            PoiseDamage = poiseDamage;
            Cooldown = cooldown;
            UnlockType = unlockType;
            Effect = effect;
            ContentEnabled = contentEnabled;
            UnlockConditionType = unlockConditionType;
            UnlockTargetID = unlockTargetID;
            UnlockRequiredValue = unlockRequiredValue;
            FirstNoticeTextID = firstNoticeTextID;
            NoticeIcon = noticeIcon ?? "";
            Kind = kind;
            Category = category;
            Windup = windup;
            Active = active;
            Recovery = recovery;
            Distance = distance;
        }
    }
}
