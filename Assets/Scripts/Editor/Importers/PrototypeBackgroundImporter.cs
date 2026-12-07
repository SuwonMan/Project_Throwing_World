using System;
using System.Collections.Generic;
using System.Linq;
using ThrowingWorld.Core;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEngine;

namespace ThrowingWorld.Editor
{
    public static class PrototypeBackgroundImporter
    {
        private const string CsvPath = "Assets/Data/Backgrounds.csv";
        private const string AssetPath = "Assets/Resources/" + PrototypeBackgroundCatalog.ResourcePath + ".asset";
        private const string ImageFolder = "Assets/Resources/Backgrounds/Images/";


        [MenuItem("Tools/Throwing World/Import Prototype Backgrounds")]
        public static void Import()
        {
            var rows = CsvFileReader.ReadRows(CsvFileReader.ReadText(CsvPath));
            if (rows.Count < 2 || CsvTableLayout.Cell(rows[0].Fields, 0) != "backgrounds_resources" ||
                !rows[1].Fields.SequenceEqual(new[] { "area_id", "panel_id", "floor_id" }))
                throw new FormatException($"{CsvPath}: expected backgrounds_resources with area_id, panel_id and floor_id.");

            var areas = new Dictionary<string, PrototypeBackgroundCatalog.Layers>(StringComparer.Ordinal);
            foreach (var (line, fields) in rows.Skip(2))
            {
                if (fields.All(string.IsNullOrWhiteSpace)) continue;
                if (fields.Count != 3 || fields.Any(string.IsNullOrWhiteSpace))
                    throw new FormatException($"{CsvPath} row {line}: expected an area, panel and floor.");

                var area = fields[0].Trim();
                var layers = new PrototypeBackgroundCatalog.Layers(
                    LoadTexture(fields[1].Trim(), line), LoadTexture(fields[2].Trim(), line));
                if (!areas.TryAdd(area, layers))
                    throw new FormatException($"{CsvPath} row {line}: duplicate area '{area}'.");
            }

            var floorLayers = RunStageRules.LandRegionIds.Select(area => areas.TryGetValue(area, out var layers)
                ? layers
                : throw new FormatException($"{CsvPath}: missing area '{area}'.")).ToArray();

            var existing = AssetDatabase.LoadMainAssetAtPath(AssetPath);
            if (existing != null && existing is not PrototypeBackgroundCatalog)
                throw new InvalidOperationException($"Unexpected asset type at {AssetPath}.");

            var catalog = existing as PrototypeBackgroundCatalog ?? ScriptableObject.CreateInstance<PrototypeBackgroundCatalog>();
            catalog.SetImportedData(floorLayers);
            if (existing == null) AssetDatabase.CreateAsset(catalog, AssetPath);
            else EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssetIfDirty(catalog);
        }

        private static Texture2D LoadTexture(string id, int line)
        {
            var path = ImageFolder + id + ".png";
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture == null) throw new FormatException($"{CsvPath} row {line}: missing image '{path}'.");
            return texture;
        }
    }
}
