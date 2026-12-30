#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using HumanGhost.Data.Definitions;
using HumanGhost.Data.Infrastructure;
using HumanGhost.Data.Storage;
using HumanGhost.Gameplay.Adapters;
using UnityEditor;
using UnityEngine;

namespace HumanGhost.Gameplay.Preview
{
    // 편집기 전용: 실제 프리팹·배포 데이터로 조립 설치자 4개의 설치·중복 설치·중복 해제·부분 실패 해제·해제 실패 계속·필수 참조 누락을 확인합니다.
    // 임시 범위 객체만 만들고 끝에 지웁니다. 저장·설정 파일과 씬 에셋은 읽거나 쓰지 않습니다. Play를 끈 상태에서 실행합니다.
    public static class PreviewInstallerVerification
    {
        private const BindingFlags _flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static int _checks;

        private static void Check(bool result, string message)
        {
            if (!result) throw new InvalidOperationException("PREVIEW_INSTALLER_FAIL: " + message);
            _checks++; Debug.Log("PREVIEW_INSTALLER_PASS: " + message);
        }
        private static bool Throws<T>(Action action) where T : Exception
        {
            try { action(); } catch (T) { return true; }
            return false;
        }
        private static object Field(object target, string name) => (target.GetType().GetField(name, _flags)
            ?? throw new MissingFieldException(target.GetType().Name, name)).GetValue(target);
        // 필드형 이벤트의 현재 구독 수입니다.
        private static int Count(object target, string eventName) => (Field(target, eventName) as Delegate)?.GetInvocationList().Length ?? 0;
        private static void InjectCleanupFailure(object installer)
            => ((SubscriptionScope)Field(installer, "_scope")).Add(() => throw new InvalidOperationException("PREVIEW_INSTALLER_INJECTED"));
        private static T Spawn<T>(string prefab, Transform parent) where T : Component
            => UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/2.Model/Prefabs/MOP/" + prefab + ".prefab"), parent)
                .GetComponent<T>();
        private static SpriteRenderer Renderer(string name, Transform parent)
        {
            var renderer = new GameObject(name, typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
            renderer.transform.SetParent(parent, false);
            return renderer;
        }

        [MenuItem("인귀/검증/조립 설치자 수명 검사")]
        public static async void Run()
        {
            if (EditorApplication.isPlaying) { Debug.LogError("PREVIEW_INSTALLER_FAIL: Play를 끈 상태에서 실행해 주세요."); return; }
            // 검사 객체는 별도 미리보기 씬에만 두고 끝에 씬째 닫습니다. 열린 씬(예: Title)의 변경 여부를 전후로 비교합니다.
            UnityEngine.SceneManagement.Scene active = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            bool activeWasDirty = active.isDirty;
            UnityEngine.SceneManagement.Scene preview = default;
            int exitCode = 1;
            try
            {
                _checks = 0;
                var assets = AssetDatabase.LoadAssetAtPath<GameDataAssets>("Assets/Data/GameDataAssets.asset");
                var data = await new DataBootstrapper(assets.CreateSource(), path => path).InitializeAsync(CancellationToken.None);
                preview = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
                var root = new GameObject("PreviewInstallerAuditScope");
                root.SetActive(false);
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, preview);
                var player = Spawn<PlayerRuntime>("PlayerGameplay", root.transform);
                player.Initialize(data, 100, true);
                SpriteRenderer body = player.GetComponentsInChildren<SpriteRenderer>(true).First(renderer => renderer.name == "Body");
                var monster = Spawn<MonsterRuntime>("JigegwiThrowerGameplay", root.transform);
                monster.Initialize(data);
                var boss = Spawn<BossRuntime>("BossGameplay", root.transform);
                boss.Initialize(data);
                SpriteRenderer bossBody = boss.GetComponentsInChildren<SpriteRenderer>(true).First(renderer => renderer.name == "Body");
                SpriteRenderer attack = Renderer("AuditAttack", root.transform);
                var driver = new PreviewMonsterDriver(monster, player, body, attack, 3, 1, 1f);
                try
                {
                    CheckPlayerInput(player);
                    var hitFeedback = new HitFeedbackSet(data.GetTable<HitFeedback>().All, 1f);
                    CheckCombatFeedback(hitFeedback, player, body, boss, monster, driver, root.transform);
                    CheckEnemyView(hitFeedback, player, boss, bossBody, monster, root.transform);
                    CheckEditorTests(data, player, boss, driver, root);
                    CheckExecutionDummyFacade(root.transform);
                }
                finally { driver.Dispose(); }
                Debug.Log("PREVIEW_INSTALLER_COMPLETE: " + _checks);
                exitCode = 0;
            }
            catch (Exception error) { Debug.LogException(error); exitCode = 1; }
            finally
            {
                // 씬을 닫으면 그 안의 프리팹 사본·임시 객체가 함께 파괴됩니다(실패 경로 포함). 카탈로그는 관리 객체라 별도 해제가 없습니다.
                try { if (preview.IsValid()) UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(preview); }
                catch (Exception error) { Debug.LogException(error); exitCode = 1; }
                if (!activeWasDirty && active.IsValid() && active.isDirty)
                {
                    // 제품 막대 생성처럼 new GameObject가 잠시 활성 씬을 거치면 표시가 남을 수 있습니다. 저장하지 말고 GPT 보고 대상입니다.
                    Debug.LogWarning("PREVIEW_INSTALLER_SCENE_DIRTY: 검사 뒤 열린 씬이 변경 표시됐습니다. 저장하지 말고 다시 열어 확인해 주세요: " + active.path);
                }
                if (Application.isBatchMode) EditorApplication.Exit(exitCode);
            }
        }

