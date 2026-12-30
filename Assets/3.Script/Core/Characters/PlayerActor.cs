using System;
using System.Collections.Generic;
using HumanGhost.Data.Definitions;
using HumanGhost.Gameplay.States;

namespace HumanGhost.Gameplay
{
    // 위치·히트박스·입력을 소유하지 않는 플레이어 전투/행동 런타임입니다.
    public sealed partial class PlayerActor
    {
        private readonly PlayerCombo _combo;
        private readonly AttackWindow _attackWindow = new AttackWindow();
        private int _elapsed;
        private int _duration;
        private int _invulnerableRemaining;
        private int _facing = 1;
        private IExecutionTarget _executionTarget;
        private int _bindPresses;
        private bool _cutsceneDamageBlocked;
        private bool _ledgeDamageProtected;
        public bool IsTraversalProtected => IsHanging && _ledgeDamageProtected;
        private PlayerSkill _skill;
        private PlayerHerbs _herbs;
        private bool _usingSkill;

        public Player Definition { get; }
        public ActorStateMachine States { get; }
        public PlayerLocomotion Locomotion { get; }
        public PlayerStamina Stamina { get; }
        public int Health { get; private set; }
        public StateKey CurrentState => States.Current;
        // 현재 이 플레이어를 잡고 있는 일반몹. 구속(Bound) 중에만 값이 있습니다.
        public MonsterActor BoundBy { get; private set; }
        public int BindPressesRemaining => CurrentState == StateKey.Bound ? _bindPresses : 0;
        // 보스 사슬 구속입니다. 일반몹 구속과 달리 잡은 일반몹이 없습니다.
        public bool IsChained => CurrentState == StateKey.Bound && BoundBy == null;
        public bool IsHanging => CurrentState == StateKey.Hang;
        public bool IsDead => Health == 0;
        public bool IsAttacking => _combo.Index >= 0;
        public bool IsAirAttacking => _combo.Index == 4;
        public int AttackElapsed => IsAttacking || _usingSkill ? _elapsed : 0;
        // 공중 평타는 행동 잠금을 유지하면서 수평 조작만 허용합니다.
        private int _bossSlowRemaining, _bossSlowRate = 10000;
        public int HorizontalMoveSpeed => (int)((long)UnmodifiedMoveSpeed * (_bossSlowRemaining > 0 ? _bossSlowRate : 10000) / 10000);
        private int UnmodifiedMoveSpeed => CurrentState == StateKey.Heal ? HealMoveSpeed :
            IsAirAttacking && !Locomotion.IsGrounded ? Locomotion.Direction * Definition.MoveSpeed : Locomotion.HorizontalSpeed;
        public bool IsAttackActive => _attackWindow.IsActive;
        public AttackSpec CurrentAttack => _usingSkill ? _skill.Attack : _combo.Current;
        // 결박 가르기(C07) 해금·연결 여부와 남은 쿨타임(ms)입니다.
        public bool HasSkill => _skill != null;
        public int SkillCooldownRemaining => _skill == null ? 0 : _skill.Remaining;
        public int SkillCooldownSeconds => _skill == null ? 0 : _skill.CooldownSeconds;
        public event Action DisplayChanged;
        public int DownDuration => CurrentState == StateKey.Stun ? _duration : 0;
        public int HerbCount => _herbs == null ? 0 : _herbs.Count;
        public bool HasHerbs => _herbs != null;
        // 11/14 A7: 약초 사용 시간에는 수평 이동을 막습니다. 사용 시간은 Buff를 소비합니다.
        public int HealMoveSpeed => 0;
        public bool IsInvulnerable => _cutsceneDamageBlocked || IsTraversalProtected || (CurrentState == StateKey.Execute && IsExecutionProtected) || _invulnerableRemaining > 0 ||
            (CurrentState == StateKey.Roll && _elapsed < _rollIFrame) || CombatTuning.IsOn(CombatTuning.Field.PlayerInvulnerable);
        // 구르기 무적은 시작 시점 값을 씁니다. 해체 무적은 기본 전체 구간이며 시험 값이 있으면 그 시간(ms)까지만입니다.
        private int _rollIFrame, _executionElapsed;
        private bool IsExecutionProtected
        {
            get { int limit = CombatTuning.Get(CombatTuning.Field.ExecutionIFrame, -1); return limit < 0 || _executionElapsed < limit; }
        }
        public event Action<int> HealthChanged;
        public event Action HerbRecovered;
        public event Action<int> AttackStarted;
        public event Action<bool> AttackWindowChanged
        {
            add { _attackWindow.Changed += value; }
            remove { _attackWindow.Changed -= value; }
        }
        public event Action<int, int, int> RollRequested;
        // 스태미나가 모자라 공격·구르기를 못 했을 때입니다(C03 게이지 깜빡임).
        public event Action StaminaRefused;
        // 방향·거리(tile_x100)·이동 시간(ms). 위치 이동은 외부가 합니다.
        public event Action<int, int, int> SkillStarted;

