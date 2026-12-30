using System;
using System.Collections.Generic;
using HumanGhost.Gameplay.Adapters;
using UnityEngine;

namespace HumanGhost.Gameplay.Preview
{
    // 일반몹·보스의 표시 구독과 표시 객체를 소유합니다. 이동·판정·보상·저장은 드라이버와 조립자가 맡고 여기서는 읽기만 합니다.
    internal sealed class EnemyViewInstaller : IDisposable
    {
        private readonly IReadOnlyList<MonsterRuntime> _monsters;
        private readonly SpriteRenderer _playerBody;
        private readonly Transform _mapRoot;
        private readonly int _stageId;
        private readonly BossRuntime _boss;
        private readonly bool _bossActive;
        private readonly TextMesh _bossLabel;
        private readonly SpriteRenderer _bossBody;
        private readonly PlayerRuntime _player;
        private readonly PreviewFollowCamera _camera;
        private readonly GameAudio _audio;
        private readonly PreviewBossDriver _bossDriver;
        private readonly HitFeedbackSet _hitFeedback;
        private SubscriptionScope _scope;
        private PreviewPresentation _presentation;
        private BossPhaseTwoView _bossView;
        private Color _bossColor;

        // mapRoot가 없으면(씬 배치 장면) 맵 그림 순서는 보지 않습니다. 카메라·소리·보스 드라이버는 없을 수 있습니다.
        public EnemyViewInstaller(IReadOnlyList<MonsterRuntime> monsters, SpriteRenderer playerBody, Transform mapRoot, int stageId,
            BossRuntime boss, bool bossActive, TextMesh bossLabel, SpriteRenderer bossBody, PlayerRuntime player,
            PreviewFollowCamera camera, GameAudio audio, PreviewBossDriver bossDriver, HitFeedbackSet hitFeedback)
        {
            _hitFeedback = hitFeedback ?? throw new ArgumentNullException(nameof(hitFeedback));
            _monsters = monsters ?? throw new ArgumentNullException(nameof(monsters));
            _playerBody = playerBody != null ? playerBody : throw new ArgumentNullException(nameof(playerBody));
            _boss = boss != null && boss.Actor != null ? boss : throw new ArgumentException("초기화된 보스를 연결해 주세요.", nameof(boss));
            _bossLabel = bossLabel != null ? bossLabel : throw new ArgumentNullException(nameof(bossLabel));
            _bossBody = bossBody != null ? bossBody : throw new ArgumentNullException(nameof(bossBody));
            _player = player != null ? player : throw new ArgumentNullException(nameof(player));
            _mapRoot = mapRoot; _stageId = stageId; _bossActive = bossActive;
            _camera = camera; _audio = audio; _bossDriver = bossDriver;
        }

        public bool IsInstalled => _scope != null;

        public void Install()
        {
            if (_scope != null) throw new InvalidOperationException("적 표시가 이미 연결됐습니다.");
            _scope = SubscriptionScope.Open(Connect);
        }

        private void Connect(SubscriptionScope scope)
        {
            BossChainView chain = _boss.GetComponent<BossChainView>();
            if (chain != null)
            {
                scope.Add(() => { if (chain != null) chain.Connect(null, null); });
                chain.Connect(_player, _playerBody);
            }
            BossPhaseTwoView view = _boss.GetComponent<BossPhaseTwoView>();
            if (view != null)
            {
                scope.Add(() =>
                {
                    _bossView = null;
                    if (view == null) return;
                    view.ConnectCamera(null, null); view.ConnectWalkStep(null); view.ConnectWarningGeometry(null, null);
                });
                ConnectBossPhaseView(scope, view);
                _bossView = view;
            }
            _bossColor = _bossBody.color;
            var presentation = new PreviewPresentation();
            scope.Add(() => { _presentation = null; presentation.Reset(); });
            _presentation = presentation;
            ConnectMonsterVitals(scope);
        }

        private void ConnectBossPhaseView(SubscriptionScope scope, BossPhaseTwoView view)
        {
            BossRuntime boss = _boss;
            PreviewBossDriver driver = _bossDriver;
            GameAudio audio = _audio;
            view.ConnectCamera(_camera, _hitFeedback);
            view.ConnectWalkStep(scope.Guard(() => audio?.PlayEffect("BOSS_2_WALK")));
            view.ConnectWarningGeometry(
                () => driver != null ? driver.WarningOriginX : boss.ToWorld(boss.Position.X),
                () => driver != null ? driver.WarningChargeEndX : boss.ToWorld(boss.Position.X));
        }

