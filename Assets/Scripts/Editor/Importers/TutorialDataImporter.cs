using System;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEngine;

namespace ThrowingWorld.Editor
{
    public static class TutorialDataImporter
    {
        public const string CsvPath = "Assets/Data/Tutorial.csv";
        public const string AssetPath = "Assets/Resources/TutorialData.asset";

        [MenuItem("Tools/Throwing World/Import Tutorial CSV")]
        public static void Import() => ImportFiles(CsvPath, AssetPath);

        public static void ImportFiles(string csvPath, string assetPath)
        {
            var data = TutorialCsvReader.ReadFile(csvPath);
            var existing = AssetDatabase.LoadMainAssetAtPath(assetPath);
            if (existing != null && existing is not TutorialData)
                throw new InvalidOperationException("Unexpected asset type at " + assetPath);
            var asset = existing as TutorialData ?? ScriptableObject.CreateInstance<TutorialData>();
            asset.SetImportedData(data.Battle, data.Steps);
            if (existing == null) AssetDatabase.CreateAsset(asset, assetPath);
            else EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
            Debug.Log($"Tutorial import complete: {data.Steps.Length} steps.");
        }
    }
}