        // attacks = 지상 1/2/3/4타, 공중 1타 순서. 초기 자원은 호출자가 명시합니다.
        public PlayerActor(Player definition, IReadOnlyList<AttackSpec> attacks, bool grounded, int currentStamina)
        {
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
            if (definition.HP <= 0 || definition.RollTime < 0 || definition.RollIFrame < 0 || definition.RollIFrame > definition.RollTime ||
                definition.HitStunTime < 0 || definition.CritHitStunTime < 0 || definition.HitIFrame < 0 || definition.InputBuffer < 0)
                throw new ArgumentException("플레이어 HP·행동 시간 범위를 확인하세요.", nameof(definition));
            _combo = new PlayerCombo(attacks);
            States = new ActorStateMachine(new IdleState());
            Locomotion = new PlayerLocomotion(definition, grounded, States);
            Stamina = new PlayerStamina(definition, currentStamina);
            Health = definition.HP;
            States.Changed += OnDisplayValueChanged;
            Stamina.Changed += OnDisplayValueChanged;
            HealthChanged += OnDisplayValueChanged;
        }

        public void SetMove(int direction)
        {
            Locomotion.SetMove(direction);
            if (direction != 0 && !IsActionBusy && !IsHanging && CurrentState != StateKey.Execute && !IsAttacking && !_usingSkill) _facing = direction;
        }

        public bool TryJump() => !IsDead && Locomotion.TryJump();

        public void SetGrounded(bool grounded)
        {
            Locomotion.SetGrounded(grounded);
            if (!grounded || !IsAirAttacking) return;
            ClearAttack();
            ResumeMovement();
        }

        // 공중에서 외부가 모서리를 확인한 뒤 요청합니다. 매달린 동안 공격·구르기·이동은 막히고 스태미나를 쓰지 않습니다.
        public bool TryHang(int facing = 0, bool protectFromDamage = false)
        {
            if (facing < -1 || facing > 1) throw new ArgumentOutOfRangeException(nameof(facing));
            if (IsDead || !Locomotion.CanMove || Locomotion.IsGrounded) return false;
            if (facing != 0) _facing = facing;
            _ledgeDamageProtected = protectFromDamage;
            States.Call(StateKey.Hang);
            return true;
        }

        // 올라가기는 접지 관측을 먼저 전달한 뒤 호출합니다. 놓기는 공중 상태로 돌아갑니다.
        public bool EndHang()
        {
            _ledgeDamageProtected = false;
            if (!IsHanging) return false;
            ResumeMovement();
            return true;
        }

        // 해금된 뒤 조립자가 한 번 연결합니다. 미연결이면 입력해도 나가지 않습니다.
        public void ConfigureSkill(AttackSpec attack, int cooldown, int distance)
        {
            var skill = new PlayerSkill(attack, cooldown, distance);
            if (_skill != null) _skill.CooldownSecondsChanged -= OnDisplayValueChanged;
            _skill = skill;
            _skill.CooldownSecondsChanged += OnDisplayValueChanged;
            NotifyDisplayChanged();
        }

