using System;
using System.Collections.Generic;
using HumanGhost.Data.Definitions;
using HumanGhost.Gameplay.States;

namespace HumanGhost.Gameplay
{
    // 위치·충돌·시간·난수를 직접 읽지 않는 일반몹 AI 런타임. 관측과 정수 ms를 받아 상태·이동 요청을 결정합니다.
    // 체세·노출·해체는 제공된 Monster/UnitStat 값을 소비합니다.
    public sealed class MonsterActor : IExecutionTarget
    {
        private readonly IdleState _idle = new IdleState();
        private readonly WalkState _walk = new WalkState();
        private readonly MonsterPattern[] _patterns;
        private readonly List<MonsterPattern> _candidates = new List<MonsterPattern>();
        private readonly AttackWindow _attackWindow = new AttackWindow();
        private readonly Func<int, int, int> _random;
        private readonly int _hitStun;
        private readonly int _critHitStun;
        private MonsterPattern _pattern;
        private PlayerActor _holding;
        private int _elapsed;
        private int _stunRemaining;
        private int _stunDuration;
        public int StunDuration => CurrentState == StateKey.Stun ? _stunDuration : 0;
        private int _waitRemaining;
        private int _targetId;
        private int _distance;
        private int _direction;
        private bool _initialFacingSet;
        private int _sinceHit;
        private int _poiseRemainder;
        private int _exposedRemaining;
        private readonly MonsterAwareness _awareness;
        private int _returnDirection;
        private int _height;
        private bool _targetOnReachableFloor;
        private int[] _cooldowns;
        // 물러서기 착지점(뒤 RetreatDistance 안)에 벽·낭떠러지·발판 끝이 없는지 묻는 공간 관측(인자: 물러설 방향)입니다.
        // 어댑터가 공급하며, 물러서기 외 조건(쿨타임·층·거리)이 모두 맞을 때만 호출해 매 프레임 물리 조회를 하지 않습니다. 없으면 허용합니다.
        private Func<int, bool> _retreatSpace;
        public void UseRetreatSpace(Func<int, bool> retreatSpace) => _retreatSpace = retreatSpace;
        // 같은 층으로 보는 발 높이 차이(tile_x100) 상한·공격 재판단 대기(ms)는 Monster, 첫 공격 대기(ms)는 MonsterAggro 값입니다(12/30 코드 상수에서 이전).
        // 인식 설정이 없으면 첫 공격 대기를 쓰지 않습니다(0).
        private readonly int _firstAttackDelay;
        private int _firstAttackRemaining;
        private Func<bool> _canStartAttack;
        public void UseAttackAvailability(Func<bool> canStart) => _canStartAttack = canStart;

        public Monster Definition { get; }
        public ActorStateMachine States { get; }
        public int Health { get; private set; }
        public bool KeepsHealth { get; }
        public int Poise { get; private set; }
        public bool IsExposed => CurrentState == StateKey.Exposed;
        public bool IsInvulnerable => CurrentState == StateKey.Execute;
        public bool WasExecuted { get; private set; }
        public bool HasAggro => _awareness != null ? _awareness.IsEngaged : _targetId != 0 && _distance <= Definition.SightRange;
        public bool IsReturning => _awareness != null && _awareness.IsReturning;
        public StateKey CurrentState => States.Current;
        public bool IsDead => Health == 0;
        public int Facing { get; private set; } = 1;
        public MonsterPattern CurrentPattern => _pattern;
        public IReadOnlyList<MonsterPattern> Patterns => _patterns;
        public int AttackElapsed => _pattern == null ? 0 : _elapsed;
        public bool IsHolding => _holding != null;
        public bool IsAttackActive => _attackWindow.IsActive;
        public bool IsCharging => IsAttackActive && _pattern.IsCharge;
        // SuperArmor는 돌진 판정 구간에만 적용합니다. 상시 피격 면제가 아닙니다.
        public bool IsSuperArmor => IsCharging && Definition.SuperArmor;
        // tile_x100/초 그대로. 월드 단위 변환·실제 이동은 어댑터 책임입니다.
        public bool IsRetreating => _pattern != null && _pattern.IsRetreat;
        public int Velocity => IsCharging ? Facing * _pattern.ChargeSpeed :
            IsRetreating && IsAttackActive ? -Facing * (int)((long)_pattern.RetreatDistance * 1000 / _pattern.Attack.Active) :
            CurrentState == StateKey.Walk ? Facing * Definition.MoveSpeed : 0;
        public event Action<int> HealthChanged;
        public event Action<MonsterPattern> PatternStarted;
        // 공격 취소와 경직 진입을 완료한 뒤 표시 소비자에게 알립니다.
        public event Action Parried;
        public event Action<bool> AttackWindowChanged
        {
            add { _attackWindow.Changed += value; }
            remove { _attackWindow.Changed -= value; }
        }

