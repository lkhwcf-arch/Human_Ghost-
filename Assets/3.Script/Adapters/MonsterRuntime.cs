using System;
using System.Linq;
using HumanGhost.Data.Definitions;
using HumanGhost.Data.Storage;
using UnityEngine;

namespace HumanGhost.Gameplay.Adapters
{
    // 데이터(Monster·MonsterSkill 패턴 행·MonsterAggro)로 개체별 AI 런타임을 조립합니다. 관측·이동·판정은 외부 어댑터가 공급합니다.
    public sealed class MonsterRuntime : SpatialRuntime
    {
        [SerializeField, Min(1)] private int _monsterId = 3001;
        private System.Random _random;
        private System.Random _hitRandom;
        private MillisecondClock _clock;

        public int MonsterId => _monsterId;
        public Monster Definition { get; private set; }
        public MonsterAggro Aggro { get; private set; }
        public MonsterActor Actor { get; private set; }
        // 이 몬스터가 공격자일 때의 회피·치명 난수. 패턴/대기 난수열과 분리합니다.
        public Func<int, int, int> HitRandom { get; private set; }
        public bool IsInitialized => Definition != null;
#if UNITY_EDITOR
        // 정지 테스트 개체만 사용합니다. 상태 변경·애니메이션은 그대로 작동합니다.
        public bool FreezeForEditorTest { get; set; }
#endif
        public event Action<Monster> Initialized;
        // 패턴을 만든 MonsterSkill 행입니다. 표시 어댑터가 예고 길이·높이 던지기 값을 읽습니다. 초기화 때 만들고 이 개체가 끝날 때까지 바꾸지 않습니다.
        private readonly System.Collections.Generic.Dictionary<MonsterPattern, MonsterSkill> _skills = new System.Collections.Generic.Dictionary<MonsterPattern, MonsterSkill>();
        public MonsterSkill SkillOf(MonsterPattern pattern) => pattern != null && _skills.TryGetValue(pattern, out MonsterSkill row) ? row : null;

        public void Initialize(IReadOnlyDataCatalog catalog, bool keepHealth = false)
        {
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));
            if (IsInitialized) throw new InvalidOperationException("이미 초기화된 일반 몬스터입니다.");
            Monster definition = catalog.GetTable<Monster>().Get(_monsterId);
            // 기획자가 끈 몬스터(ContentEnabled=N)는 스폰 경로와 관계없이 실행하지 않습니다(조건 규칙 감사 3.4).
            if (!definition.ContentEnabled)
                throw new InvalidOperationException($"몬스터 {definition.ID}는 기획 중지(ContentEnabled=N) 콘텐츠입니다. 데이터를 확인하거나 배치에서 제외하세요.");
            // 같은 프레임에 생성돼도 개체마다 다른 난수열을 쓰도록 인스턴스 ID를 섞습니다.
            _random = new System.Random(Environment.TickCount ^ GetInstanceID());
            _hitRandom = new System.Random(Environment.TickCount ^ ~GetInstanceID());
            MonsterAggro aggro = null;
            foreach (MonsterAggro row in catalog.GetTable<MonsterAggro>().All)
                if (row.MonsterID == definition.ID)
                {
                    if (aggro != null) throw new InvalidOperationException("몬스터 인식 설정이 중복됩니다.");
                    aggro = row;
                }
            if (aggro == null) throw new InvalidOperationException($"몬스터 {definition.ID}의 MonsterAggro 설정이 없습니다.");
            // 패턴은 MonsterSkill의 이 몬스터 행을 StateID 순서(Attack1 → Attack2 → Attack3)로 씁니다(11/19 패턴 설정 파일에서 이전).
            MonsterSkill[] rows = catalog.GetTable<MonsterSkill>().All.Where(row => row.MonsterID == definition.ID).OrderBy(row => row.StateID).ToArray();
            var patterns = new MonsterPattern[rows.Length];
            for (int i = 0; i < rows.Length; i++)
            {
                MonsterSkill row = rows[i];
                // 투척·높이 던지기가 아니면 0인지는 배포 도구가 검사합니다. 높이 던지기의 착지 판정 크기는 1 이상이어야 맞힐 수 있습니다.
                if (row.Lob && (row.LobHitHalfWidth <= 0 || row.LobHitHeight <= 0))
                    throw new InvalidOperationException($"몬스터 패턴 {row.ID}의 높이 던지기 LobHitHalfWidth·LobHitHeight를 1 이상으로 설정하세요.");
                patterns[i] = new MonsterPattern((StateKey)row.StateID, row.Range, new AttackSpec(row.Windup, row.Active, row.Recovery, 0, row.ExtraDamage, 0, 0),
                    row.BindTime, row.BindPresses, row.ChargeSpeed, row.WallStun, row.MinRange, row.Projectile, row.Lob, row.RetreatDistance, row.Cooldown);
                _skills.Add(patterns[i], row);
            }
            Actor = new MonsterActor(definition, patterns, definition.HitStun, definition.CritHitStun, _random.Next, keepHealth, aggro);
            HitRandom = _hitRandom.Next;
            Aggro = aggro;
            Definition = definition;
            Initialized?.Invoke(definition);
        }

        // 비활성화 시 남은 구속·판정·돌진을 정리합니다. 재활성 후 새 관측부터 다시 판단합니다.
        private void OnEnable() => NotifyAvailability(true);
        private void OnDisable()
        {
            SubscriptionScope.Cleanup(() => NotifyAvailability(false), () => Actor?.Release());
        }

        private void Update()
        {
#if UNITY_EDITOR
            if (FreezeForEditorTest) return;
#endif
            if (Actor == null || Actor.IsDead) return;
            Actor.Tick(_clock.AdvanceFrame(Time.deltaTime));
        }
    }
}