        private static void CheckPlayerInput(PlayerRuntime player)
        {
            var input = player.GetComponent<PlayerLocomotionInput>();
            Check(input != null, "플레이어 프리팹의 입력 부품");
            PlayerActor actor = player.Actor;
            var motion = new PreviewPlayerMotion(player, player.transform.position.y, false, new Vector2(0.3f, 0.65f),
                Array.Empty<Transform>(), actor.Definition.JumpHeight, 800);
            PropertyInfo dropThrough = typeof(PlayerLocomotionInput).GetProperty(nameof(PlayerLocomotionInput.TryDropThrough), _flags);
            int jump = Count(input, "JumpAccepted"), rejected = Count(input, "JumpRejected"), interact = Count(input, "InteractPressed"),
                vertical = Count(input, "VerticalPressed"), roll = Count(actor, "RollRequested"), skill = Count(actor, "SkillStarted");
            bool Connected(int added) => Count(input, "JumpAccepted") == jump + added && Count(input, "JumpRejected") == rejected + added &&
                Count(input, "InteractPressed") == interact + added && Count(input, "VerticalPressed") == vertical + added &&
                Count(actor, "RollRequested") == roll + added && Count(actor, "SkillStarted") == skill + added &&
                (dropThrough.GetValue(input) != null) == (added > 0);
            bool Locked() => (bool)Field(input, "_locked");

            Check(Throws<ArgumentNullException>(() => new PlayerInputInstaller(null, motion, actor, null)) &&
                Throws<ArgumentNullException>(() => new PlayerInputInstaller(input, null, actor, null)), "입력: 필수 참조 누락은 생성 실패로 전달");
            var installer = new PlayerInputInstaller(input, motion, actor, null);
            installer.Install();
            Check(Connected(1), "입력: 설치 1회에 콜백 1개씩");
            Check(Throws<InvalidOperationException>(installer.Install) && Connected(1), "입력: 중복 설치 거부·콜백 중복 없음");
            input.SetLocked(true); installer.ApplyLock(false);
            Check(!Locked(), "입력: 조립자 잠금 조건 적용");
            installer.Dispose(); installer.Dispose();
            Check(Connected(0) && Locked() && !installer.IsInstalled, "입력: 중복 해제 안전·구독 해제·잠금 복원");
            installer.ApplyLock(false);
            Check(Locked(), "입력: 해제 뒤 잠금 해제 요청 무시");
            installer.Install();
            Check(Connected(1), "입력: 재설치도 콜백 1개씩");
            InjectCleanupFailure(installer);
            Check(Throws<AggregateException>(installer.Dispose) && Connected(0) && Locked(), "입력: 해제 실패 하나에도 나머지 해제·잠금 후 보고");
        }