        // 조립자가 Buff 값으로 한 번 연결합니다. 재시작은 새 개체로 다시 채웁니다.
        public void ConfigureHerbs(int heal, int useTime, int charges)
        {
            var herbs = new PlayerHerbs(heal, useTime, charges);
            _baseHerbHeal = heal; _baseHerbCharges = charges;
            if (_herbs != null) _herbs.Changed -= NotifyDisplayChanged;
            _herbs = herbs;
            _herbs.Changed += NotifyDisplayChanged;
            NotifyDisplayChanged();
        }
        private void NotifyDisplayChanged() => DisplayChanged?.Invoke();
        private void OnDisplayValueChanged(int value) => NotifyDisplayChanged();
        private void OnDisplayValueChanged(StateKey value) => NotifyDisplayChanged();

        // 맵 이동처럼 같은 진행을 이어 갈 때 HP·약초를 되돌립니다. 살아 있는 값만 받습니다. 약초 연결 뒤 호출합니다.
        // 저장 뒤 데이터의 최대치가 줄었으면 현재 최대치로 맞춥니다(수치 조정으로 기존 저장을 못 쓰게 되지 않게).
        public void RestoreVitals(int health, int herbs)
        {
            if (health <= 0) throw new ArgumentOutOfRangeException(nameof(health));
            if (_herbs == null) throw new InvalidOperationException("약초 연결이 필요합니다.");
            _herbs.Restore(Math.Min(herbs, _herbs.Capacity));
            Health = Math.Min(health, MaxHealth);
            HealthChanged?.Invoke(Health);
        }

        // 사용 시간 뒤 회복합니다. 그 사이 맞으면 취소되고 개수는 줄어든 채입니다. 체력이 가득하면 쓰지 않습니다.
        public bool TryUseHerb()
        {
            if (_herbs == null || IsDead || !Locomotion.CanMove || Health >= MaxHealth || !_herbs.TryConsume()) return false;
            _elapsed = 0; _duration = _herbs.UseTime;
            States.Call(StateKey.Heal);
            if (_duration == 0) FinishHerb();
            return true;
        }

        public event Action ExecutionRecovered;

        // 보상 담당이 다른 지급과 함께 확정합니다. 이 단계에서는 알림을 보내지 않습니다.
        internal bool ApplyExecutionHealing(int amount)
        {
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
            if (IsDead) return false;
            amount = CombatTuning.Get(CombatTuning.Field.ExecutionHeal, amount);
            int next = (int)Math.Min(MaxHealth, (long)Health + amount);
            bool changed = next != Health;
            Health = next;
            return changed;
        }

        internal void NotifyExecutionHealing()
        {
            HealthChanged?.Invoke(Health);
            ExecutionRecovered?.Invoke();
        }

        // 일반 해체 보상 확정 뒤 최대 기력의 rate/10000만큼 회복합니다. rate는 ExecuteReward.HealStaminaRate(12/16 확정 7000)입니다.
        // 에디터 전투 밸런스 조정 창에 값이 있으면 그 값이 우선합니다. 빌드에서는 항상 데이터 값입니다.
        internal void RestoreExecutionStamina(int rate)
        {
            rate = CombatTuning.Get(CombatTuning.Field.ExecutionStaminaRate, rate);
            if (rate > 0 && !IsDead) Stamina.Restore((int)((long)Stamina.Max * Math.Min(rate, CombatTuning.RateScale) / CombatTuning.RateScale));
        }

        private void FinishHerb()
        {
            Health = Math.Min(MaxHealth, Health + _herbs.Heal);
            HealthChanged?.Invoke(Health);
            HerbRecovered?.Invoke();
            ResumeMovement();
        }

