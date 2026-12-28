using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HumanGhost.Data.Definitions;
using HumanGhost.Gameplay.Adapters;
using UnityEngine;

namespace HumanGhost.Gameplay.Preview
{
    // 현재 테스트 맵의 상태 소유자가 기존 저장 계약을 구현합니다. 파일·슬롯 규칙은 복제하지 않습니다.
    public sealed partial class GameplayPreview
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        [SerializeField, InspectorName("수동 저장 화면 프리팹")] private ManualSaveHost _manualSavePrefab = null;
        private ManualSaveHost _manualSaveHost;
        private GameObject _manualSaveRoot;
#endif
        private SaveGameFlow _saveFlow;
        private SaveSession _saveSession;
        private CancellationTokenSource _saveLifetime;
        private bool _saveLocked;
        private bool _saveFailed;
        private SubscriptionScope _progressScope;
        private bool _shrineCheckPending;
        private bool _shrineSaving;
        private bool _levelApplyPending, _upgradesApplyPending;
        // 강화 구매·보스 처치를 현재 칸에 저장할 차례인지입니다. 맵 조립 때 비우고, 저장을 시작하거나 실패하면 끕니다.
        private bool _progressSavePending;
        // Runtime은 연출 사건(UNIT_DEFEATED·UNIT_EXECUTED)의 위치에만 씁니다. 몬스터 수명은 스테이지가 소유합니다.
        private readonly System.Collections.Generic.Queue<(MonsterActor Actor, MonsterSpawnId Spawn, MonsterRuntime Runtime)> _pendingMonsterRewards =
            new System.Collections.Generic.Queue<(MonsterActor, MonsterSpawnId, MonsterRuntime)>();
        private bool _grantingMonsterRewards;
        // 서낭당 첫 접촉 자동 저장이 이 자리에서 실패했는지입니다. 반경을 벗어나면 풀립니다.
        private bool _savePointFailed;
        // 본 기록(안내·대사·연출·컷씬)을 현재 칸에 합쳐 쓸 차례인지, 쓰는 중인지, 실패해 다음 변경이나 다음 맵까지 멈췄는지입니다.
        private bool _viewedSavePending, _viewedSaving, _viewedSaveFailed;
        // 저장 준비·실패 동안의 게임 정지 소유자 표식입니다. 일시정지 메뉴·보스 전환이 서로 풀지 않게 합니다.
        private readonly object _savePauseOwner = new object();

        private void ConnectProgress()
        {
            _progressScope?.Dispose();
            _levelApplyPending = false; _upgradesApplyPending = false; _progressSavePending = false;
            _pendingMonsterRewards.Clear(); _savePointFailed = false;
            var scope = new SubscriptionScope();
            _progressScope = scope;
            PlayerRuntime player = _player;
            Action moved = scope.Guard(() => _shrineCheckPending = true);
            scope.Add(() => player.SpatialChanged -= moved); player.SpatialChanged += moved;
            _shrineCheckPending = true;
            MonsterRewards rewards = _progress.Rewards;
            Action applyLevel = scope.Guard(() => _levelApplyPending = true);
            Action<int, int> leveledUp = (before, after) => applyLevel();
            scope.Add(() => rewards.LeveledUp -= leveledUp); rewards.LeveledUp += leveledUp;
            UpgradeSession upgrades = _progress.Upgrades;
            Action effectsChanged = scope.Guard(() => { _upgradesApplyPending = true; _progressSavePending = true; });
            scope.Add(() => upgrades.EffectsChanged -= effectsChanged); upgrades.EffectsChanged += effectsChanged;
            Action<int, int> currency = (id, balance) =>
            {
                if (!scope.IsDisposed && balance > 0) QueueFirstNotice(CurrencyFirstNotice(_catalog.GetTable<Currency>().Get(id)));
            };
            scope.Add(() => rewards.Wallet.Changed -= currency); rewards.Wallet.Changed += currency;
            Action skillChanged = scope.Guard(() => QueueFirstNotice(SkillFirstNotice()));
            scope.Add(() => _actor.DisplayChanged -= skillChanged); _actor.DisplayChanged += skillChanged;
            GameProgressState progress = _progress;
            Action viewed = scope.Guard(() => { _viewedSavePending = true; _viewedSaveFailed = false; });
            scope.Add(() => progress.ViewedHistoryChanged -= viewed); progress.ViewedHistoryChanged += viewed;
            // 사망 연출처럼 맵이 바뀌기 직전에 본 기록은 이전 맵이 쓰지 못했을 수 있어 한 번 확인합니다. 새 기록이 없으면 파일을 쓰지 않습니다.
            _viewedSavePending = true; _viewedSaveFailed = false;
            if (_stage == null) return;
            foreach (var pair in _stage.MonsterIds)
            {
                MonsterRuntime runtime = pair.Key;
                MonsterActor actor = runtime.Actor;
                MonsterSpawnId id = pair.Value;
                Action<int> changed = scope.Guard<int>(health =>
                {
                    // 사망 알림 안에서 다른 코어 명령을 호출하지 않습니다. 처형 양쪽 정리 뒤 조립자가 지급합니다.
                    if (health == 0 && !_progress.HasDefeatedMonster(id)) _pendingMonsterRewards.Enqueue((actor, id, runtime));
                });
                scope.Add(() => actor.HealthChanged -= changed); actor.HealthChanged += changed;
            }
        }

