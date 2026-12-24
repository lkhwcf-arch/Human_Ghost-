using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HumanGhost.Data.Csv;
using HumanGhost.Data.Infrastructure;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace HumanGhost.Editor.Data
{
    // 원본은 그대로 두고 빌드에 포함할 에셋 참조 목록만 갱신합니다.
    internal sealed class GameDataAssetBuilder : AssetPostprocessor, IPreprocessBuildWithReport
    {
        internal const string AssetPath = "Assets/Data/GameDataAssets.asset";
        public int callbackOrder => 0;

        [InitializeOnLoadMethod]
        private static void ScheduleRefresh() => EditorApplication.delayCall += RefreshWhenReady;

        private static void RefreshWhenReady()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            RefreshAll();
        }

        private static void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets, string[] movedAssets, string[] movedFromAssetPaths)
        {
            if (importedAssets.Concat(deletedAssets).Concat(movedAssets).Concat(movedFromAssetPaths)
                .Any(path => path.StartsWith("Assets/Data/Csv/", StringComparison.Ordinal) || path.StartsWith("Assets/Data/Json/", StringComparison.Ordinal)
                    || path.StartsWith(HealthDisplayPrefabBuilder.PrefabFolder + "/", StringComparison.Ordinal)))
                ScheduleRefresh();
        }

        public void OnPreprocessBuild(BuildReport report) => RefreshAll();

        [MenuItem("인귀/데이터/에셋 목록 갱신")]
        private static void RefreshFromMenu() => RefreshAll();

        private static void RefreshAll()
        {
            Refresh();
            HealthDisplayPrefabBuilder.Refresh();
        }

        internal static GameDataAssets Refresh()
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameDataAssets>(AssetPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<GameDataAssets>();
                AssetDatabase.CreateAsset(asset, AssetPath);
            }
            var serialized = new SerializedObject(asset);
            SetReferences(serialized.FindProperty("_csvFiles"), "Assets/Data/Csv");
            SetReferences(serialized.FindProperty("_jsonFiles"), "Assets/Data/Json");
            SetPresentationClips(serialized.FindProperty("_presentationClips"));
            if (serialized.ApplyModifiedPropertiesWithoutUndo()) AssetDatabase.SaveAssets();
            return asset;
        }

        // 연출 행과 시간표에 적힌 SoundID의 클립을 모읍니다. 기획자가 다른 소리 번호를 적어도 코드·프리팹 수정 없이 재생됩니다.
        private static void SetPresentationClips(SerializedProperty property)
        {
            var ids = new HashSet<string>(ReadCsv("PresentationCue").Select(row => row.Get("SoundID")), StringComparer.Ordinal);
            const string folder = "Assets/Data/Json/presentation";
            if (Directory.Exists(folder))
                foreach (string path in Directory.GetFiles(folder, "*.json"))
                    foreach (JToken id in JObject.Parse(File.ReadAllText(path)).SelectTokens("Tracks[*].SoundID")) ids.Add(id.ToString());
            string[] addresses = ReadCsv("Sound").Where(row => ids.Contains(row.Get("ID"))).Select(row => row.Get("Address"))
                .Distinct(StringComparer.Ordinal).OrderBy(address => address, StringComparer.Ordinal).ToArray();
            if (property.arraySize != addresses.Length) property.arraySize = addresses.Length;
            for (int index = 0; index < addresses.Length; index++)
            {
                AudioClip clip = _audioExtensions.Select(extension => AssetDatabase.LoadAssetAtPath<AudioClip>(addresses[index] + extension))
                    .FirstOrDefault(found => found != null);
                if (clip == null) throw new BuildFailedException("연출이 쓰는 소리 파일을 찾지 못했습니다: " + addresses[index]);
                SerializedProperty entry = property.GetArrayElementAtIndex(index);
                SerializedProperty address = entry.FindPropertyRelative("_address"), reference = entry.FindPropertyRelative("_clip");
                if (address.stringValue != addresses[index]) address.stringValue = addresses[index];
                if (reference.objectReferenceValue != clip) reference.objectReferenceValue = clip;
            }
        }
        private static readonly string[] _audioExtensions = { ".wav", ".ogg", ".mp3" };
        private static IEnumerable<CsvRow> ReadCsv(string table)
        {
            string path = "Assets/Data/Csv/" + table + ".csv";
            return new CsvParser().Read(File.ReadAllText(path), path).Rows;
        }

        private static void SetReferences(SerializedProperty property, string folder)
        {
            TextAsset[] files = AssetDatabase.FindAssets("t:TextAsset", new[] { folder }).Select(AssetDatabase.GUIDToAssetPath)
                .OrderBy(path => path, StringComparer.Ordinal).Select(AssetDatabase.LoadAssetAtPath<TextAsset>).ToArray();
            if (property.arraySize != files.Length) property.arraySize = files.Length;
            for (int index = 0; index < files.Length; index++)
                if (property.GetArrayElementAtIndex(index).objectReferenceValue != files[index])
                    property.GetArrayElementAtIndex(index).objectReferenceValue = files[index];
        }
    }
}
