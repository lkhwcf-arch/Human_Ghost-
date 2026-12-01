using System;
using HumanGhost.Gameplay.Adapters;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;

namespace HumanGhost.Gameplay.Presentation
{
    // 키 설정 화면(2026-12-01)입니다. SettingsScreen이 직렬화된 같은 프리팹을 자식으로 만들어 타이틀·일시정지에서 재사용합니다.
    // 메뉴 이동·결정·뒤로는 부모 설정 화면이 전달하고, 새 키는 대기 상태에서만 키보드를 직접 읽습니다.
    // 규칙·저장은 KeyBindingMenu가 소유하며 이 화면은 표시와 입력 전달만 담당합니다. 키판 그림은 직렬화 목록으로만 받습니다.
    public sealed class KeyBindingScreen : MonoBehaviour
    {
        [Serializable]
        private sealed class Row
        {
            [SerializeField] private KeyAction _action = KeyAction.MoveUp;
            [SerializeField] private Text _label = null;
            [SerializeField] private Image _key = null;
            [SerializeField] private Text _keyText = null;
            [SerializeField] private GameObject _highlight = null;
            public KeyAction Action => _action;
            public Text Label => _label;
            public Image Key => _key;
            public Text KeyText => _keyText;
            public GameObject Highlight => _highlight;
        }

        // 키 이름은 Input System 키 컨트롤 이름(예: z, upArrow, leftShift, 1, numpad8)입니다.
        [Serializable]
        private sealed class Glyph
        {
            [SerializeField] private string _key = "";
            [SerializeField] private Sprite _normal = null, _selected = null, _locked = null;
            // 새 키 대기 중 이 키 길이에 맞는 빈 대기 키판(base_*_wait)입니다.
            [SerializeField] private Sprite _waiting = null;
            public string Key => _key;
            public Sprite Normal => _normal;
            public Sprite Selected => _selected;
            public Sprite Locked => _locked;
            public Sprite Waiting => _waiting;
        }

        private const int _referenceWidth = 2048, _referenceHeight = 1152;
        [SerializeField] private RectTransform _frame = null;
        [SerializeField] private Text _title = null, _status = null, _moveHeader = null, _combatHeader = null, _itemHeader = null;
        // 시안의 고정 안내입니다. 빵부스러기·하단 조작 도움말·Esc 잠금 행 이름·오른쪽 전투 머리글입니다.
        [SerializeField] private Text _breadcrumb = null, _help = null, _lockedText = null, _rightCombatHeader = null;
        [SerializeField] private Text _reset = null, _back = null;
        [SerializeField] private GameObject _resetHighlight = null, _backHighlight = null;
        [SerializeField] private GameObject _warning = null;
        [SerializeField] private Text _warningText = null;
        [SerializeField] private Image _warningKey = null;
        [SerializeField] private Row[] _rows = Array.Empty<Row>();
        [SerializeField] private Glyph[] _glyphs = Array.Empty<Glyph>();
        [SerializeField] private Sprite _keyNormal = null, _keySelected = null, _keyLocked = null, _keyWait = null;
        private KeyBindingMenu _menu;
        private LanguageTextSource _text;
        private LanguageCode _language;
        private Action _closed;
        // 열기·입력 대기 진입·키 확정/취소·초기화 경계의 프레임입니다. 선택만 바뀌는 변경(포인터 진입 등)은 기록하지 않습니다.
        private int _boundaryFrame;
        private bool _wasWaiting;
        private KeyBindings _shownBindings;
        private bool _blocked, _connected;
        private bool CanInteract => !_blocked && _menu != null && Time.frameCount > _boundaryFrame;
        public bool IsOpen => _menu != null;

        public void Open(LanguageTextSource text, LanguageCode language, Action closed)
        {
            if (IsOpen) throw new InvalidOperationException("이미 열린 키 설정 화면입니다.");
            RequireReferences();
            _text = text ?? throw new ArgumentNullException(nameof(text));
            _language = language; _closed = closed;
            _menu = new KeyBindingMenu(KeyboardControls.CopyBindings(), KeyBindingStore.Save, KeyboardControls.SetBindings);
            _menu.Changed += OnMenuChanged;
            _menu.Failed += OnFailed;
            // 연 프레임의 결정 입력을 키 대기로 이어 받지 않습니다.
            _boundaryFrame = Time.frameCount;
            _wasWaiting = false;
            _shownBindings = _menu.Current;
            Connect();
            gameObject.SetActive(true);
            FitFrame();
            Render();
        }