        // random(minInclusive, maxExclusive): 패턴 선택·대기 시간용 개체별 난수. 전역 난수를 쓰지 않습니다.
        public MonsterActor(Monster definition, IReadOnlyList<MonsterPattern> patterns, int hitStun, int critHitStun, Func<int, int, int> random, bool keepHealth = false)
            : this(definition, patterns, hitStun, critHitStun, random, keepHealth, null) { }

        public MonsterActor(Monster definition, IReadOnlyList<MonsterPattern> patterns, int hitStun, int critHitStun, Func<int, int, int> random, bool keepHealth, MonsterAggro aggro)
        {
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
            if (aggro != null)
            {
                if (aggro.MonsterID != definition.ID) throw new ArgumentException("인식 설정의 몬스터 ID가 다릅니다.", nameof(aggro));
                _awareness = new MonsterAwareness(aggro);
            }
            if (definition.HP <= 0 || definition.MoveSpeed < 0 || definition.SightRange < 0 || definition.AttackRange < 0 ||
                definition.IdleMin < 0 || definition.IdleMax < definition.IdleMin || definition.AttackRetryTime <= 0 || definition.AttackFloorHeight < 0 ||
                (aggro != null && aggro.FirstAttackDelay < 0))
                throw new ArgumentException("일반몹 HP·속도·거리·대기 범위를 확인하세요.", nameof(definition));
            _firstAttackDelay = aggro?.FirstAttackDelay ?? 0;
            _firstAttackRemaining = _firstAttackDelay;
            if (definition.Poise < 0 || definition.PoiseRegenDelay < 0 || definition.PoiseRegen < 0 ||
                (definition.Poise > 0 && (definition.ExposeTime <= 0 ||
                (definition.ExecuteType != "KILL" && definition.ExecuteType != "DAMAGE") ||
                definition.ExecuteDamage < 0 || definition.ExecuteDamage > 10000)))
                throw new ArgumentException("일반몹 체세·해체 정의를 확인하세요.", nameof(definition));
            if (patterns == null || patterns.Count == 0) throw new ArgumentException("패턴 설정이 필요합니다.", nameof(patterns));
            if (hitStun < 0 || critHitStun < 0) throw new ArgumentOutOfRangeException(nameof(hitStun));
            _patterns = new MonsterPattern[patterns.Count];
            for (int i = 0; i < _patterns.Length; i++) _patterns[i] = patterns[i] ?? throw new ArgumentException("빈 패턴 설정입니다.", nameof(patterns));
            _cooldowns = new int[_patterns.Length];
            _random = random ?? throw new ArgumentNullException(nameof(random));
            _hitStun = hitStun; _critHitStun = critHitStun;
            States = new ActorStateMachine(_idle);
            Health = definition.HP;
            KeepsHealth = keepHealth;
            Poise = definition.Poise;
        }

        // 외부 관측: 목표 개체ID(양수)·거리(tile_x100)·목표 방향(-1/0/1). 목표 사망/이탈 시 ClearTarget.
        public void Observe(int targetId, int distance, int direction) => Observe(targetId, distance, direction, 0, 0, 0);