        private static void CheckCombatFeedback(HitFeedbackSet hitFeedback, PlayerRuntime player, SpriteRenderer body, BossRuntime boss, MonsterRuntime monster,
            PreviewMonsterDriver driver, Transform parent)
        {
            var audioObject = new GameObject("AuditAudio"); audioObject.transform.SetParent(parent, false);
            GameAudio audio = audioObject.AddComponent<GameAudio>();
            PlayerActor actor = player.Actor;
            var monsterAudio = monster.GetComponent<MonsterAnimationAudio>();
            int parry = Count(actor, "ParrySucceeded"), roll = Count(actor, "RollRequested"), dodge = Count(driver, "PlayerDodged"),
                released = Count(driver, "ProjectileReleased"), pattern = Count(boss.Combat, "PatternStarted"), airborne = Count(boss.Combat, "AirborneChanged");
            bool Connected(int added) => Count(actor, "ParrySucceeded") == parry + added && Count(actor, "RollRequested") == roll + added &&
                Count(driver, "PlayerDodged") == dodge + added && Count(boss.Combat, "PatternStarted") == pattern + added &&
                Count(boss.Combat, "AirborneChanged") == airborne + added &&
                Count(driver, "ProjectileReleased") == released + (monsterAudio != null ? added : 0);
            // 조립자와 같은 방식으로 플레이어 소유 수신 부품을 준비합니다(없으면 붙임). 설치자는 연결만 소유합니다.
            PlayerAnimationAudio receiver = player.GetComponent<PlayerAnimationAudio>();
            if (receiver == null) receiver = player.gameObject.AddComponent<PlayerAnimationAudio>();
            bool PlayerSoundConnected() => Field(receiver, "_play") != null;
            bool ReceiverKept() => receiver != null && player.GetComponents<PlayerAnimationAudio>().Length == 1 &&
                ReferenceEquals(player.GetComponent<PlayerAnimationAudio>(), receiver);
            CombatFeedbackInstaller Create(MonsterRuntime[] monsters, PreviewMonsterDriver[] drivers) => new CombatFeedbackInstaller(hitFeedback, null, null, audio,
                null, null, null, player, body, null, receiver, boss, monsters, drivers, null);

            Check(Throws<ArgumentException>(() => new CombatFeedbackInstaller(hitFeedback, null, null, audio, null, null, null, null, body, null, receiver, boss,
                new[] { monster }, new[] { driver }, null)) && Throws<ArgumentException>(() => Create(new[] { monster }, new PreviewMonsterDriver[0])) &&
                Throws<ArgumentNullException>(() => new CombatFeedbackInstaller(hitFeedback, null, null, audio, null, null, null, player, body, null, null, boss,
                new[] { monster }, new[] { driver }, null)),
                "전투 연출: 필수 참조 누락·드라이버 수 불일치·소리 있는데 수신 부품 없음은 생성 실패로 전달");
            // 소리 없는 구성은 수신 부품 없이도 동작합니다(기존과 같이 소리 연결 생략).
            var silent = new CombatFeedbackInstaller(hitFeedback, null, null, null, null, null, null, player, body, null, null, boss, new[] { monster }, new[] { driver }, null);
            silent.Install();
            Check(Count(actor, "ParrySucceeded") == parry + 1 && !PlayerSoundConnected(), "전투 연출: 소리 없는 구성은 연출만 연결");
            silent.Dispose();
            CombatFeedbackInstaller installer = Create(new[] { monster }, new[] { driver });
            installer.Install();
            Check(Connected(1) && PlayerSoundConnected(), "전투 연출: 설치 1회에 패링·구르기·회피·보스 패턴·소리 연결 1개씩");
            Check(Throws<InvalidOperationException>(installer.Install) && Connected(1), "전투 연출: 중복 설치 거부·콜백 중복 없음");
            installer.Dispose(); installer.Dispose();
            Check(Connected(0) && !PlayerSoundConnected() && ReceiverKept(), "전투 연출: 중복 해제 안전·구독·소리 연결 해제·플레이어 수신 부품 유지");
            installer.ShowExecute(); installer.PlayPlayerSound("PLAYER_SAVE");
            Check(true, "전투 연출: 해제 뒤 표시 요청은 무시");
            for (int round = 0; round < 3; round++) { installer.Install(); installer.Dispose(); }
            Check(Connected(0) && !PlayerSoundConnected() && ReceiverKept(), "전투 연출: 설치·해제 3회 반복 뒤 구독 0·수신 부품 1개 유지");
            installer.Install();
            Check(Connected(1) && PlayerSoundConnected() && ReceiverKept(), "전투 연출: 재설치도 콜백 1개씩·같은 수신 부품 재연결");
            InjectCleanupFailure(installer);
            Check(Throws<AggregateException>(installer.Dispose) && Connected(0) && !PlayerSoundConnected() && ReceiverKept(),
                "전투 연출: 해제 실패 하나에도 나머지 해제 후 보고");
            // 두 번째 드라이버가 비어 있으면 앞서 연결한 패링·보스·구르기·첫 회피 구독을 풀고 원래 실패를 전달합니다.
            CombatFeedbackInstaller failing = Create(new[] { monster, monster }, new[] { driver, null });
            Check(Throws<ArgumentException>(failing.Install) && Connected(0) && !failing.IsInstalled, "전투 연출: 부분 설치 실패는 앞선 구독 해제 후 실패 전달");
        }

