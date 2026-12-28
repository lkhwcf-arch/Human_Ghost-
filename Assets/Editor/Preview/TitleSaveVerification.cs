using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using HumanGhost.Editor.Data;
using HumanGhost.Gameplay;
using HumanGhost.Gameplay.Adapters;
using HumanGhost.Gameplay.Presentation;
using HumanGhost.Gameplay.Preview;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace HumanGhost.EditorTools
{
    // 실제 타이틀 씬에서 저장 칸 선택 → 덮어쓰기 확인 → 게임 진입 → 기준 칸 자동 저장을 플레이 모드로 확인합니다.
    // Run은 저장 폴더 아래 검증 전용 폴더만 쓰고 끝나면 지웁니다. RunRelease는 출시 미리보기로 창만 열고 닫으며 파일을 쓰지 않습니다.
    // 별도 Unity 배치 프로세스에서 -executeMethod로 실행합니다. HG_CAPTURE 환경 변수에 폴더를 주면 화면을 PNG로 남깁니다.
    public static class TitleSaveVerification
    {
        private const string _activeKey = "TitleSaveVerification.Active", _releaseKey = "TitleSaveVerification.Release", _previousKey = "TitleSaveVerification.Previous";
        private const string _folder = "Saves/TitleSaveVerification";
        private const int _timeoutMs = 30000;
        private const BindingFlags _flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static readonly List<string> _errors = new List<string>();
        private static int _checks;
        private static TitleSceneHost _host;
        private static string SavePath => Path.Combine(Application.persistentDataPath, _folder);

        public static void Run() => Begin(false);
        public static void RunRelease() => Begin(true);

        private static void Begin(bool release)
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("타이틀 저장 검증은 별도 Unity 배치 프로세스에서 실행해 주세요.");
            GameDataAssetBuilder.Refresh();
            // 열린 씬 사본의 저장 폴더만 바꿉니다. 씬 파일은 저장하지 않습니다.
            EditorSceneManager.OpenScene("Assets/1.Scene/Title.unity", OpenSceneMode.Single);
            var entry = new SerializedObject(UnityEngine.Object.FindFirstObjectByType<TitleGameEntry>());
            entry.FindProperty("_saveSubdirectory").stringValue = _folder;
            entry.ApplyModifiedPropertiesWithoutUndo();
            // 타이틀이 켜지자마자 저장을 읽으므로 Play 전에 기록을 둡니다.
            if (!release) Seed().GetAwaiter().GetResult();
            SessionState.SetBool(_previousKey, TestFeatureGate.IsReleasePreview);
            TestFeatureGate.SetReleasePreview(release);
            SessionState.SetBool(_releaseKey, release);
            SessionState.SetBool(_activeKey, true);
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        private static void Resume() => EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(_activeKey, false)) return;
            SessionState.SetBool(_activeKey, false);
            RunAsync(SessionState.GetBool(_releaseKey, false));
        };

        private static object Get(object target, string name)
        {
            FieldInfo field = target.GetType().GetField(name, _flags);
            return field != null ? field.GetValue(target) : throw new MissingMemberException(target.GetType().Name, name);
        }
        private static void Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, _flags).Invoke(target, args);
        private static void Check(bool result, string message)
        {
            if (!result) throw new InvalidOperationException("TITLE_SAVE_FAIL: " + message);
            _checks++; Debug.Log("TITLE_SAVE_PASS: " + message);
        }
        private static async Task Until(Func<bool> done, string what)
        {
            DateTime end = DateTime.UtcNow.AddMilliseconds(_timeoutMs);
            while (!done())
            {
                if (DateTime.UtcNow > end) throw new TimeoutException("TITLE_SAVE_FAIL: 시간 초과 - " + what);
                await Task.Yield();
            }
        }

        private static TitleMenu Menu => (TitleMenu)Get(_host, "_menu");
        private static TitleSaveSelection Selection => (TitleSaveSelection)Get(_host, "_saveSelection");
        private static IReadOnlyList<SaveSlotEntry> Slots => (IReadOnlyList<SaveSlotEntry>)Get(Selection, "_slots");
        private static bool Confirming => ((GameObject)Get(Get(Selection, "_screen"), "_confirmation")).activeSelf;
        private static void Choose(TitleAction action) { Menu.SelectItem(action); Call(_host, "OnKeySubmit"); }

        private static async void RunAsync(bool release)
        {
            int exit = 1;
            Application.LogCallback log = (message, trace, type) => { if (type == LogType.Exception || type == LogType.Error) _errors.Add(message); };
            Application.logMessageReceived += log;
            try
            {
                await Until(() => (_host = UnityEngine.Object.FindFirstObjectByType<TitleSceneHost>()) != null && Menu != null, "타이틀 준비");
                Check(UnityEngine.Object.FindFirstObjectByType<TitleSaveSelection>(FindObjectsInactive.Include) != null, "저장 칸 선택 창 존재");
                Check(GameSaveContext.Mode == (release ? SaveBuildMode.Release : SaveBuildMode.Demo), "저장 모드");
                if (!release) Check(Menu.Items.Contains(TitleAction.Continue), "기록이 있으면 이어하기 표시");
                if (Menu.Items.Contains(TitleAction.Continue)) await CheckContinue();
                await CheckNewGame(release);
                Check(_errors.Count == 0, "검증 중 오류 로그 없음: " + string.Join(" | ", _errors.Take(5)));
                Debug.Log("TITLE_SAVE_COMPLETE: " + _checks);
                exit = 0;
            }
            catch (Exception error) { Debug.LogException(error); }
            finally
            {
                Application.logMessageReceived -= log;
                try { if (!release && Directory.Exists(SavePath)) Directory.Delete(SavePath, true); } catch (IOException error) { Debug.LogWarning(error.Message); }
                EditorPrefs.SetBool(TestFeatureGate.ReleasePreviewKey, SessionState.GetBool(_previousKey, false));
                EditorApplication.Exit(exit);
            }
        }

        // 2·3번 칸에 기록을 두고 1번은 비웁니다. 3번이 최신입니다. 빈 칸이 앞에 있어도 고른 칸을 쓰는지 봅니다.
        private static async Task Seed()
        {
            var store = new JsonSaveStore(SavePath, 1, SaveSession.SlotCount);
            SaveSnapshot Snapshot(int hp) => new SaveSnapshot(8001, 0, 125, 0, hp, 2, Array.Empty<int>(), Array.Empty<int>(), Array.Empty<int>(), Array.Empty<int>(), Array.Empty<int>());
            await store.WriteAsync(new SaveRecord(1, 2, 1000, Snapshot(31), 1)).ConfigureAwait(false);
            await store.WriteAsync(new SaveRecord(1, 3, 2000, Snapshot(33), 2)).ConfigureAwait(false);
        }

        private static async Task CheckContinue()
        {
            Choose(TitleAction.Continue);
            Check(Selection.IsOpen && Slots.Count > 0 && Slots.All(slot => slot.Record != null), "이어하기는 기록이 있는 칸 목록을 엶");
            await Capture("continue");
            Call(_host, "OnKeyCancel");
            Check(!Selection.IsOpen && Menu.State == TitleMenuState.Selecting, "목록을 닫으면 메뉴로 복귀");
        }

        private static async Task CheckNewGame(bool release)
        {
            Choose(TitleAction.NewGame);
            Check(Selection.IsOpen && Slots.Count == SaveSession.SlotCount, "새 게임은 저장할 칸 3개를 엶");
            await Capture("newgame");
            if (Slots[0].Record != null)
            {
                Call(_host, "OnKeySubmit");
                Check(Confirming, "기록이 있는 칸은 덮어쓰기 확인");
                await Capture("overwrite");
                Call(_host, "OnKeySubmit");
                Check(!Confirming && Selection.IsOpen, "기본 답(아니오)은 목록으로 복귀");
            }
            if (release) { Call(_host, "OnKeyCancel"); Check(!Selection.IsOpen && Menu.State == TitleMenuState.Selecting, "출시에서도 닫으면 메뉴로 복귀"); return; }

            // 오래된 2번을 골라 바꿉니다. 최신 3번과 빈 칸은 그대로여야 합니다.
            Call(_host, "OnKeyMove", 1);
            Call(_host, "OnKeySubmit");
            Call(_host, "OnKeyMove", 1);
            Call(_host, "OnKeySubmit");
            Check(!Selection.IsOpen, "덮어쓰기를 승인하면 새 게임 시작");
            TitleGameEntry entry = UnityEngine.Object.FindFirstObjectByType<TitleGameEntry>();
            if ((bool)Get(entry, "_introPending")) Call(Get(entry, "_cutscenes"), "Complete", CutsceneEndReason.Skipped);
            GameplayPreview game = null;
            await Until(() => (game = UnityEngine.Object.FindFirstObjectByType<GameplayPreview>()) != null
                && Get(game, "_saveFlow") is SaveGameFlow ready && ready.IsPlayable, "맵 진입");
            SaveSession session = GameSaveContext.Current.Session;
            Check(session.CurrentSlot == 2 && session.GetRecords().Count == 2, "고른 2번 칸에서 시작하고 빈 칸은 유지");
            var store = new JsonSaveStore(SavePath, 1, SaveSession.SlotCount);
            IReadOnlyList<SaveRecord> files = await store.ReadAsync();
            Check(files.Single(record => record.Slot == 2).SavedAtUnixMs > 2000 && files.Single(record => record.Slot == 3).Snapshot.Hp == 33, "2번 파일만 교체");
            var flow = (SaveGameFlow)Get(game, "_saveFlow");
            Check(await flow.SaveManualAsync(1, false) && session.CurrentSlot == 2, "다른 칸에 수동 저장해도 기준 칸 유지");
            Check(await flow.SaveAutomaticAsync(999999) && session.GetRecords()[0].Slot == 2, "자동 저장은 타이틀에서 고른 칸에 기록");
        }

        // 배치 모드에는 화면이 없어 캔버스를 잠시 카메라에 그려 저장합니다.
        private static async Task Capture(string name)
        {
            string folder = Environment.GetEnvironmentVariable("HG_CAPTURE");
            if (string.IsNullOrEmpty(folder)) return;
            Canvas canvas = _host.GetComponentInParent<Canvas>(true) ?? UnityEngine.Object.FindFirstObjectByType<TitleScreen>().GetComponentInParent<Canvas>();
            RenderMode mode = canvas.renderMode; Camera previous = canvas.worldCamera;
            var holder = new GameObject("TitleSaveCapture");
            var target = new RenderTexture(1920, 1080, 24);
            var image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            try
            {
                Camera camera = holder.AddComponent<Camera>();
                camera.targetTexture = target; camera.orthographic = true;
                canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera;
                int frame = Time.frameCount;
                await Until(() => Time.frameCount > frame + 2, "화면 갱신");
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); image.Apply();
                File.WriteAllBytes(Path.Combine(folder, "title-" + name + "-" + GameSaveContext.Mode + ".png"), image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = null;
                canvas.renderMode = mode; canvas.worldCamera = previous;
                UnityEngine.Object.DestroyImmediate(holder); target.Release();
                UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(image);
            }
        }
    }
}