        public void Observe(int targetId, int distance, int direction, int height, int spawnDistance, int spawnDirection,
            bool targetEligible = true, int heightDirection = 1, bool targetOnReachableFloor = true)
        {
            if (targetId <= 0) throw new ArgumentOutOfRangeException(nameof(targetId));
            if (distance < 0) throw new ArgumentOutOfRangeException(nameof(distance));
            if (direction < -1 || direction > 1) throw new ArgumentOutOfRangeException(nameof(direction));
            if (height < 0 || spawnDistance < 0 || spawnDirection < -1 || spawnDirection > 1) throw new ArgumentOutOfRangeException(nameof(height));
            if (heightDirection < -1 || heightDirection > 1 || height > 0 && heightDirection == 0)
                throw new ArgumentOutOfRangeException(nameof(heightDirection));
            _targetId = targetEligible ? targetId : 0; _distance = distance; _direction = direction; _returnDirection = spawnDirection; _height = height;
            _targetOnReachableFloor = targetOnReachableFloor;
            // 생성 뒤 첫 관측에서 한 번 플레이어 쪽을 봅니다(같은 x면 왼쪽). 정면 인식 거리가 의도대로 적용됩니다(몬스터생성방향_1117).
            if (!_initialFacingSet) { _initialFacingSet = true; Facing = direction > 0 ? 1 : -1; }
            bool wasReturning = IsReturning;
            _awareness?.Observe(distance * direction, height * heightDirection, spawnDistance, targetEligible, Facing);
            // 스폰 자리로 돌아와 멈추면 다시 플레이어 쪽을 봅니다.
            if (wasReturning && !IsReturning && !_awareness.IsEngaged) Facing = direction > 0 ? 1 : -1;
            if (!targetEligible)
            {
                // 비활성 등 유효하지 않은 대상을 향한 준비·판정·돌진·잡기를 멈춥니다. 피격·노출·처형과 체세는 보존합니다.
                if (_holding != null) { _holding.ReleaseBind(this); _holding = null; }
                if (_pattern != null) { ClearPattern(); _waitRemaining = 0; }
            }
            Decide();
        }

        // 잡고 있던 목표를 잃으면 구속을 풀고 후딜로 진행합니다. 일반 패턴은 끝까지 진행합니다.
        public void ClearTarget()
        {
            _targetId = 0;
            if (!IsDead && _awareness != null && _awareness.LoseTarget())
            { BeginReturn(); States.Change(_idle); }
            if (_holding != null) { _holding.ReleaseBind(this); _holding = null; }
            Decide();
        }

        // 물리 어댑터의 벽 충돌 관측. 돌진 판정 중에만 허점(Stun)으로 전환합니다.
        public bool NotifyWallHit()
        {
            if (!IsCharging) return false;
            int stun = _pattern.WallStun;
            ClearPattern();
            if (stun == 0) { StartWait(); return true; }
            _stunRemaining = _stunDuration = stun;
            States.Call(StateKey.Stun);
            return true;
        }

        // 외부 판정이 확정한 HP 피해. 회피·방어 계산은 CombatMath/판정자 책임입니다.
        public bool ReceiveHit(int damage, bool critical = false, int poiseDamage = 0)
            => ReceiveDamage(damage, critical, poiseDamage, true);

        public bool ReceiveFieldDamage(int damage) => ReceiveDamage(damage, false, 0, false);

        private bool ReceiveDamage(int damage, bool critical, int poiseDamage, bool react)
        {
            if (damage < 0 || poiseDamage < 0) throw new ArgumentOutOfRangeException(nameof(damage));
            if (IsDead || IsInvulnerable || (damage == 0 && poiseDamage == 0)) return false;
            if (react) _awareness?.NotifyHit();
            if (!KeepsHealth) Health = Math.Max(0, Health - damage);
            DamagePoise(poiseDamage);
            if (IsDead)
            {
                ClearPattern(); _stunRemaining = 0; _waitRemaining = 0;
                States.Change(new DeadState());
            }
            // 벽 충돌 허점(Stun)은 피해만 받고 남은 허점 시간을 유지합니다.
            else if (react && Definition.Poise > 0 && Poise == 0 && !IsExposed) Expose();
            else if (react && !IsExposed && !IsSuperArmor && CurrentState != StateKey.Stun)
            {
                ClearPattern(); _waitRemaining = 0;
                _stunRemaining = critical ? _critHitStun : _hitStun;
                States.Change(new HitState(critical));
                if (_stunRemaining == 0) EnterNeutral();
            }
            HealthChanged?.Invoke(Health);
            return true;
        }

        // 판정자가 확정한 패링을 적용합니다. 표시 구독 없이도 전투 상태를 정리합니다.
        public bool ReceiveParried(int stunMilliseconds, int poiseDamage = 0)
        {
            if (stunMilliseconds <= 0 || poiseDamage < 0) throw new ArgumentOutOfRangeException(nameof(stunMilliseconds));
            if (IsDead || !IsAttackActive || _pattern == null || !_pattern.IsParryable) return false;
            ClearPattern(); _waitRemaining = 0;
            _stunRemaining = _stunDuration = stunMilliseconds;
            DamagePoise(poiseDamage);
            if (Definition.Poise > 0 && Poise == 0) Expose();
            else States.Call(StateKey.Stun);
            Parried?.Invoke();
            return true;
        }

        // 판정 창마다 대상 ID를 한 번만 허용합니다.
        public bool TryRegisterTarget(int targetId) => _attackWindow.TryRegisterTarget(targetId);

