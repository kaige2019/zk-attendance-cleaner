using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ZKAttendanceCleaner.Core
{
    /// <summary>统一的 CSV 转义与导出，避免各窗口转义规则不一致。</summary>
    public static class CsvUtil
    {
        public static string Escape(object value)
        {
            var s = value == null ? "" : value.ToString();
            if (s.IndexOf(',') >= 0 || s.IndexOf('"') >= 0 || s.IndexOf('\r') >= 0 || s.IndexOf('\n') >= 0)
                return "\"" + s.Replace("\"", "\"\"") + "\"";
            return s;
        }

        public static string Row(params object[] values)
        {
            if (values == null) return "";
            var parts = new List<string>();
            foreach (var v in values) parts.Add(Escape(v));
            return string.Join(",", parts);
        }

        public static string Build(string header, IEnumerable<string[]> rows)
        {
            var sb = new StringBuilder();
            sb.AppendLine(header ?? "");
            if (rows != null)
                foreach (var r in rows)
                    if (r != null) sb.AppendLine(string.Join(",", r));
            return sb.ToString();
        }

        public static void WriteFile(string path, string header, IEnumerable<string[]> rows)
        {
            File.WriteAllText(path, Build(header, rows), new UTF8Encoding(true));
        }
    }
}