        // 오류 팝업 등 외부 잠금입니다. 잠기면 입력 대기를 취소합니다.
        public void SetBlocked(bool blocked)
        {
            _blocked = blocked;
            if (blocked && _menu != null && _menu.IsWaiting) _menu.Back();
        }

        public void Move(int direction) { if (CanInteract) _menu.Move(direction); }
        public void Side(int direction) { if (CanInteract) _menu.Side(direction); }
        public void Submit() { if (CanInteract && _menu.Submit()) Close(); }
        public void Back() { if (CanInteract && _menu.Back()) Close(); }

        public void Close()
        {
            if (_menu == null) return;
            _menu.Changed -= OnMenuChanged;
            _menu.Failed -= OnFailed;
            _menu = null;
            Action closed = _closed;
            _closed = null;
            // 부모 비활성화 중에는 상태만 정리합니다. 부모가 다시 열 때 이 화면을 숨깁니다.
            if (gameObject.activeInHierarchy) gameObject.SetActive(false);
            closed?.Invoke();
        }

        private void OnDisable() => Close();

        private void Update()
        {
            if (_blocked || _menu == null || !_menu.IsWaiting || Time.frameCount <= _boundaryFrame) return;
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;
            foreach (KeyControl key in keyboard.allKeys)
            {
                if (key == null || !key.wasPressedThisFrame) continue;
                KeyboardControls.NoteDevice(keyboard);
                // Esc는 보통 부모 메뉴의 뒤로가 먼저 대기를 취소합니다. 남은 경우에도 대기 취소만 합니다.
                if (key.keyCode == UnityEngine.InputSystem.Key.Escape) _menu.Back();
                else _menu.Press(key.name);
                return;
            }
        }

        private void OnMenuChanged()
        {
            // 대기 진입·취소·키 확정·초기화가 일어난 프레임의 메뉴 입력(새 키 눌림의 결정·Esc 등)은 다음 프레임부터 받습니다.
            // 선택만 바뀐 경우는 막지 않아 포인터 진입과 같은 프레임의 클릭도 바로 대기로 들어갑니다.
            if (_menu.IsWaiting != _wasWaiting || !ReferenceEquals(_menu.Current, _shownBindings)) _boundaryFrame = Time.frameCount;
            _wasWaiting = _menu.IsWaiting;
            _shownBindings = _menu.Current;
            Render();
        }

        private void OnFailed(Exception error) => Debug.LogException(error, this);

        private void RequireReferences()
        {
            foreach (var item in new (UnityEngine.Object, string)[] { (_frame, "배치 틀"), (_title, "제목"), (_status, "현재 상태"), (_moveHeader, "이동 머리글"),
                (_combatHeader, "왼쪽 전투 머리글"), (_rightCombatHeader, "오른쪽 전투 머리글"), (_itemHeader, "아이템 머리글"),
                (_breadcrumb, "빵부스러기"), (_help, "조작 도움말"), (_lockedText, "Esc 잠금 행 이름"), (_reset, "기본값으로"), (_back, "뒤로"), (_resetHighlight, "기본값 선택 표시"),
                (_backHighlight, "뒤로 선택 표시"), (_warning, "경고창"), (_warningText, "경고 문구"), (_warningKey, "경고 키판"),
                (_keyNormal, "기본 키판"), (_keySelected, "선택 키판"), (_keyLocked, "잠금 키판"), (_keyWait, "대기 키판") })
                if (item.Item1 == null) throw new InvalidOperationException($"키 설정 화면의 {item.Item2} 참조가 없습니다. KeyBindingScreen 프리팹 연결을 확인해 주세요.");
            if (_rows.Length != KeyBindings.ActionCount) throw new InvalidOperationException($"키 설정 화면의 행은 {KeyBindings.ActionCount}개여야 합니다.");
            var seen = new bool[KeyBindings.ActionCount];
            foreach (Row row in _rows)
            {
                int index = row == null ? -1 : (int)row.Action;
                if (index < 0 || index >= seen.Length || seen[index] || row.Label == null || row.Key == null || row.KeyText == null || row.Highlight == null)
                    throw new InvalidOperationException("키 설정 화면의 행 참조가 비었거나 같은 행동이 중복됩니다. KeyBindingScreen 프리팹 연결을 확인해 주세요.");
                seen[index] = true;
            }
        }

