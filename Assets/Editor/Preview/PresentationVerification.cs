using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using HumanGhost.Gameplay;
using HumanGhost.Gameplay.Adapters;
using HumanGhost.Gameplay.Presentation;
using HumanGhost.Gameplay.Preview;
using HumanGhost.Editor.Data;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace HumanGhost.EditorTools
{
    // 실제 맵 씬·배포 데이터로 게임 사건이 연출로 이어지는지 플레이 모드에서 확인합니다.
    // 저장은 임시 폴더에만 쓰고 끝나면 지웁니다. 별도 Unity 배치 프로세스에서 -executeMethod로 실행합니다.
    public static class PresentationVerification
    {
        private const string _activeKey = "PresentationVerification.Active";
        private const string _scenePath = "Assets/1.Scene/MapDohwagolTest.unity";
        private const int _timeoutMs = 20000;
        private const int _shrineStage = 8003;
        private const int _unsavedId = 99999;
        private const BindingFlags _flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static int _checks;
        private static readonly List<string> _errors = new List<string>();

        public static void Run()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("연출 검증은 별도 Unity 배치 프로세스에서 실행해 주세요.");
            GameDataAssetBuilder.Refresh();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SessionState.SetBool(_activeKey, true);
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        private static void Resume() => EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(_activeKey, false)) return;
            SessionState.SetBool(_activeKey, false);
            EditorApplication.delayCall += RunAsync;
        };

        private static object Get(object target, string name)
        {
            for (Type type = target.GetType(); type != null; type = type.BaseType)
            {
                FieldInfo field = type.GetField(name, _flags); if (field != null) return field.GetValue(target);
                PropertyInfo property = type.GetProperty(name, _flags); if (property != null) return property.GetValue(target);
            }
            throw new MissingMemberException(target.GetType().Name, name);
        }
        private static void Check(bool result, string message)
        {
            if (!result) throw new InvalidOperationException("PRESENTATION_FAIL: " + message);
            _checks++; Debug.Log("PRESENTATION_PASS: " + message);
        }
        private static async Task Until(Func<bool> done, string what)
        {
            DateTime end = DateTime.UtcNow.AddMilliseconds(_timeoutMs);
            while (!done())
            {
                if (DateTime.UtcNow > end) throw new TimeoutException("PRESENTATION_FAIL: 시간 초과 - " + what);
                await Task.Yield();
            }
        }

        private static GameplayPreview _game;
        private static object Player => Get(_game, "_presentationPlayer");
        private static bool Playing => (bool)Get(Player, "IsPlaying");
        private static bool Locked => (bool)Get(Player, "IsLocked");
        private static string Status => (string)Get(Player, "LastStatus");
        private static PlayerActor Actor => (PlayerActor)Get(_game, "_actor");
        private static BossPoise Boss => ((BossRuntime)Get(_game, "_boss")).Actor;
        private static TextboxScreen Textbox => (TextboxScreen)Get(_game, "_textbox");

        // 방을 새로 읽고 저장 준비까지 끝나기를 기다립니다. 조립자는 씬마다 새로 만들어집니다.
        private static async Task Load()
        {
            GameplayPreview previous = _game;
            EditorSceneManager.LoadSceneInPlayMode(_scenePath, new LoadSceneParameters(LoadSceneMode.Single));
            await Until(Ready(previous), "맵 준비");
        }
        private static Func<bool> Ready(GameplayPreview previous) => () =>
        {
            GameplayPreview found = UnityEngine.Object.FindFirstObjectByType<GameplayPreview>();
            if (found == null || ReferenceEquals(found, previous) || !(bool)Get(found, "_subscribed") || Get(found, "_saveFlow") == null
                || !((SaveGameFlow)Get(found, "_saveFlow")).IsPlayable) return false;
            _game = found; return true;
        };

        private static async Task Finished(string sequence)
        {
            await Until(() => { Check1(Status); return !Playing; }, "시간표 " + sequence + " 끝");
            Check(Status == "시간표 " + sequence + " 완료", "시간표 " + sequence + " 끝까지 재생");
            void Check1(string status) { if (status.StartsWith("재생 실패", StringComparison.Ordinal)) throw new InvalidOperationException("PRESENTATION_FAIL: " + status); }
        }

        // 대기 중인 대사를 닫으며 조건을 기다립니다.
        private static Task ClosingDialogues(Func<bool> done, string what) => Until(() =>
        {
            if (done()) return true;
            if (Textbox.IsOpen) Textbox.TrySkip(SkipScope.Dialogue);
            return false;
        }, what);

        private static async void RunAsync()
        {
            string saves = Path.Combine(Path.GetTempPath(), "HumanGhostPresentation-" + Guid.NewGuid().ToString("N"));
            int exit = 1;
            Application.LogCallback log = (message, trace, type) => { if (type == LogType.Exception || type == LogType.Error) _errors.Add(message); };
            Application.logMessageReceived += log;
            try
            {
                var progress = new GameProgressState();
                GameSaveContext.Set(GameSaveContext.Create(Array.Empty<SaveRecord>(), new JsonSaveStore(saves, 1), 1, id => true, progress: progress));

                await CheckField(progress);
                await CheckBoss(progress);
                await CheckReopened();
                await CheckPurchaseAndDeath();

                Check(_errors.Count == 0, "검증 중 오류 로그 없음: " + string.Join(" | ", _errors.Take(5)));
                Debug.Log("PRESENTATION_COMPLETE: " + _checks);
                exit = 0;
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                try { Debug.Log("PRESENTATION_STATUS: " + Status); } catch (Exception) { }
            }
            finally
            {
                Application.logMessageReceived -= log;
                try { if (Directory.Exists(saves)) Directory.Delete(saves, true); } catch (IOException error) { Debug.LogWarning(error.Message); }
                EditorApplication.Exit(exit);
            }
        }

        // 필드: 착지, 처치, 해체, 사망과 재시작 대기.
        private static async Task CheckField(GameProgressState progress)
        {
            progress.Travel(8002, null, 0, 0);
            progress.ClearCarriedVitals();
            await Load();
            Check(Player != null, "실제 맵에 연출 재생기 연결");

            await ClosingDialogues(() => Actor.NotifyLanded(100000), "착지 가능 상태");
            await Until(() => Status.StartsWith("행 83003", StringComparison.Ordinal), "세게 착지");
            Check(true, "세게 착지 → 83003");

            MonsterRuntime[] monsters = (MonsterRuntime[])Get(_game, "_monsters");
            MonsterRuntime[] targets = monsters.Where(row => row.Actor != null && !row.Actor.IsDead && row.Actor.Definition.Poise > 0).Take(2).ToArray();
            Check(targets.Length == 2, "처치·해체에 쓸 몬스터 2마리");
            targets[0].Actor.ReceiveHit(1000000);
            await Until(() => Status.StartsWith("행 83001", StringComparison.Ordinal) || Status.Contains("50001"), "처치");
            Check(targets[0].Actor.IsDead && !Locked, "처치 → 83001 또는 50001, 조작은 잠그지 않음");
            await Until(() => !Playing, "처치 연출 끝");

            MonsterActor executed = targets[1].Actor;
            executed.ReceiveHit(0, false, 1000000);
            Check(executed.TryBeginExecution() && executed.CompleteExecution(false), "체세를 무너뜨려 해체");
            if (!executed.IsDead) { executed.ReceiveHit(0); Check(false, "해체로 쓰러지지 않는 몬스터입니다: " + executed.Definition.ID); }
            await Until(() => Status.StartsWith("행 83012", StringComparison.Ordinal), "해체");
            Check(true, "잡몹 해체 → 83012");

            GameplayPreview before = _game;
            Actor.ApplyFall(1000000);
            Check(Actor.IsDead, "사망");
            await Until(() => Status.Contains("50007"), "사망 연출");
            Check(Locked && Playing, "사망 → 50007 잠금 연출");
            await Finished("50007");
            Check(!PreviewScreenFade.IsActive, "연출이 끝나기 전에는 재시작 암전이 시작되지 않음");
            await Until(Ready(before), "사망 재시작");
            Check(!Actor.IsDead && progress.HasViewedPresentation(50007), "사망 뒤 다시 시작하고 이미 본 기록은 유지");
        }

        // 보스를 잡기 직전의 저장 기록입니다. 다시 켠 상황 검사에서만 읽습니다.
        private static SaveRecord _beforeKill;

        // 보스방: 첫 만남 전체 → 재입장 짧게 → 2페이즈 → 최후.
        private static async Task CheckBoss(GameProgressState progress)
        {
            progress.Travel(8004, "Spawn_FromHyeopgok", 0, 0);
            progress.ClearCarriedVitals();
            await Load();
            await ClosingDialogues(() => Status.Contains("50003"), "보스 첫 만남");
            Check(Locked && ((GameSpeedController)Get(_game, "_speed")).State.IsPaused, "보스 첫 만남 → 50003, 게임 시간 정지");
            Check(!Textbox.IsOpen, "잠금 연출 위에 대화가 열리지 않음");
            await Finished("50003");
            Check(!(bool)Get(_game, "_presentationLocked"), "끝나면 잠금 해제");

            progress.Travel(8004, "Spawn_FromHyeopgok", 0, 0);
            progress.ClearCarriedVitals();
            await Load();
            await ClosingDialogues(() => Status.Contains("5000"), "보스 다시 만남");
            Check(Status.Contains("50004"), "보스방에 다시 들어오면 짧은 연출 50004: " + Status);
            await Finished("50004");

            BossPoise boss = Boss;
            int half = boss.Definition.HP * 6 / 10;
            await ClosingDialogues(() => boss.ReceiveHit(half, 0), "보스 피격");
            await Until(() => Status.Contains("50005"), "보스 2페이즈");
            Check(Locked && boss.IsTransitioning, "보스 2페이즈 → 50005");
            await Finished("50005");
            Check(boss.IsTransitioning && !Textbox.IsOpen, "2페이즈 대사는 연출이 끝난 뒤");
            await ClosingDialogues(() => !boss.IsTransitioning, "2페이즈 전환 완료");
            Check(!(bool)Get(_game, "_bossPhaseRunning"), "2페이즈 뒤 전투로 복귀");

            await Until(() => new[] { 50003, 50005 }.All(GameSaveContext.Current.Session.CurrentSnapshot.ViewedPresentations.Contains)
                && GameSaveContext.Current.Session.CurrentSnapshot.ViewedDialogues.Contains(24003), "처치 전 본 기록 저장");
            _beforeKill = (await GameSaveContext.Current.Store.ReadAsync()).Single();
            Check(!_beforeKill.Snapshot.ClearedStages.Contains(8004) && _beforeKill.Snapshot.StageId != 8004, "본 기록 저장은 저장 위치와 클리어를 앞당기지 않음");

            await ClosingDialogues(() => boss.ReceiveHit(boss.Health - 1, 1000000) || boss.IsExposed, "보스 체세 무너짐");
            Check(boss.TryBeginExecution(), "보스 해체 시작");
            await Task.Yield(); await Task.Yield();
            Check(boss.CompleteExecution(false) && boss.IsDead, "보스 해체로 처치");
            await Until(() => GameSaveContext.Current.Session.CurrentSnapshot.ClearedStages.Contains(8004), "보스 처치 저장");
            SaveSnapshot killed = (await GameSaveContext.Current.Store.ReadAsync()).Single().Snapshot;
            Check(killed.StageId == 8004 && killed.ClearedStages.Contains(8004) && !killed.UsedSavePoints.Contains(8004), "보스를 잡은 직후 파일에 처치와 자리 저장");
            await Until(() => Status.Contains("50008"), "보스 최후");
            Check(Locked && !Textbox.IsOpen, "보스 최후 → 50008, 처치 대사는 아직 열리지 않음");
            await Finished("50008");
            await Until(() => Textbox.IsOpen, "보스 처치 대사");
            Check(true, "최후 연출 뒤 처치 대사");
            await ClosingDialogues(() => progress.HasViewedDialogue(24004), "처치 대사 끝까지 보기");
            await Until(() => GameSaveContext.Current.Session.CurrentSnapshot.ViewedDialogues.Contains(24004), "본 대사 저장");
        }

        // 강화 구매는 바로 저장되고, 사망하면 저장 뒤에 얻은 재화만 사라집니다.
        private static async Task CheckPurchaseAndDeath()
        {
            GameProgressState progress = GameSaveContext.Current.Progress;
            progress.Travel(_shrineStage, null, 0, 0);
            progress.ClearCarriedVitals();
            await Load();
            Check((Transform)Get(_game, "_savePoint") != null, "서낭당이 있는 맵");
            CurrencyWallet wallet = progress.Rewards.Wallet;
            int level = progress.Upgrades.ShrineLevel;
            Check(wallet.TryAdd(MonsterRewards.SoulCurrencyId, 1000) && progress.Upgrades.BuyShrine("Crit") == UpgradePurchaseResult.Purchased, "강화 구매");
            await Until(() => GameSaveContext.Current.Session.CurrentSnapshot.Upgrades.ShrineLevel == level + 1, "구매 저장");
            int soul = wallet.GetBalance(MonsterRewards.SoulCurrencyId);
            IReadOnlyList<SaveRecord> records = await GameSaveContext.Current.Store.ReadAsync();
            Check(records.Single().Snapshot.Upgrades.ShrineLevel == level + 1 && records.Single().Snapshot.Rewards.Balances[MonsterRewards.SoulCurrencyId] == soul,
                "산 강화와 남은 혼이 파일에 함께 저장");
            Check(wallet.TryAdd(MonsterRewards.SoulCurrencyId, 7) && wallet.TryAdd(MonsterRewards.CoinCurrencyId, 5), "저장 뒤 재화 획득");
            int coin = records.Single().Snapshot.Rewards.Balances[MonsterRewards.CoinCurrencyId];
            // 저장하지 않고 다른 맵으로 가서 진행한 뒤 죽습니다.
            SaveSnapshot saved = GameSaveContext.Current.Session.CurrentSnapshot;
            progress.Travel(8002, null, 0, 0);
            progress.ClearCarriedVitals();
            await Load();
            progress.OpenGate(_unsavedId); progress.Progress.Clear(8002); progress.MarkDialogueViewed(_unsavedId);
            GameplayPreview before = _game;
            await ClosingDialogues(() => { Actor.ApplyFall(1000000); return Actor.IsDead; }, "사망");
            await Until(Ready(before), "구매 뒤 사망 재시작");
            var position = ((PlayerRuntime)Get(_game, "_player")).Position;
            Check((int)Get(_game, "_stageId") == _shrineStage, "다른 맵에서 죽어도 저장한 맵으로 복귀");
            Check(Math.Abs(IntegerPosition.ToData(position.X) - saved.PositionX) <= 5 && Math.Abs(IntegerPosition.ToData(position.Y) - saved.PositionY) <= 5,
                "저장한 자리에서 다시 시작: " + IntegerPosition.ToData(position.X) + "," + IntegerPosition.ToData(position.Y) + " / " + saved.PositionX + "," + saved.PositionY);
            Check(Actor.Health == saved.Hp && Actor.HerbCount == saved.Herbs, "체력과 약초도 저장 값");
            Check(!progress.HasOpenedGate(_unsavedId) && progress.Progress.IsCleared(8002) == saved.ClearedStages.Contains(8002), "저장하지 않은 관문·클리어는 되돌아감");
            Check(progress.HasViewedDialogue(_unsavedId), "이미 본 대사는 유지");
            Check(!GameSaveContext.Current.EntryPending, "복원 요청은 한 번만 소비");
            Check(wallet.GetBalance(MonsterRewards.SoulCurrencyId) == soul && wallet.GetBalance(MonsterRewards.CoinCurrencyId) == coin, "사망하면 혼과 엽전은 마지막 저장 값");
            Check(progress.Upgrades.ShrineLevel == level + 1, "저장된 강화는 사망해도 유지");
        }

        // 게임을 끄고 다시 켠 상황: 파일만 남기고 진행 상태와 세션을 새로 만듭니다.
        private static async Task CheckReopened()
        {
            JsonSaveStore store = GameSaveContext.Current.Store;
            IReadOnlyList<SaveRecord> records = await store.ReadAsync();
            SaveSnapshot saved = records.Single().Snapshot;
            Check(new[] { 24002, 24003, 24004 }.All(saved.ViewedDialogues.Contains) && new[] { 50003, 50005, 50007, 50008 }.All(saved.ViewedPresentations.Contains),
                "본 대사·연출이 파일에 남음");
            var progress = new GameProgressState();
            GameSaveContext.Set(GameSaveContext.Create(records, store, 1, id => true, records.Single(), progress));
            await Load();
            Check(progress.HasViewedDialogue(24002) && progress.HasViewedPresentation(50003), "이어하기에서 본 기록 복원");
            Check((int)Get(_game, "_stageId") == 8004 && !(bool)Get(_game, "_bossActive"), "처치한 뒤 다시 켜면 보스방에서 보스 없이 시작");
            GameplayPreview before = _game;
            await ClosingDialogues(() => { Actor.ApplyFall(1000000); return Actor.IsDead; }, "처치 뒤 사망");
            await Until(Ready(before), "처치 뒤 사망 재시작");
            Check((int)Get(_game, "_stageId") == 8004 && !(bool)Get(_game, "_bossActive") && !Actor.IsDead, "처치한 뒤 죽어도 보스는 다시 나오지 않음");

            // 엔딩은 실제로 시작한 뒤 스킵으로 끝냅니다. 영상 재생 자체는 배치 모드에서 확인하지 않습니다.
            await Until(() => ((DemoEndingFlow)Get(_game, "_ending")).Phase == DemoEndingPhase.Playing, "엔딩 시작");
            int ending = (int)Get(_game, "_endingCutsceneId");
            Check(!GameSaveContext.Current.Session.CurrentSnapshot.ViewedCutscenes.Contains(ending), "엔딩이 끝나기 전에는 기록하지 않음");
            object cutscenes = Get(_game, "_cutscenes");
            cutscenes.GetType().GetMethod("Complete", _flags).Invoke(cutscenes, new object[] { CutsceneEndReason.Skipped });
            await Until(() => GameSaveContext.Current.Session.CurrentSnapshot.ViewedCutscenes.Contains(ending), "엔딩 기록 저장");
            records = await store.ReadAsync();
            Check(records.Single().Snapshot.ViewedCutscenes.Contains(ending), "본 엔딩이 파일에 남음");
            GameSaveContext.Set(GameSaveContext.Create(records, store, 1, id => true, records.Single(), new GameProgressState()));
            await Load();
            Check(((DemoEndingFlow)Get(_game, "_ending")).CanFinish, "엔딩을 본 뒤 다시 켜면 영상 없이 마무리 출구가 열림");

            // 보스를 잡기 전 기록으로 다시 켠 상황입니다.
            progress = new GameProgressState();
            GameSaveContext.Set(GameSaveContext.Create(new[] { _beforeKill }, store, 1, id => true, _beforeKill, progress));
            await Load();
            progress.Travel(8004, "Spawn_FromHyeopgok", 0, 0);
            progress.ClearCarriedVitals();
            await Load();
            await Until(() => Status.Contains("5000"), "다시 켠 뒤 보스 만남");
            Check(Status.Contains("50004"), "다시 켜도 짧은 연출 50004: " + Status);
            await Finished("50004");
            int frame = Time.frameCount;
            await Until(() => Time.frameCount > frame + 30, "대사 대기");
            Check(!Textbox.IsOpen, "한 번만 나오는 등장 대사는 다시 켜도 나오지 않음");
        }
    }
}
