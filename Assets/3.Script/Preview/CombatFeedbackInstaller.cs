using System;
using System.Collections.Generic;
using HumanGhost.Gameplay.Adapters;
using HumanGhost.Gameplay.Presentation;
using UnityEngine;

namespace HumanGhost.Gameplay.Preview
{
    // 패링·타격·해체·피격 연출과 전투 소리 연결을 소유합니다. 확정된 결과만 표시하고 코어 명령을 다시 부르지 않습니다.
    internal sealed class CombatFeedbackInstaller : IDisposable
    {
        private readonly HitFeedbackSet _hitFeedback;
        private readonly GameSpeedController _speed;
        private readonly PreviewFollowCamera _camera;
        private readonly GameAudio _audio;
        private readonly SpriteClipEffect _hitImpactPrefab, _parryImpactPrefab, _rollDustPrefab;
        private readonly PlayerRuntime _player;
        private readonly SpriteRenderer _playerBody;
        private readonly PreviewPlayerSprite _playerSprite;
        private readonly BossRuntime _boss;
        private readonly IReadOnlyList<MonsterRuntime> _monsters;
        private readonly IReadOnlyList<PreviewMonsterDriver> _monsterDrivers;
        private readonly PreviewBossDriver _bossDriver;
        private readonly PlayerAnimationAudio _playerAudioReceiver;
        private SubscriptionScope _scope;
        private PreviewCombatFeedback _feedback;
        private PreviewParryFeedback _parryFeedback;
        private PlayerAnimationAudio _playerAudio;

        // 연출 객체(속도·카메라·소리·이펙트 원본·발소리 그림·보스 드라이버)는 없을 수 있습니다. 드라이버 i는 monsters[i]로 만든 것이어야 합니다.
        // playerAudio: 플레이어 소유의 소리 수신 부품(애니메이션 이벤트 수신자). 이 설치자는 연결·해제만 하고 만들거나 지우지 않습니다.
        // audio가 있으면 필수입니다. hitFeedback(타격감 표)은 필수입니다.
        public CombatFeedbackInstaller(HitFeedbackSet hitFeedback, GameSpeedController speed, PreviewFollowCamera camera, GameAudio audio,
            SpriteClipEffect hitImpactPrefab, SpriteClipEffect parryImpactPrefab, SpriteClipEffect rollDustPrefab,
            PlayerRuntime player, SpriteRenderer playerBody, PreviewPlayerSprite playerSprite, PlayerAnimationAudio playerAudio, BossRuntime boss,
            IReadOnlyList<MonsterRuntime> monsters, IReadOnlyList<PreviewMonsterDriver> monsterDrivers, PreviewBossDriver bossDriver)
        {
            _hitFeedback = hitFeedback ?? throw new ArgumentNullException(nameof(hitFeedback));
            if (audio != null && playerAudio == null) throw new ArgumentNullException(nameof(playerAudio), "소리를 연결하려면 플레이어 소리 수신 부품이 필요합니다.");
            _playerAudioReceiver = playerAudio;
            _player = player != null && player.Actor != null ? player : throw new ArgumentException("초기화된 플레이어를 연결해 주세요.", nameof(player));
            _playerBody = playerBody != null ? playerBody : throw new ArgumentNullException(nameof(playerBody));
            _boss = boss != null ? boss : throw new ArgumentNullException(nameof(boss));
            _monsters = monsters ?? throw new ArgumentNullException(nameof(monsters));
            _monsterDrivers = monsterDrivers ?? throw new ArgumentNullException(nameof(monsterDrivers));
            if (_monsters.Count != _monsterDrivers.Count) throw new ArgumentException("일반몹과 드라이버 수가 다릅니다.", nameof(monsterDrivers));
            _speed = speed; _camera = camera; _audio = audio;
            _hitImpactPrefab = hitImpactPrefab; _parryImpactPrefab = parryImpactPrefab; _rollDustPrefab = rollDustPrefab;
            _playerSprite = playerSprite; _bossDriver = bossDriver;
        }

        public bool IsInstalled => _scope != null;

        public void Install()
        {
            if (_scope != null) throw new InvalidOperationException("전투 연출이 이미 연결됐습니다.");
            _scope = SubscriptionScope.Open(Connect);
        }

