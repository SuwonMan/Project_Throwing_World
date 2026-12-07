using System;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEngine;

namespace ThrowingWorld.Editor
{
    public static class GoldDataImporter
    {
        public const string CsvPath = "Assets/Data/Gold.csv";
        public const string AssetPath = "Assets/Resources/GoldCatalog.asset";

        [MenuItem("Tools/Throwing World/Import Gold CSV")]
        public static void Import() => ImportFiles(CsvPath, CombatantDataImporter.CharacterCsvPath, AssetPath);

        public static void ImportFiles(string goldCsvPath, string characterCsvPath, string assetPath)
        {
            var data = GoldCsvReader.ReadFile(goldCsvPath);
            // A lower cap must also validate every character's starting balance before replacing the catalog.
            CombatantCsvReader.ReadFile(characterCsvPath, false, data.MaxGold);
            var existing = AssetDatabase.LoadMainAssetAtPath(assetPath);
            if (existing != null && existing is not GoldCatalog)
                throw new InvalidOperationException("Unexpected asset type at " + assetPath);
            var catalog = existing as GoldCatalog ?? ScriptableObject.CreateInstance<GoldCatalog>();
            catalog.SetImportedData(data.MaxGold, data.ValueId, data.Values);
            if (existing == null) AssetDatabase.CreateAsset(catalog, assetPath);
            else EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssetIfDirty(catalog);
            Debug.Log($"Gold import complete: max_gold {data.MaxGold}, {data.Values.Length} value records.");
        }
    }
}