        // 충돌 판정자가 공급한 대상에 플레이어 Dodge·이 몬스터 Crit 확률로 한 번 적용. 잡기는 비치명 피해와 구속을 함께 적용하며 회피만 판정합니다.
        // random은 패턴/대기용과 분리된 이 몬스터 소유 타격 난수입니다.
        public HitOutcome TryHitPlayer(int targetId, PlayerActor target, Func<int, int, int> random, int direction = 0)
            => HitPlayer(targetId, target, random ?? throw new ArgumentNullException(nameof(random)), false, false, direction);

        // 검사·제어용: 회피/치명을 호출자가 확정합니다.
        public bool TryHitPlayer(int targetId, PlayerActor target, bool dodged, bool critical)
            => HitPlayer(targetId, target, null, dodged, critical) >= HitOutcome.Hit;

        private HitOutcome HitPlayer(int targetId, PlayerActor target, Func<int, int, int> random, bool dodged, bool critical, int direction = 0)
        {
            if (target == null) throw new ArgumentNullException(nameof(target));
            if (_pattern != null && _pattern.IsRetreat) return HitOutcome.None;
            bool grab = _pattern != null && _pattern.IsGrab;
            if (!IsDead && _pattern != null && _pattern.IsParryable && target.TryParryContact(_attackWindow, targetId, direction, deferFeedback: true))
            {
                ReceiveParried(target.ParryStunTime, target.ParryPoiseDamage);
                target.CompleteParryContact();
                return HitOutcome.Parried;
            }
            HitOutcome outcome = HitRoll.Resolve(_attackWindow, targetId, target.CombatStats.Dodge, Definition.Crit,
                target.IsDead || target.IsInvulnerable, !grab, random, dodged, critical);
            if (outcome < HitOutcome.Hit) return outcome;
            bool isCritical = outcome == HitOutcome.Critical;
            int damage = CombatMath.Damage(Definition, target.CombatStats, _pattern.Attack.ExtraDamage, isCritical);
            if (!grab)
            {
                if (!target.ReceiveHit(damage, isCritical)) return HitOutcome.None;
                if (_pattern.IsCharge)
                {
                    _elapsed = _pattern.Attack.Windup + _pattern.Attack.Active;
                    SetAttackActive(false);
                }
                return outcome;
            }
            if (!target.TryBind(this, _pattern.BindTime, _pattern.BindPresses, damage)) return HitOutcome.None;
            // 잡는 동안 패턴 시간을 멈추고, 플레이어가 풀려나면 후딜로 이어갑니다. 사망 대상은 잡지 않습니다.
            _holding = target.IsDead ? null : target;
            _elapsed = _pattern.Attack.Windup + _pattern.Attack.Active;
            SetAttackActive(false);
            return outcome;
        }

        // 비활성화·풀 반환 시 남은 구속·판정·대기를 정리합니다. HP는 유지합니다.
        public void Release()
        {
            ClearPattern(); _stunRemaining = 0; _waitRemaining = 0; _targetId = 0;
            _awareness?.Reset();
            Poise = Definition.Poise; _exposedRemaining = 0; _sinceHit = 0; _poiseRemainder = 0;
            if (!IsDead) States.Change(_idle);
        }

        private void DamagePoise(int damage)
        {
            if (!KeepsHealth) Poise = Math.Max(0, Poise - damage);
            _sinceHit = 0; _poiseRemainder = 0;
        }

        private void Expose()
        {
            ClearPattern(); _stunRemaining = 0; _waitRemaining = 0;
            _exposedRemaining = CombatTuning.Get(CombatTuning.Field.ExposeTime, Definition.ExposeTime);
            States.Call(StateKey.Exposed);
        }

        public bool TryBeginExecution()
        {
            if (IsDead || KeepsHealth || !IsExposed) return false;
            States.Change(new ExecuteState());
            return true;
        }

        public bool CompleteExecution(bool restorePoise)
        {
            if (!IsInvulnerable) return false;
            int damage = Definition.ExecuteType == "KILL" ? Health : (int)((long)Definition.HP * Definition.ExecuteDamage / 10000);
            Health = Math.Max(0, Health - damage);
            WasExecuted = IsDead;
            if (IsDead) States.Change(new DeadState());
            else if (restorePoise) { Poise = Definition.Poise; EnterNeutral(); }
            else Expose();
            _sinceHit = 0; _poiseRemainder = 0;
            HealthChanged?.Invoke(Health);
            return true;
        }

