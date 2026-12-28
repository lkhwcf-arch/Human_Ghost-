using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace HumanGhost.Gameplay
{
    public enum SaveBuildMode { Demo, Release }
    public enum SaveKind { NewGame, Manual, Automatic, ViewedHistory }

    // 구현체는 임시 파일 기록 후 교체하며, 실패 시 기존 슬롯을 보존해야 합니다.
    public interface ISaveStore
    {
        Task WriteAsync(SaveRecord record);
    }

    // 조립자가 읽어 온 기록·시계·저장소를 주입합니다. 한 실행 흐름에서 호출하며 파일·입력·화면을 소유하지 않습니다.
    public sealed class SaveSession
    {
        private readonly ISaveStore _store;
        private readonly Func<long> _utcNowMs;
        private readonly Dictionary<int, SaveRecord> _records;
        private readonly HashSet<int> _usedSavePoints = new HashSet<int>();
        private readonly SaveBuildMode _mode;
        private readonly int _version;
        private long _saveOrder;

        // 저장 칸 수입니다. 시험·출시가 같고, 저장소도 같은 값으로 읽을 슬롯 범위를 정합니다.
        public const int SlotCount = 3;
        public int Capacity => SlotCount;
        public bool ManualSaveEnabled => _mode == SaveBuildMode.Demo;
        public int? CurrentSlot { get; private set; }
        public SaveSnapshot CurrentSnapshot => CurrentSlot.HasValue && _records.TryGetValue(CurrentSlot.Value, out SaveRecord record)
            ? record.Snapshot : null;
        public bool IsSaving { get; private set; }
        public Task PendingWrite { get; private set; } = Task.CompletedTask;
        public event Action<SaveRecord, SaveKind> Saved;

        public SaveSession(SaveBuildMode mode, int version, ISaveStore store, Func<long> utcNowMs,
            IEnumerable<SaveRecord> records)
        {
            if (!Enum.IsDefined(typeof(SaveBuildMode), mode) || version <= 0)
                throw new ArgumentOutOfRangeException(nameof(mode), "저장 빌드 정책과 버전을 확인하세요.");
            _mode = mode;
            _version = version;
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _utcNowMs = utcNowMs ?? throw new ArgumentNullException(nameof(utcNowMs));
            _records = (records ?? throw new ArgumentNullException(nameof(records))).ToDictionary(record => record.Slot);
            if (_records.Values.Any(record => record.Slot > Capacity || record.Version != version))
                throw new ArgumentException("불러온 기록의 슬롯 범위 또는 버전이 맞지 않습니다.", nameof(records));
            _saveOrder = _records.Values.Select(record => record.SaveOrder).DefaultIfEmpty(0).Max();
        }

        // 기록이 있는 슬롯만 날짜 내림차순으로 반환합니다. 화면은 Capacity를 사용해 빈 슬롯도 표시합니다.
        public IReadOnlyList<SaveRecord> GetRecords() => SaveRecord.LatestFirst(_records.Values);

        public IReadOnlyList<SaveSlotEntry> GetSlots(bool includeEmpty)
        {
            var slots = GetRecords().Select(record => new SaveSlotEntry(record.Slot, record)).ToList();
            if (includeEmpty)
                slots.AddRange(Enumerable.Range(1, Capacity).Where(slot => !_records.ContainsKey(slot))
                    .Select(slot => new SaveSlotEntry(slot, null)));
            return slots.AsReadOnly();
        }

        public bool TryContinue(out SaveSnapshot snapshot)
        {
            snapshot = null;
            if (IsSaving || _records.Count == 0) return false;
            return TryContinue(GetRecords()[0].Slot, out snapshot);
        }

        // 테스트 화면에서 선택한 내부 슬롯을 사용합니다. 화면 정렬 순번을 슬롯 ID로 쓰지 않습니다.
        public bool TryContinue(int slot, out SaveSnapshot snapshot)
        {
            snapshot = null;
            if (IsSaving || !_records.TryGetValue(slot, out SaveRecord record)) return false;
            SetCurrent(record);
            snapshot = record.Snapshot;
            return true;
        }

        // 사망 뒤 이어하기에 쓸 현재 칸의 마지막 저장입니다. 이미 본 안내·대사·연출·컷씬만 더하고, 파일과 현재 기록은 바꾸지 않습니다.
        public SaveRecord GetRestartRecord(GameProgressState progress)
        {
            if (progress == null) throw new ArgumentNullException(nameof(progress));
            if (CurrentSnapshot == null) throw new InvalidOperationException("사망 뒤 돌아갈 저장 기록이 없습니다.");
            SaveRecord current = _records[CurrentSlot.Value];
            return new SaveRecord(current.Version, current.Slot, current.SavedAtUnixMs,
                current.Snapshot.WithViewed(progress.ViewedNotices, progress.ViewedDialogues, progress.ViewedPresentations, progress.ViewedCutscenes), current.SaveOrder);
        }

        // chosenSlot은 타이틀에서 고른 칸이며 덮어쓰기 확인을 마친 값입니다. 화면 없이 시작할 때만 비워 두고 빈 칸, 없으면 가장 오래된 칸을 씁니다.
        public Task<bool> NewGameAsync(SaveSnapshot initial, int? chosenSlot = null)
        {
            if (IsSaving) return Task.FromResult(false);
            if (chosenSlot < 1 || chosenSlot > Capacity) throw new ArgumentOutOfRangeException(nameof(chosenSlot), "저장 슬롯 범위를 확인하세요.");
            int slot = chosenSlot ?? Enumerable.Range(1, Capacity).FirstOrDefault(index => !_records.ContainsKey(index));
            if (slot == 0) slot = GetRecords().Last().Slot;
            return WriteAsync(slot, initial.WithSavePoints(Array.Empty<int>()), SaveKind.NewGame);
        }

        // 덮어쓰기 확인은 화면에서 받고, 승인된 요청만 전달합니다. 빈 슬롯도 자동 선택하지 않습니다.
        public Task<bool> SaveManualAsync(int slot, bool overwriteConfirmed, SaveSnapshot snapshot)
        {
            if (!ManualSaveEnabled || IsSaving || !CurrentSlot.HasValue) return Task.FromResult(false);
            if (slot < 1 || slot > Capacity) throw new ArgumentOutOfRangeException(nameof(slot), "저장 슬롯 범위를 확인하세요.");
            if (_records.ContainsKey(slot) && !overwriteConfirmed) return Task.FromResult(false);
            return WriteAsync(slot, snapshot.WithSavePoints(_usedSavePoints), SaveKind.Manual);
        }

        public Task<bool> SaveAutomaticAsync(int savePointId, SaveSnapshot snapshot, bool repeat = false)
        {
            if (savePointId <= 0) throw new ArgumentOutOfRangeException(nameof(savePointId), "자동 저장 지점 식별자가 필요합니다.");
            if (IsSaving || !CurrentSlot.HasValue || (!repeat && _usedSavePoints.Contains(savePointId))) return Task.FromResult(false);
            return WriteAsync(CurrentSlot.Value, snapshot.WithSavePoints(_usedSavePoints.Concat(new[] { savePointId })), SaveKind.Automatic);
        }

        // 저장 지점과 상관없이 확정된 결과(강화 구매·보스 처치)를 현재 칸에 남깁니다. 저장 지점 사용 이력은 바꾸지 않습니다.
        public Task<bool> SaveProgressAsync(SaveSnapshot snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            if (IsSaving || !CurrentSlot.HasValue) return Task.FromResult(false);
            return WriteAsync(CurrentSlot.Value, snapshot.WithSavePoints(_usedSavePoints), SaveKind.Automatic);
        }

        private Task<bool> WriteAsync(int slot, SaveSnapshot snapshot, SaveKind kind)
        {
            Task<bool> operation = WriteCoreAsync(slot, snapshot, kind);
            PendingWrite = operation;
            return operation;
        }

        // 본 기록(안내·대사·연출·컷씬)만 기록합니다. 체크포인트·위치·재화·저장 시각/정렬은 앞으로 당기지 않습니다.
        public Task<bool> SaveViewedHistoryAsync(IEnumerable<int> notices, IEnumerable<int> dialogues, IEnumerable<int> presentations, IEnumerable<int> cutscenes)
        {
            if (notices == null || dialogues == null || presentations == null || cutscenes == null) throw new ArgumentNullException(nameof(notices), "본 기록 목록 네 개가 필요합니다.");
            if (IsSaving || CurrentSnapshot == null) return Task.FromResult(false);
            SaveRecord previous = _records[CurrentSlot.Value];
            SaveSnapshot snapshot = previous.Snapshot.WithViewed(notices, dialogues, presentations, cutscenes);
            if (ReferenceEquals(snapshot, previous.Snapshot)) return Task.FromResult(true);
            Task<bool> operation = WriteViewedHistoryAsync(previous, snapshot);
            PendingWrite = operation;
            return operation;
        }

        private async Task<bool> WriteViewedHistoryAsync(SaveRecord previous, SaveSnapshot snapshot)
        {
            IsSaving = true;
            try
            {
                var record = new SaveRecord(previous.Version, previous.Slot, previous.SavedAtUnixMs, snapshot, previous.SaveOrder);
                await _store.WriteAsync(record);
                _records[record.Slot] = record;
                Saved?.Invoke(record, SaveKind.ViewedHistory);
                return true;
            }
            finally { IsSaving = false; }
        }

        private async Task<bool> WriteCoreAsync(int slot, SaveSnapshot snapshot, SaveKind kind)
        {
            IsSaving = true;
            try
            {
                var record = new SaveRecord(_version, slot, _utcNowMs(), snapshot, checked(_saveOrder + 1));
                await _store.WriteAsync(record);
                _records[slot] = record;
                _saveOrder = record.SaveOrder;
                // 자동 저장은 타이틀에서 고른 칸(새 게임·이어하기)에 계속합니다. 수동 저장은 다른 칸에 사본만 남기고 기준 칸을 옮기지 않습니다.
                if (kind != SaveKind.Manual) SetCurrent(record);
                // 저장 성공과 소비자 오류는 구분합니다. 소비자 예외가 발생해도 성공한 기록을 되돌리지 않습니다.
                Saved?.Invoke(record, kind);
                return true;
            }
            finally { IsSaving = false; }
        }

        private void SetCurrent(SaveRecord record)
        {
            CurrentSlot = record.Slot;
            _usedSavePoints.Clear();
            _usedSavePoints.UnionWith(record.Snapshot.UsedSavePoints);
        }
    }
}
