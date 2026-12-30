// 최초 생성 데이터 정의입니다. 기존 파일은 자동 갱신하지 않으므로 시트 구조 변경 시 함께 수정하세요.
namespace HumanGhost.Data.Definitions
{
    public sealed class MonsterSkill
    {
        public int ID { get; }
        public int MonsterID { get; }
        public int StateID { get; }
        public int EffectID { get; }
        // 공격 패턴 값(11/19 패턴 설정 파일에서 이전). 거리 tile_x100, 시간 ms, 돌진 속도 tile_x100/초입니다.
        public int Range { get; }
        public int MinRange { get; }
        public int Windup { get; }
        public int Active { get; }
        public int Recovery { get; }
        public int ExtraDamage { get; }
        public int BindTime { get; }
        public int BindPresses { get; }
        public int ChargeSpeed { get; }
        public int WallStun { get; }
        public bool Projectile { get; }
        public bool Lob { get; }
        public int RetreatDistance { get; }
        public int Cooldown { get; }
        // 공격 예고 번쩍임 길이(ms, 0 = 없음), 투척 궤적 높이(tile_x100, 투척이 아니면 0), 높이 던지기 착지 판정(Lob이 아니면 0)입니다(12/30 코드 상수에서 이전).
        public int WarnPulse { get; }
        public int ThrowArc { get; }
        public int LobLandTime { get; }
        public int LobHitHalfWidth { get; }
        public int LobHitHeight { get; }
        public MonsterSkill(int id, int monsterID, int stateID, int effectID, int range = 0, int minRange = 0, int windup = 0, int active = 0, int recovery = 0, int extraDamage = 0,
            int bindTime = 0, int bindPresses = 0, int chargeSpeed = 0, int wallStun = 0, bool projectile = false, bool lob = false, int retreatDistance = 0, int cooldown = 0,
            int warnPulse = 0, int throwArc = 0, int lobLandTime = 0, int lobHitHalfWidth = 0, int lobHitHeight = 0)
        {
            ID = id;
            MonsterID = monsterID;
            StateID = stateID;
            EffectID = effectID;
            Range = range;
            MinRange = minRange;
            Windup = windup;
            Active = active;
            Recovery = recovery;
            ExtraDamage = extraDamage;
            BindTime = bindTime;
            BindPresses = bindPresses;
            ChargeSpeed = chargeSpeed;
            WallStun = wallStun;
            Projectile = projectile;
            Lob = lob;
            RetreatDistance = retreatDistance;
            Cooldown = cooldown;
            WarnPulse = warnPulse;
            ThrowArc = throwArc;
            LobLandTime = lobLandTime;
            LobHitHalfWidth = lobHitHalfWidth;
            LobHitHeight = lobHitHeight;
        }
    }
}
