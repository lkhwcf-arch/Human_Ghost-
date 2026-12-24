using System;
using System.Collections.Generic;

namespace HumanGhost.Gameplay
{
    // 새 게임마다 생성하며 씬은 같은 인스턴스를 전달받습니다. 조회 결과로 내부 목록을 변경할 수 없습니다.
    public class GameProgressState
    {
        private readonly HashSet<int> _openedGates = new HashSet<int>();
        private readonly HashSet<int> _activeShrines = new HashSet<int>();
        private readonly HashSet<int> _viewedDialogues = new HashSet<int>();
        public bool HasViewedDialogue(int id) => _viewedDialogues.Contains(id);
        public void MarkDialogueViewed(int id)
        {
            if (id <= 0) throw new ArgumentOutOfRangeException(nameof(id));
            _viewedDialogues.Add(id);
        }
        private readonly HashSet<int> _viewedCutscenes = new HashSet<int>();
        // 끝까지 봤거나 스킵한 연출 시간표 ID입니다. 방 이동·사망 재시작에도 유지하며 아직 저장 파일에는 넣지 않습니다(다른 기록을 불러오면 비움).
        private readonly HashSet<int> _viewedPresentations = new HashSet<int>();
        public bool HasViewedPresentation(int id) => _viewedPresentations.Contains(id);
        public void MarkPresentationViewed(int id)
        {
            if (id <= 0) throw new ArgumentOutOfRangeException(nameof(id));
            _viewedPresentations.Add(id);
        }
        private readonly HashSet<int> _viewedNotices = new HashSet<int>();
        public int[] ViewedNotices => Copy(_viewedNotices);
        public bool HasViewedNotice(int id) => _viewedNotices.Contains(id);
        public void MarkNoticeViewed(int id)
        {
            if (id <= 0) throw new ArgumentOutOfRangeException(nameof(id));
            _viewedNotices.Add(id);
        }
        private readonly HashSet<MonsterSpawnId> _defeatedMonsters = new HashSet<MonsterSpawnId>();
        public StageProgress Progress { get; private set; } = new StageProgress();
        public MonsterRewards Rewards { get; private set; }
        public UpgradeSession Upgrades { get; private set; }
        public GalimgilRewards Galimgil { get; private set; }
        public ExecutionRewardSession Executions { get; private set; }
        public void ConnectExecutions(ExecutionRewardSession executions)
        {
            if (Executions != null) throw new InvalidOperationException("처형 보상은 이미 연결됐습니다.");
            Executions = executions ?? throw new ArgumentNullException(nameof(executions));
        }
        public void ConnectGalimgil(GalimgilRewards galimgil)
        {
            if (Galimgil != null) throw new InvalidOperationException("갈림길 보상은 이미 연결됐습니다.");
            Galimgil = galimgil ?? throw new ArgumentNullException(nameof(galimgil));
        }
        public void ConnectUpgrades(UpgradeSession upgrades)
        {
            if (Upgrades != null) throw new InvalidOperationException("세션의 강화는 이미 연결됐습니다.");
            Upgrades = upgrades ?? throw new ArgumentNullException(nameof(upgrades));
        }
        public void ConnectRewards(MonsterRewards rewards)
        {
            if (Rewards != null) throw new InvalidOperationException("세션의 자동 보상은 이미 연결됐습니다.");
            Rewards = rewards ?? throw new ArgumentNullException(nameof(rewards));
        }
        // 0은 새 게임(아직 맵에 들어가지 않음)입니다. 시작 맵은 데이터(Stage.Role VILLAGE)가 정합니다.
        public int CurrentStage { get; private set; }
        public int ShrineId { get; private set; }
        public bool CheckpointPassed => ShrineId != 0;
        public string ArrivalAnchor { get; private set; }
        public string StageEntrance { get; private set; }
        public void SetStageEntrance(string anchor)
        {
            if (string.IsNullOrWhiteSpace(anchor)) throw new ArgumentException("맵 입구 앵커를 연결해 주세요.", nameof(anchor));
            StageEntrance = anchor;
        }
        public int? CarriedHealth { get; private set; }
        public int CarriedHerbs { get; private set; }
        public int[] OpenedGates => Copy(_openedGates);
        public int[] ActiveShrines => Copy(_activeShrines);
        public int[] ViewedCutscenes => Copy(_viewedCutscenes);
        public MonsterSpawnId[] DefeatedMonsters => Copy(_defeatedMonsters);
        public bool HasOpenedGate(int id) => _openedGates.Contains(id);
        public bool HasDefeatedBoss(int id) => Progress.IsCleared(id);
        public bool HasActiveShrine(int id) => _activeShrines.Contains(id);
        public bool HasDefeatedMonster(MonsterSpawnId id) => _defeatedMonsters.Contains(id);
        public void OpenGate(int id) => _openedGates.Add(id);
        public void MarkBossDefeated(int id) => Progress.Clear(id);
        public void MarkMonsterDefeated(MonsterSpawnId id) => _defeatedMonsters.Add(id);
        public void MarkCutsceneViewed(int id) => _viewedCutscenes.Add(id);
        public void ActivateShrine(int id) { ShrineId = id; _activeShrines.Add(id); }
        public void Travel(int stageId, string anchor, int health, int herbs)
        {
            CurrentStage = stageId; ArrivalAnchor = StageEntrance = anchor; CarriedHealth = health; CarriedHerbs = herbs;
        }
        public string TakeArrival() { string anchor = ArrivalAnchor; ArrivalAnchor = null; return anchor; }
        public void ClearCarriedVitals() { CarriedHealth = null; CarriedHerbs = 0; }
        public void Restore(SaveSnapshot snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            Rewards?.Restore(snapshot.Rewards);
            Upgrades?.Restore(snapshot.Upgrades);
            Galimgil?.Restore(snapshot.Galimgil);
            Executions?.Restore(snapshot.Executions);
            Progress = new StageProgress();
            foreach (int id in snapshot.ClearedStages) Progress.Clear(id);
            Replace(_openedGates, snapshot.OpenedGates);
            Replace(_activeShrines, snapshot.ActiveShrines);
            Replace(_viewedCutscenes, snapshot.ViewedCutscenes);
            Replace(_viewedNotices, snapshot.ViewedNotices);
            _viewedPresentations.Clear();
            Replace(_defeatedMonsters, snapshot.DefeatedMonsters);
            CurrentStage = snapshot.StageId; ShrineId = snapshot.ShrineId;
            ArrivalAnchor = StageEntrance = null; ClearCarriedVitals();
        }
        // 맵 역할(보스방·마을·장부방)은 데이터(StageRoles)로 판단합니다.
        public void RestartAfterDeath(SaveSnapshot lastSaved, StageRoles stages)
        {
            if (stages == null) throw new ArgumentNullException(nameof(stages));
            if (Rewards != null && !Rewards.ApplyDeathLoss()) throw new InvalidOperationException("사망 재화 손실을 적용하지 못했습니다.");
            Executions?.Restore(lastSaved?.Executions ?? new ExecutionRewardSnapshot());
            _defeatedMonsters.Clear();
            if (lastSaved != null) _defeatedMonsters.UnionWith(lastSaved.DefeatedMonsters);
            ClearCarriedVitals();
            // 보스방만 마지막 서낭당, 필드는 죽은 맵에 들어온 입구를 유지합니다.
            if (CurrentStage == 0) CurrentStage = stages.VillageStage;
            if (stages.IsBoss(CurrentStage))
            {
                CurrentStage = CheckpointPassed ? ShrineId : stages.VillageStage;
                ArrivalAnchor = CheckpointPassed ? "Respawn_Seonangdang" : null;
                StageEntrance = null;
            }
            else ArrivalAnchor = StageEntrance;
            // 조사 완료 뒤의 초반 사망은 장부방을 반복하지 않습니다. 후반 서낭당은 우선 유지합니다.
            if (stages.StageAfterLedger.HasValue && Progress.IsCleared(stages.LedgerStage)
                && (stages.IsVillage(CurrentStage) || stages.IsLedger(CurrentStage)))
            {
                CurrentStage = stages.StageAfterLedger.Value;
                ArrivalAnchor = StageEntrance = null;
            }
        }
        private static T[] Copy<T>(HashSet<T> source) { var result = new T[source.Count]; source.CopyTo(result); return result; }
        private static void Replace<T>(HashSet<T> target, IEnumerable<T> source) { target.Clear(); target.UnionWith(source); }
    }
}
