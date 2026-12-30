// 최초 생성 데이터 정의입니다. 기존 파일은 자동 갱신하지 않으므로 시트 구조 변경 시 함께 수정하세요.
namespace HumanGhost.Data.Definitions
{
    public sealed class PlayerAttack
    {
        public int ID { get; }
        public int PlayerID { get; }
        public int Step { get; }
        public bool Air { get; }
        public int Windup { get; }
        public int Active { get; }
        public int Recovery { get; }
        public int ComboWindow { get; }
        public int ExtraDamage { get; }
        public int PoiseDamage { get; }
        public int StaminaCost { get; }
        public PlayerAttack(int id, int playerID, int step, bool air, int windup, int active, int recovery, int comboWindow, int extraDamage, int poiseDamage, int staminaCost)
        {
            ID = id;
            PlayerID = playerID;
            Step = step;
            Air = air;
            Windup = windup;
            Active = active;
            Recovery = recovery;
            ComboWindow = comboWindow;
            ExtraDamage = extraDamage;
            PoiseDamage = poiseDamage;
            StaminaCost = staminaCost;
        }
    }
}