        // 스태미나를 쓰지 않습니다. 보스 사슬에 잡힌 동안에도 쓸 수 있고 사슬을 끊습니다. 매달리기·일반몹 구속 중에는 쓸 수 없습니다.
        public bool TryUseSkill()
        {
            if (_skill == null || IsDead || !_skill.IsReady || !(Locomotion.CanMove || IsChained)) return false;
            // 원래 스킬은 기력을 쓰지 않습니다(비용 0은 변경 없이 통과). 시험 비용만 기존 소모 규칙으로 처리합니다.
            if (!Stamina.TryConsume(CombatTuning.Get(CombatTuning.Field.SkillStamina, 0))) { StaminaRefused?.Invoke(); return false; }
            if (IsChained) EndBind();
            ClearAttack();
            _usingSkill = true; _elapsed = 0;
            _skill.StartCooldown();
            States.Call(StateKey.Skill1);
            SkillStarted?.Invoke(_facing, _skill.Distance, _skill.Attack.Windup + _skill.Attack.Active);
            return true;
        }

        // 접지 관측을 먼저 전달한 뒤 낙하 높이(tile_x100)와 함께 호출합니다. 낙하 피해는 없고 조건을 넘으면 착지 모션만 재생합니다.
        public bool NotifyLanded(int fallHeight)
        {
            if (IsDead || !Locomotion.CanMove || Definition.LandTime <= 0 || fallHeight < Definition.LandFallHeight) return false;
            _elapsed = 0; _duration = Definition.LandTime;
            States.Call(StateKey.Land);
            return true;
        }

        // 구덩이 낙하(K04). 무적과 상관없이 고정 피해를 받으며 true면 낙사입니다. 컷씬 차단 중에는 받지 않습니다.
        public bool ApplyFall(int damage)
        {
            if (damage < 0) throw new ArgumentOutOfRangeException(nameof(damage));
            if (IsDead || _cutsceneDamageBlocked) return IsDead;
            Health = Math.Max(0, Health - damage);
            ClearAttack();
            BoundBy = null; _bindPresses = 0;
            if (IsDead) States.Change(new DeadState());
            HealthChanged?.Invoke(Health);
            return IsDead;
        }

        // 메뉴 전환은 다음 타수 선입력만 지우며 현재 공격은 유지합니다.
        public void DiscardBufferedInput() => _combo.DiscardBufferedInput();

        public bool TryAttack()
        {
            if (IsDead) return false;
            if (CurrentState == StateKey.Bound)
            {
                // 구속 중 공격 입력은 연타 해제로만 소비합니다.
                if (--_bindPresses == 0) EndBind();
                else NotifyDisplayChanged();
                return true;
            }
            if (IsAttacking)
            {
                return _combo.TryQueue(_elapsed, CombatTuning.Get(CombatTuning.Field.InputBuffer, Definition.InputBuffer));
            }
            if (!Locomotion.CanMove) return false;
            return StartAttack(Locomotion.IsGrounded ? 0 : 4);
        }

        public bool TryRoll()
        {
            if (IsDead || CurrentState == StateKey.Attack4 || (IsAttacking ? _elapsed < CurrentAttack.Windup + CurrentAttack.Active : !Locomotion.CanMove)) return false;
            if (!Stamina.TryConsume(CombatTuning.Get(CombatTuning.Field.RollStamina, Definition.RollStamina))) { StaminaRefused?.Invoke(); return false; }
            ClearAttack();
            _elapsed = 0; _duration = Definition.RollTime;
            _rollIFrame = CombatTuning.Get(CombatTuning.Field.RollIFrame, Definition.RollIFrame);
            States.Call(StateKey.Roll);
            RollRequested?.Invoke(_facing, CombatTuning.Get(CombatTuning.Field.RollDistance, Definition.RollDistance), Definition.RollTime);
            if (_duration == 0) ResumeMovement();
            return true;
        }

        // 컷씬 조립자 한 곳이 시작 전 켜고 완료·스킵·취소·실패 때 해제합니다. 입력/시간 잠금은 별도입니다.
        public void SetCutsceneDamageBlocked(bool blocked) => _cutsceneDamageBlocked = blocked;

        // 외부 판정이 확정한 HP 피해를 받습니다. 회피·방어 계산은 CombatMath/판정자 책임입니다.
        public bool ReceiveHit(int damage, bool critical = false)
            => ReceiveDamage(damage, critical, true);

