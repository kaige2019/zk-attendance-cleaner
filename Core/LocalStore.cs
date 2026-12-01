using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace ZKAttendanceCleaner.Core
{
    /// <summary>
    /// 本机 SQLite 数据库：缓存数据源人员、设备指纹模板、删除日志、上传日志。
    /// 数据库文件放在程序目录 data\zk-local.db，随程序便携，不依赖 SQL Server。
    /// </summary>
    public static class LocalStore
    {
        private static readonly object SyncRoot = new object();
        private static bool _initialized;
        private static string _lastError = "";
        private const string EncPrefix = "dpapi1:";

        public static string DataDir
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data"); }
        }

        public static string DbPath
        {
            get { return Path.Combine(DataDir, "zk-local.db"); }
        }

        public static bool Available { get; private set; }
        public static string LastError { get { return _lastError; } }

        public static void Init()
        {
            if (_initialized) return;
            lock (SyncRoot)
            {
                if (_initialized) return;
                try
                {
                    Directory.CreateDirectory(DataDir);
                    using (var conn = new SQLiteConnection(ConnectionString))
                    {
                        conn.Open();
                        using (var cmd = conn.CreateCommand())
                        {
                            cmd.CommandText = @"
CREATE TABLE IF NOT EXISTS staff(
  emp_id TEXT PRIMARY KEY,
  name TEXT, card_no TEXT, state TEXT, leave_date TEXT,
  department TEXT, source TEXT, updated_at TEXT
);
CREATE TABLE IF NOT EXISTS fingerprints(
  device_key TEXT NOT NULL, device_name TEXT, ip TEXT,
  enroll TEXT NOT NULL, finger_index INTEGER NOT NULL,
  flag INTEGER, tmp_data TEXT, tmp_len INTEGER, captured_at TEXT,
  PRIMARY KEY(device_key, enroll, finger_index)
);
CREATE TABLE IF NOT EXISTS delete_log(
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  batch_id TEXT, device TEXT, ip TEXT, enroll TEXT, staff_name TEXT,
  status TEXT, message TEXT, created_at TEXT
);
CREATE TABLE IF NOT EXISTS upload_log(
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  batch_id TEXT, device TEXT, ip TEXT, enroll TEXT, staff_name TEXT,
  fingerprint_count INTEGER, status TEXT, message TEXT, created_at TEXT
);
CREATE INDEX IF NOT EXISTS idx_delete_log_time ON delete_log(created_at);
CREATE INDEX IF NOT EXISTS idx_fingerprint_enroll ON fingerprints(enroll);
";
                            cmd.ExecuteNonQuery();
                        }
                    }
                    Available = true;
                    _lastError = "";
                    Logger.Info("本地数据库就绪：" + DbPath);
                }
                catch (Exception ex)
                {
                    Available = false;
                    _lastError = ex.Message;
                    Logger.Warn("本地数据库不可用：" + ex.Message);
                }
                _initialized = true;
            }
        }

        private static string ConnectionString
        {
            get { return "Data Source=" + DbPath + ";Version=3;Pooling=True;Max Pool Size=10;"; }
        }

        private static SQLiteConnection Open()
        {
            Init();
            if (!Available) throw new InvalidOperationException("本地数据库不可用：" + _lastError);
            var conn = new SQLiteConnection(ConnectionString);
            conn.Open();
            return conn;
        }

        private static string Now()
        {
            return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        }

        public static int UpsertStaff(IEnumerable<Staff> staff, string source)
        {
            if (staff == null) return 0;
            var list = staff.Where(x => x != null && !string.IsNullOrWhiteSpace(x.EmpId)).ToList();
            if (list.Count == 0) return 0;
            lock (SyncRoot)
            {
                using (var conn = Open())
                using (var tx = conn.BeginTransaction())
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = @"INSERT OR REPLACE INTO staff
(emp_id,name,card_no,state,leave_date,department,source,updated_at)
VALUES(@id,@name,@card,@state,@leave,@dept,@source,@time)";
                    var pId = cmd.Parameters.Add("@id", DbType.String);
                    var pName = cmd.Parameters.Add("@name", DbType.String);
                    var pCard = cmd.Parameters.Add("@card", DbType.String);
                    var pState = cmd.Parameters.Add("@state", DbType.String);
                    var pLeave = cmd.Parameters.Add("@leave", DbType.String);
                    var pDept = cmd.Parameters.Add("@dept", DbType.String);
                    var pSource = cmd.Parameters.Add("@source", DbType.String);
                    var pTime = cmd.Parameters.Add("@time", DbType.String);
                    var now = Now();
                    foreach (var s in list)
                    {
                        pId.Value = s.EmpId ?? "";
                        pName.Value = s.Name ?? "";
                        pCard.Value = s.CardNo ?? "";
                        pState.Value = s.State ?? "";
                        pLeave.Value = s.LeaveDate ?? "";
                        pDept.Value = s.Department ?? "";
                        pSource.Value = source ?? "";
                        pTime.Value = now;
                        cmd.ExecuteNonQuery();
                    }
                    tx.Commit();
                }
            }
            Logger.Info("本地数据库已缓存人员 " + list.Count + " 人（来源：" + source + "）");
            return list.Count;
        }

        public static List<Staff> GetStaff()
        {
            var list = new List<Staff>();
            try
            {
                using (var conn = Open())
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "SELECT emp_id,name,card_no,state,leave_date,department FROM staff ORDER BY state,name";
                    using (var r = cmd.ExecuteReader())
                        while (r.Read())
                            list.Add(new Staff
                            {
                                EmpId = r.IsDBNull(0) ? "" : r.GetString(0),
                                Name = r.IsDBNull(1) ? "" : r.GetString(1),
                                CardNo = r.IsDBNull(2) ? "" : r.GetString(2),
                                State = r.IsDBNull(3) ? "" : r.GetString(3),
                                LeaveDate = r.IsDBNull(4) ? "" : r.GetString(4),
                                Department = r.IsDBNull(5) ? "" : r.GetString(5),
                                Selected = true
                            });
                }
            }
            catch (Exception ex) { Logger.Warn("读取本地人员失败：" + ex.Message); }
            return list;
        }

        public static int SaveFingerprints(IEnumerable<FingerprintTemplate> items)
        {
            if (items == null) return 0;
            var list = items.Where(x => x != null && !string.IsNullOrEmpty(x.EnrollNumber) && !string.IsNullOrEmpty(x.TmpData)).ToList();
            if (list.Count == 0) return 0;
            lock (SyncRoot)
            {
                using (var conn = Open())
                using (var tx = conn.BeginTransaction())
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = @"INSERT OR REPLACE INTO fingerprints
(device_key,device_name,ip,enroll,finger_index,flag,tmp_data,tmp_len,captured_at)
VALUES(@key,@dname,@ip,@enroll,@idx,@flag,@data,@len,@time)";
                    var key = cmd.Parameters.Add("@key", DbType.String);
                    var dname = cmd.Parameters.Add("@dname", DbType.String);
                    var ip = cmd.Parameters.Add("@ip", DbType.String);
                    var enroll = cmd.Parameters.Add("@enroll", DbType.String);
                    var idx = cmd.Parameters.Add("@idx", DbType.Int32);
                    var flag = cmd.Parameters.Add("@flag", DbType.Int32);
                    var data = cmd.Parameters.Add("@data", DbType.String);
                    var len = cmd.Parameters.Add("@len", DbType.Int32);
                    var time = cmd.Parameters.Add("@time", DbType.String);
                    foreach (var f in list)
                    {
                        key.Value = f.DeviceKey ?? "";
                        dname.Value = f.DeviceName ?? "";
                        ip.Value = f.Ip ?? "";
                        enroll.Value = f.EnrollNumber ?? "";
                        idx.Value = f.FingerIndex;
                        flag.Value = f.Flag;
                        data.Value = Protect(f.TmpData ?? "");
                        len.Value = f.TmpLength;
                        time.Value = f.CapturedAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                        cmd.ExecuteNonQuery();
                    }
                    tx.Commit();
                }
            }
            Logger.Info("本地数据库已保存指纹 " + list.Count + " 枚");
            return list.Count;
        }

        /// <summary>读取某工号所有指纹，按指纹位去重保留最新一条。</summary>
        public static List<FingerprintTemplate> GetFingerprintsForEnroll(string enroll)
        {
            var list = new List<FingerprintTemplate>();
            if (string.IsNullOrEmpty(enroll)) return list;
            try
            {
                using (var conn = Open())
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"SELECT device_key,device_name,ip,enroll,finger_index,flag,tmp_data,tmp_len,captured_at
FROM fingerprints WHERE enroll=@enroll ORDER BY captured_at DESC";
                    cmd.Parameters.AddWithValue("@enroll", enroll);
                    using (var r = cmd.ExecuteReader())
                    {
                        var seen = new HashSet<int>();
                        while (r.Read())
                        {
                            int idx = r.IsDBNull(4) ? 0 : r.GetInt32(4);
                            if (!seen.Add(idx)) continue;
                            list.Add(new FingerprintTemplate
                            {
                                DeviceKey = r.IsDBNull(0) ? "" : r.GetString(0),
                                DeviceName = r.IsDBNull(1) ? "" : r.GetString(1),
                                Ip = r.IsDBNull(2) ? "" : r.GetString(2),
                                EnrollNumber = r.IsDBNull(3) ? "" : r.GetString(3),
                                FingerIndex = idx,
                                Flag = r.IsDBNull(5) ? 0 : r.GetInt32(5),
                                TmpData = Unprotect(r.IsDBNull(6) ? "" : r.GetString(6)),
                                TmpLength = r.IsDBNull(7) ? 0 : r.GetInt32(7),
                                CapturedAt = ParseTime(r.IsDBNull(8) ? "" : r.GetString(8))
                            });
                        }
                    }
                }
            }
            catch (Exception ex) { Logger.Warn("读取本地指纹失败：" + ex.Message); }
            return list.OrderBy(x => x.FingerIndex).ToList();
        }

        public static int CountFingerprintsForEnroll(string enroll)
        {
            if (string.IsNullOrEmpty(enroll)) return 0;
            try
            {
                using (var conn = Open())
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "SELECT COUNT(DISTINCT finger_index) FROM fingerprints WHERE enroll=@e";
                    cmd.Parameters.AddWithValue("@e", enroll);
                    return Convert.ToInt32(cmd.ExecuteScalar());
                }
            }
            catch { return 0; }
        }

        public static long LogDelete(string batchId, string device, string ip, string enroll, string staffName,
            string status, string message)
        {
            try
            {
                lock (SyncRoot)
                {
                    using (var conn = Open())
                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = @"INSERT INTO delete_log(batch_id,device,ip,enroll,staff_name,status,message,created_at)
VALUES(@b,@d,@ip,@e,@n,@s,@m,@t); SELECT last_insert_rowid();";
                        cmd.Parameters.AddWithValue("@b", batchId ?? "");
                        cmd.Parameters.AddWithValue("@d", device ?? "");
                        cmd.Parameters.AddWithValue("@ip", ip ?? "");
                        cmd.Parameters.AddWithValue("@e", enroll ?? "");
                        cmd.Parameters.AddWithValue("@n", staffName ?? "");
                        cmd.Parameters.AddWithValue("@s", status ?? "");
                        cmd.Parameters.AddWithValue("@m", message ?? "");
                        cmd.Parameters.AddWithValue("@t", Now());
                        return Convert.ToInt64(cmd.ExecuteScalar());
                    }
                }
            }
            catch (Exception ex) { Logger.Warn("写删除日志失败：" + ex.Message); return 0; }
        }

        public static long LogUpload(string batchId, string device, string ip, string enroll, string staffName,
            int fingerprintCount, string status, string message)
        {
            try
            {
                lock (SyncRoot)
                {
                    using (var conn = Open())
                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = @"INSERT INTO upload_log(batch_id,device,ip,enroll,staff_name,fingerprint_count,status,message,created_at)
VALUES(@b,@d,@ip,@e,@n,@c,@s,@m,@t); SELECT last_insert_rowid();";
                        cmd.Parameters.AddWithValue("@b", batchId ?? "");
                        cmd.Parameters.AddWithValue("@d", device ?? "");
                        cmd.Parameters.AddWithValue("@ip", ip ?? "");
                        cmd.Parameters.AddWithValue("@e", enroll ?? "");
                        cmd.Parameters.AddWithValue("@n", staffName ?? "");
                        cmd.Parameters.AddWithValue("@c", fingerprintCount);
                        cmd.Parameters.AddWithValue("@s", status ?? "");
                        cmd.Parameters.AddWithValue("@m", message ?? "");
                        cmd.Parameters.AddWithValue("@t", Now());
                        return Convert.ToInt64(cmd.ExecuteScalar());
                    }
                }
            }
            catch (Exception ex) { Logger.Warn("写上传日志失败：" + ex.Message); return 0; }
        }

        public static DataTable GetDeleteLogs()
        {
            return GetDeleteLogs(null, null, null);
        }

        public static DataTable GetDeleteLogs(DateTime? from, DateTime? to, string batch)
        {
            var table = new DataTable();
            table.Columns.Add("id", typeof(long));
            table.Columns.Add("batch_id");
            table.Columns.Add("device");
            table.Columns.Add("ip");
            table.Columns.Add("enroll");
            table.Columns.Add("staff_name");
            table.Columns.Add("status");
            table.Columns.Add("message");
            table.Columns.Add("created_at");
            try
            {
                using (var conn = Open())
                using (var cmd = conn.CreateCommand())
                {
                    var where = new List<string>();
                    if (from.HasValue)
                    {
                        where.Add("created_at >= @from");
                        cmd.Parameters.AddWithValue("@from", from.Value.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
                    }
                    if (to.HasValue)
                    {
                        where.Add("created_at < @to");
                        cmd.Parameters.AddWithValue("@to", to.Value.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
                    }
                    if (!string.IsNullOrWhiteSpace(batch))
                    {
                        where.Add("batch_id LIKE @batch");
                        cmd.Parameters.AddWithValue("@batch", "%" + batch.Trim() + "%");
                    }
                    cmd.CommandText = "SELECT id,batch_id,device,ip,enroll,staff_name,status,message,created_at FROM delete_log"
                        + (where.Count == 0 ? "" : " WHERE " + string.Join(" AND ", where.ToArray()))
                        + " ORDER BY id DESC";
                    using (var r = cmd.ExecuteReader())
                        while (r.Read())
                            table.Rows.Add(r.GetInt64(0), r.IsDBNull(1) ? "" : r.GetString(1), r.IsDBNull(2) ? "" : r.GetString(2),
                                r.IsDBNull(3) ? "" : r.GetString(3), r.IsDBNull(4) ? "" : r.GetString(4),
                                r.IsDBNull(5) ? "" : r.GetString(5), r.IsDBNull(6) ? "" : r.GetString(6),
                                r.IsDBNull(7) ? "" : r.GetString(7), r.IsDBNull(8) ? "" : r.GetString(8));
                }
            }
            catch (Exception ex) { Logger.Warn("读取删除日志失败：" + ex.Message); }
            return table;
        }

        /// <summary>备份数据库到指定文件（SQLite 在线备份，不中断当前操作）。</summary>
        public static bool Backup(string target)
        {
            if (string.IsNullOrWhiteSpace(target)) return false;
            try
            {
                var dir = Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                lock (SyncRoot)
                {
                    using (var source = Open())
                    using (var dest = new SQLiteConnection("Data Source=" + target + ";Version=3;"))
                    {
                        dest.Open();
                        source.BackupDatabase(dest, "main", "main", -1, null, 0);
                    }
                }
                Logger.Info("本地数据库已备份：" + target);
                return true;
            }
            catch (Exception ex)
            {
                Logger.Warn("备份本地数据库失败：" + ex.Message);
                _lastError = ex.Message;
                return false;
            }
        }

        /// <summary>用备份文件恢复数据库；当前连接池会先清空，成功后重新初始化。</summary>
        public static bool Restore(string sourceFile)
        {
            if (string.IsNullOrWhiteSpace(sourceFile) || !File.Exists(sourceFile)) return false;
            try
            {
                if (string.Equals(Path.GetFullPath(sourceFile), Path.GetFullPath(DbPath), StringComparison.OrdinalIgnoreCase))
                    return false;
                lock (SyncRoot)
                {
                    SQLiteConnection.ClearAllPools();
                    File.Copy(sourceFile, DbPath, true);
                    _initialized = false;
                }
                Init();
                RefreshFingerprintIndex();
                Logger.Info("本地数据库已恢复：" + sourceFile);
                return Available;
            }
            catch (Exception ex)
            {
                Logger.Warn("恢复本地数据库失败：" + ex.Message);
                _lastError = ex.Message;
                return false;
            }
        }

        /// <summary>清理指定天数之前的删除/上传日志。</summary>
        public static int PurgeLogs(int days)
        {
            var keep = Math.Max(1, days);
            var cut = DateTime.Now.AddDays(-keep).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            try
            {
                lock (SyncRoot)
                {
                    using (var conn = Open())
                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = "DELETE FROM delete_log WHERE created_at < @cut; DELETE FROM upload_log WHERE created_at < @cut;";
                        cmd.Parameters.AddWithValue("@cut", cut);
                        return cmd.ExecuteNonQuery();
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("清理本地日志失败：" + ex.Message);
                return -1;
            }
        }

        private static void RefreshFingerprintIndex()
        {
            // 恢复数据库后连接池已重建，这里只做一次轻量校验，确保表结构可读。
            try { CountFingerprints(); } catch { }
        }

        private static string Protect(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return "";
            try
            {
                var bytes = Encoding.UTF8.GetBytes(plain);
                var enc = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
                return EncPrefix + Convert.ToBase64String(enc);
            }
            catch
            {
                // DPAPI 不可用时保留原值，至少不影响功能；日志中不记录指纹内容。
                return plain;
            }
        }

        private static string Unprotect(string stored)
        {
            if (string.IsNullOrEmpty(stored)) return "";
            if (!stored.StartsWith(EncPrefix, StringComparison.Ordinal)) return stored;
            try
            {
                var enc = Convert.FromBase64String(stored.Substring(EncPrefix.Length));
                var bytes = ProtectedData.Unprotect(enc, null, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(bytes);
            }
            catch (Exception ex)
            {
                Logger.Warn("解密本地指纹失败：" + ex.Message);
                return "";
            }
        }

        public static int CountStaff()
        {
            return Count("staff");
        }

        public static int CountFingerprints()
        {
            return Count("fingerprints");
        }

        public static int CountDeleteLogs()
        {
            return Count("delete_log");
        }

        public static int CountUploadLogs()
        {
            return Count("upload_log");
        }

        private static int Count(string table)
        {
            try
            {
                using (var conn = Open())
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "SELECT COUNT(*) FROM " + table;
                    return Convert.ToInt32(cmd.ExecuteScalar());
                }
            }
            catch { return 0; }
        }

        private static DateTime ParseTime(string text)
        {
            DateTime t;
            if (DateTime.TryParse(text, out t)) return t;
            return DateTime.MinValue;
        }
    }
}