        public bool CancelExecution()
        {
            if (!IsInvulnerable) return false;
            States.Call(StateKey.Exposed);
            return true;
        }

        public void Tick(int milliseconds)
        {
            if (milliseconds < 0) throw new ArgumentOutOfRangeException(nameof(milliseconds));
            if (IsDead || IsInvulnerable || milliseconds == 0) return;
            int frameMilliseconds = milliseconds;
            for (int i = 0; i < _cooldowns.Length; i++) _cooldowns[i] = Math.Max(0, _cooldowns[i] - milliseconds);
            if (_awareness != null)
            {
                if (_awareness.Advance(milliseconds, _pattern != null || _stunRemaining > 0 || IsExposed)) BeginReturn();
                Decide();
            }
            if (IsExposed)
            {
                if (milliseconds < _exposedRemaining) { _exposedRemaining -= milliseconds; return; }
                milliseconds -= _exposedRemaining;
                Poise = Definition.Poise; _poiseRemainder = 0;
                EnterNeutral();
            }
            // 시험 대기 값이 줄어도 음수 진행이 되지 않게 0 아래로 내리지 않습니다(원래 값에서는 항상 0 이상).
            int delayed = Math.Min(milliseconds, Math.Max(0, CombatTuning.Get(CombatTuning.Field.PoiseRegenDelay, Definition.PoiseRegenDelay) - _sinceHit));
            _sinceHit += delayed;
            long amount = (long)CombatTuning.Get(CombatTuning.Field.PoiseRegen, Definition.PoiseRegen) * (milliseconds - delayed) + _poiseRemainder;
            Poise = (int)Math.Min(Definition.Poise, Poise + amount / 1000);
            _poiseRemainder = Poise == Definition.Poise ? 0 : (int)(amount % 1000);
            while (milliseconds > 0 && !IsDead)
            {
                if (_holding != null)
                {
                    if (_holding.BoundBy == this) return;
                    _holding = null;
                }
                if (_pattern != null)
                {
                    AttackSpec spec = _pattern.Attack;
                    int end = _elapsed < spec.Windup ? spec.Windup : _elapsed < spec.Windup + spec.Active ? spec.Windup + spec.Active : spec.TotalTime;
                    int step = Math.Min(milliseconds, end - _elapsed);
                    _elapsed += step; milliseconds -= step;
                    SetAttackActive(_elapsed >= spec.Windup && _elapsed < spec.Windup + spec.Active);
                    if (_elapsed == spec.TotalTime)
                    {
                        // 뒤로 깡총 착지 직후에는 대기 없이 보통 던지기로 이어집니다.
                        MonsterPattern next = _pattern.IsRetreat ? FollowUpThrow() : null;
                        ClearPattern();
                        if (next != null && _targetId != 0 && HasAggro && _canStartAttack?.Invoke() != false) StartPattern(next); else StartWait();
                    }
                }
                else if (_stunRemaining > 0)
                {
                    int step = Math.Min(milliseconds, _stunRemaining);
                    _stunRemaining -= step; milliseconds -= step;
                    if (_stunRemaining > 0) continue;
                    if (CurrentState == StateKey.Stun) StartWait();
                    else EnterNeutral();
                }
                else if (_waitRemaining > 0)
                {
                    int step = Math.Min(milliseconds, _waitRemaining);
                    _waitRemaining -= step; milliseconds -= step;
                    if (_waitRemaining == 0) EnterNeutral();
                }
                else break;
            }
            if (_awareness != null && HasAggro && _firstAttackRemaining > 0)
            {
                _firstAttackRemaining = Math.Max(0, _firstAttackRemaining - frameMilliseconds);
                if (_firstAttackRemaining == 0) Decide();
            }
        }