        public bool ReceiveBossHit(int damage, bool critical, BossHitReaction reaction)
            => ReceiveDamage(damage, critical, true, reaction ?? throw new ArgumentNullException(nameof(reaction)));

        // 필드 피해는 살아 있는 동안 행동을 끊지 않고 사망 시에만 공통 종료를 수행합니다.
        public bool ReceiveFieldDamage(int damage) => ReceiveDamage(damage, false, false);

        private bool ReceiveDamage(int damage, bool critical, bool react, BossHitReaction reaction = null)
        {
            if (damage < 0) throw new ArgumentOutOfRangeException(nameof(damage));
            if (IsDead || IsInvulnerable || damage == 0) return false;
            Health = Math.Max(0, Health - damage);
            if (reaction != null && reaction.SlowTime > 0)
            { _bossSlowRemaining = reaction.SlowTime; _bossSlowRate = reaction.SlowRate; }
            if (react || IsDead)
            {
                AbortExecution();
                ClearAttack();
                BoundBy = null; _bindPresses = 0;
                _elapsed = 0;
                _invulnerableRemaining = react ? Definition.HitIFrame : 0;
                if (IsDead) States.Change(new DeadState());
                else
                {
                    _duration = reaction != null && reaction.DownTime > 0 ? reaction.DownTime : critical ? Definition.CritHitStunTime : Definition.HitStunTime;
                    if (reaction != null) _invulnerableRemaining = checked(_duration + Definition.HitIFrame);
                    if (reaction != null && reaction.DownTime > 0) States.Call(StateKey.Stun);
                    else States.Change(new HitState(critical));
                    if (_duration == 0) ResumeMovement();
                }
            }
            HealthChanged?.Invoke(Health);
            return true;
        }

        // 일반몹 잡기. 공격 입력 presses번이면 풀립니다. duration>0이면 그 시간이 지나도 풀리고, 0이면 연타로만 풀립니다.
        public bool TryBind(MonsterActor by, int duration, int presses, int damage = 0)
        {
            if (by == null) throw new ArgumentNullException(nameof(by));
            return Bind(by, duration, presses, damage);
        }

        // 보스 사슬 구속. 일반몹 잡기와 같은 연타 해제·상한 시간을 씁니다.
        public bool TryChainBind(int duration, int presses, int damage = 0) => Bind(null, duration, presses, damage);

        // 사슬 패턴이 끝나거나 비활성화될 때 호출합니다.
        public bool ReleaseChain()
        {
            if (!IsChained) return false;
            EndBind();
            return true;
        }

        private bool Bind(MonsterActor by, int duration, int presses, int damage)
        {
            if (duration < 0 || presses <= 0 || damage < 0) throw new ArgumentOutOfRangeException(nameof(duration));
            if (IsDead || IsInvulnerable || CurrentState == StateKey.Bound) return false;
            AbortExecution();
            ClearAttack();
            Health = Math.Max(0, Health - damage);
            if (damage > 0) _invulnerableRemaining = Definition.HitIFrame;
            if (IsDead)
            {
                States.Change(new DeadState());
                HealthChanged?.Invoke(Health);
                return true;
            }
            BoundBy = by; _bindPresses = presses;
            _elapsed = 0; _duration = duration;
            States.Call(StateKey.Bound);
            if (damage > 0) HealthChanged?.Invoke(Health);
            return true;
        }

        // 잡은 몬스터의 사망·비활성화·피격 시 호출. 다른 몬스터의 구속은 풀지 않습니다.
        public bool ReleaseBind(MonsterActor by)
        {
            if (by == null || BoundBy != by || CurrentState != StateKey.Bound) return false;
            EndBind();
            return true;
        }

        // 판정 창마다 대상 ID를 한 번만 허용합니다. 충돌 위치/대상 선택은 외부에서 공급합니다.
        public bool TryRegisterTarget(int targetId) => _attackWindow.TryRegisterTarget(targetId);

        // 충돌 판정자가 공급한 대상에 보스 Dodge·플레이어 Crit 확률로 피해를 한 번 적용합니다. random은 이 플레이어 소유 난수입니다.
        public HitOutcome TryHitBoss(int targetId, BossPoise target, Func<int, int, int> random)
            => HitBoss(targetId, target, random ?? throw new ArgumentNullException(nameof(random)), false, false);

