using System;
using System.Collections.Generic;
using System.Windows.Forms;
using ZKAttendanceCleaner.Core;

namespace ZKAttendanceCleaner
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            Logger.Purge(30);
            SQLiteBootstrap.Ensure();
            LocalStore.Init();

            bool silent = false;
            foreach (var a in args)
            {
                if (string.Equals(a, "/silent", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(a, "-silent", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(a, "--silent", StringComparison.OrdinalIgnoreCase))
                    silent = true;
            }

            if (silent) return RunSilent();

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
            return 0;
        }

        /// <summary>计划任务 / 无人值守模式：读配置→取名单→批量删除→写日志与 CSV。</summary>
        private static int RunSilent()
        {
            try
            {
                Logger.Info("==== 静默模式启动 ====");
                var settings = AppSettings.Load();
                var devices = CleanupEngine.EnabledDevices(DeviceStore.Load());

                if (devices.Count == 0)
                {
                    Logger.Error("没有启用的设备，退出");
                    return 2;
                }

                List<Staff> staff;
                if (!string.IsNullOrWhiteSpace(settings.DbServer))
                {
                    staff = StaffSource.FromSql(settings);
                }
                else if (!string.IsNullOrWhiteSpace(settings.ExcelPath))
                {
                    staff = StaffSource.FromFile(settings.ExcelPath);
                }
                else
                {
                    Logger.Error("未配置数据源（数据库或 Excel），退出");
                    return 2;
                }

                var items = new List<CleanLogItem>();
                if (settings.AutoSyncDeviceTime)
                {
                    var syncText = CleanupEngine.SyncAllDeviceTime(devices, line => Logger.Info(line));
                    Logger.Info(syncText);
                }
                var summary = CleanupEngine.Run(devices, staff, settings, i => { lock (items) items.Add(i); });
                Logger.Info("静默模式结果：" + summary.Describe());
                if (items.Count > 0)
                {
                    var csv = CleanupEngine.ExportCsv(items);
                    Logger.Info("结果明细：" + csv);
                }
                return summary.Failed > 0 || summary.DeviceErrors > 0 ? 1 : 0;
            }
            catch (Exception ex)
            {
                Logger.Error("静默模式异常：" + ex);
                return 3;
            }
        }
    }
}
