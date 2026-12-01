using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HumanGhost.Gameplay;
using HumanGhost.Gameplay.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace HumanGhost.EditorTools
{
    // 키 설정 화면 프리팹(2026-12-01)을 시안 기준 좌표(2048x1152, 왼쪽 위 원점)로 만들고 공용 설정 프리팹에 연결합니다.
    // 키판 그림 목록은 여기서만 폴더를 읽어 직렬화하며 실행 중에는 폴더를 탐색하지 않습니다. 원본 PNG·meta는 바꾸지 않습니다.
    internal static class KeyBindingScreenPrefabBuilder
    {
        private const string _prefabPath = "Assets/2.Model/Prefabs/UI/KeyBindingScreen.prefab";
        private const string _settingsPath = "Assets/2.Model/Prefabs/UI/SettingsScreen.prefab";
        private const string _uiFolder = "Assets/4.Sprite/KeySetting_UI/";
        private const string _keyFolder = "Assets/4.Sprite/CustomKey/";
        private static readonly Color _ink = new Color(.16f, .10f, .06f), _headerInk = new Color(.35f, .12f, .06f);

        [MenuItem("인귀/UI/키 설정 프리팹 생성·연결")]
        internal static void Build()
        {
            Font font = AssetDatabase.LoadAssetAtPath<GameObject>(_settingsPath)?.GetComponentInChildren<Text>(true)?.font;
            if (font == null) throw new InvalidOperationException("SettingsScreen 프리팹에서 UI 글꼴을 찾지 못했습니다: " + _settingsPath);
            var host = new GameObject("KeyBindingBuildHost", typeof(RectTransform), typeof(Canvas));
            try
            {
                var root = new GameObject("KeyBindingScreen", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
                root.transform.SetParent(host.transform, false);
                Stretch((RectTransform)root.transform);
                var canvas = root.GetComponent<Canvas>();
                canvas.overrideSorting = true;
                canvas.sortingOrder = 750;
                var screen = root.AddComponent<KeyBindingScreen>();
                var backdrop = AddImage("Backdrop", root.transform, null);
                Stretch(backdrop.rectTransform);
                backdrop.color = new Color(0f, 0f, 0f, .78f);

                var frame = new GameObject("Frame", typeof(RectTransform)).GetComponent<RectTransform>();
                frame.SetParent(root.transform, false);
                frame.sizeDelta = new Vector2(2048, 1152);
                Transform f = frame;
                // 원본 종이는 시안보다 어두워 원본을 보존한 채 종이 모양(Mask) 안에만 크림색 얕은 Wash를 덮습니다. 모서리·글자는 그 위 형제입니다.
                Image paper = AddImage("Paper", f, Ui("01_paper_panel_reconstructed"));
                Place(paper.rectTransform, 1023.5f, 555.5f, 1895, 1009);
                paper.gameObject.AddComponent<Mask>().showMaskGraphic = true;
                Image wash = AddImage("Wash", paper.transform, null);
                Stretch(wash.rectTransform);
                wash.color = new Color(1f, .96f, .86f, .38f);
                wash.raycastTarget = false;
                Corner(f, "02_corner_TL", 76, 51, new Vector2(0, 1));
                Corner(f, "03_corner_TR", 1971, 51, new Vector2(1, 1));
                Corner(f, "04_corner_BL", 76, 1060, new Vector2(0, 0));
                Corner(f, "05_corner_BR", 1971, 1060, new Vector2(1, 0));
                Text breadcrumb = AddText("Breadcrumb", f, font, 26, TextAnchor.MiddleLeft, _headerInk, 520, 140, 500, 40);
                Text title = AddText("Title", f, font, 56, TextAnchor.MiddleCenter, _ink, 1024, 150, 900, 80);
                Text status = AddText("Status", f, font, 28, TextAnchor.MiddleCenter, _headerInk, 1700, 140, 400, 40);
                Image divider = AddImage("Divider", f, Ui("06_ink_divider"));
                divider.preserveAspect = true;
                divider.raycastTarget = false;
                Place(divider.rectTransform, 1024, 195, 1500, 24);

                // 시안 좌표: 왼쪽 열 x270~950, 오른쪽 열 x1100~1800. 행 y는 시안의 행 중심입니다.
                Text moveHeader = AddText("MoveHeader", f, font, 32, TextAnchor.MiddleLeft, _headerInk, 610, 262, 680, 44);
                Text combatHeader = AddText("CombatHeader", f, font, 32, TextAnchor.MiddleLeft, _headerInk, 610, 580, 680, 44);
                Text rightCombatHeader = AddText("RightCombatHeader", f, font, 32, TextAnchor.MiddleLeft, _headerInk, 1450, 262, 700, 44);
                Text itemHeader = AddText("ItemHeader", f, font, 32, TextAnchor.MiddleLeft, _headerInk, 1450, 470, 700, 44);
                var layout = new List<(KeyAction action, int x0, int x1, int y)>
                {
                    (KeyAction.MoveUp, 270, 950, 318), (KeyAction.MoveDown, 270, 950, 388), (KeyAction.MoveLeft, 270, 950, 458),
                    (KeyAction.MoveRight, 270, 950, 528), (KeyAction.Jump, 270, 950, 631), (KeyAction.Attack, 270, 950, 701),
                    (KeyAction.Roll, 270, 950, 771),
                    (KeyAction.Parry, 1100, 1800, 318), (KeyAction.Skill, 1100, 1800, 418),
                    (KeyAction.Herb, 1100, 1800, 522), (KeyAction.Interact, 1100, 1800, 592),
                };
                var rows = new List<(KeyAction action, Text label, Image key, Text keyText, GameObject highlight)>();
                foreach (var item in layout.OrderBy(entry => (int)entry.action))
                {
                    Transform row = RowRoot(f, "Row_" + item.action, item.x0, item.x1, item.y);
                    GameObject highlight = Highlight(row, item.x1 - item.x0 + 40);
                    (Text label, Image key) = RowContent(row, font, Ui("08_key_normal"));
                    Text keyText = AddText("KeyText", key.transform, font, 26, TextAnchor.MiddleCenter, _ink, 0, 0, 0, 0);
                    Stretch(keyText.rectTransform, 6, 4, -6, -4);
                    keyText.raycastTarget = false;
                    keyText.resizeTextForBestFit = true; keyText.resizeTextMinSize = 12; keyText.resizeTextMaxSize = 26;
                    rows.Add((item.action, label, key, keyText, highlight));
                }

                // Esc는 메뉴·뒤로에 고정된 표시 전용 행입니다. 선택·클릭 대상이 아닙니다.
                Transform lockedRow = RowRoot(f, "Row_Escape_Locked", 1100, 1800, 803);
                (Text lockedText, Image lockedKey) = RowContent(lockedRow, font, Full(_keyFolder + "locked/lock_Esc.png"));
                lockedText.raycastTarget = false; lockedKey.raycastTarget = false;
                lockedKey.rectTransform.sizeDelta = new Vector2(64 * lockedKey.sprite.rect.width / lockedKey.sprite.rect.height, 64);

                (Text reset, GameObject resetHighlight) = Footer(f, font, "Reset", 880);
                (Text back, GameObject backHighlight) = Footer(f, font, "Back", 936);
                Text help = AddText("Help", f, font, 24, TextAnchor.MiddleCenter, _headerInk, 1024, 1005, 1600, 40);
                help.raycastTarget = false;

                Image warning = AddImage("Warning", f, Ui("22_warning_panel_reconstructed"));
                Sprite warningSprite = warning.sprite;
                float warningWidth = Mathf.Min(1500, 80 * warningSprite.rect.width / warningSprite.rect.height);
                Place(warning.rectTransform, 1024, 1005, warningWidth, 80);
                Image warningKey = AddImage("WarningKey", warning.transform, Ui("09_key_locked"));
                warningKey.rectTransform.anchorMin = warningKey.rectTransform.anchorMax = new Vector2(0, .5f);
                warningKey.rectTransform.pivot = new Vector2(0, .5f);
                warningKey.rectTransform.anchoredPosition = new Vector2(48, 0);
                warningKey.rectTransform.sizeDelta = new Vector2(56, 56);
                warningKey.raycastTarget = false;
                Text warningText = AddText("WarningText", warning.transform, font, 28, TextAnchor.MiddleCenter, _ink, 0, 0, 0, 0);
                Stretch(warningText.rectTransform, 150, 8, -40, -8);
                warningText.raycastTarget = false;
                warning.raycastTarget = false;
                warning.gameObject.SetActive(false);

                var so = new SerializedObject(screen);
                void Set(string name, UnityEngine.Object value) => so.FindProperty(name).objectReferenceValue = value;
                Set("_frame", frame); Set("_title", title); Set("_status", status); Set("_moveHeader", moveHeader);
                Set("_combatHeader", combatHeader); Set("_itemHeader", itemHeader); Set("_reset", reset); Set("_back", back);
                Set("_resetHighlight", resetHighlight); Set("_backHighlight", backHighlight); Set("_warning", warning.gameObject);
                Set("_warningText", warningText); Set("_warningKey", warningKey);
                Set("_breadcrumb", breadcrumb); Set("_help", help); Set("_lockedText", lockedText); Set("_rightCombatHeader", rightCombatHeader);
                Set("_keyNormal", Ui("08_key_normal")); Set("_keySelected", Ui("10_key_selected"));
                Set("_keyLocked", Ui("09_key_locked")); Set("_keyWait", Full(_keyFolder + "base/base_1u_wait.png"));
                SerializedProperty rowList = so.FindProperty("_rows");
                rowList.arraySize = rows.Count;
                for (int i = 0; i < rows.Count; i++)
                {
                    SerializedProperty element = rowList.GetArrayElementAtIndex(i);
                    element.FindPropertyRelative("_action").enumValueIndex = (int)rows[i].action;
                    element.FindPropertyRelative("_label").objectReferenceValue = rows[i].label;
                    element.FindPropertyRelative("_key").objectReferenceValue = rows[i].key;
                    element.FindPropertyRelative("_keyText").objectReferenceValue = rows[i].keyText;
                    element.FindPropertyRelative("_highlight").objectReferenceValue = rows[i].highlight;
                }
                var glyphs = ReadGlyphs();
                SerializedProperty glyphList = so.FindProperty("_glyphs");
                glyphList.arraySize = glyphs.Count;
                for (int i = 0; i < glyphs.Count; i++)
                {
                    SerializedProperty element = glyphList.GetArrayElementAtIndex(i);
                    element.FindPropertyRelative("_key").stringValue = glyphs[i].key;
                    element.FindPropertyRelative("_normal").objectReferenceValue = glyphs[i].normal;
                    element.FindPropertyRelative("_selected").objectReferenceValue = glyphs[i].selected;
                    element.FindPropertyRelative("_locked").objectReferenceValue = glyphs[i].locked;
                    element.FindPropertyRelative("_waiting").objectReferenceValue = ClosestWait(glyphs[i].normal ?? glyphs[i].selected ?? glyphs[i].locked);
                }
                so.ApplyModifiedPropertiesWithoutUndo();

                // 실행 중 생성·설정을 마친 뒤 활성화하도록 비활성 상태로 저장합니다.
                root.SetActive(false);
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, _prefabPath).GetComponent<KeyBindingScreen>();
                ConnectSettings(prefab);
                Debug.Log($"키 설정 프리팹 생성·연결 완료: {_prefabPath}, 키판 그림 {glyphs.Count}개");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        private static void ConnectSettings(KeyBindingScreen prefab)
        {
            GameObject contents = PrefabUtility.LoadPrefabContents(_settingsPath);
            try
            {
                var settings = contents.GetComponent<SettingsScreen>();
                if (settings == null) throw new InvalidOperationException("SettingsScreen 프리팹 루트에 SettingsScreen이 없습니다.");
                var so = new SerializedObject(settings);
                so.FindProperty("_keyBindingsPrefab").objectReferenceValue = prefab;
                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(contents, _settingsPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(contents); }
        }

        // keys/key_X(일반), selected/sel_X(선택), locked/lock_X(잠금) 파일명을 Input System 키 이름으로 묶습니다.
        // 키캡 가로세로 비율과 가장 가까운 대기 키판(1u·1.5u·2u·2.25u·3u)을 고릅니다. 키 이름으로 분류하지 않습니다.
        private static Sprite ClosestWait(Sprite keycap)
        {
            if (keycap == null) return null;
            float ratio = keycap.rect.width / keycap.rect.height;
            return new[] { "1u", "1_5u", "2u", "2_25u", "3u" }.Select(size => Full(_keyFolder + "base/base_" + size + "_wait.png"))
                .OrderBy(wait => Mathf.Abs(wait.rect.width / wait.rect.height - ratio)).First();
        }

        private static List<(string key, Sprite normal, Sprite selected, Sprite locked)> ReadGlyphs()
        {
            var map = new SortedDictionary<string, Sprite[]>(StringComparer.Ordinal);
            void Collect(string folder, string prefix, int slot)
            {
                foreach (string path in Directory.GetFiles(_keyFolder + folder, prefix + "*.png").Select(p => p.Replace('\\', '/')))
                {
                    string key = ControlName(Path.GetFileNameWithoutExtension(path).Substring(prefix.Length));
                    if (key == null) continue;
                    Sprite sprite = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().OrderByDescending(item => item.rect.width * item.rect.height).FirstOrDefault();
                    if (sprite == null) { Debug.LogWarning("스프라이트로 가져오지 않은 키판 그림이라 건너뜁니다: " + path); continue; }
                    if (!map.TryGetValue(key, out Sprite[] slots)) map[key] = slots = new Sprite[3];
                    slots[slot] = sprite;
                }
            }
            Collect("keys", "key_", 0);
            Collect("selected", "sel_", 1);
            Collect("locked", "lock_", 2);
            return map.Select(pair => (pair.Key, pair.Value[0], pair.Value[1], pair.Value[2])).ToList();
        }

        private static string ControlName(string suffix)
        {
            switch (suffix)
            {
                case "Arrow_Up": return "upArrow";
                case "Arrow_Down": return "downArrow";
                case "Arrow_Left": return "leftArrow";
                case "Arrow_Right": return "rightArrow";
                case "Esc": return "escape";
                case "LeftWin": return "leftMeta";
                case "RightWin": return "rightMeta";
                case "Menu": return "contextMenu";
                // Input System 키보드에 대응 키가 없는 그림입니다.
                case "Fn": case "HanEng": case "Hanja": return null;
            }
            return suffix.Length == 1 ? suffix.ToLowerInvariant() : char.ToLowerInvariant(suffix[0]) + suffix.Substring(1);
        }

        // 기본값으로·뒤로는 시안처럼 화면 가운데(x1024)에 세로로 둡니다.
        private static (Text, GameObject) Footer(Transform parent, Font font, string name, float y)
        {
            Transform root = new GameObject(name, typeof(RectTransform)).transform;
            root.SetParent(parent, false);
            Place((RectTransform)root, 1024, y, 520, 52);
            GameObject highlight = Highlight(root, 520);
            Text label = AddText("Label", root, font, 34, TextAnchor.MiddleCenter, _ink, 0, 0, 0, 0);
            Stretch(label.rectTransform);
            return (label, highlight);
        }

        private static Transform RowRoot(Transform parent, string name, int x0, int x1, int y)
        {
            Transform row = new GameObject(name, typeof(RectTransform)).transform;
            row.SetParent(parent, false);
            Place((RectTransform)row, (x0 + x1) / 2f, y, x1 - x0 + 40, 70);
            return row;
        }

        // 행 이름(왼쪽)과 키판(오른쪽 끝 정렬)입니다.
        private static (Text, Image) RowContent(Transform row, Font font, Sprite keySprite)
        {
            Text label = AddText("Label", row, font, 32, TextAnchor.MiddleLeft, _ink, 0, 0, 0, 0);
            Stretch(label.rectTransform, 30, 0, -240, 0);
            label.resizeTextForBestFit = true; label.resizeTextMinSize = 18; label.resizeTextMaxSize = 32;
            label.horizontalOverflow = HorizontalWrapMode.Wrap; label.verticalOverflow = VerticalWrapMode.Truncate;
            Image key = AddImage("Key", row, keySprite);
            key.rectTransform.anchorMin = key.rectTransform.anchorMax = new Vector2(1, .5f);
            key.rectTransform.pivot = new Vector2(1, .5f);
            key.rectTransform.anchoredPosition = new Vector2(-30, 0);
            key.rectTransform.sizeDelta = new Vector2(64, 64);
            return (label, key);
        }

        private static GameObject Highlight(Transform row, float width)
        {
            Image band = AddImage("Highlight", row, Ui("21_selection_row_reconstructed"));
            Stretch(band.rectTransform);
            band.raycastTarget = false;
            Image pin = AddImage("Pin", band.transform, Ui("07_selection_pin"));
            pin.SetNativeSize();
            pin.rectTransform.anchorMin = pin.rectTransform.anchorMax = new Vector2(0, .5f);
            pin.rectTransform.pivot = new Vector2(1, .5f);
            pin.rectTransform.anchoredPosition = Vector2.zero;
            pin.raycastTarget = false;
            band.gameObject.SetActive(false);
            return band.gameObject;
        }

        private static void Corner(Transform parent, string sprite, float x, float y, Vector2 pivot)
        {
            Image image = AddImage(sprite, parent, Ui(sprite));
            image.SetNativeSize();
            image.raycastTarget = false;
            image.rectTransform.pivot = pivot;
            image.rectTransform.anchoredPosition = new Vector2(x - 1024, 576 - y);
        }

        private static Sprite Ui(string name) => Full(_uiFolder + name + ".png");

        // 여러 조각으로 잘린 그림이어도 가장 큰(완전한) 스프라이트를 씁니다.
        private static Sprite Full(string path)
        {
            return AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().OrderByDescending(sprite => sprite.rect.width * sprite.rect.height).FirstOrDefault()
                ?? throw new InvalidOperationException("키 설정 UI 스프라이트를 찾지 못했습니다: " + path);
        }

        private static Image AddImage(string name, Transform parent, Sprite sprite)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent, false);
            image.sprite = sprite;
            return image;
        }

        private static Text AddText(string name, Transform parent, Font font, int size, TextAnchor anchor, Color color, float x, float y, float width, float height)
        {
            var text = new GameObject(name, typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            text.transform.SetParent(parent, false);
            text.font = font; text.fontSize = size; text.alignment = anchor; text.color = color;
            text.horizontalOverflow = HorizontalWrapMode.Overflow; text.verticalOverflow = VerticalWrapMode.Overflow;
            if (width > 0) Place(text.rectTransform, x, y, width, height);
            return text;
        }

        // 시안 좌표(왼쪽 위 원점)의 중심을 Frame 중심 기준 위치로 바꿉니다.
        private static void Place(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(x - 1024, 576 - y);
        }

        private static void Stretch(RectTransform rect, float left = 0, float bottom = 0, float right = 0, float top = 0)
        {
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom); rect.offsetMax = new Vector2(right, top);
        }
    }
}
