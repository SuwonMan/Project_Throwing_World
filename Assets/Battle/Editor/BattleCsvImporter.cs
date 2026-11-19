using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace ThrowingWorld.Battle.Editor
{
    [ScriptedImporter(2, "battlecsv")]
    public class BattleCsvImporter : ScriptedImporter
    {
        // Excel doubles a quote inside a quoted cell. Such cells may span multiple lines.
        static readonly Regex Cell = new Regex(
            @"\G(?:""(?<quoted>(?:[^""]|"""")*)""|(?<plain>[^"",\r\n]*))(?<end>,|\r\n|\r|\n|\z)");

        public override void OnImportAsset(AssetImportContext context)
        {
            var data = ScriptableObject.CreateInstance<BattleData>();
            try
            {
                var sections = new HashSet<string>();
                string directory = Path.GetDirectoryName(context.assetPath);
                var paths = File.ReadAllLines(context.assetPath)
                    .Where(line => !string.IsNullOrWhiteSpace(line))
                    .Select(line => Path.GetRelativePath(".", Path.Combine(directory, line.Trim())).Replace('\\','/')).ToArray();
                foreach (var path in paths) context.DependsOnSourceAsset(path);
                foreach (var path in paths)
                {
                    var section = Path.GetFileNameWithoutExtension(path);
                    var field = typeof(BattleData).GetField(section, BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                    if (field == null || !sections.Add(section)) throw new FormatException("Unknown or duplicate table: " + path);
                    ReadTable(path, (IList)field.GetValue(data), field.FieldType.GetGenericArguments()[0]);
                }
                foreach (var field in typeof(BattleData).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
                    if (!sections.Contains(field.Name)) throw new FormatException("Missing table: " + field.Name);
                data.Validate();
                context.AddObjectToAsset("BattleData", data);
                context.SetMainObject(data);
            }
            catch (Exception ex)
            {
                DestroyImmediate(data);
                context.LogImportError($"{context.assetPath}: {ex.Message}");
            }
        }

        static void ReadTable(string path, IList rows, Type type)
        {
            string csv = File.ReadAllText(path);
            var cells = new List<string>();
            FieldInfo[] header = null;
            int position = 0, record = 1;
            try
            {
                while (position < csv.Length)
                {
                    cells.Clear();
                    string delimiter;
                    do
                    {
                        var match = Cell.Match(csv, position);
                        if (!match.Success) throw new FormatException("Invalid CSV quoting");
                        var quoted = match.Groups["quoted"];
                        cells.Add(quoted.Success ? quoted.Value.Replace("\"\"", "\"") : match.Groups["plain"].Value);
                        position += match.Length;
                        delimiter = match.Groups["end"].Value;
                    } while (delimiter == ",");

                    if (cells.Any(cell => !string.IsNullOrWhiteSpace(cell)))
                    {
                        if (header == null)
                        {
                            header = cells.Select(name => type.GetField(name.Trim()) ?? throw new FormatException("Unknown column: " + name)).ToArray();
                            if (header.Distinct().Count() != header.Length || header.Length != type.GetFields().Length)
                                throw new FormatException("Duplicate or missing column");
                        }
                        else
                        {
                            if (cells.Count != header.Length) throw new FormatException("Incorrect column count");
                            var row = Activator.CreateInstance(type);
                            for (int i = 0; i < header.Length; i++)
                            {
                                var field = header[i];
                                var value = Convert.ChangeType(cells[i].Trim(), field.FieldType, CultureInfo.InvariantCulture);
                                if (value is float n && (float.IsNaN(n) || float.IsInfinity(n))) throw new FormatException(field.Name);
                                field.SetValue(row, value);
                            }
                            rows.Add(row);
                        }
                    }
                    record++;
                }
                if (header == null) throw new FormatException("Missing header");
            }
            catch (Exception ex)
            {
                throw new FormatException($"{path} (row {record}): {ex.Message}", ex);
            }
        }
    }
}
