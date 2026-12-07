#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using HumanGhost.Data.Definitions;
using HumanGhost.Data.Infrastructure;
using HumanGhost.Data.Storage;
using HumanGhost.Gameplay.Adapters;
using UnityEngine;

namespace HumanGhost.Gameplay.Preview
{
    // 편집기 Play 전용 QA 진입점입니다(편집 상태 검사 PreviewInstallerVerification.Run과 별개).
    // 실제 씬의 조립자·설치자 상태를 읽기만 하고, 저장은 UseIsolatedSaves로 지정한 격리 폴더에만 씁니다. 설정 파일은 쓰지 않습니다.
    public static class PreviewInstallerPlayQa
    {
        private const BindingFlags _flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        private static object Field(object target, string name) => target?.GetType().GetField(name, _flags)?.GetValue(target);
        private static int Count(object target, string eventName) => (Field(target, eventName) as Delegate)?.GetInvocationList().Length ?? 0;
        private static GameplayPreview Find() => UnityEngine.Object.FindAnyObjectByType<GameplayPreview>();

        // 맵 씬을 직접 불러오기 전에 호출합니다. 실제 저장 폴더(persistentDataPath 아래)는 거부합니다.
        // 타이틀 메뉴로 진입하면 타이틀이 자기 저장소로 덮어쓰므로, 이 함수 뒤에는 SceneManager.LoadScene으로 맵을 엽니다.
        public static string UseIsolatedSaves(string directory)
        {
            if (!Application.isPlaying) throw new InvalidOperationException("Play 중에 호출해 주세요.");
            string path = Path.GetFullPath(directory);
            string saves = Path.GetFullPath(Application.persistentDataPath);
            if (path.StartsWith(saves, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("격리 저장 폴더는 게임 저장 경로 밖이어야 합니다: " + path);
            var data = UnityEngine.Object.FindAnyObjectByType<GameDataInitializer>();
            if (data == null || data.Data == null) throw new InvalidOperationException("데이터가 준비된 씬(예: Title)에서 호출해 주세요.");
            var gates = data.Data.GetTable<GateConfig>();
            var store = new JsonSaveStore(path, 1);
            GameSaveContext.Set(GameSaveContext.Create(Array.Empty<SaveRecord>(), store, 1, id => gates.TryGet(id, out _)));
            return "격리 저장소 연결: " + path;
        }

        public static void SetEnabled(bool enabled)
        {
            GameplayPreview preview = Find();
            if (preview == null) throw new InvalidOperationException("GameplayPreview가 없습니다.");
            preview.enabled = enabled;
        }

        // 끄고 켠 직후의 구독 수를 비교합니다. 막대·더미 파괴는 프레임 끝이라 남은 객체 확인은 다음 프레임에 Capture로 합니다.
        public static string Reenable()
        {
            string before = Capture();
            SetEnabled(false);
            SetEnabled(true);
            return "[재연결 전]\n" + before + "\n[재연결 직후]\n" + Capture();
        }

        public static string Capture()
        {
            GameplayPreview preview = Find();
            if (preview == null) return "GameplayPreview 없음";
            var report = new StringBuilder();
            report.AppendLine("frame=" + Time.frameCount + " scene=" + preview.gameObject.scene.name + " enabled=" + preview.isActiveAndEnabled +
                " ready=" + preview.IsReady + " stage=" + Field(preview, "_stageId"));
            report.AppendLine("installers input=" + State(preview, "_playerInput") + " combat=" + State(preview, "_combatFeedback") +
                " enemy=" + State(preview, "_enemyView") + " tests=" + State(preview, "_editorTests"));
            object input = Field(preview, "_input");
            report.AppendLine("input JumpAccepted=" + Count(input, "JumpAccepted") + " JumpRejected=" + Count(input, "JumpRejected") +
                " InteractPressed=" + Count(input, "InteractPressed") + " VerticalPressed=" + Count(input, "VerticalPressed") +
                " locked=" + Field(input, "_locked") + " dropThrough=" + (input?.GetType().GetProperty("TryDropThrough", _flags)?.GetValue(input) != null));
            PlayerActor actor = preview.Player != null ? preview.Player.Actor : null;
            report.AppendLine("actor RollRequested=" + Count(actor, "RollRequested") + " SkillStarted=" + Count(actor, "SkillStarted") +
                " ParrySucceeded=" + Count(actor, "ParrySucceeded") + " HealthChanged=" + Count(actor, "HealthChanged"));
            if (preview.Player != null)
            {
                var receivers = preview.Player.GetComponents<PlayerAnimationAudio>();
                report.AppendLine("playerAudio receivers=" + receivers.Length + " connected=" + receivers.Count(receiver => Field(receiver, "_play") != null) +
                    " footstep=" + Count(Field(preview, "_playerSprite"), "Footstep"));
            }
            if (preview.Boss != null && preview.Boss.Combat != null)
                report.AppendLine("boss PatternStarted=" + Count(preview.Boss.Combat, "PatternStarted") + " AirborneChanged=" + Count(preview.Boss.Combat, "AirborneChanged"));
            var drivers = Field(preview, "_monsterDrivers") as Array ?? Array.Empty<object>();
            int dodged = 0, released = 0;
            foreach (object driver in drivers) { dodged += Count(driver, "PlayerDodged"); released += Count(driver, "ProjectileReleased"); }
            report.AppendLine("drivers=" + drivers.Length + " PlayerDodged=" + dodged + " ProjectileReleased=" + released);
            var monsters = Field(preview, "_monsters") as MonsterRuntime[] ?? Array.Empty<MonsterRuntime>();
            int enabledViews = 0, allViews = 0;
            foreach (MonsterRuntime monster in monsters)
            {
                if (monster == null) continue;
                var views = monster.GetComponents<MonsterPoiseView>();
                allViews += views.Length; enabledViews += views.Count(view => view.enabled);
            }
            var transforms = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            report.AppendLine("monsters=" + monsters.Length + " poiseViews(enabled/all)=" + enabledViews + "/" + allViews +
                " MonsterVitals(scene)=" + transforms.Count(node => node.name == "MonsterVitals"));
            report.AppendLine("testScopes hit=" + transforms.Count(node => node.name == "EditorHitDummyScope") +
                " execution=" + transforms.Count(node => node.name == "ExecutionTestHusugwiScope" || node.name == "ExecutionTestJigegwiScope") +
                " activeEffects=" + UnityEngine.Object.FindObjectsByType<Presentation.SpriteClipEffect>(FindObjectsSortMode.None).Count(effect => effect.isActiveAndEnabled));
            return report.ToString();
        }

        // 늦은 데이터 준비 통지 회귀 검사(격리 저장소 Play 전용). 실제 DataReadyNotification.Publish로
        // ① 앞 소비자가 조립자를 끈 뒤 복사된 조립자 처리기가 불려도 준비·설치자·구독이 되살아나지 않는지,
        // ② 다시 켠 뒤 예전에 복사한 처리기를 불러도 무시되고 콜백이 중복되지 않는지 확인합니다. 실패하면 예외를 던집니다.
        public static string CheckLateDataReady()
        {
            if (!Application.isPlaying) throw new InvalidOperationException("Play 중에 호출해 주세요.");
            object store = GameSaveContext.Current?.Store;
            string directory = Field(store, "_directory") as string;
            if (directory == null || Path.GetFullPath(directory).StartsWith(Path.GetFullPath(Application.persistentDataPath), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("UseIsolatedSaves로 격리 저장소를 연결한 뒤 실행해 주세요.");
            GameplayPreview preview = Find();
            var data = Field(preview, "_data") as GameDataInitializer;
            if (preview == null || data == null || data.Data == null || !preview.IsReady || !preview.isActiveAndEnabled)
                throw new InvalidOperationException("준비 완료된 활성 GameplayPreview에서 실행해 주세요.");
            object input = Field(preview, "_input");
            PlayerActor actor = preview.Player.Actor;
            var errors = new System.Collections.Generic.List<string>();
            Action<string, Exception> report = (name, error) => errors.Add(name + ": " + error.Message);
            void Require(bool result, string message) { if (!result) throw new InvalidOperationException("LATE_DATA_READY_FAIL: " + message + "\n" + Capture()); }
            Action<IReadOnlyDataCatalog> FindHandler()
            {
                var handlers = ((Field(data, "Initialized") as Delegate)?.GetInvocationList() ?? Array.Empty<Delegate>())
                    .Where(handler => IsPreviewReadyHandler(handler, preview)).ToArray();
                Require(handlers.Length == 1, "조립자 데이터 준비 처리기 수 " + handlers.Length + " (기대 1)");
                return (Action<IReadOnlyDataCatalog>)handlers[0];
            }

            Action<IReadOnlyDataCatalog> cached = FindHandler();
            Action<IReadOnlyDataCatalog> stopFirst = catalog => preview.enabled = false;
            DataReadyNotification.Publish((Action<IReadOnlyDataCatalog>)Delegate.Combine(stopFirst, cached), data.Data, report);
            Require(errors.Count == 0, "소비자 오류 " + string.Join(" | ", errors));
            Require(!preview.enabled && !preview.IsReady, "꺼진 조립자가 다시 준비됨");
            Require(Field(preview, "_playerInput") == null && Field(preview, "_combatFeedback") == null && Field(preview, "_enemyView") == null &&
                Field(preview, "_editorTests") == null, "꺼진 조립자에 설치자가 다시 생김");
            Require(Count(input, "JumpAccepted") == 0 && Count(actor, "RollRequested") == 0 && Count(actor, "ParrySucceeded") == 0,
                "꺼진 조립자의 입력·전투 구독이 되살아남");
            string disabled = Capture();

            preview.enabled = true;
            Require(preview.IsReady, "다시 켠 뒤 준비되지 않음");
            int jump = Count(input, "JumpAccepted"), roll = Count(actor, "RollRequested"), parry = Count(actor, "ParrySucceeded");
            Require(jump == 1 && parry == 1, "다시 켠 뒤 입력·패링 구독 수 " + jump + "/" + parry + " (기대 1/1)");
            DataReadyNotification.Publish(cached, data.Data, report);
            Require(errors.Count == 0 && preview.IsReady && preview.isActiveAndEnabled, "예전 처리기 호출이 현재 수명에 영향");
            Require(Count(input, "JumpAccepted") == jump && Count(actor, "RollRequested") == roll && Count(actor, "ParrySucceeded") == parry,
                "예전 처리기 호출로 콜백 중복");
            FindHandler();
            return "LATE_DATA_READY_PASS\n[꺼진 뒤]\n" + disabled + "[다시 켠 뒤]\n" + Capture();
        }

        // 현재 수명 처리기(Guard 감싼 OnDataReady) 또는 이전 형식의 직접 메서드 처리기를 찾습니다.
        private static bool IsPreviewReadyHandler(Delegate handler, GameplayPreview preview)
        {
            bool Direct(Delegate candidate) => candidate != null && ReferenceEquals(candidate.Target, preview) && candidate.Method.Name == "OnDataReady";
            if (Direct(handler)) return true;
            object closure = handler.Target;
            return closure != null && closure.GetType().GetFields(_flags).Any(field => Direct(field.GetValue(closure) as Delegate));
        }

        private static string State(object owner, string field)
        {
            object installer = Field(owner, field);
            if (installer == null) return "none";
            return Equals(installer.GetType().GetProperty("IsInstalled")?.GetValue(installer), true) ? "installed" : "disposed";
        }
    }
}
#endif