        private void Connect()
        {
            if (_connected) return;
            _connected = true;
            foreach (Row row in _rows)
            {
                int item = (int)row.Action;
                MenuText.Connect(row.Label.gameObject, () => Hover(item), () => Click(item));
                MenuText.Connect(row.Key.gameObject, () => Hover(item), () => Click(item));
            }
            MenuText.Connect(_reset.gameObject, () => Hover(KeyBindingMenu.ResetItem), () => Click(KeyBindingMenu.ResetItem));
            MenuText.Connect(_back.gameObject, () => Hover(KeyBindingMenu.BackItem), () => Click(KeyBindingMenu.BackItem));
        }

        private void Hover(int item) { if (CanInteract && !_menu.IsWaiting) _menu.Select(item); }
        private void Click(int item)
        {
            if (!CanInteract || _menu.IsWaiting) return;
            _menu.Select(item);
            if (_menu.Submit()) Close();
        }

        // 기준 해상도(2048x1152) 시안을 화면 비율에 맞게 여백을 남기고 줄입니다.
        private void FitFrame()
        {
            Rect area = ((RectTransform)transform).rect;
            float scale = Mathf.Min(area.width / _referenceWidth, area.height / _referenceHeight);
            if (scale > 0f) _frame.localScale = new Vector3(scale, scale, 1f);
        }

        private void OnRectTransformDimensionsChange() { if (_frame != null) FitFrame(); }

        private void Render()
        {
            if (_menu == null) return;
            KeyBindings keys = _menu.Current;
            _title.text = Pick("키 설정", "Key Settings");
            _status.text = StatusText(keys.IsDefault, _language);
            _moveHeader.text = _text.ReadUi(51305, _language);
            _combatHeader.text = Pick("전투", "Combat");
            _rightCombatHeader.text = _combatHeader.text;
            _itemHeader.text = Pick("아이템", "Items");
            _breadcrumb.text = _text.ReadUi(51201, _language) + " > " + Pick("조작", "Controls");
            _help.text = Pick("↑↓ 행동 · ←→ 열 · Enter 새 키 · Esc 뒤로 · 바로 저장",
                "↑↓ Action · ←→ Column · Enter New key · Esc Back · Saved instantly");
            _lockedText.text = Pick("메뉴 · 뒤로 (변경 불가)", "Menu · Back (locked)");
            _reset.text = Pick("기본값으로", "Reset to Default");
            _back.text = _text.ReadUi(51404, _language);
            foreach (Row row in _rows)
            {
                bool selected = _menu.Selected == (int)row.Action;
                row.Label.text = ActionName(row.Action);
                SetColor(row.Label, selected);
                row.Highlight.SetActive(selected);
                ShowKey(row.Key, row.KeyText, keys.Read(row.Action), selected, selected && _menu.IsWaiting);
            }
            SetColor(_reset, _menu.Selected == KeyBindingMenu.ResetItem);
            SetColor(_back, _menu.Selected == KeyBindingMenu.BackItem);
            _resetHighlight.SetActive(_menu.Selected == KeyBindingMenu.ResetItem);
            _backHighlight.SetActive(_menu.Selected == KeyBindingMenu.BackItem);
            RenderWarning();
        }

        private void RenderWarning()
        {
            string message = _menu.IsWaiting ? Pick("새 키를 누르세요 · Esc 취소", "Press a new key · Esc to cancel")
                : _menu.Notice == KeyBindingNotice.Conflict ? string.Format(Pick("이미 '{0}'에 쓰는 키입니다. 이전 키를 유지합니다.", "Already used by '{0}'. Previous key kept."), ActionName(_menu.ConflictAction))
                : _menu.Notice == KeyBindingNotice.Reserved ? Pick("메뉴·시스템 고정 키는 지정할 수 없습니다.", "This key is reserved.")
                : _menu.Notice == KeyBindingNotice.Unsupported ? Pick("지원하지 않는 키입니다.", "This key is not supported.")
                : _menu.Notice == KeyBindingNotice.SaveFailed ? Pick("저장하지 못해 이전 키를 유지합니다.", "Could not save. Previous keys kept.")
                : null;
            // 하단 한 줄을 도움말과 경고가 나눠 씁니다. 경고·대기 안내가 있으면 그것을 보입니다.
            _warning.SetActive(message != null);
            _help.gameObject.SetActive(message == null);
            if (message == null) return;
            _warningText.text = message;
            bool rejected = !_menu.IsWaiting && _menu.Notice != KeyBindingNotice.SaveFailed && _menu.RejectedKey != null;
            _warningKey.gameObject.SetActive(rejected);
            if (!rejected) return;
            Glyph glyph = FindGlyph(_menu.RejectedKey);
            Sprite sprite = _menu.Notice == KeyBindingNotice.Conflict ? glyph?.Normal : glyph?.Locked;
            _warningKey.sprite = sprite != null ? sprite : _keyLocked;
            FitKey(_warningKey);
        }

