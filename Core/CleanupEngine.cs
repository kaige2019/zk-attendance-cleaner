using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ZKAttendanceCleaner.Core
{
    /// <summary>执行“删除离职人员”核心流程。</summary>
    public static class CleanupEngine
    {
        public class RunSummary
        {
            public int Devices { get; set; }
            public int Staff { get; set; }
            public int Deleted { get; set; }
            public int Failed { get; set; }
            public int NotFound { get; set; }
            public int DeviceErrors { get; set; }

            public string Describe()
            {
                return string.Format("设备 {0} 台，名单 {1} 人：删除 {2}，不存在 {3}，失败 {4}，设备连接失败 {5}",
                    Devices, Staff, Deleted, NotFound, Failed, DeviceErrors);
            }
        }

        /// <summary>
        /// 对设备列表执行清理。onItem 每处理一条回调一次（用于界面和日志）。
        /// </summary>
        public static RunSummary Run(IList<Device> devices, IList<Staff> staff, AppSettings settings,
            Action<CleanLogItem> onItem)
        {
            var summary = new RunSummary();
            summary.Devices = devices.Count;
            summary.Staff = staff.Count;

            if (devices.Count == 0 || staff.Count == 0)
            {
                Logger.Warn("设备或名单为空，未执行");
                return summary;
            }

            foreach (var device in devices)
            {
                if (!device.Enabled) continue;

                string connectError;
                var enrolled = ZkDevice.RunSta(() =>
                {
                    ZkDevice dev = null;
                    try
                    {
                        dev = new ZkDevice();
                        if (!dev.Connect(device.Ip, device.Port, device.CommPassword))
                        {
                            return new Tuple<HashSet<string>, string>(null,
                                "连接失败，错误码=" + dev.LastErrorCode);
                        }

                        var info = dev.ReadInfo();
                        device.Serial = info.Serial;
                        device.Model = info.ProductCode;
                        device.Firmware = info.Firmware;

                        var users = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (var u in dev.ListUsers()) users.Add(u.EnrollNumber ?? "");

                        foreach (var st in staff)
                        {
                            string enroll = settings.DeleteByEnrollNumber
                                ? (st.EmpId ?? "")
                                : (string.IsNullOrEmpty(st.CardNo) ? st.EmpId : st.CardNo);

                            var item = new CleanLogItem();
                            item.Device = device.Display;
                            item.EmpId = st.EmpId;
                            item.Name = st.Name;

                            if (string.IsNullOrEmpty(enroll))
                            {
                                item.Result = CleanResult.Skipped;
                                item.Message = "工号/卡号为空，跳过";
                                summary.Failed++;
                                if (onItem != null) onItem(item);
                                Logger.Info(item.ToLine());
                                continue;
                            }

                            if (!users.Contains(enroll))
                            {
                                item.Result = CleanResult.NotOnDevice;
                                item.Message = "设备中无此登记号（" + enroll + "），未删除";
                                summary.NotFound++;
                                if (onItem != null) onItem(item);
                                Logger.Info(item.ToLine());
                                continue;
                            }

                            string message;
                            bool ok = dev.DeleteUser(enroll, settings.BackupNumber, out message);
                            if (ok)
                            {
                                item.Result = CleanResult.Deleted;
                                item.Message = "已删除登记号 " + enroll;
                                summary.Deleted++;
                                users.Remove(enroll);
                            }
                            else
                            {
                                item.Result = CleanResult.DeleteFailed;
                                item.Message = message;
                                summary.Failed++;
                            }
                            if (onItem != null) onItem(item);
                            Logger.Info(item.ToLine());
                        }

                        return new Tuple<HashSet<string>, string>(users, null);
                    }
                    catch (Exception ex)
                    {
                        return new Tuple<HashSet<string>, string>(null, "异常：" + ex.Message);
                    }
                    finally
                    {
                        if (dev != null) dev.Dispose();
                    }
                });

                connectError = enrolled.Item2;
                if (!string.IsNullOrEmpty(connectError))
                {
                    summary.DeviceErrors++;
                    device.State = connectError;
                    var item = new CleanLogItem();
                    item.Device = device.Display;
                    item.Result = CleanResult.ConnectFailed;
                    item.Message = connectError;
                    if (onItem != null) onItem(item);
                    Logger.Error(device.Display + " " + connectError);
                }
                else
                {
                    device.State = "已执行";
                }
            }

            Logger.Info("本次执行结果：" + summary.Describe());
            return summary;
        }

        public static List<Device> EnabledDevices(IEnumerable<Device> all)
        {
            var list = new List<Device>();
            foreach (var d in all) if (d.Enabled) list.Add(d);
            return list;
        }

        /// <summary>把每台已启用设备的时间校准为本机时间，返回结果说明。</summary>
        public static string SyncAllDeviceTime(IList<Device> devices, Action<string> log)
        {
            int ok = 0, fail = 0;
            foreach (var device in devices)
            {
                if (!device.Enabled) continue;
                var result = ZkDevice.RunSta(() =>
                {
                    ZkDevice dev = null;
                    try
                    {
                        dev = new ZkDevice();
                        if (!dev.Connect(device.Ip, device.Port, device.CommPassword))
                            return "连接失败，错误码=" + dev.LastErrorCode;
                        string msg;
                        return dev.SyncTime(out msg) ? msg : msg;
                    }
                    catch (Exception ex)
                    {
                        return "异常：" + ex.Message;
                    }
                    finally
                    {
                        if (dev != null) dev.Dispose();
                    }
                });

                bool success = result.StartsWith("设备时间已同步");
                if (success) ok++; else fail++;
                device.State = result;
                var line = device.Ip + " " + result;
                if (log != null) log(line);
                Logger.Info("[校时] " + line);
            }
            return "设备校时完成：成功 " + ok + " 台，失败 " + fail + " 台";
        }

        /// <summary>保存一份 CSV 结果，方便 HR 留档。</summary>
        public static string ExportCsv(IEnumerable<CleanLogItem> items)
        {
            var dir = Logger.LogDirectory;
            var file = Path.Combine(dir, "result-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".csv");
            var sb = new StringBuilder();
            sb.AppendLine("时间,设备,工号,姓名,结果,说明");
            foreach (var i in items)
            {
                sb.AppendFormat("{0:yyyy-MM-dd HH:mm:ss},{1},{2},{3},{4},\"{5}\"\r\n",
                    i.Time, i.Device, i.EmpId, i.Name, i.Result, i.Message.Replace("\"", "'"));
            }
            File.WriteAllText(file, sb.ToString(), new UTF8Encoding(true));
            return file;
        }
    }
}
