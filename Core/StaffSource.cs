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

        /// <summary>
        /// 沿用原逻辑：emp 表 state='F' 视为离职。
        /// 用 select * 取列，再按列名自动识别（工号/姓名/卡号/离职日期），避免客户表结构不同导致报错。
        /// </summary>
        public static List<Staff> FromSql(AppSettings s)
        {
            return QuerySql(s, "state='F'", "离职");
        }

        /// <summary>读取在职人员（state 不是 F）。</summary>
        public static List<Staff> FromSqlActive(AppSettings s)
        {
            return QuerySql(s, "(state<>'F' OR state IS NULL OR state='')", "在职");
        }

        private static List<Staff> QuerySql(AppSettings s, string where, string label)
        {
            var list = new List<Staff>();
            using (var conn = new SqlConnection(BuildConnectionString(s)))
            {
                conn.Open();
                var sql = "select * from emp where " + where;
                using (var cmd = new SqlCommand(sql, conn))
                using (var reader = cmd.ExecuteReader())
                {
                    if (!reader.Read()) return list;
                    var map = BuildColumnMap(reader);
                    do
                    {
                        var st = new Staff();
                        st.EmpId = GetCell(reader, map, "emp_id", "empid", "工号", "emp_no", "employee_no", "user_id");
                        st.Name = GetCell(reader, map, "name", "姓名", "emp_name", "real_name");
                        st.CardNo = GetCell(reader, map, "emp_card_no", "card_no", "cardno", "卡号", "card");
                        st.State = GetCell(reader, map, "state", "状态", "emp_state");
                        st.Department = GetCell(reader, map, "dept", "department", "部门", "dept_name", "org_name");
                        st.LeaveDate = GetCell(reader, map, "leave_date", "resign_date", "dimission_date",
                            "quit_date", "leave_time", "离职日期", "离职时间", "离厂日期", "dimission");
                        if (string.IsNullOrWhiteSpace(st.EmpId)) st.EmpId = GuessFirstCell(reader);
                        list.Add(st);
                    } while (reader.Read());
                }
            }
            Logger.Info("从数据库读取" + label + "人员 " + list.Count + " 人");
            return list;
        }

        private static Dictionary<string, int> BuildColumnMap(SqlDataReader reader)
        {
            var map = new Dictionary<string, int>();
            for (int i = 0; i < reader.FieldCount; i++)
            {
                var name = reader.GetName(i).Trim().ToLower();
                if (!map.ContainsKey(name)) map[name] = i;
            }
            return map;
        }

        private static bool TryFindColumn(Dictionary<string, int> map, out int index, params string[] candidates)
        {
            index = -1;
            foreach (var c in candidates)
            {
                var key = c.ToLower();
                if (map.ContainsKey(key)) { index = map[key]; return true; }
                foreach (var kv in map)
                {
                    if (kv.Key.Contains(key)) { index = kv.Value; return true; }
                }
            }
            return false;
        }

        private static string GetCell(SqlDataReader reader, Dictionary<string, int> map, params string[] candidates)
        {
            int idx;
            if (!TryFindColumn(map, out idx, candidates)) return "";
            var v = reader.GetValue(idx);
            if (v == null || v == DBNull.Value) return "";
            if (v is DateTime) return ((DateTime)v).ToString("yyyy-MM-dd");
            return Convert.ToString(v).Trim();
        }

        private static string GuessFirstCell(SqlDataReader reader)
        {
            var v = reader.GetValue(0);
            return v == null || v == DBNull.Value ? "" : Convert.ToString(v).Trim();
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

            int idCol = 0, nameCol = 1, cardCol = 2, dateCol = -1;
            int startRow = 0;

            // 尝试识别表头
            for (int i = 0; i < Math.Min(rows.Count, 5); i++)
            {
                var row = rows[i];
                bool hasId = false, hasName = false;
                int tmpId = -1, tmpName = -1, tmpCard = -1, tmpDate = -1;
                for (int c = 0; c < row.Length; c++)
                {
                    var h = (row[c] ?? "").Trim().ToLower();
                    if (h.Contains("工号") || h.Contains("emp_id") || h.Contains("员工编号") || h == "id")
                    { tmpId = c; hasId = true; }
                    if (h.Contains("姓名") || h.Contains("name"))
                    { tmpName = c; hasName = true; }
                    if (h.Contains("卡号") || h.Contains("card"))
                    { tmpCard = c; }
                    if (h.Contains("离职日期") || h.Contains("离职时间") || h.Contains("leave_date") || h.Contains("quit_date") || h.Contains("resign"))
                    { tmpDate = c; }
                }
                if (hasId && hasName)
                {
                    idCol = tmpId;
                    nameCol = tmpName;
                    if (tmpCard >= 0) cardCol = tmpCard;
                    dateCol = tmpDate;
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
                st.State = "F";
                if (dateCol >= 0) st.LeaveDate = Get(row, dateCol);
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
            // 带 BOM 的 UTF-8 / UTF-16 直接按对应编码读
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
                return new UTF8Encoding(false).GetString(bytes, 3, bytes.Length - 3);
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
                return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);

            // 先按严格 UTF-8 解；失败说明是 ANSI/GBK（Excel 另存 CSV 常见），再用 936 解
            try
            {
                return new UTF8Encoding(false, true).GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                try { return Encoding.GetEncoding(936).GetString(bytes); }
                catch { return Encoding.Default.GetString(bytes); }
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
