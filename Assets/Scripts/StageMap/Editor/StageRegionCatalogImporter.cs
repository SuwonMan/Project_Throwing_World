using System;
using System.Collections.Generic;
using System.IO;
using ThrowingWorld.StageMap;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public sealed class StageRegionCatalogImporter : AssetPostprocessor
{
    private const string Source = "Assets/Data/StageMap/StageRegions.csv";
    private const string Target = "Assets/Resources/StageMap/RegionCatalog.asset";
    static StageRegionCatalogImporter() { EditorApplication.delayCall += Import; }
    private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] old)
    {
        if (Array.IndexOf(imported, Source) >= 0) EditorApplication.delayCall += Import;
    }

    [MenuItem("Tools/Stage Map/Import Region Catalog")]
    public static void Import()
    {
        if (!File.Exists(Source)) return;
        try
        {
            var rows = new List<StageRegionDefinition>();
            using (var reader = new StreamReader(Source))
            {
                if (reader.ReadLine()?.TrimStart('\uFEFF') != "theme_id,theme_name,stage_order,region_id,region_name,region_display_name")
                    throw new InvalidDataException("Invalid region CSV header.");
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    var fields = line.Split(',');
                    if (fields.Length != 6 || !int.TryParse(fields[2], out int order)) throw new InvalidDataException("Invalid region CSV row.");
                    rows.Add(new StageRegionDefinition { themeId = fields[0], themeName = fields[1], order = order, regionId = fields[3], regionName = fields[4], regionDisplayName = fields[5].Trim() });
                }
            }
            var definitions = rows.ToArray(); StageRunProgress.ValidateCatalog(definitions);
            var asset = AssetDatabase.LoadAssetAtPath<StageRegionCatalog>(Target);
            if (asset != null && asset.regions != null && asset.regions.Length == definitions.Length)
            {
                bool same = true;
                for (int i = 0; i < definitions.Length; i++)
                    same &= JsonUtility.ToJson(asset.regions[i]) == JsonUtility.ToJson(definitions[i]);
                if (same) return;
            }
            if (asset == null) { asset = Create(definitions); AssetDatabase.CreateAsset(asset, Target); }
            else { asset.regions = definitions; EditorUtility.SetDirty(asset); }
            AssetDatabase.SaveAssets();
        }
        catch (Exception error) { Debug.LogError("지역 데이터 변환 실패. 기존 에셋을 보존합니다: " + error.Message); }
    }
    private static StageRegionCatalog Create(StageRegionDefinition[] definitions)
    {
        var asset = ScriptableObject.CreateInstance<StageRegionCatalog>(); asset.regions = definitions; return asset;
    }
}