        private void ConnectMonsterVitals(SubscriptionScope scope)
        {
            if (_monsters.Count == 0) return;
            int vitalsOrder = PrepareMonsterVitalsOrder(scope);
            foreach (MonsterRuntime monster in _monsters)
            {
                if (monster == null) throw new ArgumentException("일반몹 참조가 비어 있습니다.");
                // 미리 붙어 있던 막대는 이 설치자의 소유가 아니므로 건드리지 않습니다. 해제 중(꺼짐·파괴 예약)인 이전 막대는 제외합니다.
                MonsterPoiseView existing = monster.GetComponent<MonsterPoiseView>();
                if (existing != null && existing.enabled) continue;
                MonsterPoiseView poise = monster.gameObject.AddComponent<MonsterPoiseView>();
                scope.Add(() => DestroyOwned(poise));
                poise.Connect(monster, monster.GetComponentInChildren<SpriteRenderer>(true), _playerBody.sprite, vitalsOrder);
            }
        }

        // 적 체력·체세 막대의 공통 그리기 순서를 맵 조립 끝(필드 그림·월드 안내 포함)에 한 번 정합니다(맵·스폰 플랫폼은 MapRoot 아래, 몬스터는 밖).
        // 막대 = max(실루엣 아닌 맵 그림 최대 + 1, 몸 최대 + 20), 채움 = 막대 + 1. 맵 그림 순서는 바꾸지 않습니다.
        // 앞 가림 실루엣(이름이 Foreground로 시작하는 오브젝트 아래, PreviewParallax 기본 FRONT와 같은 이름 규칙)이 채움 이하이면
        // 이 맵 인스턴스의 실루엣 그림만 같은 만큼 올려 채움보다 위에 둡니다(실루엣끼리 상대 순서 보존, 원본 프리팹 불변). 해제 때 되돌립니다.
        private int PrepareMonsterVitalsOrder(SubscriptionScope scope)
        {
            int order = short.MinValue;
            foreach (MonsterRuntime monster in _monsters)
            {
                SpriteRenderer body = monster != null ? monster.GetComponentInChildren<SpriteRenderer>(true) : null;
                if (body != null) order = Math.Max(order, body.sortingOrder + 20);
            }
            if (_mapRoot == null) return order;
            Transform map = _mapRoot;
            var foreground = new List<Renderer>();
            int foregroundMin = int.MaxValue, foregroundMax = int.MinValue;
            foreach (Renderer renderer in map.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.sortingLayerID != _playerBody.sortingLayerID) continue;
                bool isForeground = false;
                for (Transform node = renderer.transform; node != map && !isForeground; node = node.parent)
                    isForeground = node.name.StartsWith("Foreground", StringComparison.Ordinal);
                if (!isForeground) { order = Math.Max(order, renderer.sortingOrder + 1); continue; }
                foreground.Add(renderer);
                foregroundMin = Math.Min(foregroundMin, renderer.sortingOrder);
                foregroundMax = Math.Max(foregroundMax, renderer.sortingOrder);
            }
            if (order >= short.MaxValue)
                throw new InvalidOperationException($"스테이지 {_stageId}: 적 막대 순서 {order}(채움 +1)가 정렬 순서 범위를 넘습니다.");
            int shift = foreground.Count == 0 ? 0 : Math.Max(0, order + 2 - foregroundMin);
            if (shift > 0 && foregroundMax + shift > short.MaxValue)
                throw new InvalidOperationException($"스테이지 {_stageId}: 앞 가림 실루엣을 막대 위로 올릴 순서 범위가 부족합니다({foregroundMax}+{shift}).");
            if (shift == 0) return order;
            scope.Add(() => { foreach (Renderer renderer in foreground) if (renderer != null) renderer.sortingOrder -= shift; });
            foreach (Renderer renderer in foreground) renderer.sortingOrder += shift;
            return order;
        }

        // 보스 이름표·몸 색을 갱신합니다. 보스가 없는 방이나 연결 전·해제 뒤에는 하지 않습니다.
        public void Refresh()
        {
            if (_presentation == null || !_bossActive) return;
            _presentation.RefreshBoss(_boss.Actor, _bossLabel, _bossBody, _bossColor);
            if (_boss.Combat != null && _boss.Combat.IsAttacking) PreviewPresentation.SetColor(_bossBody, new Color(1f, 0.2f, 0.2f));
        }

        // 보스 페이즈 전환 표시입니다. 전환 진행은 조립자가 소유합니다.
        public void FlashBossTransition() => _bossView?.FlashTransition();

        private static void DestroyOwned(MonsterPoiseView view)
        {
            if (view == null) return;
            // Play 중 파괴는 프레임 끝에 일어나므로 먼저 꺼서 즉시 숨기고 같은 프레임 재설치와 구분합니다.
            view.enabled = false;
            view.Disconnect();
            if (Application.isPlaying) UnityEngine.Object.Destroy(view);
            else UnityEngine.Object.DestroyImmediate(view);
        }

        public void Dispose()
        {
            SubscriptionScope scope = _scope;
            if (scope == null) return;
            _scope = null;
            scope.Dispose();
        }
    }
}
