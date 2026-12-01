using System;
using System.Collections.Generic;

namespace HumanGhost.Gameplay
{
    // 키보드에서 다시 지정할 수 있는 행동입니다(2026-12-01). 저장 파일은 이름으로 기록하므로 이름을 바꾸지 않습니다.
    public enum KeyAction { MoveUp = 0, MoveDown = 1, MoveLeft = 2, MoveRight = 3, Jump = 4, Attack = 5, Roll = 6, Parry = 7, Skill = 8, Herb = 9, Interact = 10 }
    public enum KeyBindResult { Changed, Unchanged, Conflict, Reserved, Unsupported }

    // 사용자 키 배치입니다. 키 이름은 Input System 키 컨트롤 이름이며 기본값은 기존 A안입니다.
    // 한 키는 한 행동에만 쓰고, 메뉴·운영체제 고정 키와 키판 그림이 없는 키는 받지 않습니다.
    public sealed class KeyBindings
    {
        public const int ActionCount = 11;
        private static readonly string[] _defaults = { "upArrow", "downArrow", "leftArrow", "rightArrow", "z", "x", "c", "leftShift", "d", "a", "f" };
        // 메뉴(Esc·Enter)와 운영체제가 쓰는 고정 키입니다. 잠금 키판 그림(CustomKey/locked)과 같은 범위입니다.
        private static readonly string[] _reserved = { "escape", "enter", "numpadEnter", "f1", "f2", "f3", "f4", "f5", "f6", "f7", "f8", "f9", "f10", "f11", "f12",
            "leftMeta", "rightMeta", "contextMenu", "numLock", "pause", "printScreen", "scrollLock" };
        // 일반 키판 그림(CustomKey/keys)이 있는 키입니다.
        private static readonly string[] _supported = BuildSupported();
        private static readonly string[] _actionNames = Enum.GetNames(typeof(KeyAction));
        private readonly string[] _keys;

        public KeyBindings() { _keys = (string[])_defaults.Clone(); }
        private KeyBindings(string[] keys) { _keys = keys; }

        public string Read(KeyAction action) => _keys[Index(action)];
        public bool IsDefault => SameKeys(_defaults);
        public KeyBindings Clone() => new KeyBindings((string[])_keys.Clone());
        public bool SameAs(KeyBindings other) => other != null && SameKeys(other._keys);
        public void Reset() => Array.Copy(_defaults, _keys, ActionCount);

        // 바꾸지 못하면 기존 키를 그대로 둡니다. 충돌이면 이미 그 키를 쓰는 행동을 알려 줍니다.
        public KeyBindResult TrySet(KeyAction action, string key, out KeyAction conflict)
        {
            int index = Index(action);
            conflict = action;
            if (IsReserved(key)) return KeyBindResult.Reserved;
            string canonical = Canonical(key);
            if (canonical == null) return KeyBindResult.Unsupported;
            for (int i = 0; i < ActionCount; i++)
            {
                if (!string.Equals(_keys[i], canonical, StringComparison.Ordinal)) continue;
                if (i == index) return KeyBindResult.Unchanged;
                conflict = (KeyAction)i;
                return KeyBindResult.Conflict;
            }
            _keys[index] = canonical;
            return KeyBindResult.Changed;
        }

        public static bool IsReserved(string key) => key != null && Array.Exists(_reserved, item => string.Equals(item, key, StringComparison.OrdinalIgnoreCase));
        // 지원 키의 표준 이름을 돌려줍니다. 지원하지 않으면 null입니다.
        public static string Canonical(string key) => key == null ? null : Array.Find(_supported, item => string.Equals(item, key, StringComparison.OrdinalIgnoreCase));

        // 저장 파일 검증입니다. 모든 행동이 정확히 한 번, 지원 키가 중복 없이 있을 때만 완전한 배치를 만듭니다.
        public static bool TryCreate(IReadOnlyList<KeyValuePair<string, string>> entries, out KeyBindings result)
        {
            result = null;
            if (entries == null || entries.Count != ActionCount) return false;
            var keys = new string[ActionCount];
            foreach (KeyValuePair<string, string> entry in entries)
            {
                // GetNames는 값 순서이며 0부터 연속이라 위치가 곧 행동 값입니다. 숫자 문자열은 받지 않습니다.
                int index = Array.IndexOf(_actionNames, entry.Key);
                if (index < 0 || keys[index] != null) return false;
                string key = IsReserved(entry.Value) ? null : Canonical(entry.Value);
                if (key == null || Array.IndexOf(keys, key) >= 0) return false;
                keys[index] = key;
            }
            result = new KeyBindings(keys);
            return true;
        }

        private bool SameKeys(string[] other)
        {
            for (int i = 0; i < ActionCount; i++)
                if (!string.Equals(_keys[i], other[i], StringComparison.Ordinal)) return false;
            return true;
        }

        private static int Index(KeyAction action)
        {
            int index = (int)action;
            if (index < 0 || index >= ActionCount) throw new ArgumentOutOfRangeException(nameof(action));
            return index;
        }

        private static string[] BuildSupported()
        {
            var keys = new List<string>();
            for (char letter = 'a'; letter <= 'z'; letter++) keys.Add(letter.ToString());
            for (int digit = 0; digit <= 9; digit++) { keys.Add(digit.ToString()); keys.Add("numpad" + digit); }
            keys.AddRange(new[] { "upArrow", "downArrow", "leftArrow", "rightArrow", "space", "leftShift", "rightShift", "leftCtrl", "rightCtrl",
                "leftAlt", "rightAlt", "tab", "capsLock", "backspace", "backquote", "minus", "equals", "leftBracket", "rightBracket", "backslash",
                "semicolon", "quote", "comma", "period", "slash", "insert", "delete", "home", "end", "pageUp", "pageDown",
                "numpadDivide", "numpadMultiply", "numpadMinus", "numpadPlus", "numpadPeriod" });
            return keys.ToArray();
        }
    }
}
