using System.Collections.Generic;
using HumanGhost.Gameplay.Adapters;
using HumanGhost.Gameplay.Presentation;
using UnityEngine;

namespace HumanGhost.Gameplay.Preview
{
    // 전투 피드백(C11)입니다. 멈춤·느려짐·흔들림·번쩍임 수치는 HitFeedback 표(12/30 코드 상수에서 이전)이며 위치·표시는 임시입니다. 이펙트 원본이 오면 표시만 교체합니다.
    internal class PreviewCombatFeedback : System.IDisposable
    {
        private readonly HitFeedbackSet _hitFeedback;
        private MillisecondClock _unscaledClock;
        private struct Flash { public SpriteRenderer Target; public Color Color; public int Remaining; }
        private readonly List<Flash> _flashes = new List<Flash>();
        private readonly GameSpeedController _speed;
        private readonly PreviewFollowCamera _camera;
        private readonly GameAudio _audio;
        private readonly SpriteClipEffect _hitPrefab;
        private readonly List<(SpriteClipEffect Effect, Stack<SpriteClipEffect> Pool)> _impacts = new();
        private readonly Dictionary<SpriteClipEffect, Stack<SpriteClipEffect>> _impactPools = new();
        private const int _maxRetainedImpacts = 16;

        public PreviewCombatFeedback(HitFeedbackSet hitFeedback, GameSpeedController speed, PreviewFollowCamera camera, GameAudio audio, SpriteClipEffect hitPrefab = null)
        {
            _hitFeedback = hitFeedback ?? throw new System.ArgumentNullException(nameof(hitFeedback));
            _speed = speed; _camera = camera; _audio = audio; _hitPrefab = hitPrefab;
        }

        // 플레이어가 적을 때린 결과입니다. 회피는 히트스톱·글자 표시 없이 빗나감 소리만 냅니다.
        public void OnPlayerHit(HitOutcome outcome, SpriteRenderer target, Vector3 position, int direction = 1, SpriteClipEffect impactPrefab = null)
        {
            switch (outcome)
            {
                case HitOutcome.Dodged:
                    _audio?.PlayEffect("SFX_MISS");
                    break;
                case HitOutcome.Hit:
                    _hitFeedback.Play(HitFeedbackSet.EnemyHit, _speed, _camera);
                    AddFlash(target, Color.white, HitFeedbackSet.EnemyHit);
                    ShowImpact(target, position, direction, impactPrefab);
                    break;
                case HitOutcome.Critical:
                    _hitFeedback.Play(HitFeedbackSet.EnemyCrit, _speed, _camera);
                    AddFlash(target, new Color(1f, 0.15f, 0.15f), HitFeedbackSet.EnemyCrit);
                    ShowImpact(target, position, direction, impactPrefab);
                    break;
            }
        }

        public void OnExecute()
        {
            // 해체는 진행 중인 치명타 느려짐을 끊고 해체 멈춤으로 바꿉니다.
            _speed?.State.ClearSlow();
            _hitFeedback.Play(HitFeedbackSet.Execute, _speed, _camera);
        }

        public void OnPlayerDamaged(bool byBoss, bool knockedDown = false, SpriteRenderer target = null)
        {
            _hitFeedback.Play(knockedDown ? HitFeedbackSet.PlayerKnockdown : byBoss ? HitFeedbackSet.PlayerHitBoss : HitFeedbackSet.PlayerHit, _speed, _camera);
            if (knockedDown && target != null) ShowImpact(target, target.bounds.center, 1);
        }

        // 다른 표시가 색을 정한 뒤 마지막에 덮습니다.
        public void Step(float unscaledSeconds)
        {
            int realMilliseconds = _unscaledClock.AdvanceFrame(unscaledSeconds);
            for (int i = _impacts.Count - 1; i >= 0; i--)
            {
                var (impact, pool) = _impacts[i];
                impact.Step(unscaledSeconds);
                if (impact.IsPlaying) continue;
                _impacts.RemoveAt(i);
                if (pool.Count < _maxRetainedImpacts) pool.Push(impact);
                else Object.Destroy(impact.gameObject);
            }
            for (int i = _flashes.Count - 1; i >= 0; i--)
            {
                Flash flash = _flashes[i];
                if (flash.Target != null) flash.Target.color = flash.Color;
                flash.Remaining -= realMilliseconds;
                if (flash.Remaining <= 0) _flashes.RemoveAt(i); else _flashes[i] = flash;
            }
        }

        private void ShowImpact(SpriteRenderer target, Vector3 position, int direction, SpriteClipEffect prefab = null)
        {
            if (prefab == null) prefab = _hitPrefab;
            if (prefab == null) return;
            Vector3 center = target != null ? target.bounds.center : position;
            PlayEffect(prefab, target, center + Vector3.right * (direction * 0.2f), direction, 1);
        }

        public void ShowRollDust(SpriteClipEffect prefab, SpriteRenderer playerBody, int direction)
        {
            if (prefab == null || playerBody == null) return;
            Bounds body = playerBody.bounds;
            // 두 줄의 발밑 기준을 맞춘 스프라이트에서 먼지는 왼쪽으로 퍼집니다.
            var center = new Vector3(body.center.x - direction * (body.extents.x + 0.3f),
                body.min.y + 0.216f, body.center.z);
            PlayEffect(prefab, playerBody, center, -direction, -1);
        }

        private void PlayEffect(SpriteClipEffect prefab, SpriteRenderer target, Vector3 position, int direction, int sortingOffset)
        {
            if (!_impactPools.TryGetValue(prefab, out var pool))
            {
                pool = new Stack<SpriteClipEffect>();
                _impactPools.Add(prefab, pool);
            }
            SpriteClipEffect impact = null;
            try
            {
                impact = pool.Count > 0 ? pool.Pop() : Object.Instantiate(prefab);
                var source = prefab.GetComponent<SpriteRenderer>();
                var renderer = impact.GetComponent<SpriteRenderer>();
                // 원본이 오른쪽으로 펼쳐지는 이펙트는 프리팹의 Flip X로 구분합니다.
                renderer.flipX = (direction > 0) != source.flipX;
                if (target != null) { renderer.sortingLayerID = target.sortingLayerID; renderer.sortingOrder = target.sortingOrder + sortingOffset; }
                else { renderer.sortingLayerID = source.sortingLayerID; renderer.sortingOrder = source.sortingOrder; }
                impact.Play(position);
                _impacts.Add((impact, pool));
            }
            catch (System.Exception error) { Debug.LogException(error); if (impact != null) Object.Destroy(impact.gameObject); }
        }

        private void AddFlash(SpriteRenderer target, Color color, string key)
        {
            int milliseconds = _hitFeedback.FlashMilliseconds(key);
            if (target != null && milliseconds > 0) _flashes.Add(new Flash { Target = target, Color = color, Remaining = milliseconds });
        }

        public void Dispose()
        {
            foreach (var (impact, _) in _impacts) if (impact != null) Object.Destroy(impact.gameObject);
            foreach (var pool in _impactPools.Values)
                foreach (SpriteClipEffect impact in pool) if (impact != null) Object.Destroy(impact.gameObject);
            _impacts.Clear(); _impactPools.Clear();
            _flashes.Clear();
        }
    }
}
