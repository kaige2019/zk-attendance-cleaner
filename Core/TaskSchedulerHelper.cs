using System;
using System.Diagnostics;
using System.IO;

namespace ZKAttendanceCleaner.Core
{
    /// <summary>通过 schtasks 注册 Windows 计划任务（无人值守执行 /silent）。</summary>
    public static class TaskSchedulerHelper
    {
        public const string DefaultTaskName = "OIT考勤机离职人员清理";

        public static string ExePath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ZKAttendanceCleaner.exe"); }
        }

        public static bool Register(string time, string taskName, out string message)
        {
            taskName = string.IsNullOrWhiteSpace(taskName) ? DefaultTaskName : taskName;
            message = "";
            try
            {
                var args = string.Format("/Create /F /TN \"{0}\" /TR \"\\\"{1}\\\" /silent\" /SC DAILY /ST {2} /RL HIGHEST",
                    taskName, ExePath, time);
                var output = RunSchTasks(args);
                message = output.Trim();
                if (message.Length == 0) message = "已注册计划任务：" + taskName + "，每天 " + time;
                return true;
            }
            catch (Exception ex)
            {
                message = "注册失败：" + ex.Message;
                return false;
            }
        }

        /// <summary>注册一次性计划任务（指定日期 + 时间执行一次）。</summary>
        public static bool RegisterOnce(string date, string time, string taskName, out string message)
        {
            taskName = string.IsNullOrWhiteSpace(taskName) ? DefaultTaskName : taskName;
            message = "";
            try
            {
                DateTime day;
                if (!DateTime.TryParse(date, out day)) throw new Exception("日期格式不正确：" + date);
                var sd = day.ToString("yyyy/MM/dd");
                var args = string.Format("/Create /F /TN \"{0}\" /TR \"\\\"{1}\\\" /silent\" /SC ONCE /SD {2} /ST {3} /RL HIGHEST",
                    taskName, ExePath, sd, time);
                var output = RunSchTasks(args);
                message = output.Trim();
                if (message.Length == 0) message = "已注册一次性计划任务：" + taskName + "，" + sd + " " + time;
                return true;
            }
            catch (Exception ex)
            {
                message = "注册失败：" + ex.Message;
                return false;
            }
        }

        public static bool Unregister(string taskName, out string message)
        {
            taskName = string.IsNullOrWhiteSpace(taskName) ? DefaultTaskName : taskName;
            message = "";
            try
            {
                message = RunSchTasks(string.Format("/Delete /F /TN \"{0}\"", taskName)).Trim();
                if (message.Length == 0) message = "已删除计划任务：" + taskName;
                return true;
            }
            catch (Exception ex)
            {
                message = "删除失败：" + ex.Message;
                return false;
            }
        }

        public static bool Exists(string taskName)
        {
            taskName = string.IsNullOrWhiteSpace(taskName) ? DefaultTaskName : taskName;
            try
            {
                RunSchTasks(string.Format("/Query /TN \"{0}\"", taskName));
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static string RunSchTasks(string arguments)
        {
            var psi = new ProcessStartInfo("schtasks.exe", arguments)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = System.Text.Encoding.Default,
                StandardErrorEncoding = System.Text.Encoding.Default
            };
            using (var p = Process.Start(psi))
            {
                var stdout = p.StandardOutput.ReadToEnd();
                var stderr = p.StandardError.ReadToEnd();
                p.WaitForExit();
                if (p.ExitCode != 0)
                    throw new Exception("schtasks 返回 " + p.ExitCode + "：" + (stderr.Length > 0 ? stderr : stdout));
                return stdout;
            }
        }
    }
}