        // 배회(목표 없음 → 대기) → 발견(시야 안 → 추적) → 공격 거리 안이면 거리가 맞는 패턴 중 하나.
        // shortcut: 배회 이동 범위가 시트/기획에 없어 목표가 없으면 제자리 대기, 순찰 기획 확정 시 추가.
        private void Decide()
        {
            if (IsDead || IsExposed || IsInvulnerable || _pattern != null || _stunRemaining > 0 || _waitRemaining > 0) return;
            if (_awareness != null && _awareness.Advance(0, false)) BeginReturn();
            if (IsReturning)
            {
                _firstAttackRemaining = _firstAttackDelay;
                if (_returnDirection != 0) Facing = _returnDirection;
                if (_returnDirection == 0) States.Change(_idle); else States.Change(_walk);
                return;
            }
            if (_targetId == 0 || !HasAggro)
            {
                _firstAttackRemaining = _firstAttackDelay;
                States.Change(_idle);
                return;
            }
            if (_direction != 0) Facing = _direction;
            bool sameFloor = _targetOnReachableFloor && _height <= Definition.AttackFloorHeight;
            if (_distance <= Definition.AttackRange)
            {
                bool firstAttackWaiting = _awareness != null && _firstAttackRemaining > 0;
                bool inRange = false;
                // 붙으면(같은 층·거리 안·뒤 공간 있음·쿨타임 끝) 물러서기가 먼저입니다. 막혔으면 그 자리에서 다른 패턴을 고릅니다.
                for (int i = 0; i < _patterns.Length; i++)
                {
                    MonsterPattern pattern = _patterns[i];
                    if (pattern.IsRetreat && _cooldowns[i] == 0 && sameFloor &&
                        _distance <= pattern.Range && _distance >= pattern.MinRange && (_retreatSpace == null || _retreatSpace(-_direction)))
                    {
                        if (firstAttackWaiting) States.Change(_idle);
                        else if (CanStartPattern()) StartPattern(pattern);
                        return;
                    }
                }
                _candidates.Clear();
                for (int i = 0; i < _patterns.Length; i++)
                {
                    MonsterPattern pattern = _patterns[i];
                    if (pattern.IsRetreat || (!pattern.IsProjectile && !sameFloor) ||
                        _distance > pattern.Range || _distance < pattern.MinRange) continue;
                    inRange = true;
                    if (_cooldowns[i] == 0) _candidates.Add(pattern);
                }
                if (inRange)
                {
                    if (firstAttackWaiting) States.Change(_idle);
                    else if (_candidates.Count == 0) WaitToRetry();
                    else if (CanStartPattern()) StartPattern(_candidates[Pick(0, _candidates.Count)]);
                    return;
                }
            }
            States.Change(_walk);
        }

        private bool CanStartPattern()
        {
            if (_canStartAttack?.Invoke() != false) return true;
            WaitToRetry();
            return false;
        }

        private void WaitToRetry()
        {
            _waitRemaining = Definition.AttackRetryTime;
            States.Change(_idle);
        }

        private void BeginReturn()
        {
            _firstAttackRemaining = _firstAttackDelay;
            ClearPattern(); _stunRemaining = _waitRemaining = _exposedRemaining = 0;
            Poise = Definition.Poise; _sinceHit = _poiseRemainder = 0;
        }

        private MonsterPattern FollowUpThrow()
        {
            for (int i = 0; i < _patterns.Length; i++)
            {
                MonsterPattern pattern = _patterns[i];
                if (pattern.IsProjectile && !pattern.IsLob && _cooldowns[i] == 0 &&
                    _distance <= pattern.Range && _distance >= pattern.MinRange) return pattern;
            }
            return null;
        }

        private void StartPattern(MonsterPattern pattern)
        {
            int index = Array.IndexOf(_patterns, pattern);
            if (index >= 0) _cooldowns[index] = pattern.Cooldown;
            _pattern = pattern; _elapsed = 0; _attackWindow.ClearTargets();
            if (pattern.Key == StateKey.Skill1) States.Call(StateKey.Skill1);
            else States.Change(new AttackState(pattern.Key));
            PatternStarted?.Invoke(pattern);
        }

        // 패턴 사이 대기 IdleMin~IdleMax(양끝 포함).
        private void StartWait()
        {
            _waitRemaining = Pick(Definition.IdleMin, checked(Definition.IdleMax + 1));
            States.Change(_idle);
            if (_waitRemaining == 0) Decide();
        }

        private void EnterNeutral()
        {
            States.Change(_idle);
            Decide();
        }

        private int Pick(int min, int maxExclusive)
        {
            int value = _random(min, maxExclusive);
            if (value < min || value >= maxExclusive) throw new InvalidOperationException("난수 공급 범위를 벗어났습니다.");
            return value;
        }

        // 코어 정리(패턴·대상·구속)를 먼저 끝낸 뒤 판정 창 닫힘을 알립니다. 통지 소비자가 예외를 내도 패턴이 남아 다음 판단이 막히지 않습니다(조건 규칙 감사 4.1).
        private void ClearPattern()
        {
            _pattern = null; _attackWindow.ClearTargets();
            if (_holding != null) { _holding.ReleaseBind(this); _holding = null; }
            SetAttackActive(false);
        }

        private void SetAttackActive(bool active) => _attackWindow.SetActive(active);
    }
}