        private void Connect(SubscriptionScope scope)
        {
            PlayerActor actor = _player.Actor;
            var feedback = new PreviewCombatFeedback(_hitFeedback, _speed, _camera, _audio, _hitImpactPrefab);
            scope.Add(() => { _feedback = null; feedback.Dispose(); });
            _feedback = feedback;
            var parry = new PreviewParryFeedback(_hitFeedback, _speed, _camera, _audio, _parryImpactPrefab);
            scope.Add(() => { _parryFeedback = null; parry.Dispose(); });
            _parryFeedback = parry;

            Action<int> parried = scope.Guard<int>(OnParrySucceeded);
            scope.Add(() => actor.ParrySucceeded -= parried); actor.ParrySucceeded += parried;
            BossCombat combat = _boss.Combat;
            if (combat != null)
            {
                Action<BossPattern> pattern = scope.Guard<BossPattern>(OnBossPatternStarted);
                Action<bool> airborne = scope.Guard<bool>(OnBossAirborneChanged);
                scope.Add(() => combat.PatternStarted -= pattern); combat.PatternStarted += pattern;
                scope.Add(() => combat.AirborneChanged -= airborne); combat.AirborneChanged += airborne;
            }
            PreviewPlayerSprite sprite = _playerSprite;
            if (sprite != null)
            {
                Action<bool> footstep = scope.Guard<bool>(OnFootstep);
                scope.Add(() => { if (sprite != null) sprite.Footstep -= footstep; }); sprite.Footstep += footstep;
            }
            // 이동은 입력 설치자가 먼저 시작합니다(먼저 구독). 여기서는 먼지 표시만 맡습니다.
            Action<int, int, int> rolled = (direction, distance, duration) => { if (!scope.IsDisposed) OnRoll(direction, duration); };
            scope.Add(() => actor.RollRequested -= rolled); actor.RollRequested += rolled;
            Action dodged = scope.Guard(OnPlayerDodged);
            if (_bossDriver != null)
            {
                PreviewBossDriver bossDriver = _bossDriver;
                scope.Add(() => bossDriver.PlayerDodged -= dodged); bossDriver.PlayerDodged += dodged;
            }
            foreach (PreviewMonsterDriver driver in _monsterDrivers)
            {
                if (driver == null) throw new ArgumentException("일반몹 드라이버가 비어 있습니다.");
                scope.Add(() => driver.PlayerDodged -= dodged); driver.PlayerDodged += dodged;
            }
            if (_audio == null) return;
            // 수신 부품은 플레이어 소유입니다. 여기서는 이 설치 수명의 연결만 맺고 해제 때 끊습니다.
            PlayerAnimationAudio playerAudio = _playerAudioReceiver;
            scope.Add(() => { _playerAudio = null; if (playerAudio != null) playerAudio.Disconnect(); });
            GameAudio audio = _audio;
            playerAudio.Connect(_player, key => { if (audio != null) audio.PlayEffect(key); });
            _playerAudio = playerAudio;
            // 드라이버 i는 monsters[i]로 만들었으므로 같은 인덱스의 소리에 실제 발사를 연결합니다.
            for (int i = 0; i < _monsters.Count; i++)
            {
                MonsterAnimationAudio monsterAudio = _monsters[i] != null ? _monsters[i].GetComponent<MonsterAnimationAudio>() : null;
                if (monsterAudio == null) continue;
                PreviewMonsterDriver driver = _monsterDrivers[i];
                Action<MonsterPattern> released = monsterAudio.PlayProjectileRelease;
                scope.Add(() => { if (monsterAudio != null) monsterAudio.Disconnect(); });
                monsterAudio.Connect(_monsters[i], audio.PlayEffect);
                scope.Add(() => driver.ProjectileReleased -= released); driver.ProjectileReleased += released;
            }
        }

        private void OnParrySucceeded(int milliseconds)
            => _parryFeedback?.Show(milliseconds, _player.transform.position + Vector3.right * _player.Actor.Facing * 0.6f);

        // 패턴 시작 효과음은 BossSkill.SoundKey가 정합니다(11/19 코드 매핑에서 이전).
        private void OnBossPatternStarted(BossPattern pattern) => _audio?.PlayEffect(_boss.SoundKeyOf(pattern));

        // 필사 도약 착지음은 패턴 시작음(BOSS_2_LEAP)과 다른 시점입니다. 공중→착지(false)마다 한 번 냅니다.
        // 취소·사망·비활성화는 패턴을 먼저 비운 뒤 false를 알리므로 CurrentPattern이 없어 울리지 않습니다.
        private void OnBossAirborneChanged(bool airborne)
        {
            if (airborne || _boss.Combat.CurrentPattern?.Kind != BossPatternKind.DesperationLeap) return;
            _audio?.PlayEffect("BOSS_2_LEAP_LAND");
        }

        private void OnFootstep(bool run) => _audio?.PlayEffect(run ? "PLAYER_RUN" : "PLAYER_WALK");

        private void OnRoll(int direction, int duration)
        {
            if (duration > 0) _feedback?.ShowRollDust(_rollDustPrefab, _playerBody, direction);
        }

        private void OnPlayerDodged() => PlayPlayerSound("PLAYER_BACK_EVADE");

        // 플레이어 애니메이션 소리 키를 냅니다(이동·저장 등 다른 소유자의 표시 요청). 연결 전·해제 뒤에는 무시합니다.
        public void PlayPlayerSound(string key) => _playerAudio?.PlayAnimationSound(key);

        // 플레이어가 보스를 때린 확정 결과입니다.
        public void ShowBossHit(HitOutcome outcome, Vector3 position, int direction)
        {
            if (_feedback == null) return;
            if (outcome == HitOutcome.Hit || outcome == HitOutcome.Critical) _audio?.PlayEffect("BOSS_HIT");
            _feedback.OnPlayerHit(outcome, null, position, direction);
        }

        // 플레이어가 일반몹·시험 대상을 때린 확정 결과입니다. impact가 없으면 기본 명중 이펙트를 씁니다.
        public void ShowHit(HitOutcome outcome, SpriteRenderer target, Vector3 position, int direction, SpriteClipEffect impact = null)
            => _feedback?.OnPlayerHit(outcome, target, position, direction, impact);

        public void ShowExecute() => _feedback?.OnExecute();

        public void ShowPlayerDamaged(bool byBoss, bool knockedDown) => _feedback?.OnPlayerDamaged(byBoss, knockedDown, _playerBody);

        // 다른 표시가 색을 정한 뒤 마지막에 덮습니다(게임 레이어 갱신 끝).
        public void Step(float unscaledSeconds) => _feedback?.Step(unscaledSeconds);

        // 패링 표시는 정지·암전 중에도 진행합니다(LateUpdate 앞부분).
        public void StepParry(float unscaledSeconds) => _parryFeedback?.Step(unscaledSeconds);

        public void Dispose()
        {
            SubscriptionScope scope = _scope;
            if (scope == null) return;
            _scope = null;
            scope.Dispose();
        }
    }
}