        private static void CheckEnemyView(HitFeedbackSet hitFeedback, PlayerRuntime player, BossRuntime boss, SpriteRenderer bossBody, MonsterRuntime monster, Transform parent)
        {
            // 내장 흰 텍스처는 공유 자산이라 지우지 않고, 여기서 만든 Sprite만 끝에 지웁니다.
            Texture2D white = Texture2D.whiteTexture;
            Sprite sprite = Sprite.Create(white, new Rect(0, 0, white.width, white.height), new Vector2(0.5f, 0.5f), white.width);
            try { CheckEnemyView(hitFeedback, player, boss, bossBody, monster, parent, sprite); }
            finally { UnityEngine.Object.DestroyImmediate(sprite); }
        }

        private static void CheckEnemyView(HitFeedbackSet hitFeedback, PlayerRuntime player, BossRuntime boss, SpriteRenderer bossBody, MonsterRuntime monster, Transform parent, Sprite sprite)
        {
            SpriteRenderer rectangle = Renderer("AuditRectangle", parent);
            rectangle.sprite = sprite;
            // 이름표는 켜져 있을 때만 갱신하므로(12/28 최적화) 꺼진 범위 밖, 같은 미리보기 씬의 최상위에 둡니다. 씬을 닫을 때 함께 파괴됩니다.
            var labelObject = new GameObject("AuditBossLabel");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(labelObject, parent.gameObject.scene);
            TextMesh label = labelObject.AddComponent<TextMesh>();
            var chain = boss.GetComponent<BossChainView>();
            int Views(MonsterRuntime target) => target.GetComponents<MonsterPoiseView>().Length;
            int Bars(MonsterRuntime target) => target.GetComponentsInChildren<Transform>(true).Count(node => node.name == "MonsterVitals");
            EnemyViewInstaller Create(MonsterRuntime[] monsters) => new EnemyViewInstaller(monsters, rectangle, null, 0, boss, true, label, bossBody,
                player, null, null, null, hitFeedback);

            Check(Throws<ArgumentNullException>(() => Create(null)) &&
                Throws<ArgumentNullException>(() => new EnemyViewInstaller(new[] { monster }, rectangle, null, 0, boss, true, null, bossBody, player, null, null, null, hitFeedback)),
                "적 표시: 필수 참조 누락은 생성 실패로 전달");
            EnemyViewInstaller installer = Create(new[] { monster });
            installer.Install();
            Check(Views(monster) == 1 && Bars(monster) == 1, "적 표시: 설치 1회에 소유 막대 1개");
            Check(chain == null || ReferenceEquals(Field(chain, "_player"), player), "적 표시: 보스 사슬 표시 연결");
            installer.Refresh();
            Check(label.text.Contains("보스"), "적 표시: 보스 이름표 갱신");
            Check(Throws<InvalidOperationException>(installer.Install) && Views(monster) == 1 && Bars(monster) == 1, "적 표시: 중복 설치 거부·막대 중복 없음");
            installer.Dispose(); installer.Dispose();
            Check(Views(monster) == 0 && Bars(monster) == 0 && (chain == null || Field(chain, "_player") == null), "적 표시: 중복 해제 안전·소유 막대 제거·사슬 연결 해제");
            label.text = "";
            installer.Refresh();
            Check(label.text == "", "적 표시: 해제 뒤 갱신 요청은 무시");
            installer.Install();
            Check(Views(monster) == 1 && Bars(monster) == 1, "적 표시: 재설치도 막대 1개");
            InjectCleanupFailure(installer);
            Check(Throws<AggregateException>(installer.Dispose) && Views(monster) == 0 && Bars(monster) == 0, "적 표시: 해제 실패 하나에도 나머지 막대 제거 후 보고");
            // 초기화되지 않은 두 번째 몬스터에서 막대 연결이 실패하면 첫 몬스터에 만든 막대도 지웁니다.
            var raw = Spawn<MonsterRuntime>("JigegwiThrowerGameplay", parent);
            EnemyViewInstaller failing = Create(new[] { monster, raw });
            Check(Throws<ArgumentException>(failing.Install) && Views(monster) == 0 && Views(raw) == 0 && Bars(monster) == 0 && !failing.IsInstalled,
                "적 표시: 부분 설치 실패는 앞서 만든 막대 제거 후 실패 전달");
        }

