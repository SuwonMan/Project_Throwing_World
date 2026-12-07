using System;
using System.Collections.Generic;

namespace ThrowingWorld.Editor
{
    internal sealed class CsvTableLayout
    {
        private readonly List<string> titles;
        private readonly List<string> headers;
        private readonly List<string> types;
        private readonly HashSet<int> occupied = new HashSet<int>();

        public CsvTableLayout(List<(int Line, List<string> Fields)> rows, string context)
        {
            if (rows.Count < 3) throw new FormatException($"{context}: missing CSV table headers or types.");
            titles = rows[0].Fields;
            headers = rows[1].Fields;
            types = rows[2].Fields;
        }

        public int FindTable(string table)
        {
            var start = titles.IndexOf(table);
            if (start < 0) throw new FormatException($"{table}: missing table.");
            if (start != titles.LastIndexOf(table)) throw new FormatException($"{table}: duplicate table.");
            return start;
        }

        public int FindOptionalTable(string table) => titles.IndexOf(table);

        public void IgnoreTable(int start, int width)
        {
            for (var i = 0; i < width; i++) occupied.Add(start + i);
        }

        public void ValidateTable(string table, int start, string[] columns, string[] expectedTypes)
        {
            for (var i = 0; i < columns.Length; i++)
            {
                var column = start + i;
                if (!occupied.Add(column) || (i > 0 && Cell(titles, column) != ""))
                    throw new FormatException($"{table}: overlapping tables at column {column + 1}.");
                if (Cell(headers, column) != columns[i] || Cell(types, column) != expectedTypes[i])
                    throw new FormatException($"{table}: expected '{columns[i]}' of type '{expectedTypes[i]}' at column {column + 1}.");
            }
        }

        public void ValidateRow(List<string> fields, int line, string context)
        {
            for (var column = 0; column < fields.Count; column++)
                if (!occupied.Contains(column) && !string.IsNullOrWhiteSpace(fields[column]))
                    throw new FormatException($"{context} row {line}: unexpected content outside a table at column {column + 1}.");
        }

        public static string Cell(List<string> row, int column) => column < row.Count ? row[column] : "";

        public static bool HasRecord(List<string> row, int start, int width)
        {
            for (var i = 0; i < width; i++)
                if (!string.IsNullOrWhiteSpace(Cell(row, start + i))) return true;
            return false;
        }
    }
}
