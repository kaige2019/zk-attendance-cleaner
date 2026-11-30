using System;
using System.IO;
using System.Text;

namespace ZKAttendanceCleaner.Core
{
    /// <summary>简单文件日志，按天切分；同时把日志抛给界面。</summary>
    public static class Logger
    {
        private static readonly object Sync = new object();
        private static readonly StringBuilder Buffer = new StringBuilder();

        /// <summary>UI 订阅：收到一条日志。</summary>
        public static event Action<string> OnLine;

        public static string LogDirectory
        {
            get
            {
                var dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static string CurrentFile
        {
            get { return Path.Combine(LogDirectory, "zk-" + DateTime.Now.ToString("yyyyMMdd") + ".log"); }
        }

        public static void Info(string msg) { Write("INFO", msg); }
        public static void Warn(string msg) { Write("WARN", msg); }
        public static void Error(string msg) { Write("ERROR", msg); }

        public static void Write(string level, string msg)
        {
            var line = string.Format("{0:yyyy-MM-dd HH:mm:ss.fff}\t{1}\t{2}", DateTime.Now, level, msg);
            lock (Sync)
            {
                try
                {
                    using (var sw = new StreamWriter(CurrentFile, true, Encoding.UTF8))
                    {
                        sw.WriteLine(line);
                    }
                }
                catch
                {
                    // 日志失败不能影响主流程
                }
            }
            var handler = OnLine;
            if (handler != null)
            {
                try { handler(line); } catch { }
            }
        }

        /// <summary>清理 N 天前的日志文件。</summary>
        public static void Purge(int keepDays)
        {
            if (keepDays <= 0) return;
            try
            {
                var limit = DateTime.Now.AddDays(-keepDays);
                foreach (var f in Directory.GetFiles(LogDirectory, "zk-*.log"))
                {
                    if (File.GetLastWriteTime(f) < limit) File.Delete(f);
                }
            }
            catch { }
        }
    }
}