        // 같은 키의 상태별 완성 키판을 우선 쓰고, 그림이 없으면 일반 키판 위에 키 이름을 씁니다.
        private void ShowKey(Image image, Text label, string key, bool selected, bool waiting)
        {
            // 대기 중에도 현재 키의 글리프로 같은 길이의 대기 키판을 고릅니다. 없으면 단일칸 _keyWait입니다.
            Glyph glyph = FindGlyph(key);
            string caption = "";
            Sprite sprite;
            if (waiting)
            {
                sprite = glyph?.Waiting != null ? glyph.Waiting : _keyWait;
                // 짧은 키판(가로 < 세로 2배)에는 긴 문장 대신 짧은 문구를 씁니다. 하단 대기 안내는 그대로입니다.
                caption = sprite.rect.width < 2 * sprite.rect.height ? Pick("새 키", "Key") : Pick("새 키 누르기", "Press new key");
            }
            else
            {
                sprite = glyph == null ? null : selected && glyph.Selected != null ? glyph.Selected : glyph.Normal;
                if (sprite == null)
                {
                    sprite = selected ? _keySelected : _keyNormal;
                    caption = KeyboardControls.DisplayKey(key, id => _text.ReadUi(id, _language));
                }
            }
            image.sprite = sprite;
            FitKey(image);
            label.text = caption;
            // 대기는 붉은 글씨, 검은 키판 위 대체 이름은 밝은 글씨(선택은 금빛)로 상태별 색을 명시합니다.
            label.color = waiting ? new Color(.80f, .12f, .08f) : selected ? new Color(1f, .86f, .55f) : new Color(.96f, .93f, .86f);
            label.gameObject.SetActive(caption.Length > 0);
        }

        // 높이는 프리팹 값을 유지하고 너비를 그림 비율에 맞춥니다. 오른쪽 기준점이면 열 끝에 맞춰 정렬됩니다.
        private static void FitKey(Image image)
        {
            Rect size = image.sprite.rect;
            RectTransform rect = image.rectTransform;
            rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, rect.rect.height * size.width / size.height);
        }

        private Glyph FindGlyph(string key)
        {
            if (key == null) return null;
            foreach (Glyph glyph in _glyphs)
                if (glyph != null && string.Equals(glyph.Key, key, StringComparison.OrdinalIgnoreCase)) return glyph;
            return null;
        }

        private string ActionName(KeyAction action)
        {
            switch (action)
            {
                case KeyAction.MoveUp: return Pick("위 · 오르기 / 위 보기", "Up · Climb / Look up");
                case KeyAction.MoveDown: return Pick("아래 · 내리기 / 아래 보기", "Down · Descend / Look down");
                case KeyAction.MoveLeft: return Pick("왼쪽", "Left");
                case KeyAction.MoveRight: return Pick("오른쪽", "Right");
                case KeyAction.Jump: return _text.ReadUi(51306, _language);
                case KeyAction.Attack: return _text.ReadUi(51307, _language);
                case KeyAction.Roll: return _text.ReadUi(51308, _language);
                case KeyAction.Parry: return Pick("패링", "Parry");
                case KeyAction.Skill: return _text.ReadUi(51314, _language);
                case KeyAction.Herb: return _text.ReadUi(51310, _language);
                case KeyAction.Interact: return _text.ReadUi(51309, _language);
                default: throw new ArgumentOutOfRangeException(nameof(action));
            }
        }

        // 키 설정 전용 짧은 문구입니다. 언어 시트에 문구가 생기면 ID 조회로 바꿉니다.
        private string Pick(string korean, string english) => _language == LanguageCode.English ? english : korean;
        internal static string StatusText(bool isDefault, LanguageCode language) =>
            language == LanguageCode.English ? (isDefault ? "Default (A)" : "Custom") : (isDefault ? "기본(A안)" : "사용자 설정");

        private static void SetColor(Text text, bool selected) =>
            text.color = selected ? new Color(.42f, .08f, .04f) : new Color(.16f, .10f, .06f);
    }
}
