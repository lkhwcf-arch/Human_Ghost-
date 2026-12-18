using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using HumanGhost.Gameplay.Adapters;
using UnityEditor;
using UnityEngine;
using Field = HumanGhost.Gameplay.CombatTuning.Field;

namespace HumanGhost.Gameplay.Preview.Editor
{
    // 테스트 전용: Play 중 전투 밸런스 값을 덮어써 다음 행동부터 확인합니다. 데이터·에셋·씬·저장은 바꾸지 않습니다.
    // 덮어쓰기는 Play 시작·종료(도메인 리로드 꺼짐 포함)와 창 닫기 때 모두 해제합니다. 프리셋은 이 PC의 EditorPrefs에만 수동 저장합니다.
    [InitializeOnLoad]
    internal sealed class CombatTuningWindow : EditorWindow
    {
        private const string _presetKey = "HumanGhost.CombatTuningPreset";

        private sealed class Row
        {
            public readonly string Group, Label;
            public readonly Field Field;
            public readonly int Min, Max, Default;
            public readonly bool Toggle, PerEnemy, Unconnected;
            public Row(string group, Field field, string label, int min, int max, int @default, bool perEnemy = false, bool unconnected = false)
            {
                Group = group; Field = field; Label = label; Min = min; Max = max; Default = @default;
                PerEnemy = perEnemy; Unconnected = unconnected; Toggle = min == 0 && max == 1;
            }
        }

        private const string _attack = "공격 (배율은 분모 10000, 10000 = 1배)", _parry = "패링", _roll = "구르기", _enemy = "적 체세 (보스·일반몹 공통)",
            _execution = "해체", _skill = "스킬 (결박 가르기)", _player = "플레이어", _unconnected = "미연결 설정 자리 (동작 영향 없음)";

        // 범위는 입력 경계 검증입니다. 기본값은 원본을 아직 읽지 못했을 때의 제안 시작값일 뿐이며 원본이 있으면 원본이 우선합니다.
        private static readonly Row[] _rows =
        {
            new Row(_attack, Field.AttackSpeedRate, "공격 속도 배율", 2500, 40000, 10000),
            new Row(_attack, Field.AttackDamageRate, "공격 피해 배율", 1000, 100000, 10000),
            new Row(_attack, Field.AttackPoiseRate, "공격 체세 피해 배율", 0, 100000, 10000),
            new Row(_attack, Field.ComboMax, "콤보 최대 타수", 1, 4, 4),
            new Row(_attack, Field.InputBuffer, "콤보 입력 버퍼 (ms)", 0, 1000, 150),
            new Row(_attack, Field.ComboWindow, "콤보 연계창 (ms, 후딜 이내로 제한)", 0, 2000, 300),
            new Row(_parry, Field.ParryWindow, "패링 판정 (ms)", 1, 2000, 300),
            new Row(_parry, Field.ParryStunTime, "패링 적 경직 (ms)", 1, 10000, 1000),
            new Row(_parry, Field.ParryStamina, "패링 기력 (상점 보정 전)", 0, 1000, 30),
            new Row(_roll, Field.RollIFrame, "구르기 무적 (ms)", 0, 5000, 400),
            new Row(_roll, Field.RollDistance, "구르기 거리 (tile_x100)", 0, 2000, 400),
            new Row(_roll, Field.RollStamina, "구르기 기력", 0, 1000, 20),
            new Row(_enemy, Field.PoiseRegenDelay, "체세 회복 대기 (ms)", 0, 20000, 2000, perEnemy: true),
            new Row(_enemy, Field.PoiseRegen, "체세 회복량 (초당)", 0, 1000, 10, perEnemy: true),
            new Row(_enemy, Field.ExposeTime, "노출 시간 (ms)", 1, 20000, 1500, perEnemy: true),
            new Row(_execution, Field.ExecutionRange, "해체 거리 (tile_x100)", 0, 1000, 175),
            new Row(_execution, Field.ExecutionIFrame, "해체 무적 (ms, 이후 피격 허용)", 0, 10000, 0),
            new Row(_execution, Field.ExecutionHeal, "해체 회복 HP", 0, 1000, 5),
            new Row(_execution, Field.ExecutionStaminaRate, "일반 해체 기력 회복 (최대치, 분모 10000)", 0, 10000, 7000),
            new Row(_execution, Field.BossExecuteDamageRate, "보스 해체 피해율 (분모 10000)", 0, 10000, 1800),
            new Row(_skill, Field.SkillStamina, "스킬 기력 소모", 0, 1000, 0),
            new Row(_skill, Field.SkillCooldown, "스킬 쿨타임 (ms)", 0, 60000, 8000),
            new Row(_skill, Field.SkillDamageRate, "스킬 피해 배율", 1000, 100000, 10000),
            new Row(_player, Field.InfiniteStamina, "무한 기력", 0, 1, 1),
            new Row(_player, Field.PlayerInvulnerable, "플레이어 무적", 0, 1, 1),
            new Row(_unconnected, Field.WeaknessRate, "약점 피해 배율 (미연결)", 0, 100000, 10000, unconnected: true),
            new Row(_unconnected, Field.HitStop, "신규 히트스톱 ms (미연결)", 0, 1000, 0, unconnected: true),
            new Row(_unconnected, Field.Cancel, "캔슬 허용 (미연결)", 0, 1, 1, unconnected: true),
        };

