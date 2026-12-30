using System;
using HumanGhost.Data.Definitions;
using HumanGhost.Gameplay;

internal static class MonsterChecks
{
    public static int Run(Player player)
    {
        int checks = 0;
        void Check(bool result, string message) { if (!result) throw new Exception(message); checks++; }
        void Expect<T>(Action action) where T : Exception
        { try { action(); } catch (T) { checks++; return; } throw new Exception("예외 누락 " + typeof(T).Name); }

        Monster husugwi = TestDefinitions.Monster(false), jigegwi = TestDefinitions.Monster(true);
        // 설정 에셋 시작값과 같은 개발 값.
        MonsterPattern[] HusugwiPatterns() => new[]
        {
            new MonsterPattern(StateKey.Attack1, 150, new AttackSpec(400, 100, 400, 0, 0, 0, 0)),
            new MonsterPattern(StateKey.Attack2, 150, new AttackSpec(500, 100, 500, 0, 0, 0, 0), bindTime: 1000, bindPresses: 3)
        };
        MonsterPattern[] JigegwiPatterns() => new[]
        {
            new MonsterPattern(StateKey.Attack1, 150, new AttackSpec(500, 100, 500, 0, 0, 0, 0)),
            new MonsterPattern(StateKey.Attack2, 600, new AttackSpec(600, 1000, 400, 0, 5, 0, 0), chargeSpeed: 900, wallStun: 800)
        };
        bool pickLast = false;
        int lastMin = -1, lastMax = -1;
        int Random(int min, int max) { lastMin = min; lastMax = max; return pickLast ? max - 1 : min; }
        MonsterActor H() => new MonsterActor(husugwi, HusugwiPatterns(), 300, 500, Random);
        MonsterActor J() => new MonsterActor(jigegwi, JigegwiPatterns(), 300, 500, Random);
        AttackSpec[] PlayerAttacks() => new[]
        {
            new AttackSpec(120,80,250,200,0,8,12), new AttackSpec(120,80,250,200,0,8,12),
            new AttackSpec(120,80,250,200,0,8,12), new AttackSpec(200,100,400,0,10,16,12),
            new AttackSpec(100,80,200,0,-2,8,12)
        };
        PlayerActor P() => new PlayerActor(player, PlayerAttacks(), true, player.StaminaMax);

        var cinematicTarget = P(); cinematicTarget.SetCutsceneDamageBlocked(true);
        var cinematicAttacker = H(); cinematicAttacker.Observe(1, 150, 1); cinematicAttacker.Tick(400);
        int cinematicRandomCalls = 0;
        int CinematicRandom(int min, int max) { cinematicRandomCalls++; return max - 1; }
        Check(cinematicAttacker.TryHitPlayer(2001, cinematicTarget, CinematicRandom) == HitOutcome.None && cinematicRandomCalls == 0 && cinematicTarget.Health == player.HP, "컷씬 피해 차단은 난수 추첨 전 적용");
        Check(!cinematicTarget.TryBind(cinematicAttacker, 1000, 3, 15) && cinematicTarget.BoundBy == null && cinematicTarget.Health == player.HP, "컷씬 중 잡기 피해·구속 차단");
        cinematicTarget.SetCutsceneDamageBlocked(false);
        Check(cinematicAttacker.TryHitPlayer(2001, cinematicTarget, CinematicRandom) == HitOutcome.Hit && cinematicRandomCalls == 2 && cinematicTarget.Health < player.HP, "컷씬 해제 후 같은 판정 창 정상 피해");

        // 판정 창 닫힘 통지 전에 코어 정리를 끝냅니다(조건 규칙 감사 4.1). 소비자 예외는 격리하지 않고 전파하지만 패턴은 남지 않습니다.
        var closing = H(); closing.Observe(1, 150, 1); closing.Tick(400);
        Check(closing.IsAttackActive && closing.CurrentPattern != null, "닫힘 순서 검사 준비: 판정 창 열림");
        bool clearedAtClose = false;
        closing.AttackWindowChanged += active =>
        { if (active) return; clearedAtClose = closing.CurrentPattern == null; throw new InvalidOperationException("표시 소비자 실패"); };
        Expect<InvalidOperationException>(() => closing.Release());
        Check(clearedAtClose && closing.CurrentPattern == null && !closing.IsAttackActive, "닫힘 통지 시점에 패턴 정리 완료, 소비자 예외 뒤에도 패턴이 남지 않음");

        // 무한 체력은 피해를 인정하되 HP만 유지합니다. 기본 개체의 사망 규칙은 그대로입니다.
        var dummy = new MonsterActor(husugwi, HusugwiPatterns(), 300, 500, Random, keepHealth: true);
        int dummyHits = 0, dummyPatterns = 0;
        dummy.HealthChanged += hp => dummyHits++;
        dummy.PatternStarted += pattern => dummyPatterns++;
        Check(dummy.KeepsHealth && !H().KeepsHealth, "무한 체력은 명시한 개체에만 적용");
        for (int i = 0; i < 20; i++)
        {
            Check(dummy.ReceiveHit(int.MaxValue, i % 2 == 1) && dummy.Health == husugwi.HP && !dummy.IsDead,
                "반복 최대 피해에도 살아 있고 실제 명중을 인정");
            Check(dummy.CurrentState == (i % 2 == 1 ? StateKey.CritHit : StateKey.Hit), "무한 체력도 일반·치명 피격 상태 유지");
            dummy.Tick(60000);
            Check(dummy.CurrentState == StateKey.Idle && dummy.Velocity == 0 && !dummy.IsAttackActive,
                "미관측 허수귀는 경직 후에도 이동·공격 없음");
        }
        Check(dummyHits == 20 && dummyPatterns == 0, "명중 통지20회·자율 공격0회");
        Check(!dummy.ReceiveHit(0) && dummyHits == 20, "0피해는 통지하지 않음");
        Expect<ArgumentOutOfRangeException>(() => dummy.ReceiveHit(-1));
        var mortal = H();
        Check(mortal.ReceiveHit(int.MaxValue) && mortal.IsDead, "기본 몬스터는 기존대로 사망");

        // 배회·발견·공격 거리 경계
        var h = H();
        int patterns = 0;
        h.PatternStarted += p => patterns++;
        Check(h.CurrentState == StateKey.Idle && h.Health == 35 && h.Velocity == 0, "초기 대기·현재 HP");
        h.Observe(1, 801, 1);
        Check(h.CurrentState == StateKey.Idle, "시야 밖은 대기");
        h.Observe(1, 800, 1);
        Check(h.CurrentState == StateKey.Walk && h.Velocity == 300, "시야 경계 포함 추적");
        h.Observe(1, 151, -1);
        Check(h.Velocity == -300 && h.Facing == -1, "목표 방향 추적");
        h.ClearTarget();
        Check(h.CurrentState == StateKey.Idle && h.Velocity == 0, "목표 상실 시 대기");
        h.Observe(1, 150, -1);
        Check(h.CurrentState == StateKey.Attack1 && patterns == 1 && h.Velocity == 0, "공격 거리 경계 포함 패턴 시작");
        h.ClearTarget();
        Check(h.CurrentState == StateKey.Attack1, "패턴 중 목표 상실은 패턴 유지");
        h.Observe(1, 150, 1);
        Check(h.Facing == -1, "패턴 중 방향 고정");
        h.Tick(399);
        Check(!h.IsAttackActive, "선딜 경계 이전");
        h.Tick(1);
        Check(h.IsAttackActive, "판정 시작");
        var p1 = P();
        Check(h.TryHitPlayer(2001, p1, false, false) && p1.Health == 87, "CombatMath 피해 13");
        Check(!h.TryHitPlayer(2001, p1, false, false), "판정 창 대상 중복 방지");
        h.Tick(100);
        Check(!h.IsAttackActive && !h.TryRegisterTarget(5), "판정 종료");
        h.Tick(400);
        Check(h.CurrentState == StateKey.Idle && lastMin == 1000 && lastMax == 1501, "패턴 후 IdleMin~IdleMax 포함 대기");
        h.Tick(999);
        Check(h.CurrentState == StateKey.Idle && patterns == 1, "대기 중 패턴 없음");
        h.Tick(1);
        Check(h.CurrentState == StateKey.Attack1 && patterns == 2, "대기 종료 후 재공격");

        // 큰 Tick과 분할 Tick 동일
        var big = H(); var split = H();
        big.Observe(1, 100, 1); split.Observe(1, 100, 1);
        big.Tick(2350);
        for (int i = 0; i < 2350; i++) split.Tick(1);
        Check(big.CurrentState == split.CurrentState && big.IsAttackActive == split.IsAttackActive && big.CurrentState == StateKey.Attack1 && big.IsAttackActive,
            "큰 Tick·분할 Tick 결과 동일");

        // 개체 독립
        var a = H(); var b = H();
        a.Observe(1, 100, 1);
        Check(a.ReceiveHit(10) && a.Health == 25 && b.Health == 35 && b.CurrentState == StateKey.Idle, "같은 정의 개체별 HP·상태 독립");

        // 피격 경직·치명·사망
        Check(a.CurrentState == StateKey.Hit && !a.IsAttackActive, "피격이 패턴 중단");
        a.Tick(299);
        Check(a.CurrentState == StateKey.Hit, "피격 경직 유지");
        a.Tick(1);
        Check(a.CurrentState == StateKey.Attack1, "경직 종료 후 재판단");
        a.ReceiveHit(1, true);
        a.Tick(499);
        Check(a.CurrentState == StateKey.CritHit, "치명 피격 경직");
        Check(a.ReceiveHit(100) && a.IsDead && a.Health == 0 && a.CurrentState == StateKey.Dead, "HP0 사망");
        a.Observe(1, 100, 1); a.Tick(5000);
        Check(a.CurrentState == StateKey.Dead && !a.ReceiveHit(1) && !a.TryRegisterTarget(1), "사망 뒤 판단·피격·판정 거부");

        // 플레이어 → 일반몹 피해
        var target = H();
        var attacker = P();
        attacker.TryAttack(); attacker.Tick(120);
        Check(attacker.TryHitMonster(5, target, false, false) && target.Health == 20, "플레이어 평타 피해 15");
        Check(!attacker.TryHitMonster(5, target, false, false), "플레이어 창당 대상 중복 방지");
        Check(!attacker.TryHitMonster(6, target, true, false) && target.Health == 20, "회피 시 무피해");

        // 허수귀 잡기·연타 해제
        pickLast = true;
        var g = H(); var bound = P();
        g.Observe(1, 150, 1);
        Check(g.CurrentState == StateKey.Attack2, "잡기 패턴 선택");
        g.Tick(500);
        var rolling = P(); rolling.TryRoll();
        Check(!g.TryHitPlayer(3, rolling, false, false) && rolling.CurrentState == StateKey.Roll, "구르기 무적은 잡기 회피");
        int stamina = bound.Stamina.Current;
        Check(g.TryHitPlayer(2001, bound, false, false) && bound.CurrentState == StateKey.Bound && bound.BoundBy == g && bound.Health == 87,
            "잡기 피해와 구속");
        Check(!g.IsAttackActive, "잡기 성공 후 판정 종료");
        bound.SetMove(1);
        Check(bound.Locomotion.HorizontalSpeed == 0 && !bound.TryJump() && !bound.TryRoll(), "구속 중 이동·점프·구르기 잠금");
        g.Tick(5000);
        Check(g.CurrentState == StateKey.Attack2, "구속 유지 동안 몬스터 패턴 정지");
        Check(bound.TryAttack() && bound.TryAttack() && bound.CurrentState == StateKey.Bound && bound.BindPressesRemaining == 1, "연타 누적");
        Check(bound.TryAttack() && bound.CurrentState == StateKey.Walk && bound.BoundBy == null && bound.Stamina.Current == stamina,
            "연타 해제·스태미나 소모 없음");
        g.Tick(499);
        Check(g.CurrentState == StateKey.Attack2, "해제 뒤 후딜");
        g.Tick(1);
        Check(g.CurrentState == StateKey.Idle, "후딜 후 대기");

        var timed = H(); var timedPlayer = P();
        timed.Observe(1, 150, 1); timed.Tick(500); timed.TryHitPlayer(2001, timedPlayer, false, false);
        timedPlayer.Tick(999);
        Check(timedPlayer.CurrentState == StateKey.Bound, "구속 시간 경계 이전");
        timedPlayer.Tick(1);
        Check(timedPlayer.CurrentState == StateKey.Idle && timedPlayer.BoundBy == null, "구속 시간 만료 해제");

        var killed = H(); var held = P();
        killed.Observe(1, 150, 1); killed.Tick(500); killed.TryHitPlayer(2001, held, false, false);
        killed.ReceiveHit(35);
        Check(killed.IsDead && held.CurrentState == StateKey.Idle && held.BoundBy == null, "잡은 몬스터 사망 시 구속 해제");

        var released = H(); var heldByReleased = P();
        released.Observe(1, 150, 1); released.Tick(500); released.TryHitPlayer(2001, heldByReleased, false, false);
        released.Release();
        Check(heldByReleased.BoundBy == null && released.CurrentState == StateKey.Idle && !released.IsAttackActive, "비활성화 시 구속·판정 정리");
        released.Tick(5000);
        Check(released.CurrentState == StateKey.Idle, "비활성화 뒤 목표 없음 유지");

        var other = H(); var hitWhileBound = P();
        other.Observe(1, 150, 1); other.Tick(500); other.TryHitPlayer(2001, hitWhileBound, false, false);
        Check(!H().TryHitPlayer(2001, hitWhileBound, false, false), "비판정 몬스터는 대상 등록 없음");
        hitWhileBound.Tick(player.HitIFrame);
        hitWhileBound.ReceiveHit(5);
        Check(hitWhileBound.CurrentState == StateKey.Hit && hitWhileBound.BoundBy == null, "구속 중 피격은 구속 해제");
        Check(!hitWhileBound.ReleaseBind(other), "이미 풀린 구속 재해제 거부");
        other.Tick(500);
        Check(other.CurrentState == StateKey.Idle, "구속이 끊기면 몬스터 후딜 진행");

        // 잡힌 목표 상실·플레이어 비활성화: 플레이어 Tick 없이 양쪽 정리
        var lost = H(); var lostPlayer = P();
        lost.Observe(1, 150, 1); lost.Tick(500); lost.TryHitPlayer(2001, lostPlayer, false, false);
        lost.ClearTarget();
        Check(lostPlayer.BoundBy == null && lostPlayer.CurrentState == StateKey.Idle, "잡은 목표 상실 시 플레이어 Tick 없이 구속 해제");
        lost.ClearTarget();
        lost.Tick(500);
        Check(lost.CurrentState == StateKey.Idle && lost.CurrentPattern == null, "목표 상실 후 잡기 후딜 진행·중복 정리 안전");

        var holder = H(); var disabled = P();
        holder.Observe(1, 150, 1); holder.Tick(500); holder.TryHitPlayer(2001, disabled, false, false);
        Check(disabled.ReleaseBind(disabled.BoundBy) && disabled.BoundBy == null && !disabled.ReleaseBind(holder), "플레이어 쪽 구속 정리(비활성화 경로)·재정리 거부");
        holder.Tick(500);
        Check(holder.CurrentState == StateKey.Idle && holder.CurrentPattern == null, "플레이어 정리 후 몬스터 후딜 종료·보유 해제");
        Check(disabled.CurrentState != StateKey.Bound, "재활성 시 이전 구속 없음");

        // C08 잡기 추가 피해 -5, 구속과 피해의 원자적 적용·HP 0 우선.
        MonsterActor Grab() => new MonsterActor(husugwi, new[] {
            new MonsterPattern(StateKey.Attack2, 150, new AttackSpec(500,100,500,0,-5,0,0), bindTime:1000, bindPresses:3)
        }, 300, 500, Random);
        var damagingGrab = Grab(); var grabbedPlayer = P();
        damagingGrab.Observe(1,150,1); damagingGrab.Tick(500);
        Check(damagingGrab.TryHitPlayer(1,grabbedPlayer,false,false) && grabbedPlayer.Health == 92 && grabbedPlayer.BoundBy == damagingGrab,
            "잡기 ATK13-5 피해8과 구속");
        Check(!damagingGrab.TryHitPlayer(1,grabbedPlayer,false,false) && grabbedPlayer.Health == 92, "잡기 중복 피해 없음");
        Check(!grabbedPlayer.ReceiveHit(1), "잡기 피해도 피격 무적 적용");
        var lethalGrab = Grab(); var dyingPlayer = P();
        dyingPlayer.ReceiveHit(player.HP - 1); dyingPlayer.Tick(player.HitIFrame);
        lethalGrab.Observe(1,150,1); lethalGrab.Tick(500);
        Check(lethalGrab.TryHitPlayer(1,dyingPlayer,false,false) && dyingPlayer.IsDead && dyingPlayer.BoundBy == null,
            "잡기 사망은 구속보다 우선");
        lethalGrab.Tick(500);
        Check(lethalGrab.CurrentState == StateKey.Idle, "사망 대상을 잡고 대기하지 않음");
        Expect<ArgumentOutOfRangeException>(() => P().TryBind(Grab(),1000,3,-1));

        // BindTime 0 = 연타로만 해제
        var mashOnly = new MonsterActor(husugwi, new[] { new MonsterPattern(StateKey.Attack2, 150, new AttackSpec(500, 100, 500, 0, 0, 0, 0), bindTime: 0, bindPresses: 3) },
            300, 500, Random);
        var mashPlayer = P();
        mashOnly.Observe(1, 150, 1); mashOnly.Tick(500);
        Check(mashOnly.CurrentPattern.IsGrab && mashOnly.TryHitPlayer(2001, mashPlayer, false, false), "구속 상한0 잡기");
        mashPlayer.Tick(10000);
        Check(mashPlayer.CurrentState == StateKey.Bound, "구속 상한0은 시간 만료 해제 없음");
        mashPlayer.TryAttack(); mashPlayer.TryAttack(); mashPlayer.TryAttack();
        Check(mashPlayer.BoundBy == null && mashPlayer.CurrentState == StateKey.Idle, "구속 상한0은 연타로 해제");

        // 지게귀 돌진·슈퍼아머·벽 충돌 허점
        pickLast = false;
        var j = J(); var victim = P();
        j.Observe(1, 600, 1);
        Check(j.CurrentState == StateKey.Attack2 && !j.IsSuperArmor && j.Velocity == 0, "AttackRange 안 원거리는 돌진만 선택·선딜 정지");
        j.Tick(600);
        Check(j.IsCharging && j.IsSuperArmor && j.Velocity == 900, "돌진 판정 중 이동·슈퍼아머");
        Check(j.ReceiveHit(5) && j.Health == 35 && j.CurrentState == StateKey.Attack2 && j.IsCharging, "슈퍼아머는 HP만 깎이고 Hit 없음");
        Check(j.TryHitPlayer(2001, victim, false, false) && victim.Health == 80, "돌진 피해 15+5");
        Check(!j.TryHitPlayer(2001, victim, false, false), "돌진 창 중복 피해 방지");
        Check(!j.IsCharging && !j.IsSuperArmor, "돌진 명중 뒤 판정과 슈퍼아머 종료");
        // 명중 종료와 벽 충돌은 별개의 돌진 결과입니다.
        j = J(); j.Observe(1, 600, 1); j.Tick(600);
        Check(j.NotifyWallHit() && j.CurrentState == StateKey.Stun && j.Velocity == 0 && !j.IsSuperArmor, "벽 충돌 허점·슈퍼아머 해제");
        Check(j.ReceiveHit(5) && j.CurrentState == StateKey.Stun, "허점 중 피해는 허점 유지");
        j.Tick(799);
        Check(j.CurrentState == StateKey.Stun, "허점 경계 이전");
        j.Tick(1);
        Check(j.CurrentState == StateKey.Idle && !j.NotifyWallHit(), "허점 종료 후 대기·돌진 외 벽 충돌 무시");

        var miss = J();
        miss.Observe(1, 400, 1); miss.Tick(600 + 1000);
        Check(miss.CurrentState == StateKey.Attack2 && !miss.IsCharging && miss.Velocity == 0, "벽 없이 돌진 종료 후 후딜");
        miss.Tick(400);
        Check(miss.CurrentState == StateKey.Idle, "돌진 후딜 종료");

        var near = J();
        near.Observe(1, 100, 1);
        Check(near.CurrentState == StateKey.Attack1 && !near.IsSuperArmor, "근접 거리 내려찍기");
        near.ReceiveHit(1);
        Check(near.CurrentState == StateKey.Hit, "내려찍기 중 슈퍼아머 없음");

        var charging = J();
        charging.Observe(1, 600, 1); charging.Tick(600); charging.Release();
        Check(!charging.IsSuperArmor && charging.Velocity == 0, "비활성화 시 돌진·슈퍼아머 해제");

        // 해체: 제공 체세·노출 시간을 소비하며 HP0 사망이 우선합니다.
        var poise = H();
        Check(poise.Poise == husugwi.Poise && !poise.IsExposed && !poise.TryBeginExecution(), "일반몹 체세 초기화·노출 전 해체 거부");
        Check(poise.ReceiveHit(0, poiseDamage: 8) && poise.Health == husugwi.HP && poise.Poise == 32, "체세 전용 피해");
        poise.Tick(2000); Check(poise.Poise == 32, "회복 딜레이 경계");
        poise.Tick(99); Check(poise.Poise == 32, "회복 정수 나머지 유지");
        poise.Tick(1); Check(poise.Poise == 33, "시트 초당 체세 회복");
        poise.ReceiveHit(1); poise.Tick(2000); Check(poise.Poise == 33, "HP 피해도 체세 회복 딜레이 초기화");
        poise.Tick(int.MaxValue); Check(poise.Poise == husugwi.Poise, "긴 시간 최대 체세 상한");

        var exposed = H(); exposed.Observe(1, 150, -1); exposed.Tick(400);
        Check(exposed.IsAttackActive, "해체 검사 공격 창 열림");
        Check(exposed.ReceiveHit(0, poiseDamage: 40) && exposed.IsExposed && !exposed.IsAttackActive && exposed.CurrentPattern == null, "체세0은 공격 취소·급소 노출");
        exposed.Observe(1, 150, 1);
        Check(exposed.IsExposed && exposed.Velocity == 0 && exposed.Facing == -1, "노출 중 관측이 AI·방향을 재개하지 않음");
        exposed.Tick(1499); exposed.ReceiveHit(1);
        Check(exposed.IsExposed && exposed.Poise == 0, "노출 중 피해는 노출 시간을 연장하지 않음");
        int remainingHp = exposed.Health;
        exposed.Tick(1); Check(!exposed.IsExposed && exposed.Poise == 40 && exposed.Health == remainingHp && !exposed.IsDead && !exposed.WasExecuted,
            "1500ms 만료는 체세만 복구하며 체력 회복·자동 사망·처형 보상을 만들지 않음");

        var parriedPoise = H(); parriedPoise.Observe(1, 150, 1); parriedPoise.Tick(400);
        Check(parriedPoise.ReceiveParried(800, 8) && parriedPoise.Poise == 32 && parriedPoise.CurrentState == StateKey.Stun, "패링 경직과 체세 피해 동시 적용");
        parriedPoise.Release(); parriedPoise.Observe(1, 150, 1); parriedPoise.Tick(400);
        Check(parriedPoise.ReceiveParried(800, 40) && parriedPoise.IsExposed && parriedPoise.Velocity == 0, "패링 체세0은 노출 우선");

        var executionVictim = H(); executionVictim.ReceiveHit(0, poiseDamage: 40);
        var executor = P(); executor.SetGrounded(false);
        executor.ConfigureActions(new PlayerAction(2101, player.ID, 300, 30, 1000, 200, 30, 100, 300, 175, 3000, true));
        Check(!executor.TryExecute(executionVictim, true) && executionVictim.IsExposed, "공중 해체 거부");
        executor.SetGrounded(true);
        Check(!executor.TryExecute(executionVictim, false) && executionVictim.IsExposed, "거리 밖 해체 거부");
        executor.TryAttack(); Check(!executor.TryExecute(executionVictim, true), "공격 중 해체 거부");
        executor.Tick(1000);
        Check(executor.TryExecute(executionVictim, true) && executionVictim.IsInvulnerable && executor.IsInvulnerable, "일반몹 해체 양쪽 무적");
        Check(!P().TryExecute(executionVictim, true) && !executor.TryExecute(executionVictim, true), "한 대상·실행자 중복 해체 거부");
        int facing = executor.Facing; executor.SetMove(-facing);
        Check(executor.Facing == facing && executor.HorizontalMoveSpeed == 0 && !executor.TryJump() && !executor.TryAttack() && !executor.TryRoll(), "해체 중 방향·이동·행동 고정");
        Check(!executionVictim.ReceiveHit(int.MaxValue, poiseDamage: int.MaxValue) && !executor.ReceiveHit(100), "해체 중 실제 피해 거부");
        executionVictim.Observe(1, 150, -1); executionVictim.Tick(60000); executor.Tick(60000);
        Check(executionVictim.IsInvulnerable && executor.CurrentState == StateKey.Execute && executionVictim.Velocity == 0, "연출 완료 명령 전 시간·AI 정지");
        int deaths = 0; executionVictim.HealthChanged += hp => { if (hp == 0) deaths++; };
        Check(executor.CompleteExecution(true) && executionVictim.IsDead && executionVictim.WasExecuted && deaths == 1 && executor.Locomotion.CanMove, "KILL 완료·사망 통지1회·플레이어 해제");
        Check(!executor.CompleteExecution(true) && !executionVictim.CompleteExecution(true) && deaths == 1, "완료 중복은 사망을 재통지하지 않음");

        var cancelled = H(); cancelled.ReceiveHit(0, poiseDamage: 40); var cancelling = P(); cancelling.TryExecute(cancelled, true);
        cancelling.CancelExecution();
        Check(cancelled.IsExposed && !cancelled.IsInvulnerable && cancelled.Health == husugwi.HP && !cancelled.WasExecuted && cancelling.Locomotion.CanMove, "도중 취소는 피해 없이 양쪽 잠금 해제");
        cancelled.Tick(1500); Check(cancelled.Poise == 40 && !cancelled.IsExposed, "취소 후 노출 만료 정상");
        cancelled.ReceiveHit(int.MaxValue, poiseDamage: int.MaxValue);
        Check(cancelled.IsDead && !cancelled.IsExposed && !cancelled.TryBeginExecution(), "HP0은 노출보다 사망 우선");
        dummy.ReceiveHit(1, poiseDamage: int.MaxValue);
        Check(dummy.Poise == husugwi.Poise && !dummy.IsExposed && !dummy.TryBeginExecution(), "이펙트 허수아비는 무한 체력·해체 제외 유지");
        var releasedExecution = H(); releasedExecution.ReceiveHit(0, poiseDamage: 40); releasedExecution.TryBeginExecution(); releasedExecution.Release();
        Check(!releasedExecution.IsInvulnerable && !releasedExecution.IsExposed && releasedExecution.Poise == husugwi.Poise, "비활성화·풀 반환은 해체 상태 정리");
        Expect<ArgumentOutOfRangeException>(() => H().ReceiveHit(1, poiseDamage: -1));
        Expect<ArgumentOutOfRangeException>(() => H().ReceiveParried(1, -1));

        // 입력·설정 경계
        Expect<ArgumentOutOfRangeException>(() => H().Observe(0, 1, 1));
        Expect<ArgumentOutOfRangeException>(() => H().Observe(1, -1, 1));
        Expect<ArgumentOutOfRangeException>(() => H().Observe(1, 1, 2));
        Expect<ArgumentOutOfRangeException>(() => H().Tick(-1));
        Expect<ArgumentException>(() => new MonsterActor(husugwi, new MonsterPattern[0], 300, 500, Random));
        Expect<ArgumentNullException>(() => new MonsterActor(husugwi, HusugwiPatterns(), 300, 500, null));
        Expect<ArgumentOutOfRangeException>(() => new MonsterPattern(StateKey.Attack2, 150, new AttackSpec(1, 1, 0, 0, 0, 0, 0), bindTime: 1000));
        Expect<ArgumentOutOfRangeException>(() => new MonsterPattern(StateKey.Attack4, 150, new AttackSpec(1, 1, 0, 0, 0, 0, 0)));
        Expect<InvalidOperationException>(() => new MonsterActor(husugwi, HusugwiPatterns(), 300, 500, (min, max) => max).Observe(1, 100, 1));
        return checks + HitChecks.Run(player, jigegwi,
            () => new MonsterActor(husugwi, HusugwiPatterns(), 300, 500, (min, max) => min),
            () => new MonsterActor(husugwi, HusugwiPatterns(), 300, 500, (min, max) => max - 1));
    }

}
