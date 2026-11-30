using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace ZKAttendanceCleaner.Core
{
    /// <summary>离职人员名单来源：SQL Server 的 emp 表，或 Excel / CSV 文件。</summary>
    public static class StaffSource
    {
        public static string BuildConnectionString(AppSettings s)
        {
            return "server=" + s.DbServer + ";uid=" + s.DbUser + ";pwd=" + s.DbPassword + ";database=" + s.DbName;
        }

        /// <summary>沿用原程序逻辑：emp 表 state='F' 视为离职。</summary>
        public static List<Staff> FromSql(AppSettings s)
        {
            var list = new List<Staff>();
            var connStr = BuildConnectionString(s);
            using (var conn = new SqlConnection(connStr))
            {
                conn.Open();
                var sql = "select [emp_id],[name],[state],[emp_card_no] from emp where state='F'";
                using (var cmd = new SqlCommand(sql, conn))
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        var st = new Staff();
                        st.EmpId = Convert.ToString(reader["emp_id"]).Trim();
                        st.Name = Convert.ToString(reader["name"]).Trim();
                        st.State = Convert.ToString(reader["state"]).Trim();
                        st.CardNo = Convert.ToString(reader["emp_card_no"]).Trim();
                        list.Add(st);
                    }
                }
            }
            Logger.Info("从数据库读取离职人员 " + list.Count + " 人");
            return list;
        }

        public static List<Staff> FromFile(string path)
        {
            var rows = path.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)
                ? ExcelReader.ReadFirstSheet(path)
                : CsvReader.Read(path);
            return MapRows(rows);
        }

        private static List<Staff> MapRows(List<string[]> rows)
        {
            var list = new List<Staff>();
            if (rows == null || rows.Count == 0) return list;

            int idCol = 0, nameCol = 1, cardCol = 2;
            int startRow = 0;

            // 尝试识别表头
            for (int i = 0; i < Math.Min(rows.Count, 5); i++)
            {
                var row = rows[i];
                bool hasId = false, hasName = false;
                int tmpId = -1, tmpName = -1, tmpCard = -1;
                for (int c = 0; c < row.Length; c++)
                {
                    var h = (row[c] ?? "").Trim().ToLower();
                    if (h.Contains("工号") || h.Contains("emp_id") || h.Contains("员工编号") || h == "id")
                    { tmpId = c; hasId = true; }
                    if (h.Contains("姓名") || h.Contains("name"))
                    { tmpName = c; hasName = true; }
                    if (h.Contains("卡号") || h.Contains("card"))
                    { tmpCard = c; }
                }
                if (hasId && hasName)
                {
                    idCol = tmpId;
                    nameCol = tmpName;
                    if (tmpCard >= 0) cardCol = tmpCard;
                    startRow = i + 1;
                    break;
                }
            }

            for (int i = startRow; i < rows.Count; i++)
            {
                var row = rows[i];
                if (row == null || row.Length == 0) continue;
                var id = Get(row, idCol);
                if (string.IsNullOrWhiteSpace(id)) continue;
                var st = new Staff();
                st.EmpId = id;
                st.Name = Get(row, nameCol);
                st.CardNo = Get(row, cardCol);
                list.Add(st);
            }
            Logger.Info("从文件读取名单 " + list.Count + " 人");
            return list;
        }

        private static string Get(string[] row, int index)
        {
            if (index < 0 || index >= row.Length) return "";
            return (row[index] ?? "").Trim();
        }
    }

    /// <summary>极简 CSV 读取（支持引号、逗号、UTF8/GBK）。</summary>
    public static class CsvReader
    {
        public static List<string[]> Read(string path)
        {
            var lines = ReadAllTextSmart(path).Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
            var rows = new List<string[]>();
            foreach (var line in lines)
            {
                if (line.Trim().Length == 0) continue;
                rows.Add(SplitLine(line));
            }
            return rows;
        }

        public static string ReadAllTextSmart(string path)
        {
            var bytes = File.ReadAllBytes(path);
            try
            {
                return new UTF8Encoding(false).GetString(bytes);
            }
            catch
            {
                return Encoding.Default.GetString(bytes);
            }
        }

        private static string[] SplitLine(string line)
        {
            var cells = new List<string>();
            var sb = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < line.Length; i++)
            {
                var ch = line[i];
                if (quoted)
                {
                    if (ch == '"')
                    {
                        if (i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                        else quoted = false;
                    }
                    else sb.Append(ch);
                }
                else
                {
                    if (ch == '"') quoted = true;
                    else if (ch == ',' || ch == '\t') { cells.Add(sb.ToString()); sb.Length = 0; }
                    else sb.Append(ch);
                }
            }
            cells.Add(sb.ToString());
            return cells.ToArray();
        }
    }

    /// <summary>极简 xlsx 读取：解压 xl/worksheets/sheet1.xml + sharedStrings.xml。</summary>
    public static class ExcelReader
    {
        public static List<string[]> ReadFirstSheet(string path)
        {
            var rows = new List<string[]>();
            using (var zip = ZipFile.OpenRead(path))
            {
                var sheet = zip.GetEntry("xl/worksheets/sheet1.xml");
                if (sheet == null)
                {
                    Logger.Warn("xlsx 中找不到 sheet1.xml，尝试其它工作表");
                    foreach (var e in zip.Entries)
                    {
                        if (e.FullName.StartsWith("xl/worksheets/sheet") && e.FullName.EndsWith(".xml"))
                        { sheet = e; break; }
                    }
                }
                if (sheet == null) throw new InvalidOperationException("不是有效的 xlsx 文件");

                var shared = new List<string>();
                var ssEntry = zip.GetEntry("xl/sharedStrings.xml");
                if (ssEntry != null) ReadSharedStrings(ssEntry, shared);

                using (var stream = sheet.Open())
                {
                    var doc = new XmlDocument();
                    doc.Load(stream);
                    var ns = new XmlNamespaceManager(doc.NameTable);
                    ns.AddNamespace("m", "http://schemas.openxmlformats.org/spreadsheetml/2006/main");

                    var rowNodes = doc.SelectNodes("//m:sheetData/m:row", ns);
                    if (rowNodes == null) return rows;

                    foreach (XmlNode rowNode in rowNodes)
                    {
                        var cells = new List<string>();
                        int maxIndex = -1;
                        foreach (XmlNode c in rowNode.SelectNodes("m:c", ns))
                        {
                            var r = c.Attributes["r"];
                            int idx = r != null ? ColumnIndex(r.Value) : cells.Count;
                            var t = c.Attributes["t"];
                            string val = "";
                            if (t != null && t.Value == "s")
                            {
                                var v = c.SelectSingleNode("m:v", ns);
                                if (v != null)
                                {
                                    int si;
                                    if (int.TryParse(v.InnerText, out si) && si < shared.Count) val = shared[si];
                                }
                            }
                            else if (t != null && t.Value == "inlineStr")
                            {
                                var isn = c.SelectSingleNode("m:is/m:t", ns);
                                if (isn != null) val = isn.InnerText;
                            }
                            else
                            {
                                var v = c.SelectSingleNode("m:v", ns);
                                if (v != null) val = v.InnerText;
                            }
                            while (cells.Count <= idx) cells.Add("");
                            cells[idx] = val;
                            if (idx > maxIndex) maxIndex = idx;
                        }
                        rows.Add(cells.ToArray());
                    }
                }
            }
            return rows;
        }

        private static void ReadSharedStrings(ZipArchiveEntry entry, List<string> shared)
        {
            using (var stream = entry.Open())
            {
                var doc = new XmlDocument();
                doc.Load(stream);
                var ns = new XmlNamespaceManager(doc.NameTable);
                ns.AddNamespace("m", "http://schemas.openxmlformats.org/spreadsheetml/2006/main");
                var sis = doc.SelectNodes("//m:si", ns);
                if (sis == null) return;
                foreach (XmlNode si in sis)
                {
                    var ts = si.SelectNodes(".//m:t", ns);
                    var sb = new StringBuilder();
                    if (ts != null) foreach (XmlNode t in ts) sb.Append(t.InnerText);
                    shared.Add(sb.ToString());
                }
            }
        }

        private static int ColumnIndex(string cellRef)
        {
            int idx = 0;
            foreach (var ch in cellRef)
            {
                if (ch >= 'A' && ch <= 'Z') idx = idx * 26 + (ch - 'A' + 1);
                else break;
            }
            return Math.Max(0, idx - 1);
        }
    }
}
