#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using HumanGhost.Data.Definitions;
using HumanGhost.Data.Infrastructure;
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

        private static string State(object owner, string field)
        {
            object installer = Field(owner, field);
            if (installer == null) return "none";
            return Equals(installer.GetType().GetProperty("IsInstalled")?.GetValue(installer), true) ? "installed" : "disposed";
        }
    }
}
#endif
