using System;
using System.Linq;
using System.Threading.Tasks;
using HumanGhost.Gameplay;

internal static class SaveChecks
{
    public static void Run(Action<bool, string> check) => RunAsync(check).GetAwaiter().GetResult();

    private static async Task RunAsync(Action<bool, string> check)
    {
        var store = new SaveTestStore();
        // 안내 확인은 진행 자동 저장과 분리하고 실제 저장점·시각·정렬을 보존합니다.
        var noticeStore = new SaveTestStore();
        var noticeSession = new SaveSession(SaveBuildMode.Demo, 1, noticeStore, () => 1000, Array.Empty<SaveRecord>());
        var noticeSnapshot = new SaveSnapshot(8001, 0, 125, -250, 70, 2,
            Array.Empty<int>(), Array.Empty<int>(), Array.Empty<int>(), Array.Empty<int>(), Array.Empty<int>());
        bool noRestart = false;
        try { noticeSession.GetRestartRecord(new GameProgressState()); } catch (InvalidOperationException) { noRestart = true; }
        check(noRestart, "저장이 없으면 사망 복귀 기록도 없음을 알림");
        await noticeSession.NewGameAsync(noticeSnapshot);
        var beforeNotice = noticeSession.GetRecords()[0];
        await noticeSession.SaveViewedHistoryAsync(new[] { 30364, 30364 }, new[] { 24003 }, new[] { 50003, 50007 }, new[] { 18003 });
        var afterNotice = noticeSession.GetRecords()[0];
        check(afterNotice.Snapshot.ViewedNotices.SequenceEqual(new[] { 30364 }) &&
            afterNotice.Snapshot.PositionX == 125 && afterNotice.Snapshot.Hp == 70 &&
            afterNotice.SavedAtUnixMs == beforeNotice.SavedAtUnixMs && afterNotice.SaveOrder == beforeNotice.SaveOrder,
            "본 기록만 저장하고 진행 위치·체력·시각·정렬 보존");
        check(afterNotice.Snapshot.ViewedDialogues.Single() == 24003 && afterNotice.Snapshot.ViewedPresentations.SequenceEqual(new[] { 50003, 50007 }),
            "본 대사·연출을 안내와 함께 기록");
        check(afterNotice.Snapshot.ViewedCutscenes.Single() == 18003 && afterNotice.Snapshot.ClearedStages.Count == 0, "본 컷씬(엔딩)도 함께 기록하고 클리어는 바꾸지 않음");
        check(await noticeSession.SaveViewedHistoryAsync(new[] { 30364 }, Array.Empty<int>(), new[] { 50003 }, new[] { 18003 }) && ReferenceEquals(afterNotice, noticeSession.GetRecords()[0]),
            "새로 본 것이 없으면 파일을 쓰지 않음");
        var noticeProgress = new GameProgressState(); noticeProgress.Restore(afterNotice.Snapshot);
        check(noticeProgress.HasViewedNotice(30364), "재실행·진행 복원 뒤 첫 안내 중복 차단");
        check(noticeProgress.HasViewedDialogue(24003) && noticeProgress.HasViewedPresentation(50007), "재실행 뒤 본 대사·연출 유지");
        int historyChanges = 0;
        Action countHistory = () => historyChanges++;
        noticeProgress.ViewedHistoryChanged += countHistory;
        noticeProgress.MarkDialogueViewed(24003); noticeProgress.MarkPresentationViewed(50003); noticeProgress.MarkCutsceneViewed(18003);
        check(historyChanges == 0, "이미 본 ID는 저장을 다시 요청하지 않음");
        noticeProgress.MarkDialogueViewed(24004); noticeProgress.MarkPresentationViewed(50008); noticeProgress.MarkNoticeViewed(30365); noticeProgress.MarkCutsceneViewed(18001);
        noticeProgress.Restore(afterNotice.Snapshot);
        noticeProgress.ViewedHistoryChanged -= countHistory;
        check(historyChanges == 4 && !noticeProgress.HasViewedDialogue(24004), "새로 본 것만 한 번씩 알리고 복원은 알리지 않으며 기록을 되돌림");
        noticeStore.Fail = true;
        try { await noticeSession.SaveViewedHistoryAsync(new[] { 30365 }, Array.Empty<int>(), Array.Empty<int>(), Array.Empty<int>()); } catch (InvalidOperationException) { }
        check(ReferenceEquals(afterNotice, noticeSession.GetRecords()[0]) && !noticeSession.IsSaving,
            "안내 기록 실패 시 기존 저장 보존·잠금 해제");
        check(afterNotice.WithExistingGates(_ => false).Snapshot.ViewedNotices.Single() == 30364,
            "저장 사본·관문 정리에서도 안내 이력 유지");
        check(afterNotice.WithExistingGates(_ => false).Snapshot.ViewedDialogues.Single() == 24003
            && afterNotice.WithExistingGates(_ => false).Snapshot.ViewedPresentations.Count == 2, "저장 사본·관문 정리에서도 본 대사·연출 유지");
        long time = 1000;
        SaveSession Create(SaveBuildMode mode, params SaveRecord[] records) =>
            new SaveSession(mode, 1, store, () => ++time, records);
        SaveSnapshot Snapshot(int x = 125) => new SaveSnapshot(8001, 0, x, -250, 70, 2,
            new[] { 8001 }, Array.Empty<int>(), Array.Empty<int>(), Array.Empty<int>(), new[] { 9001 });
        var session = Create(SaveBuildMode.Demo);
        int events = 0;
        session.Saved += (record, kind) => events++;
        check(!session.TryContinue(out _), "기록 없이 이어하기 불가");
        check(await session.NewGameAsync(Snapshot()), "새 게임 즉시 초기 기록 저장");
        check(session.CurrentSlot == 1 && session.GetRecords()[0].Snapshot.UsedSavePoints.Count == 0,
            "새 게임은 첫 빈 슬롯을 사용하고 자동 저장 지점 이력 초기화");
        check(session.TryContinue(out var restored) && restored.PositionX == 125 && restored.PositionY == -250
            && restored.Hp == 70 && restored.Herbs == 2, "이어하기는 저장 당시 위치와 자원 반환");
        check(await session.SaveManualAsync(3, false, Snapshot(777)) && session.CurrentSlot == 1
            && session.GetRecords()[0].Slot == 3, "수동 저장은 선택한 슬롯에 남기고 타이틀에서 고른 기준 슬롯은 유지");
        check(!await session.SaveManualAsync(3, false, Snapshot()), "기존 슬롯은 덮어쓰기 승인 필요");
        check(await session.SaveAutomaticAsync(9001, Snapshot()) && session.GetRecords()[0].Slot == 1, "자동 저장은 수동 저장 뒤에도 기준 슬롯에 기록");
        check(!await session.SaveAutomaticAsync(9001, Snapshot()) && session.GetRecords().Count == 2,
            "자동 저장은 현재 슬롯만 갱신하고 지점 재방문 무시");
        var kills = new[] { new MonsterSpawnId(8002, 101, 1), new MonsterSpawnId(8002, 101, 2) };
        var killedSnapshot = new SaveSnapshot(8002, 8002, 10, 20, 70, 2, Array.Empty<int>(), new[] { 8002 },
            Array.Empty<int>(), Array.Empty<int>(), Array.Empty<int>(), kills);
        kills[0] = new MonsterSpawnId(8003, 101, 1);
        check(killedSnapshot.DefeatedMonsters[0].Equals(new MonsterSpawnId(8002, 101, 1)),
            "처치 스냅샷은 원본 목록을 복사하고 맵·배치·개체 순번을 구분");
        check(await session.SaveAutomaticAsync(9001, killedSnapshot, true)
            && session.CurrentSnapshot.DefeatedMonsters.Count == 2 && session.GetRecords().Count == 2,
            "명시적인 서낭당 휴식은 같은 현재 슬롯에 반복 저장하고 처치 기록 보존");
        check(await session.SaveProgressAsync(killedSnapshot) && session.CurrentSlot == 1 && session.GetRecords().Count == 2
            && session.CurrentSnapshot.UsedSavePoints.SequenceEqual(new[] { 9001 }), "구매·보스 처치 저장은 현재 칸만 갱신하고 저장 지점 이력은 유지");
        check(!await Create(SaveBuildMode.Demo).SaveProgressAsync(killedSnapshot), "현재 칸이 없으면 결과를 저장하지 않음");
        var reloaded = Create(SaveBuildMode.Demo, session.GetRecords().ToArray());
        check(reloaded.TryContinue(out _) && reloaded.CurrentSlot == 1
            && !await reloaded.SaveAutomaticAsync(9001, Snapshot()), "재실행 후에도 자동 저장 지점 이력 유지");
        check(await reloaded.SaveManualAsync(2, false, Snapshot())
            && await reloaded.SaveAutomaticAsync(9002, Snapshot()), "수동 저장 뒤에도 기준 슬롯의 지점 이력 유지");
        check(reloaded.GetRecords()[0].Snapshot.UsedSavePoints.SequenceEqual(new[] { 9001, 9002 }),
            "저장 성공 이력만 누적");

        var before = session.GetRecords()[0];
        store.Fail = true;
        try { await session.SaveAutomaticAsync(9003, Snapshot()); }
        catch (InvalidOperationException) { }
        check(!session.IsSaving && ReferenceEquals(before, session.GetRecords()[0]) && events == 5,
            "기록 실패는 기존 슬롯과 성공 이벤트를 변경하지 않음");
        store.Fail = false;
        check(await session.SaveAutomaticAsync(9003, Snapshot()), "실패한 자동 저장 지점 재시도 가능");

        store.Pending = new TaskCompletionSource<bool>();
        Task<bool> pending = session.SaveAutomaticAsync(9004, Snapshot());
        check(session.IsSaving && !await session.SaveAutomaticAsync(9004, Snapshot())
            && !await session.SaveManualAsync(2, false, Snapshot()) && !await session.NewGameAsync(Snapshot())
            && !session.TryContinue(out _), "기록 중 모든 저장과 이어하기 중복 실행 차단");
        store.Pending.SetResult(true);
        check(await pending && !session.IsSaving, "비동기 기록 완료 후 요청 잠금 해제");
        store.Pending = null;

        var full = Create(SaveBuildMode.Demo, Enumerable.Range(1, 3)
            .Select(slot => new SaveRecord(1, slot, slot * 10, Snapshot())).ToArray());
        check(await full.NewGameAsync(Snapshot()) && full.CurrentSlot == 1 && full.GetRecords().Count == 3,
            "새 게임에서 가득 찬 슬롯은 가장 오래된 기록 교체");
        check(await full.SaveManualAsync(2, true, Snapshot()) && full.GetRecords()[0].Slot == 2,
            "수동 덮어쓰기는 지정 슬롯만 교체하고 최신 날짜순 정렬");

        var release = Create(SaveBuildMode.Release);
        check(release.Capacity == SaveSession.SlotCount && SaveSession.SlotCount == 3 && !release.ManualSaveEnabled && await release.NewGameAsync(Snapshot()),
            "출시도 시험과 같은 3칸을 쓰고 수동 저장만 제외");
        check(!await release.SaveManualAsync(1, true, Snapshot()) && await release.SaveAutomaticAsync(9001, Snapshot())
            && release.GetRecords().Count == 1, "출시 정책은 수동 저장 요청을 거부하고 자동 저장만 허용");

        check(await release.NewGameAsync(Snapshot()) && release.CurrentSlot == 2 && release.GetRecords().Count == 2,
            "출시도 새 게임은 빈 칸에 저장하고 기존 기록 유지");
        // 앞에 빈 칸이 있고 더 오래된 기록이 있어도 타이틀에서 고른 칸이 바뀌고 자동 저장도 그 칸에 이어져야 합니다.
        var chosen = Create(SaveBuildMode.Release, new[] { 2, 3 }.Select(slot => new SaveRecord(1, slot, slot * 10, Snapshot(slot))).ToArray());
        check(await chosen.NewGameAsync(Snapshot(900), 3) && chosen.CurrentSlot == 3 && chosen.GetRecords().Count == 2
            && chosen.GetRecords().Single(record => record.Slot == 2).Snapshot.PositionX == 2, "새 게임은 고른 기록의 칸만 교체");
        check(await chosen.SaveAutomaticAsync(9001, Snapshot(901)) && chosen.CurrentSlot == 3 && chosen.GetRecords().Count == 2
            && chosen.GetRecords()[0].Slot == 3, "자동 저장은 고른 칸에 계속");
        bool rejected = false;
        try { await chosen.NewGameAsync(Snapshot(), SaveSession.SlotCount + 1); }
        catch (ArgumentOutOfRangeException) { rejected = true; }
        check(rejected && chosen.CurrentSlot == 3, "범위를 벗어난 새 게임 칸 거부");

        var observed = Create(SaveBuildMode.Demo);
        observed.Saved += (record, kind) => throw new ApplicationException("표시 소비자 검사 오류");
        try { await observed.NewGameAsync(Snapshot()); }
        catch (ApplicationException) { }
        check(observed.GetRecords().Count == 1 && !observed.IsSaving, "성공 소비자 오류와 저장 실패 경계 분리");

        var sameTime = new SaveSession(SaveBuildMode.Demo, 1, store, () => 2000, Array.Empty<SaveRecord>());
        await sameTime.NewGameAsync(Snapshot());
        await sameTime.SaveManualAsync(3, false, Snapshot(900));
        check(sameTime.TryContinue(out var latest) && latest.PositionX == 900,
            "같은 밀리초에 기록해도 기록 순서로 최신 슬롯 구분");
        check(sameTime.TryContinue(1, out var selected) && selected.PositionX == 125 && sameTime.CurrentSlot == 1,
            "목록 표시 순서와 무관하게 선택한 내부 슬롯으로 이어하기");
        check(!sameTime.TryContinue(2, out _) && sameTime.CurrentSlot == 1,
            "없는 슬롯 선택은 현재 플레이 슬롯을 변경하지 않음");
    }

}

// 슬롯 검사와 복원 흐름 검사가 같은 저장 실패·대기 구현을 사용합니다.
internal sealed class SaveTestStore : ISaveStore
{
    public bool Fail { get; set; }
    public TaskCompletionSource<bool> Pending { get; set; }

    public Task WriteAsync(SaveRecord record)
    {
        if (Fail) throw new InvalidOperationException("검사용 저장 실패");
        return Pending?.Task ?? Task.CompletedTask;
    }
}