        // 공개 창구는 설치자 없이도 잘못된 ID를 먼저 거부하고, 올바른 ID는 준비 전이면 아무것도 하지 않습니다.
        // 비활성 범위 아래의 빈 조립자라 OnEnable·필수 참조 검사가 실행되지 않으며 범위 씬과 함께 정리됩니다.
        private static void CheckExecutionDummyFacade(Transform parent)
        {
            var holder = new GameObject("AuditFacade");
            holder.SetActive(false);
            holder.transform.SetParent(parent, false);
            var facade = holder.AddComponent<GameplayPreview>();
            Check(!facade.isActiveAndEnabled && Throws<ArgumentOutOfRangeException>(() => facade.SpawnEditorExecutionDummy(3003)),
                "시험 창구: 설치 전에도 잘못된 처형 더미 ID는 즉시 거부");
            bool quiet = !Throws<Exception>(() => facade.SpawnEditorExecutionDummy(3001));
            Check(quiet &&!facade.HasEditorExecutionDummies && !facade.isActiveAndEnabled, "시험 창구: 준비 전 올바른 ID는 예외·더미 없이 무시");
        }

        private static void CheckEditorTests(IReadOnlyDataCatalog data, PlayerRuntime player, BossRuntime boss, PreviewMonsterDriver driver, GameObject root)
        {
            int travels = 0, errors = 0;
            var roles = new StageRoles(data.GetTable<Stage>().All);
            EditorTestInstaller Create(IReadOnlyDataCatalog catalog) => new EditorTestInstaller(1, catalog, roles, new GameProgressState(), 0,
                player, boss, false, null, new[] { driver }, null, () => true, (stage, anchor) => travels++, stage => "PlayerStart", error => errors++
                , () => false, () => { }, null, null, 1f
                , half => new PreviewCollision(false, 0f, half), runtime => null, null
                , (outcome, target, position, direction) => { }, runtime => { }, () => { }, root.scene);

            Check(Throws<ArgumentNullException>(() => Create(null)), "시험 도구: 필수 참조 누락은 생성 실패로 전달");
            EditorTestInstaller installer = Create(data);
            installer.Install();
            Check(Throws<InvalidOperationException>(installer.Install), "시험 도구: 중복 설치 거부");
            installer.TravelToTestRoom(true); installer.SpawnEditorHitDummy();
            Check(travels == 0 && !installer.HasEditorHitDummy && !installer.CanEditorSpawnHitDummy, "시험 도구: 조립자 이동 조건이 거짓이면 이동·더미 생성 없음");
            Check(installer.CaptureFeedbackQa().Contains("맵 0"), "시험 도구: 피드백 QA 진단");
            bool cursor = Cursor.visible;
            installer.GetType().GetField("_bossTestOpen", _flags).SetValue(installer, true);
            installer.GetType().GetField("_bossTestCursor", _flags).SetValue(installer, cursor);
            installer.Dispose(); installer.Dispose();
            Check(!(bool)Field(installer, "_bossTestOpen") && Cursor.visible == cursor && !installer.IsInstalled && errors == 0,
                "시험 도구: 중복 해제 안전·열린 시험 창 닫기·커서 복원");
            installer.StepBossTests(); installer.HandleHotkeys();
            Check(true, "시험 도구: 해제 뒤 단계 호출은 무시");
            installer.Install(); installer.Dispose();
            Check(!installer.IsInstalled, "시험 도구: 재설치·해제");
        }
    }
}
#endif
