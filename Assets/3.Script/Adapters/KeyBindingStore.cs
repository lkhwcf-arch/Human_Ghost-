using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace HumanGhost.Gameplay.Adapters
{
    // 사용자 키 설정 파일입니다(2026-12-01). settings.json·세이브·콘텐츠 데이터와 분리하며 설정 파일과 같은 교체 저장을 씁니다.
    // 없거나 형식·행동·키가 하나라도 잘못되면 부분 적용하지 않고 기본(A안)으로 시작합니다.
    public static class KeyBindingStore
    {
        private const int _version = 1;
        [Serializable] private sealed class Entry { public string Action; public string Key; }
        [Serializable] private sealed class Payload { public int Version; public Entry[] Keys; }

        private static string FilePath => Path.Combine(Application.persistentDataPath, "keyboard-bindings.json");

        public static KeyBindings Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return new KeyBindings();
                Payload data = JsonUtility.FromJson<Payload>(File.ReadAllText(FilePath));
                if (data != null && data.Version == _version && data.Keys != null && data.Keys.Length == KeyBindings.ActionCount)
                {
                    var entries = new List<KeyValuePair<string, string>>(data.Keys.Length);
                    foreach (Entry entry in data.Keys)
                        if (entry != null) entries.Add(new KeyValuePair<string, string>(entry.Action, entry.Key));
                    if (KeyBindings.TryCreate(entries, out KeyBindings loaded)) return loaded;
                }
                Debug.LogWarning("키 설정 파일의 형식이나 값이 올바르지 않아 기본(A안)으로 시작합니다.");
            }
            catch (Exception error)
            {
                Debug.LogWarning("키 설정 파일을 읽지 못해 기본(A안)으로 시작합니다.\n" + error.Message);
            }
            return new KeyBindings();
        }

        // 실패하면 예외를 그대로 전달합니다. 호출자(KeyBindingMenu)가 이전 키를 유지합니다.
        public static void Save(KeyBindings bindings)
        {
            if (bindings == null) throw new ArgumentNullException(nameof(bindings));
            var keys = new Entry[KeyBindings.ActionCount];
            for (int i = 0; i < keys.Length; i++)
                keys[i] = new Entry { Action = ((KeyAction)i).ToString(), Key = bindings.Read((KeyAction)i) };
            AtomicTextFile.Write(FilePath, JsonUtility.ToJson(new Payload { Version = _version, Keys = keys }));
        }
    }
}