        // 검사·제어용: 회피/치명을 호출자가 확정합니다.
        public bool TryHitBoss(int targetId, BossPoise target, bool dodged, bool critical)
            => HitBoss(targetId, target, null, dodged, critical) >= HitOutcome.Hit;

        // 일반몹에도 같은 공격 창의 HP·체세 피해를 함께 적용합니다.
        public HitOutcome TryHitMonster(int targetId, MonsterActor target, Func<int, int, int> random)
            => HitMonster(targetId, target, random ?? throw new ArgumentNullException(nameof(random)), false, false);

        public bool TryHitMonster(int targetId, MonsterActor target, bool dodged, bool critical)
            => HitMonster(targetId, target, null, dodged, critical) >= HitOutcome.Hit;

        public bool TryExecute(IExecutionTarget target, bool inRange)
        {
            if (target == null) throw new ArgumentNullException(nameof(target));
            if (!inRange || IsDead || _cutsceneDamageBlocked || !Locomotion.IsGrounded || !Locomotion.CanMove || !target.TryBeginExecution()) return false;
            _executionTarget = target; _executionElapsed = 0;
            States.Change(new ExecuteState());
            return true;
        }

        // 해체 후 체세 회복 정책은 호출자가 회의 결과에 따라 명시합니다. 기본값 없음.
        public bool CompleteExecution(bool restorePoise)
        {
            if (CurrentState != StateKey.Execute || _executionTarget == null) return false;
            _executionTarget.CompleteExecution(restorePoise);
            _executionTarget = null;
            ResumeMovement();
            return true;
        }

        // 해체 무적이 끝난 뒤 피격·구속되면 대상을 노출 상태로 되돌리고 연결을 끊습니다. 기본 규칙(해체 중 무적)에서는 호출되어도 대상이 없습니다.
        private void AbortExecution()
        {
            IExecutionTarget target = _executionTarget;
            _executionTarget = null;
            target?.CancelExecution();
        }

        public void CancelExecution()
        {
            if (_executionTarget == null) return;
            _executionTarget.CancelExecution();
            _executionTarget = null;
            if (CurrentState == StateKey.Execute) ResumeMovement();
        }

        public void Tick(int milliseconds)
        {
            if (milliseconds < 0) throw new ArgumentOutOfRangeException(nameof(milliseconds));
            if (IsDead) return;
            if (CurrentState == StateKey.Execute) { _executionElapsed = (int)Math.Min(int.MaxValue, (long)_executionElapsed + milliseconds); return; }
            TickAction(ref milliseconds);
            if (IsActionBusy) return;
            while (milliseconds > 0)
            {
                bool timed = IsAttacking || _usingSkill || CurrentState == StateKey.Heal || CurrentState == StateKey.Land || CurrentState == StateKey.Roll || CurrentState == StateKey.Hit || CurrentState == StateKey.CritHit || CurrentState == StateKey.Stun ||
                    (CurrentState == StateKey.Bound && _duration > 0);
                if (!timed) { AdvanceTime(milliseconds); break; }
                AttackSpec spec = CurrentAttack;
                int end = IsAttacking || _usingSkill ? (_elapsed < spec.Windup ? spec.Windup : _elapsed < spec.Windup + spec.Active ? spec.Windup + spec.Active : spec.TotalTime) : _duration;
                int step = Math.Min(milliseconds, end - _elapsed);
                AdvanceTime(step);
                _elapsed += step; milliseconds -= step;
                if (_usingSkill)
                {
                    if (_elapsed == spec.Windup) SetAttackActive(true);
                    if (_elapsed == spec.Windup + spec.Active) SetAttackActive(false);
                    if (_elapsed == spec.TotalTime) { ClearAttack(); ResumeMovement(); }
                }
                else if (IsAttacking)
                {
                    if (_elapsed == spec.Windup) SetAttackActive(true);
                    if (_elapsed == spec.Windup + spec.Active) SetAttackActive(false);
                    if (_elapsed == spec.TotalTime)
                    {
                        int next = _combo.Index + 1;
                        bool chain = _combo.Queued && _combo.Index < Math.Min(3, CombatTuning.Get(CombatTuning.Field.ComboMax, 4) - 1);
                        ClearAttack();
                        if (!chain || !StartAttack(next)) ResumeMovement();
                    }
                }
                else if (_elapsed == _duration)
                {
                    if (CurrentState == StateKey.Bound) EndBind();
                    else if (CurrentState == StateKey.Heal) FinishHerb();
                    else ResumeMovement();
                }
            }
        }

