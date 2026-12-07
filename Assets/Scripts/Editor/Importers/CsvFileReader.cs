using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ThrowingWorld.Editor
{
    internal static class CsvFileReader
    {
        public static string ReadText(string path)
        {
            using var source = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var buffer = new MemoryStream();
            source.CopyTo(buffer);
            var bytes = buffer.ToArray();
            string text;
            try
            {
                text = new UTF8Encoding(false, true).GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                text = Encoding.GetEncoding(949, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback).GetString(bytes);
            }

            return text.TrimStart('\uFEFF');
        }

        public static List<(int Line, List<string> Fields)> ReadRows(string text)
        {
            var rows = new List<(int Line, List<string> Fields)>();
            var row = new List<string>();
            var field = new StringBuilder();
            var quoted = false;
            var closed = false;
            var line = 1;
            var rowStartLine = line;

            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (quoted)
                {
                    if (c != '"')
                    {
                        field.Append(c);
                        if (c == '\r' || (c == '\n' && (i == 0 || text[i - 1] != '\r')))
                            line++;
                    }
                    else if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else
                    {
                        quoted = false;
                        closed = true;
                    }

                    continue;
                }

                if (c == ',' || c == '\r' || c == '\n')
                {
                    row.Add(field.ToString());
                    field.Clear();
                    closed = false;
                    if (c != ',')
                    {
                        rows.Add((rowStartLine, row));
                        row = new List<string>();
                        if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                            i++;
                        rowStartLine = ++line;
                    }
                }
                else if (c == '"' && field.Length == 0 && !closed)
                {
                    quoted = true;
                }
                else
                {
                    if (closed || c == '"')
                        throw new FormatException($"Malformed CSV quote at line {line}, column {row.Count + 1}.");
                    field.Append(c);
                }
            }

            if (quoted)
                throw new FormatException($"Unterminated CSV quote in record at line {rowStartLine}, column {row.Count + 1}.");
            if (row.Count > 0 || field.Length > 0 || closed)
            {
                row.Add(field.ToString());
                rows.Add((rowStartLine, row));
            }

            return rows;
        }
    }
}
