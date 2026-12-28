using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Threading;
using HumanGhost.Gameplay;
using HumanGhost.Gameplay.Adapters;
using Newtonsoft.Json.Linq;

internal static class JsonSaveStoreChecks
{
    public static async Task RunAsync(Action<bool> check)
    {
        string directory = Path.Combine(Path.GetTempPath(), "HumanGhostSaveChecks-" + Guid.NewGuid().ToString("N"));
        var store = new JsonSaveStore(directory, 1);
        SaveSnapshot Snapshot(int x) => new SaveSnapshot(8003, 8001, x, -125, 50, 2,
            new[] { 8001, 8002 }, new[] { 8001 }, new[] { 8101 }, new[] { 18001 }, new[] { 9001 },
            new[] { new MonsterSpawnId(8002, 101, 2) }, new RewardSnapshot(120,
                new System.Collections.Generic.Dictionary<int, int> { [1] = 30, [2] = 7 }),
            new UpgradeSnapshot(2, new System.Collections.Generic.Dictionary<string, int> { ["Crit"] = 1 },
                new System.Collections.Generic.Dictionary<string, int> { ["HERB_HEAL"] = 1 }), new GalimgilSnapshot(1, new[] { 101, 101, 102 }),
            new ExecutionRewardSnapshot(11, new[] { new MonsterSpawnId(8002, 101, 2) }), new[] { 30364, 30365 },
            new[] { 24003 }, new[] { 50003, 50007 });
        try
        {
            check((await store.ReadAsync()).Count == 0 && !Directory.Exists(directory));
            string settings = Path.Combine(directory, "atomic", "settings.json");
            AtomicTextFile.Write(settings, "처음 설정");
            AtomicTextFile.Write(settings, "변경 설정");
            check(File.ReadAllText(settings, Encoding.UTF8) == "변경 설정");
            bool encodingFailed = false;
            try { AtomicTextFile.Write(settings, "\uD800"); } catch (EncoderFallbackException) { encodingFailed = true; }
            check(encodingFailed && File.ReadAllText(settings, Encoding.UTF8) == "변경 설정");
            bool replacementFailed = false;
            using (var locked = new FileStream(settings, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                try { AtomicTextFile.Write(settings, "실패할 설정"); } catch (IOException) { replacementFailed = true; }
            }
            check(replacementFailed && File.ReadAllText(settings, Encoding.UTF8) == "변경 설정"
                && Directory.GetFiles(Path.GetDirectoryName(settings), "*.tmp").Length == 0);

            var session = new SaveSession(SaveBuildMode.Demo, 1, store, () => 1000, Array.Empty<SaveRecord>());
            check(await session.NewGameAsync(Snapshot(100)));
            check(await session.SaveManualAsync(3, false, Snapshot(350)));
            check(session.CurrentSlot == 1 && session.TryContinue(3, out _));
            check(await session.SaveAutomaticAsync(9002, Snapshot(351)));
            check(File.Exists(Path.Combine(directory, "slot-3.json")) && Directory.GetFiles(directory).Length == 2);
            var records = await new JsonSaveStore(directory, 1).ReadAsync();
            var restored = new SaveSession(SaveBuildMode.Demo, 1, store, () => 2000, records);
            check(restored.TryContinue(out var snapshot) && restored.CurrentSlot == 3);
            check(snapshot.PositionX == 351 && snapshot.PositionY == -125 && snapshot.Hp == 50 && snapshot.Herbs == 2);
            check(snapshot.ClearedStages.SequenceEqual(new[] { 8001, 8002 })
                && snapshot.ActiveShrines.Single() == 8001 && snapshot.OpenedGates.Single() == 8101
                && snapshot.ViewedCutscenes.Single() == 18001);
            check(!await restored.SaveAutomaticAsync(9002, Snapshot(999)));
            check(snapshot.DefeatedMonsters.Single().Equals(new MonsterSpawnId(8002, 101, 2)));
            check(snapshot.Rewards.Experience == 120 && snapshot.Rewards.Balances[1] == 30 && snapshot.Rewards.Balances[2] == 7);
            check(snapshot.Galimgil.Claimed == 1 && snapshot.Galimgil.InteractedObjects.SequenceEqual(new[] { 101, 102 }));
            check(snapshot.Executions.Corruption == 11 && snapshot.Executions.Claimed.Single().Equals(new MonsterSpawnId(8002,101,2)));
            check(snapshot.ViewedNotices.SequenceEqual(new[] { 30364, 30365 }));
            check(snapshot.ViewedDialogues.Single() == 24003 && snapshot.ViewedPresentations.SequenceEqual(new[] { 50003, 50007 }));
            check(snapshot.Upgrades.ShrineLevel == 2 && snapshot.Upgrades.ShrineSteps["Crit"] == 1
                && snapshot.Upgrades.TableSteps["HERB_HEAL"] == 1);
            check(records.Single(record => record.Slot == 3).WithExistingGates(_ => false).Snapshot.Rewards.Experience == 120);

            string path = Path.Combine(directory, "slot-3.json");
            string original = File.ReadAllText(path, Encoding.UTF8);
            var oldCurrency = JObject.Parse(original);
            var balances = (JObject)oldCurrency["Snapshot"]["Rewards"]["Balances"];
            balances.Property("1").Replace(new JProperty("6301", 30));
            balances.Property("2").Replace(new JProperty("6302", 7));
            File.WriteAllText(path, oldCurrency.ToString(), new UTF8Encoding(false));
            var migrated = (await store.ReadAsync()).Single(record => record.Slot == 3).Snapshot.Rewards;
            check(migrated.Balances[1] == 30 && migrated.Balances[2] == 7 && !migrated.Balances.ContainsKey(6301));
            check(File.ReadAllText(path, Encoding.UTF8) == oldCurrency.ToString());
            balances["1"] = 30;
            File.WriteAllText(path, oldCurrency.ToString(), new UTF8Encoding(false));
            bool conflict = (await store.ReadAsync()).All(record => record.Slot != 3) && store.ReadFailures.Count == 1;
            check(conflict && File.ReadAllText(path, Encoding.UTF8) == oldCurrency.ToString());
            File.WriteAllText(path, original, new UTF8Encoding(false));
            var legacy = JObject.Parse(original);
            ((JObject)legacy["Snapshot"]).Remove("DefeatedMonsters");
            ((JObject)legacy["Snapshot"]).Remove("Rewards");
            ((JObject)legacy["Snapshot"]).Remove("Upgrades");
            ((JObject)legacy["Snapshot"]).Remove("Galimgil");
            ((JObject)legacy["Snapshot"]).Remove("Executions");
            ((JObject)legacy["Snapshot"]).Remove("ViewedNotices");
            ((JObject)legacy["Snapshot"]).Remove("ViewedDialogues");
            ((JObject)legacy["Snapshot"]).Remove("ViewedPresentations");
            File.WriteAllText(path, legacy.ToString(), new UTF8Encoding(false));
            check((await store.ReadAsync()).Single(record => record.Slot == 3).Snapshot.DefeatedMonsters.Count == 0);
            check((await store.ReadAsync()).Single(record => record.Slot == 3).Snapshot.Rewards.Experience == 0);
            check((await store.ReadAsync()).Single(record => record.Slot == 3).Snapshot.Upgrades.ShrineLevel == 1);
            check((await store.ReadAsync()).Single(record => record.Slot == 3).Snapshot.Galimgil.Claimed == 0);
            check((await store.ReadAsync()).Single(record => record.Slot == 3).Snapshot.Executions.Corruption == 0);
            check((await store.ReadAsync()).Single(record => record.Slot == 3).Snapshot.ViewedNotices.Count == 0);
            var legacyViewed = (await store.ReadAsync()).Single(record => record.Slot == 3).Snapshot;
            check(legacyViewed.ViewedDialogues.Count == 0 && legacyViewed.ViewedPresentations.Count == 0);
            check(File.ReadAllText(path, Encoding.UTF8) == legacy.ToString());
            check((await store.ReadAsync()).Single(record => record.Slot == 3).Snapshot.Executions.Claimed.Count == 0);
            check(File.ReadAllText(path, Encoding.UTF8) == legacy.ToString());
            File.WriteAllText(path, original, new UTF8Encoding(false));
            check(!File.ReadAllBytes(path).Take(3).SequenceEqual(new byte[] { 0xef, 0xbb, 0xbf }));
            File.WriteAllText(Path.Combine(directory, ".save-interrupted.tmp"), "중단된 임시 기록");
            check((await store.ReadAsync()).Count == 2);

            // 같은 읽기 경계에서 형식 오류들을 확인하고, 실패한 파일이 수정되지 않았는지 검사합니다.
            async Task RejectAsync(string damaged)
            {
                File.WriteAllText(path, damaged, new UTF8Encoding(false));
                // 손상 슬롯만 빠지고 나머지 기록은 계속 읽습니다.
                var readable = await store.ReadAsync();
                bool rejected = readable.Count == 1 && readable[0].Slot != 3
                    && store.ReadFailures.Count == 1 && store.ReadFailures[0] is InvalidDataException;
                check(rejected && File.ReadAllText(path, Encoding.UTF8) == damaged);
                File.WriteAllText(path, original, new UTF8Encoding(false));
            }
            await RejectAsync("{");
            foreach (Action<JObject> damage in new Action<JObject>[] {
                document => document.Remove("SaveOrder"),
                document => document["Version"] = 2,
                document => document["Slot"] = 8,
                document => document["Snapshot"]["Hp"] = -1,
                document => document["Snapshot"]["PositionX"] = 1.5,
                document => document["Snapshot"]["Herbs"] = "2",
                document => document["Snapshot"]["UsedSavePoints"] = null,
                document => document["Snapshot"]["DefeatedMonsters"] = null,
                document => document["Snapshot"]["Executions"] = null,
                document => document["Snapshot"]["Executions"]["Corruption"] = -1,
                document => document["Snapshot"]["Executions"]["Claimed"][0]["Sequence"] = 0,
                document => document["Snapshot"]["DefeatedMonsters"][0]["Sequence"] = 0,
                document => document["Snapshot"]["StageId"] = long.MaxValue,
                document => document["Unexpected"] = 1
            })
            {
                var document = JObject.Parse(original);
                damage(document);
                await RejectAsync(document.ToString());
            }
            await RejectAsync(original + "{}");
            await RejectAsync(original.Replace("\"Slot\": 3", "\"Slot\": 3, \"Slot\": 3"));
            File.WriteAllBytes(path, new byte[] { 0xff });
            bool invalidEncoding = (await store.ReadAsync()).Count == 1 && store.ReadFailures.Count == 1;
            check(invalidEncoding && File.ReadAllBytes(path).Single() == 0xff);
            File.WriteAllText(path, original, new UTF8Encoding(true));
            check((await store.ReadAsync()).Count == 2 && store.ReadFailures.Count == 0);

            // 손상된 슬롯에 새로 쓰면 원본을 사본으로 남깁니다. 정상 슬롯을 덮어쓸 때는 사본을 만들지 않습니다.
            string damagedDirectory = Path.Combine(directory, "damaged"), damagedPath = Path.Combine(damagedDirectory, "slot-1.json");
            var damagedStore = new JsonSaveStore(damagedDirectory, 1);
            Directory.CreateDirectory(damagedDirectory);
            File.WriteAllText(damagedPath, "{손상");
            var fresh = new SaveSession(SaveBuildMode.Release, 1, damagedStore, () => 3000, await damagedStore.ReadAsync());
            bool strictDelete = false;
            try { await damagedStore.DeleteLatestAsync(); } catch (InvalidDataException) { strictDelete = true; }
            check(strictDelete && File.ReadAllText(damagedPath) == "{손상");
            check(await fresh.NewGameAsync(Snapshot(1)) && await fresh.SaveAutomaticAsync(9001, Snapshot(2)));
            string[] copies = Directory.GetFiles(damagedDirectory, "damaged-*.json");
            check(copies.Length == 1 && File.ReadAllText(copies[0]) == "{손상");
            check((await damagedStore.ReadAsync()).Single().Snapshot.PositionX == 2 && damagedStore.ReadFailures.Count == 0);

            // 잠긴 파일은 손상이 아니므로 제외하지 않고 전체 실패로 전달합니다.
            if (Environment.OSVersion.Platform == PlatformID.Win32NT)
            {
                bool lockedRead = false;
                using (var locked = new FileStream(damagedPath, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    try { await damagedStore.ReadAsync(); } catch (IOException) { lockedRead = true; }
                }
                check(lockedRead);
            }

            bool incompatible = false;
            try { await store.WriteAsync(new SaveRecord(2, 7, 2000, Snapshot(999))); }
            catch (InvalidDataException) { incompatible = true; }
            check(incompatible && File.ReadAllText(path, Encoding.UTF8) == original);

            if (Environment.OSVersion.Platform == PlatformID.Win32NT)
            {
                bool failed = false;
                using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    try { await restored.SaveAutomaticAsync(9003, Snapshot(999)); }
                    catch (IOException) { failed = true; }
                }
                check(failed && File.ReadAllText(path, Encoding.UTF8) == original && !restored.IsSaving);
                check(await restored.SaveAutomaticAsync(9003, Snapshot(999)));
                check(Directory.GetFiles(directory, ".save-*.tmp").Select(Path.GetFileName)
                    .SequenceEqual(new[] { ".save-interrupted.tmp" }));
            }
            var resetDirectory = Path.Combine(directory, "reset");
            var resetStore = new JsonSaveStore(resetDirectory, 1);
            check(await resetStore.DeleteLatestAsync() == null && !Directory.Exists(resetDirectory));
            await resetStore.WriteAsync(new SaveRecord(1, 3, 1000, Snapshot(10), 99));
            await resetStore.WriteAsync(new SaveRecord(1, 8, 2000, Snapshot(20), 1));
            await resetStore.WriteAsync(new SaveRecord(1, 2, 2000, Snapshot(30), 2));
            string preserved = File.ReadAllText(Path.Combine(resetDirectory, "slot-3.json"));
            File.WriteAllText(Path.Combine(resetDirectory, "settings.json"), "설정 유지");
            using (var cancelled = new CancellationTokenSource())
            {
                cancelled.Cancel();
                bool stopped = false;
                try { await resetStore.DeleteLatestAsync(cancelled.Token); }
                catch (OperationCanceledException) { stopped = true; }
                check(stopped && (await resetStore.ReadAsync()).Count == 3);
            }
            if (Environment.OSVersion.Platform == PlatformID.Win32NT)
            {
                bool denied = false;
                using (var locked = new FileStream(Path.Combine(resetDirectory, "slot-2.json"), FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    try { await resetStore.DeleteLatestAsync(); }
                    catch (IOException) { denied = true; }
                }
                check(denied && (await resetStore.ReadAsync()).Count == 3);
            }
            SaveRecord removed = await resetStore.DeleteLatestAsync();
            check(removed.Slot == 2 && !File.Exists(Path.Combine(resetDirectory, "slot-2.json")));
            check(File.ReadAllText(Path.Combine(resetDirectory, "slot-3.json")) == preserved
                && File.ReadAllText(Path.Combine(resetDirectory, "settings.json")) == "설정 유지");
            check((await resetStore.DeleteLatestAsync()).Slot == 8);
            check((await resetStore.DeleteLatestAsync()).Slot == 3);
            check(await resetStore.DeleteLatestAsync() == null && File.Exists(Path.Combine(resetDirectory, "settings.json")));

            // 저장 칸보다 큰 번호의 파일은 더 최신이거나 손상됐어도 읽기·초기화 대상이 아니며 그대로 남습니다.
            var cappedDirectory = Path.Combine(directory, "capped");
            await new JsonSaveStore(cappedDirectory, 1).WriteAsync(new SaveRecord(1, 3, 1000, Snapshot(10), 1));
            await new JsonSaveStore(cappedDirectory, 1).WriteAsync(new SaveRecord(1, 4, 2000, Snapshot(20), 2));
            File.WriteAllText(Path.Combine(cappedDirectory, "slot-10.json"), "{손상");
            var capped = new JsonSaveStore(cappedDirectory, 1, SaveSession.SlotCount);
            var visible = await capped.ReadAsync();
            check(visible.Single().Slot == 3 && capped.ReadFailures.Count == 0);
            check(new SaveSession(SaveBuildMode.Demo, 1, capped, () => 3000, visible).GetSlots(true).Count == 3);
            check((await capped.DeleteLatestAsync()).Slot == 3 && await capped.DeleteLatestAsync() == null
                && File.Exists(Path.Combine(cappedDirectory, "slot-4.json")) && File.Exists(Path.Combine(cappedDirectory, "slot-10.json")));
        }
        finally
        {
            // 검사에서 직접 만든 임시 폴더만 정리합니다.
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }
}
