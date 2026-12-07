#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using HumanGhost.Gameplay.Adapters;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace HumanGhost.Gameplay.Preview
{
    // 편집기 전용 시험 더미입니다. AI 관측·이동·일반몹 목록·보상·저장 목록에 등록하지 않습니다.
    internal sealed partial class EditorTestInstaller
    {
        private GameObject _editorHitDummyRoot;
        private MonsterRuntime _editorHitDummy;
        private PreviewMonsterDriver _editorHitDummyDriver;
        private readonly MonsterRuntime[] _editorExecutionDummies = new MonsterRuntime[2];
        private readonly GameObject[] _editorExecutionDummyRoots = new GameObject[2];

        public bool HasEditorHitDummy => _editorHitDummyRoot != null;
        public bool HasEditorExecutionDummies => _editorExecutionDummies[0] != null || _editorExecutionDummies[1] != null;
        // 조립자의 해체 대상 탐색이 일반몹과 같은 규칙으로 고려합니다.
        public IReadOnlyList<MonsterRuntime> ExecutionDummies => _editorExecutionDummies;
        public bool CanEditorSpawnHitDummy => _installed && _canTravel() && Actor.Locomotion.IsGrounded &&
            Actor.Locomotion.CanMove && _content != null;

        public void SpawnEditorHitDummy()
        {
            if (!CanEditorSpawnHitDummy) return;
            MonsterRuntime prefab = _content.GetMonster(3001);
            if (prefab == null) throw new InvalidOperationException("허수귀 프리팹을 연결해 주세요.");
            if (TryGetEditorDummyPosition(prefab, 2f, out Vector3 position)) PlaceEditorHitDummy(prefab, position);
        }

        private bool TryGetEditorDummyPosition(MonsterRuntime prefab, float distance, out Vector3 position)
        {
            Vector3 scale = prefab.GetComponentInChildren<SpriteRenderer>(true).transform.lossyScale;
            var halfSize = new Vector2(Mathf.Abs(scale.x), Mathf.Abs(scale.y)) * 0.5f;
            position = _player.transform.position + Vector3.right * (Actor.Facing * distance * _worldUnitsPerTile);
            if (_stage != null) position.x = Mathf.Clamp(position.x, _stage.Area.min.x + halfSize.x, _stage.Area.max.x - halfSize.x);
            position.y += 3f * _worldUnitsPerTile;
            PreviewCollision collision = _collisionFor(halfSize);
            if (!collision.FindFloor(position, 6f * _worldUnitsPerTile, out float gap))
            {
                Debug.LogWarning("테스트 몬스터를 놓을 바닥이 없습니다. 바닥이 있는 곳으로 이동해 주세요.", _player);
                return false;
            }
            position.y -= gap;
            return true;
        }

        private void PlaceEditorHitDummy(MonsterRuntime prefab, Vector3 position)
        {
            if (_editorHitDummy == null)
            {
                ClearEditorHitDummy();
                _editorHitDummyRoot = new GameObject("EditorHitDummyScope");
                _editorHitDummyRoot.SetActive(false);
                SceneManager.MoveGameObjectToScene(_editorHitDummyRoot, _scene);
                try
                {
                    _editorHitDummy = UnityEngine.Object.Instantiate(prefab, _editorHitDummyRoot.transform);
                    _editorHitDummy.name = "EffectTestHusugwi";
                    _editorHitDummy.transform.position = position;
                    _editorHitDummy.Initialize(_catalog, true);
                    _editorHitDummyDriver = _createDummyDriver(_editorHitDummy);
                    if (_audio != null) _editorHitDummy.GetComponent<MonsterAnimationAudio>()?.Connect(_editorHitDummy, _audio.PlayEffect);
                    _editorHitDummy.GetComponent<MonsterPreviewLabel>()?.SetDisplayName("이펙트 점검용 허수귀 (체력 무제한)");
                    _editorHitDummyRoot.SetActive(true);
                }
                catch { ClearEditorHitDummy(); throw; }
            }
            _editorHitDummy.SetPosition(position);
            _editorHitDummy.Actor.Release();
            _editorHitDummyDriver.Sprite.flipX = Actor.Facing < 0;
        }

        // AI 관측·이동·일반몹 목록 등록 없이 실제 플레이어 타격만 확인합니다. 조립자의 타격 확인 순서에서 부릅니다.
        public void CheckEditorHitDummy()
        {
            if (!_installed || _editorHitDummy == null || _editorHitDummyDriver == null) return;
            _editorHitDummyDriver.Sprite.color = Color.white;
            HitOutcome outcome = _editorHitDummyDriver.CheckPlayerHit();
            _showHit(outcome, _editorHitDummyDriver.Sprite, _editorHitDummyDriver.Position, Actor.Facing);
        }

        public void ClearEditorHitDummy()
        {
            PreviewMonsterDriver driver = _editorHitDummyDriver;
            MonsterRuntime dummy = _editorHitDummy;
            GameObject root = _editorHitDummyRoot;
            _editorHitDummyDriver = null; _editorHitDummy = null; _editorHitDummyRoot = null;
            SubscriptionScope.Cleanup(
                () => driver?.Dispose(),
                () => { if (dummy != null) dummy.GetComponent<MonsterAnimationAudio>()?.Disconnect(); },
                () => DestroyOwned(root));
        }

        public void SpawnEditorExecutionDummy(int monsterId)
        {
            if (monsterId != 3001 && monsterId != 3002) throw new ArgumentOutOfRangeException(nameof(monsterId));
            if (!CanEditorSpawnHitDummy) return;
            MonsterRuntime prefab = _content.GetMonster(monsterId);
            if (prefab == null) throw new InvalidOperationException("처형 테스트 몬스터 프리팹을 연결해 주세요.");
            int index = monsterId - 3001;
            if (TryGetEditorDummyPosition(prefab, 2f + index * 2f, out Vector3 position))
                PlaceEditorExecutionDummy(prefab, position, index);
        }

        private void PlaceEditorExecutionDummy(MonsterRuntime prefab, Vector3 position, int index)
        {
            ClearEditorExecutionDummy(index);
            var holder = new GameObject(index == 0 ? "ExecutionTestHusugwiScope" : "ExecutionTestJigegwiScope");
            _editorExecutionDummyRoots[index] = holder;
            holder.SetActive(false);
            SceneManager.MoveGameObjectToScene(holder, _scene);
            try
            {
                MonsterRuntime dummy = UnityEngine.Object.Instantiate(prefab, holder.transform);
                _editorExecutionDummies[index] = dummy;
                dummy.name = index == 0 ? "ExecutionTestHusugwi" : "ExecutionTestJigegwi";
                dummy.ConfigureSpatialScale(_worldUnitsPerTile);
                dummy.SetPosition(position);
                dummy.Initialize(_catalog);
                dummy.FreezeForEditorTest = true;
                if (!dummy.Actor.ReceiveHit(0, false, dummy.Actor.Poise) || !dummy.Actor.IsExposed)
                    throw new InvalidOperationException("테스트 몬스터의 처형 노출 상태를 만들지 못했습니다.");
                if (_audio != null) dummy.GetComponent<MonsterAnimationAudio>()?.Connect(dummy, _audio.PlayEffect);
                dummy.GetComponent<MonsterPreviewLabel>()?.SetDisplayName(index == 0 ? "처형 테스트 허수귀" : "처형 테스트 지게귀");
                holder.SetActive(true);
                _refreshInteraction();
            }
            catch
            {
                ClearEditorExecutionDummy(index);
                throw;
            }
        }

        public void ClearEditorExecutionDummies()
        {
            SubscriptionScope.Cleanup(() => ClearEditorExecutionDummy(0), () => ClearEditorExecutionDummy(1));
        }

        private void ClearEditorExecutionDummy(int index)
        {
            MonsterRuntime dummy = _editorExecutionDummies[index];
            GameObject holder = _editorExecutionDummyRoots[index];
            _editorExecutionDummies[index] = null;
            _editorExecutionDummyRoots[index] = null;
            SubscriptionScope.Cleanup(
                () => { if (dummy != null) _cancelExecution(dummy); },
                () => { if (dummy != null) dummy.GetComponent<MonsterAnimationAudio>()?.Disconnect(); },
                () => DestroyOwned(holder),
                _refreshInteraction);
        }
    }
}
#endif
