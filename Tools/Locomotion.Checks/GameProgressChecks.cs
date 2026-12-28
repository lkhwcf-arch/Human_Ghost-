using System;
using HumanGhost.Gameplay;

internal static class GameProgressChecks
{
    public static void Run(Action<bool, string> check)
    {
        var first = new GameProgressState();
        var second = new GameProgressState();
        var id = new MonsterSpawnId(8002, 101, 1);
        first.OpenGate(8101); first.MarkMonsterDefeated(id); first.ActivateShrine(8002); first.MarkCutsceneViewed(18001);
        check(!second.HasOpenedGate(8101) && !second.HasDefeatedMonster(id) && second.ShrineId == 0, "새 게임의 진행 상태는 다른 세션과 분리");
        int[] gates = first.OpenedGates; gates[0] = 9999;
        check(first.HasOpenedGate(8101) && !first.HasOpenedGate(9999), "조회 사본으로 원본 진행 목록을 변경할 수 없음");
        first.Travel(8003, "Arrival_Test", 70, 2);
        check(first.CurrentStage == 8003 && first.TakeArrival() == "Arrival_Test" && first.TakeArrival() == null
            && first.CarriedHealth == 70, "이동 상태 전달과 도착 요청 한 번 소비");
        first.ClearCarriedVitals();
        check(first.CarriedHealth == null && first.CarriedHerbs == 0, "전달한 자원은 소비 후 정리");
        var saved = new SaveSnapshot(8002, 8002, 0, 0, 100, 2, new[] { 8001, 8004 }, new[] { 8002 },
            new[] { 8101 }, new[] { 18001 }, Array.Empty<int>(), new[] { id });
        second.Restore(saved);
        check(second.HasDefeatedMonster(id) && second.HasDefeatedBoss(8004) && second.Progress.IsCleared(8001)
            && second.HasActiveShrine(8002), "저장 진행 상태 복원");
        // 맵 역할은 데이터(Stage.Role)가 정합니다. 맵 ID를 바꿔도 같은 규칙이 적용됩니다(조건 규칙 감사 3.8).
        StageRoles stages = TestDefinitions.Stages();
        check(stages.VillageStage == 8001 && stages.LedgerStage == 8005 && stages.FirstBossStage == 8004
            && stages.IsBoss(8004) && stages.IsField(8003) && !stages.IsField(8005) && !stages.IsBoss(9999), "Stage.Role로 마을·장부방·보스방·일반 맵 판정");
        var moved = new StageRoles(new[] { TestDefinitions.StageRow(7001, 7002, "VILLAGE"), TestDefinitions.StageRow(7002, null, "FIELD"),
            TestDefinitions.StageRow(7003, null, "LEDGER"), TestDefinitions.StageRow(7009, null, "BOSS"), TestDefinitions.StageRow(7010, null, "BOSS") });
        check(moved.VillageStage == 7001 && moved.FirstBossStage == 7009 && moved.IsBoss(7010), "맵 ID를 바꾸거나 보스방을 늘려도 코드 수정 없이 역할로 판정");
        bool noVillage = false;
        try { new StageRoles(new[] { TestDefinitions.StageRow(8005, null, "LEDGER"), TestDefinitions.StageRow(8004, null, "BOSS") }); }
        catch (InvalidOperationException) { noVillage = true; }
        check(noVillage, "VILLAGE 역할 맵이 없으면 조립 실패");
    }
}
