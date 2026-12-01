using System;
using System.IO;
using System.Reflection;

namespace ZKAttendanceCleaner.Core
{
    /// <summary>
    /// 把 SQLite 托管库与 x86 原生库内嵌在 exe 中，首次启动释放到程序目录。
    /// 这样在线升级只需要替换 exe，也不会出现旧版本升级后缺少 SQLite.Interop.dll 的问题。
    /// </summary>
    public static class SQLiteBootstrap
    {
        private const string ManagedName = "System.Data.SQLite.dll";
        private const string InteropName = "SQLite.Interop.dll";
        private const string ManagedResource = "ZKAttendanceCleaner.Resources.System.Data.SQLite.dll";
        private const string InteropResource = "ZKAttendanceCleaner.Resources.SQLite.Interop.dll";

        public static void Ensure()
        {
            var dir = AppDomain.CurrentDomain.BaseDirectory;
            Extract(ManagedResource, Path.Combine(dir, ManagedName));
            Extract(InteropResource, Path.Combine(dir, InteropName));
        }

        private static void Extract(string resourceName, string target)
        {
            try
            {
                var asm = Assembly.GetExecutingAssembly();
                using (var stream = asm.GetManifestResourceStream(resourceName))
                {
                    if (stream == null) return;
                    var len = (int)stream.Length;
                    if (File.Exists(target) && new FileInfo(target).Length == len) return;
                    var tmp = target + ".tmp";
                    using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                        stream.CopyTo(fs);
                    if (File.Exists(target)) File.Delete(target);
                    File.Move(tmp, target);
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("释放 SQLite 运行库失败：" + ex.Message);
            }
        }
    }
}