        private void FlushMonsterRewards()
        {
            if (_grantingMonsterRewards) return;
            _grantingMonsterRewards = true;
            try
            {
                while (_pendingMonsterRewards.Count > 0)
                {
                    // 먼저 꺼냅니다. 실패한 몬스터만 처치 기록 없이 남고(다시 들어오면 재등장) 다른 보상·저장은 계속합니다.
                    var pending = _pendingMonsterRewards.Dequeue();
                    try
                    {
                        bool granting = !_progress.HasDefeatedMonster(pending.Spawn);
                        if (granting && !_progress.Rewards.TryGrant(pending.Spawn, pending.Actor.Definition.ID, _progress,
                                pending.Actor.WasExecuted ? _progress.Executions : null, _actor))
                            throw new InvalidOperationException($"몬스터 {pending.Actor.Definition.ID}의 보상을 확정하지 못했습니다.");
                        // 보상·처치 기록이 확정된 뒤 연출 사건을 보냅니다(연출이 없어도 결과는 같음).
                        if (granting) SendMonsterDefeatPresentation(pending.Actor, pending.Runtime);
                    }
                    catch (Exception error)
                    {
                        // 경험치가 확정된 뒤 알림 소비자가 실패하면 LeveledUp이 빠질 수 있어 여기서도 레벨 반영을 예약합니다. 같은 레벨이면 ApplyLevel이 무시합니다.
                        _levelApplyPending = true;
                        Debug.LogException(new InvalidOperationException($"몬스터 {pending.Actor.Definition.ID}의 처치 보상 처리에 실패했습니다. 보상 데이터를 확인해 주세요.", error), this);
                    }
                }
            }
            finally { _grantingMonsterRewards = false; }
        }

        // 완료 이벤트에서는 예약만 하고 조립자의 명령 순서에서 상태를 반영합니다.
        private void ApplyPendingProgress()
        {
            if (_progressScope == null || _progressScope.IsDisposed || _actor == null) return;
            if (_levelApplyPending)
            {
                _levelApplyPending = false;
                _actor.ApplyLevel(_progress.Rewards.CurrentLevel);
            }
            if (_upgradesApplyPending)
            {
                _upgradesApplyPending = false;
                _actor.ApplyUpgrades(_progress.Upgrades);
            }
        }

        // 강화를 사거나 보스를 처치하면 바로 저장합니다. 저장하지 않으면 사망할 때 산 강화와 보스 처치가 함께 되돌아갑니다.
        // 다른 저장 중이면 다음 프레임에 이어 합니다. 보스와 함께 죽었으면 저장하지 않습니다. 실패하면 다음 저장이 함께 기록합니다.
        private async void StepProgressSave()
        {
            if (!_progressSavePending || _shrineSaving || _leaving || _actor == null || _actor.IsDead
                || _saveFlow == null || !_saveFlow.IsPlayable || _saveFlow.IsBusy) return;
            var lifetime = _saveLifetime;
            _shrineSaving = true; _progressSavePending = false;
            try
            {
                bool saved = await _saveFlow.SaveProgressAsync();
                if (this != null && ReferenceEquals(lifetime, _saveLifetime) && !saved) _progressSavePending = true;
            }
            catch (Exception error)
            {
                if (this != null && ReferenceEquals(lifetime, _saveLifetime))
                    Debug.LogException(new InvalidOperationException("강화 구매·보스 처치 저장에 실패했습니다. 기존 저장 파일은 유지합니다.", error), this);
            }
            finally { if (this != null && ReferenceEquals(lifetime, _saveLifetime)) _shrineSaving = false; }
        }

