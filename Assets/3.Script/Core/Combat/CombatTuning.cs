using System;

namespace HumanGhost.Gameplay
{
    // 테스트 전용: 에디터 Play 중 전투 수치 조절 창(CombatTuningWindow)이 넣은 덮어쓰기 값입니다. 원본 정의·저장은 바꾸지 않습니다.
    // 에디터 밖(빌드·검사 도구)에서는 Get이 원본을 그대로 돌려주므로 동작 영향이 없습니다. 값 해제는 창이 Play 종료 때 합니다.
    public static class CombatTuning
    {
        public const int RateScale = 10000;

        // 순서가 프리셋 저장 이름과 무관하도록 이름(ToString)으로 저장합니다. Weakness·HitStop·Cancel은 설정 자리만 있고 코어가 읽지 않습니다(미연결).
        public enum Field
        {
            AttackSpeedRate, AttackDamageRate, AttackPoiseRate, ComboMax, InputBuffer, ComboWindow,
            ParryWindow, ParryStunTime, ParryStamina,
            RollIFrame, RollDistance, RollStamina,
            PoiseRegenDelay, PoiseRegen, ExposeTime,
            ExecutionRange, ExecutionIFrame, ExecutionHeal, ExecutionStaminaRate, BossExecuteDamageRate,
            SkillStamina, SkillCooldown, SkillDamageRate,
            InfiniteStamina, PlayerInvulnerable,
            WeaknessRate, HitStop, Cancel
        }

#if UNITY_EDITOR
        public static readonly int FieldCount = Enum.GetValues(typeof(Field)).Length;
        private static readonly int?[] _values = new int?[FieldCount];
        private static readonly int?[] _originals = new int?[FieldCount];

        // 원본은 마지막으로 실제 사용된 값을 기록합니다(창의 원본 비교용).
        public static int Get(Field field, int original)
        {
            _originals[(int)field] = original;
            return _values[(int)field] ?? original;
        }

        public static int? Value(Field field) => _values[(int)field];
        public static int? Original(Field field) => _originals[(int)field];
        // 범위 검증은 입력 경계인 창이 합니다. null은 해제(원본 사용)입니다.
        public static void Set(Field field, int? value) => _values[(int)field] = value;
        public static void Clear()
        {
            Array.Clear(_values, 0, _values.Length);
            Array.Clear(_originals, 0, _originals.Length);
        }
#else
        public static int Get(Field field, int original) => original;
#endif

        public static bool IsOn(Field field) => Get(field, 0) != 0;

        // 일반 공격 시작 시 한 번 적용해 진행 중인 공격은 바꾸지 않습니다. 시간 축소 규칙은 PlayerCombo.SetTimeReduction과 같습니다.
        public static AttackSpec TuneAttack(AttackSpec spec)
        {
            int speed = Get(Field.AttackSpeedRate, RateScale), poise = Get(Field.AttackPoiseRate, RateScale);
            // 연계창은 데이터 ComboWindow를 대체하고 속도 배율 뒤 후딜 길이로 제한합니다. 입력 버퍼와 별개입니다.
            int combo = Get(Field.ComboWindow, spec.ComboWindow);
            if (speed == RateScale && poise == RateScale && combo == spec.ComboWindow) return spec;
            int Scale(int time) => checked((int)(((long)time * RateScale + speed / 2) / speed));
            int recovery = Scale(spec.Recovery);
            return new AttackSpec(Math.Max(1, Scale(spec.Windup)), Math.Max(1, Scale(spec.Active)), recovery,
                Math.Min(recovery, Scale(combo)), spec.ExtraDamage,
                checked((int)((long)spec.PoiseDamage * poise / RateScale)), spec.StaminaCost);
        }

        // 확정 피해에 배율을 곱합니다. 적중 판정 의미를 지키려고 최소 1을 유지합니다.
        public static int ScaleDamage(int damage, bool skill)
        {
            int rate = Get(skill ? Field.SkillDamageRate : Field.AttackDamageRate, RateScale);
            return rate == RateScale ? damage : (int)Math.Max(1L, Math.Min(int.MaxValue, (long)damage * rate / RateScale));
        }
    }
}
