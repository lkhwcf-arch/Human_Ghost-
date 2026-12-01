using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace HumanGhost.Gameplay.Adapters
{
    // 한 사용자의 키보드 설정을 공유하며 실제 액션은 각 소비자가 복제하여 소유합니다.
    // 2026-12-01부터 프리셋(A/B/스컬) 대신 행동별 키(KeyBindings, 기본 A안)를 사용합니다. 게임패드 바인딩은 건드리지 않습니다.
    public static class KeyboardControls
    {
        private static KeyBindings _bindings = new KeyBindings();
        public static event Action Changed;
        public static bool LastDeviceWasGamepad { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Initialize()
        {
            Changed = null;
            _bindings = KeyBindingStore.Load();
            LastDeviceWasGamepad = false;
        }

        public static void NoteDevice(InputDevice device)
        {
            if (device is Keyboard || device is Mouse) LastDeviceWasGamepad = false;
            else if (device is Gamepad) LastDeviceWasGamepad = true;
        }

        // 기존 공개 API 호환입니다. 프리셋 선택은 없어졌으므로 항상 A안이며, 구 프리셋 요청은 사용자 키를 바꾸지 않습니다.
        public static KeyboardLayout Layout => KeyboardLayout.Arrows;
        public static void SetLayout(KeyboardLayout layout)
        {
            if (!Enum.IsDefined(typeof(KeyboardLayout), layout)) throw new ArgumentOutOfRangeException(nameof(layout));
        }

        public static KeyBindings CopyBindings() => _bindings.Clone();

        // 저장은 호출자(KeyBindingMenu)가 먼저 마칩니다. 소비자 예외는 격리하지 않고 호출자에게 전달합니다.
        public static void SetBindings(KeyBindings bindings)
        {
            if (bindings == null) throw new ArgumentNullException(nameof(bindings));
            if (_bindings.SameAs(bindings)) return;
            _bindings = bindings.Clone();
            Changed?.Invoke();
        }

        private static string ReadKeyboardKey(string action)
        {
            switch (action)
            {
                case "Jump": return _bindings.Read(KeyAction.Jump);
                case "Attack": return _bindings.Read(KeyAction.Attack);
                case "Roll": return _bindings.Read(KeyAction.Roll);
                case "Parry": return _bindings.Read(KeyAction.Parry);
                case "Skill": case "Skill1": return _bindings.Read(KeyAction.Skill);
                case "Herb": case "Heal": return _bindings.Read(KeyAction.Herb);
                case "Interact": return _bindings.Read(KeyAction.Interact);
                default: return null;
            }
        }
        internal static string KeyboardBinding(string action)
        {
            string key = ReadKeyboardKey(action);
            return key == null ? null : "<Keyboard>/" + key;
        }

        public static string ReadActionKey(string action) => ReadActionKeyCore(action, null);

        // 이름 있는 키(Shift·Space)는 UI_Lang 문구로 바꿔 언어를 따릅니다. 글자 키·기호는 그대로 둡니다.
        public static string ReadActionKey(string action, Func<int, string> readUi)
        {
            if (readUi == null) throw new ArgumentNullException(nameof(readUi));
            return ReadActionKeyCore(action, readUi);
        }

        private static string ReadActionKeyCore(string action, Func<int, string> readUi)
        {
            string Key(KeyAction value) => DisplayKey(_bindings.Read(value), readUi);
            switch (action)
            {
                case "Move": return Key(KeyAction.MoveLeft) + " " + Key(KeyAction.MoveUp) + " " + Key(KeyAction.MoveDown) + " " + Key(KeyAction.MoveRight);
                case "CameraLook": return Key(KeyAction.MoveUp) + " / " + Key(KeyAction.MoveDown);
                case "DropThrough": return Key(KeyAction.MoveDown) + " + " + Key(KeyAction.Jump);
                case "Execute": case "Shrine": action = "Interact"; break;
            }
            string key = ReadKeyboardKey(action);
            if (key == null) throw new ArgumentException("입력 안내에 연결할 동작이 없습니다: " + action, nameof(action));
            return DisplayKey(key, readUi);
        }

        // 키 이름을 화면 표시 문구로 바꿉니다. readUi가 있으면 Shift·Space는 언어 문구를 씁니다.
        public static string DisplayKey(string key, Func<int, string> readUi = null)
        {
            switch (key)
            {
                case "upArrow": return "↑";
                case "downArrow": return "↓";
                case "leftArrow": return "←";
                case "rightArrow": return "→";
                case "leftShift": return readUi != null ? readUi(51318) : "Left Shift";
                case "rightShift": return readUi != null ? readUi(51319) : "Right Shift";
                case "space": return readUi != null ? readUi(51320) : "Space";
            }
            string name = InputControlPath.ToHumanReadableString("<Keyboard>/" + key, InputControlPath.HumanReadableStringOptions.OmitDevice);
            return name.Length == 1 ? name.ToUpperInvariant() : name;
        }

        public static string[] ReadActionKeys()
        {
            return new[] { ReadActionKey("Move"), ReadActionKey("Jump"), ReadActionKey("DropThrough"),
                ReadActionKey("Attack"), ReadActionKey("Roll"), ReadActionKey("Parry"), ReadActionKey("Skill"), ReadActionKey("Herb"), ReadActionKey("Interact") };
        }

        // 행동마다 첫 키보드 바인딩만 현재 키로 바꾸고 나머지 키보드 바인딩(B안·미사용 행동의 키)은 비웁니다.
        public static void Apply(InputActionAsset asset)
        {
            InputActionMap player = asset.FindActionMap("Player");
            if (player == null) return;
            foreach (InputAction action in player.actions)
            {
                string mapped = KeyboardBinding(action.name);
                bool mappedKeyboard = false;
                var moveFilled = new bool[4];
                for (int i = 0; i < action.bindings.Count; i++)
                {
                    InputBinding binding = action.bindings[i];
                    string path = binding.path;
                    if (binding.isComposite || path == null || !path.StartsWith("<Keyboard>/", StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (action.name == "Move")
                    {
                        int direction = binding.isPartOfComposite ? Array.IndexOf(new[] { "up", "down", "left", "right" }, binding.name) : -1;
                        bool first = direction >= 0 && !moveFilled[direction];
                        action.ApplyBindingOverride(i, first ? "<Keyboard>/" + _bindings.Read((KeyAction)((int)KeyAction.MoveUp + direction)) : "");
                        if (first) moveFilled[direction] = true;
                    }
                    else
                    {
                        action.ApplyBindingOverride(i, mapped != null && !mappedKeyboard ? mapped : "");
                        if (mapped != null) mappedKeyboard = true;
                    }
                }
            }
        }
    }
}