        // 본 기록만 현재 칸에 합칩니다. 저장 위치·체력·재화·시각은 바꾸지 않습니다. 다른 저장 중이면 다음 프레임에 이어 합니다.
        private async void StepViewedHistory()
        {
            SaveSession session = _saveSession;
            if (!_viewedSavePending || _viewedSaving || _viewedSaveFailed || session == null || !session.CurrentSlot.HasValue
                // 맵 진입을 마친 뒤에만 씁니다. 진입 준비와 겹치면 저장 중으로 보여 진입이 거부됩니다.
                || _saveFlow == null || !_saveFlow.IsPlayable || _saveFlow.IsBusy) return;
            var lifetime = _saveLifetime;
            _viewedSaving = true; _viewedSavePending = false;
            try
            {
                bool saved = await session.SaveViewedHistoryAsync(_progress.ViewedNotices, _progress.ViewedDialogues, _progress.ViewedPresentations, _progress.ViewedCutscenes);
                if (this != null && ReferenceEquals(lifetime, _saveLifetime) && !saved) _viewedSavePending = true;
            }
            catch (Exception error)
            {
                if (this == null || !ReferenceEquals(lifetime, _saveLifetime)) return;
                _viewedSavePending = true; _viewedSaveFailed = true;
                Debug.LogException(new InvalidOperationException("본 안내·대사·연출·컷씬 기록 저장에 실패했습니다. 기존 진행 기록은 유지합니다.", error), this);
            }
            finally { if (this != null && ReferenceEquals(lifetime, _saveLifetime)) _viewedSaving = false; }
        }

        private void ImportEntryProgress()
        {
            if (_progress.Rewards == null)
                _progress.ConnectRewards(new MonsterRewards(_catalog.GetTable<Currency>().All,
                    _catalog.GetTable<MonsterReward>().All, _catalog.GetTable<PlayerLevel>().All));
            if (_progress.Upgrades == null)
                _progress.ConnectUpgrades(new UpgradeSession(_progress.Rewards.Wallet,
                    _catalog.GetDefinition<ShrineDefinitions>(), _catalog.GetTable<Upgrade>().All));
            if (_progress.Galimgil == null)
                _progress.ConnectGalimgil(new GalimgilRewards(_catalog.GetDefinition<GalimgilRewardDefinition>(), _progress.Rewards.Wallet));
            if (_progress.Executions == null)
                _progress.ConnectExecutions(new ExecutionRewardSession(_catalog.GetTable<ExecuteReward>().All,
                    _catalog.GetTable<CorruptionStep>().All));
            var context = GameSaveContext.Current;
            SaveSnapshot snapshot = context != null && context.EntryPending ? context.Entry?.Snapshot : null;
            if (snapshot == null) return;
            if (snapshot.Hp == 0) throw new InvalidOperationException("사망 상태 기록으로는 이어하기를 시작할 수 없습니다.");
            _catalog.GetTable<Stage>().Get(snapshot.StageId);
            foreach (int id in snapshot.OpenedGates) _catalog.GetTable<GateConfig>().Get(id);
            _progress.Restore(snapshot);
        }