        private HitOutcome HitBoss(int targetId, BossPoise target, Func<int, int, int> random, bool dodged, bool critical)
        {
            if (target == null) throw new ArgumentNullException(nameof(target));
            // 결박 가르기는 회피 확률을 굴리지 않습니다(C07).
            HitOutcome outcome = HitRoll.Resolve(_attackWindow, targetId, _usingSkill ? 0 : target.Definition.Dodge, CombatStats.Crit,
                target.IsDead || target.IsInvulnerable, true, random, !_usingSkill && dodged, critical);
            if (outcome < HitOutcome.Hit) return outcome;
            int damage = CombatTuning.ScaleDamage(CombatMath.Damage(CombatStats, target.Definition, CurrentAttack.ExtraDamage, outcome == HitOutcome.Critical), _usingSkill);
            return target.ReceiveHit(damage, CurrentAttack.PoiseDamage) ? outcome : HitOutcome.None;
        }

        private HitOutcome HitMonster(int targetId, MonsterActor target, Func<int, int, int> random, bool dodged, bool critical)
        {
            if (target == null) throw new ArgumentNullException(nameof(target));
            HitOutcome outcome = HitRoll.Resolve(_attackWindow, targetId, _usingSkill ? 0 : target.Definition.Dodge, CombatStats.Crit,
                target.IsDead || target.IsInvulnerable, true, random, !_usingSkill && dodged, critical);
            if (outcome < HitOutcome.Hit) return outcome;
            bool isCritical = outcome == HitOutcome.Critical;
            int damage = CombatTuning.ScaleDamage(CombatMath.Damage(CombatStats, target.Definition, CurrentAttack.ExtraDamage, isCritical), _usingSkill);
            return target.ReceiveHit(damage, isCritical, CurrentAttack.PoiseDamage) ? outcome : HitOutcome.None;
        }

        private void EndBind()
        {
            if (IsChained) _invulnerableRemaining = Math.Max(_invulnerableRemaining, Definition.HitIFrame);
            BoundBy = null; _bindPresses = 0;
            ResumeMovement();
        }

        private void ResumeMovement()
        {
            Locomotion.Resume();
            if (Locomotion.Direction != 0) _facing = Locomotion.Direction;
        }

        private void AdvanceTime(int milliseconds)
        {
            _bossSlowRemaining = Math.Max(0, _bossSlowRemaining - milliseconds);
            Stamina.Tick(milliseconds);
            _invulnerableRemaining = Math.Max(0, _invulnerableRemaining - milliseconds);
            _skill?.Tick(milliseconds);
        }

        private bool StartAttack(int index)
        {
            if (!Stamina.TryConsume(_combo.GetAttack(index).StaminaCost)) { StaminaRefused?.Invoke(); return false; }
            _combo.Start(index); _elapsed = 0; _attackWindow.ClearTargets();
            States.Change(new AttackState(index == 4 ? StateKey.Attack1 : index == 0 ? StateKey.Attack1 : index == 1 ? StateKey.Attack2 : index == 2 ? StateKey.Attack3 : StateKey.Attack4));
            AttackStarted?.Invoke(index);
            return true;
        }

        private void ClearAttack()
        {
            CancelCombatAction();
            SetAttackActive(false);
            _combo.Clear(); _attackWindow.ClearTargets();
            _usingSkill = false;
        }

        private void SetAttackActive(bool active) => _attackWindow.SetActive(active);
    }
}