        private static readonly int?[] _drafts = new int?[CombatTuning.FieldCount];
        private static string _status = "";
        // [정수화 미적용 이유] EditorGUILayout 스크롤 위치(GUI API)입니다. 규칙·상태에 쓰지 않습니다.
        private Vector2 _scroll;
        // 상태 표시용 캐시입니다. OnGUI 반복 렌더마다 씬 전체 검색을 하지 않게 OnInspectorUpdate에서만 갱신합니다.
        private GameplayPreview _preview;
        private MonsterRuntime[] _monsters = Array.Empty<MonsterRuntime>();

        static CombatTuningWindow() => EditorApplication.playModeStateChanged += OnPlayModeChanged;

        // Play 진입·종료 모두 해제합니다. 도메인 리로드를 꺼도 정적 덮어쓰기가 다음 Play로 넘어가지 않습니다.
        private static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode || change == PlayModeStateChange.ExitingPlayMode || change == PlayModeStateChange.EnteredEditMode)
                ResetAll();
        }

        private static void ResetAll()
        {
            CombatTuning.Clear();
            Array.Clear(_drafts, 0, _drafts.Length);
            _status = "";
        }

        [MenuItem("인귀/테스트/전투 밸런스 조정")]
        private static void Open() => GetWindow<CombatTuningWindow>("전투 밸런스");

        private void OnEnable() => minSize = new Vector2(660, 320);

        private void OnInspectorUpdate()
        {
            if (EditorApplication.isPlaying)
            {
                _preview = FindAnyObjectByType<GameplayPreview>();
                _monsters = FindObjectsByType<MonsterRuntime>(FindObjectsSortMode.None);
            }
            else { _preview = null; _monsters = Array.Empty<MonsterRuntime>(); }
            Repaint();
        }

        // 창을 닫으면 보이지 않는 덮어쓰기·임시값·상태 문구가 남지 않게 해제합니다.
        private void OnDestroy() => ResetAll();

        private void OnGUI()
        {
            if (!EditorApplication.isPlaying)
            {
                EditorGUILayout.HelpBox("Play 중 사용할 수 있습니다. 조절값은 Play 종료 시 모두 해제되며 데이터·에셋·저장에는 기록되지 않습니다.", MessageType.Info);
                return;
            }
            if (!TestFeatureGate.IsEnabled)
            {
                CombatTuning.Clear();
                EditorGUILayout.HelpBox("출시 빌드 미리보기 중에는 테스트 조절을 사용할 수 없습니다. 인귀/출시 빌드처럼 보기를 해제한 뒤 Play를 다시 시작해 주세요.", MessageType.Info);
                return;
            }
            EditorGUILayout.HelpBox("체크한 항목만 적용합니다. 공격·구르기·패링·노출 등은 다음 행동부터 반영됩니다. 확정값은 원본 시트·설정 에셋에 직접 넣어야 저장됩니다.", MessageType.None);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("전체 초기화")) { ResetAll(); _status = "모든 조절을 해제했습니다."; }
                if (GUILayout.Button("프리셋 저장")) _status = SavePreset();
                if (GUILayout.Button("프리셋 불러오기")) _status = LoadPreset();
            }
            if (_status.Length > 0) EditorGUILayout.LabelField(_status, EditorStyles.wordWrappedMiniLabel);
            // Scope는 ExitGUI 예외에도 Begin/End 짝을 맞춥니다.
            using (var scroll = new EditorGUILayout.ScrollViewScope(_scroll))
            {
                _scroll = scroll.scrollPosition;
                string group = null;
                foreach (Row row in _rows)
                {
                    if (row.Group != group) { group = row.Group; EditorGUILayout.Space(); EditorGUILayout.LabelField(group, EditorStyles.boldLabel); }
                    DrawRow(row);
                }
                EditorGUILayout.Space();
                DrawStatus(_preview, _monsters);
            }
        }

        private static void DrawRow(Row row)
        {
            int? value = CombatTuning.Value(row.Field);
            using (new EditorGUILayout.HorizontalScope())
            {
                bool on = EditorGUILayout.ToggleLeft(row.Label, value.HasValue, GUILayout.Width(220));
                if (row.Toggle)
                {
                    if (on != value.HasValue) CombatTuning.Set(row.Field, on ? 1 : (int?)null);
                    GUILayout.FlexibleSpace();
                }
                else
                {
                    // IntSlider가 입력을 범위 안으로 제한합니다. 사용자가 바꾼 값만 임시값으로 기억해 늦게 읽힌 원본을 가리지 않습니다.
                    int shown = Draft(row);
                    int next = EditorGUILayout.IntSlider(shown, row.Min, row.Max);
                    if (next != shown) _drafts[(int)row.Field] = next;
                    int? applied = on ? next : (int?)null;
                    if (applied != value) CombatTuning.Set(row.Field, applied);
                }
                EditorGUILayout.LabelField(OriginalText(row), GUILayout.Width(120));
                if (GUILayout.Button("초기화", GUILayout.Width(52))) { CombatTuning.Set(row.Field, null); _drafts[(int)row.Field] = null; }
            }
        }

        private static int Draft(Row row)
        {
            // 해체 기력 회복은 원본이 0(꺼짐)이라 제안값으로 시작합니다.
            int? original = row.PerEnemy || row.Field == Field.ExecutionStaminaRate ? null : CombatTuning.Original(row.Field);
            return Mathf.Clamp(_drafts[(int)row.Field] ?? CombatTuning.Value(row.Field) ?? original ?? row.Default, row.Min, row.Max);
        }

        private static string OriginalText(Row row)
        {
            if (row.Unconnected) return "미연결";
            if (row.PerEnemy) return "원본: 적별(아래)";
            int? original = CombatTuning.Original(row.Field);
            if (!original.HasValue) return "원본: 사용 전";
            if (row.Toggle) return original.Value != 0 ? "원본: 켜짐" : "원본: 꺼짐";
            if (row.Field == Field.ExecutionIFrame && original.Value < 0) return "원본: 해체 전체";
            return "원본: " + original.Value.ToString(CultureInfo.InvariantCulture);
        }

        // 캐시된 객체는 사이에 파괴될 수 있어 Unity null 검사를 거칩니다.
        private static void DrawStatus(GameplayPreview preview, MonsterRuntime[] monsters)
        {
            EditorGUILayout.LabelField("현재 상태", EditorStyles.boldLabel);
            PlayerActor actor = preview != null && preview.Player != null ? preview.Player.Actor : null;
            if (actor == null) { EditorGUILayout.HelpBox("게임 확인 장면의 플레이어가 없습니다.", MessageType.None); return; }
            GUIStyle wrap = EditorStyles.wordWrappedLabel;
            EditorGUILayout.LabelField("플레이어", $"{actor.CurrentState} | 기력 {actor.Stamina.Current}/{actor.Stamina.Max} | 무적 {(actor.IsInvulnerable ? "예" : "아니오")}", wrap);
            AttackSpec attack = actor.CurrentAttack;
            EditorGUILayout.LabelField("현재 공격 판정", attack == null ? "공격 중 아님" :
                $"선딜 {attack.Windup} / 판정 {attack.Active} / 후딜 {attack.Recovery} (콤보창 {attack.ComboWindow}) ms | 경과 {actor.AttackElapsed} | 창 {(actor.IsAttackActive ? "열림" : "닫힘")} | 체세 {attack.PoiseDamage}", wrap);
            BossRuntime boss = preview.Boss;
            if (boss != null && boss.isActiveAndEnabled && boss.Actor != null)
            {
                BossPoise b = boss.Actor;
                EditorGUILayout.LabelField("보스", $"{b.CurrentState} | HP {b.Health} | 체세 {b.Poise}/{b.Definition.Poise} | 원본 대기 {b.Phase.PoiseRegenDelay} 회복 {b.Phase.PoiseRegen}/s 노출 {b.Phase.ExposeTime} 해체 {b.Phase.ExecuteDamage}", wrap);
            }
            foreach (MonsterRuntime monster in monsters)
            {
                if (monster == null || !monster.isActiveAndEnabled || monster.Actor == null) continue;
                MonsterActor m = monster.Actor;
                EditorGUILayout.LabelField(monster.name, $"{m.CurrentState} | HP {m.Health} | 체세 {m.Poise}/{m.Definition.Poise} | 경직(패링·벽) {m.StunDuration} | 원본 대기 {m.Definition.PoiseRegenDelay} 회복 {m.Definition.PoiseRegen}/s 노출 {m.Definition.ExposeTime}", wrap);
            }
        }

        // 형식: 이름=적용(0/1),값; 원본 데이터가 아닌 이 PC의 편집기 설정에만 남습니다.
        private static string SavePreset()
        {
            var text = new StringBuilder();
            foreach (Row row in _rows)
            {
                int? value = CombatTuning.Value(row.Field);
                int saved = row.Toggle ? 1 : value ?? Draft(row);
                text.Append(row.Field).Append('=').Append(value.HasValue ? '1' : '0').Append(',').Append(saved.ToString(CultureInfo.InvariantCulture)).Append(';');
            }
            EditorPrefs.SetString(_presetKey, text.ToString());
            return "프리셋을 이 PC에 저장했습니다.";
        }

        // 잘못된 항목은 건너뛰고, 프리셋에 없는 항목은 해제합니다.
        private static string LoadPreset()
        {
            string text = EditorPrefs.GetString(_presetKey, "");
            if (text.Length == 0) return "저장된 프리셋이 없습니다.";
            var loaded = new Dictionary<Field, int?>();
            int skipped = 0;
            foreach (string entry in text.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] parts = entry.Split('=', ',');
                Row row = parts.Length == 3 ? Array.Find(_rows, candidate => candidate.Field.ToString() == parts[0]) : null;
                if (row == null || (parts[1] != "0" && parts[1] != "1") || loaded.ContainsKey(row.Field) ||
                    !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int value) || value < row.Min || value > row.Max)
                { skipped++; continue; }
                if (!row.Toggle) _drafts[(int)row.Field] = value;
                loaded[row.Field] = parts[1] == "1" ? value : (int?)null;
            }
            foreach (Row row in _rows) CombatTuning.Set(row.Field, loaded.TryGetValue(row.Field, out int? value) ? value : null);
            return skipped == 0 ? "프리셋을 불러왔습니다." : $"프리셋을 불러왔습니다. 잘못된 항목 {skipped}개는 건너뛰었습니다.";
        }
    }
}