        private async void ConnectSaves()
        {
            _saveLifetime = new CancellationTokenSource();
            CancellationToken cancellation = _saveLifetime.Token;
            _saveFailed = false;
            GameSaveContext sceneContext = GameSaveContext.Current;
            try
            {
                GameSaveContext context = GameSaveContext.Current;
                if (context == null)
                {
                    var store = new JsonSaveStore(GameSaveContext.DirectoryPath("Saves/Demo"), 1, SaveSession.SlotCount);
                    var records = await store.ReadAsync();
                    cancellation.ThrowIfCancellationRequested();
                    RequireSaveRuntime();
                    var gates = _catalog.GetTable<GateConfig>();
                    context = GameSaveContext.Create(records, store, 1, id => gates.TryGet(id, out _), progress: _progress);
                    GameSaveContext.Set(context);
                    sceneContext = context;
                }
                _saveSession = context.Session;
                try { await context.Session.PendingWrite; }
                catch (Exception error)
                {
                    cancellation.ThrowIfCancellationRequested();
                    RequireSaveRuntime();
                    if (!context.Session.CurrentSlot.HasValue) throw;
                    Debug.LogException(new InvalidOperationException("이전 파일 기록은 실패했지만 현재 게임의 임시 진행 상태는 유지합니다.", error), this);
                }
                cancellation.ThrowIfCancellationRequested();
                RequireSaveRuntime();
                _saveFlow = new SaveGameFlow(context.Session, this);
                bool ready = context.EntryPending
                    ? context.Entry == null ? await _saveFlow.NewGameAsync(Capture(), cancellation, context.NewGameSlot)
                        : await _saveFlow.ContinueAsync(context.Entry.Slot, cancellation)
                    : _saveFlow.ResumePrepared();
                cancellation.ThrowIfCancellationRequested();
                RequireSaveRuntime();
                if (!ready) throw new InvalidOperationException("저장 세션의 게임 진입을 완료하지 못했습니다.");
                context.CompleteEntry();
                context.CompleteScene(true);
                QueueAvailableFirstNotices();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (_manualSavePrefab != null && TestFeatureGate.IsEnabled)
                {
                    var holder = new GameObject("ManualSave");
                    _manualSaveRoot = holder;
                    holder.transform.SetParent(transform, false);
                    holder.SetActive(false);
                    try
                    {
                        _manualSaveHost = Instantiate(_manualSavePrefab, holder.transform);
                        _manualSaveHost.Connect(_saveFlow, _catalog, CanOpenManualSave);
                        holder.SetActive(true);
                    }
                    catch { Destroy(holder); _manualSaveHost = null; _manualSaveRoot = null; throw; }
                }
#endif
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                if (this == null || !isActiveAndEnabled || cancellation.IsCancellationRequested) return;
                _saveFailed = true;
                sceneContext?.CompleteScene(false);
                Debug.LogException(new InvalidOperationException("게임 진입의 저장 준비·복원에 실패했습니다. 기존 기록은 유지합니다.", error), this);
            }
        }

        private bool CanOpenManualSave() => _saveFlow != null && _saveFlow.IsPlayable && CanPause() && (_pause == null || !_pause.IsOpen)
            && (_textbox == null || !_textbox.IsOpen) && !LoadingScreenActive();
        private static bool LoadingScreenActive() => HumanGhost.Gameplay.Presentation.LoadingScreen.IsActive;

        private async void SaveAtPoint(bool rest)
        {
            if (_shrineSaving || _modalBlocked || _leaving || _saveFlow == null || !_saveFlow.IsPlayable || _saveFlow.IsBusy || _actor.IsDead || _savePoint == null) return;
            int savePointId = _stageId;
            var lifetime = _saveLifetime;
            var flow = _saveFlow;
            SaveSession session = _saveSession;
            SaveSnapshot previous = session.CurrentSnapshot;
            _shrineSaving = true;
            try
            {
                _progress.ActivateShrine(savePointId);
                _savePoint.GetComponent<ShrineInteract>().SetActive(true);
                if (rest) RestorePlayerVitals(_actor.MaxHealth, _actor.HerbCapacity);
                // 휴식(체력·약초 회복)이 적용된 뒤 연출 사건을 보냅니다. 저장 완료를 기다리지 않습니다.
                if (rest) SendShrineRestPresentation();
                await flow.SaveAutomaticAsync(savePointId, rest);
                if (rest && this != null && isActiveAndEnabled && ReferenceEquals(lifetime, _saveLifetime))
                {
                    // 파일 쓰기가 UI 닫힘보다 늦게 끝나도 일어서기 동작을 다시 앉기로 덮지 않습니다.
                    if (_shrinePrefab == null || (_shrineScreen != null && _shrineScreen.IsOpen))
                    {
                        _player.NotifyPresentationCue(_shrinePrefab == null ? "Save" : "Pray");
                        _combatFeedback?.PlayPlayerSound("PLAYER_SAVE");
                    }
                }
            }
            catch (Exception error)
            {
                if (this != null && ReferenceEquals(lifetime, _saveLifetime) && !rest) _savePointFailed = true;
                if (this != null && isActiveAndEnabled && ReferenceEquals(lifetime, _saveLifetime))
                    Debug.LogException(new InvalidOperationException(ReferenceEquals(previous, session.CurrentSnapshot)
                        ? "자동 저장에 실패했습니다. 기존 저장 파일은 유지합니다."
                        : "자동 저장은 완료했지만 저장 완료 알림 처리에서 오류가 발생했습니다.", error), this);
            }
            finally
            {
                if (this != null && ReferenceEquals(lifetime, _saveLifetime)) _shrineSaving = false;
            }
        }

        public SaveSnapshot Capture()
        {
            RequireSaveRuntime();
            FlushMonsterRewards();
            ApplyPendingProgress();
            if (_actor.IsDead) throw new InvalidOperationException("사망 상태에서는 현재 위치를 저장할 수 없습니다.");
            return new SaveSnapshot(_stageId, _progress.ShrineId,
                IntegerPosition.ToData(_player.Position.X),
                IntegerPosition.ToData(_player.Position.Y),
                _actor.Health, _actor.HerbCount,
                _progress.Progress.GetCleared(),
                _progress.ActiveShrines, _progress.OpenedGates, _progress.ViewedCutscenes, Array.Empty<int>(),
                _progress.DefeatedMonsters, _progress.Rewards.Capture(), _progress.Upgrades.Capture(), _progress.Galimgil.Capture(), _progress.Executions.Capture(),
                _progress.ViewedNotices, _progress.ViewedDialogues, _progress.ViewedPresentations);
        }
        public Task PrepareAsync(SaveSnapshot snapshot, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            RequireSaveRuntime();
            if (snapshot.StageId != _stageId) throw new InvalidOperationException("기록의 스테이지를 조립한 뒤 복원해야 합니다.");
            return Task.CompletedTask;
        }
        public void Apply(SaveSnapshot snapshot)
        {
            RequireSaveRuntime();
            _actor.ApplyLevel(_progress.Rewards.CurrentLevel);
            RestorePlayerVitals(snapshot.Hp, snapshot.Herbs);
            _player.SetPosition(new IntegerPosition(IntegerPosition.FromData(snapshot.PositionX), IntegerPosition.FromData(snapshot.PositionY)));
        }
        public void SetPlayable(bool playable)
        {
            RequireSaveRuntime();
            if (playable) ConnectTelemetry();
            _saveLocked = !playable;
            if (_speed != null) _speed.State.SetPauseOwner(_savePauseOwner, !playable);
            SetGameInputLocked(!playable);
            foreach (var arrival in _galimgilArrivals) if (arrival != null) arrival.SetReady(playable);
        }
        private void RequireSaveRuntime()
        {
            if (this == null || !isActiveAndEnabled || !_subscribed || _actor == null)
                throw new InvalidOperationException("게임 상태 복원 대상의 준비 수명이 끝났습니다.");
        }
        private void DisconnectSaves()
        {
            var lifetime = _saveLifetime;
            var scope = _progressScope;
            _saveLifetime = null; _progressScope = null;
            _levelApplyPending = false; _upgradesApplyPending = false;
            SubscriptionScope.Cleanup(
                () => lifetime?.Cancel(),
                () => lifetime?.Dispose(),
                () => scope?.Dispose(),
                DisconnectFirstNotices, DisconnectTelemetry, DisconnectGalimgilArrivals, DisconnectShrine,
                () => _pendingMonsterRewards.Clear(),
                () => { if (_savePoint != null) _savePoint.GetComponent<ShrineInteract>().Connect(null); },
                () => { _shrineCheckPending = false; _shrineSaving = false; _savePointFailed = false; },
                () => { _viewedSavePending = false; _viewedSaving = false; _viewedSaveFailed = false; },
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                () => { var host = _manualSaveHost; _manualSaveHost = null; if (host != null) host.Disconnect(_saveFlow); },
                () => { var root = _manualSaveRoot; _manualSaveRoot = null; if (root != null) Destroy(root); },
#endif
                () => { if (_speed != null) _speed.State.SetPauseOwner(_savePauseOwner, false); },
                () => { _saveLocked = false; _saveFlow = null; _saveSession = null; });
        }
    }
}
