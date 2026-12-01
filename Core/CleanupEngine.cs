using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ZKAttendanceCleaner.Core
{
    /// <summary>
    /// 执行“删除离职人员”核心流程。
    /// v2.3.5 起删除只认“设备内姓名 + 卡号”双条件同时一致：
    /// 卡号对应设备登记号，姓名必须与离职名单一致，任一不符都跳过，避免按工号/卡号误删同名或换卡的人。
    /// </summary>
    public static class CleanupEngine
    {
        public class RunSummary
        {
            public int Devices { get; set; }
            public int Staff { get; set; }
            public int Deleted { get; set; }
            public int Failed { get; set; }
            public int NotFound { get; set; }
            public int Skipped { get; set; }
            public int DeviceErrors { get; set; }

            public string Describe()
            {
                return string.Format("设备 {0} 台，名单 {1} 人：删除 {2}，不存在 {3}，姓名/卡号不符跳过 {4}，失败 {5}，设备连接失败 {6}",
                    Devices, Staff, Deleted, NotFound, Skipped, Failed, DeviceErrors);
            }
        }

        /// <summary>姓名比对：去掉首尾与中间所有空白、控制字符后比较，避免设备姓名带空格或尾部乱码导致漏删。</summary>
        public static string NormalizeName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            var sb = new StringBuilder(name.Length);
            foreach (var ch in ZkDevice.SanitizeName(name))
            {
                if (ch == ' ' || ch == '\u3000' || ch == '\t') continue;
                sb.Append(char.ToUpperInvariant(ch));
            }
            return sb.ToString();
        }

        /// <summary>卡号比对：去空白；纯数字去掉前导 0（0005 与 5 视为同一张卡）。</summary>
        public static string NormalizeCard(string card)
        {
            if (string.IsNullOrEmpty(card)) return "";
            var sb = new StringBuilder(card.Length);
            foreach (var ch in card.Trim())
            {
                if (ch == ' ' || ch == '\u3000' || ch == '\t') continue;
                sb.Append(ch);
            }
            var s = sb.ToString();
            bool digits = s.Length > 0;
            foreach (var ch in s) if (ch < '0' || ch > '9') { digits = false; break; }
            if (digits)
            {
                s = s.TrimStart('0');
                return s.Length == 0 ? "0" : s;
            }
            return s.ToUpperInvariant();
        }

        public static bool SameCard(string a, string b)
        {
            var na = NormalizeCard(a);
            var nb = NormalizeCard(b);
            return na.Length > 0 && na == nb;
        }

        public static bool SameName(string a, string b)
        {
            var na = NormalizeName(a);
            var nb = NormalizeName(b);
            return na.Length > 0 && na == nb;
        }

        /// <summary>取名单里用于比对的卡号；卡号为空时退回工号，但姓名仍必须一致。</summary>
        private static string StaffCard(Staff st)
        {
            return string.IsNullOrEmpty(st.CardNo) ? (st.EmpId ?? "") : st.CardNo;
        }

        /// <summary>
        /// 清理前预览：连上每台设备，对照离职名单，列出“谁会被删 / 谁设备里没有 / 谁姓名对不上”，
        /// 只读不删，用于执行前核对。
        /// </summary>
        public static string Preview(IList<Device> devices, IList<Staff> staff, AppSettings settings,
            Action<CleanPlanItem> onItem, Action<string> onLog)
        {
            int willDelete = 0, notFound = 0, bad = 0, devFail = 0;
            foreach (var device in devices)
            {
                if (!device.Enabled) continue;

                var items = ZkDevice.RunSta(() =>
                {
                    var list = new List<CleanPlanItem>();
                    ZkDevice dev = null;
                    try
                    {
                        dev = new ZkDevice();
                        if (!dev.Connect(device.Ip, device.Port, device.CommPassword))
                        {
                            var fail = new CleanPlanItem();
                            fail.Device = device.Display;
                            fail.Ip = device.Ip;
                            fail.Status = "设备连接失败，错误码=" + dev.LastErrorCode;
                            list.Add(fail);
                            return list;
                        }

                        var info = dev.ReadInfo();
                        device.Serial = info.Serial;
                        device.Model = info.ProductCode;
                        device.State = "已连接";

                        var users = dev.ListUsers();

                        foreach (var st in staff)
                        {
                            string card = StaffCard(st);
                            string cardNote = string.IsNullOrEmpty(st.CardNo) ? "（卡号为空，改用工号比对）" : "";

                            var baseItem = new CleanPlanItem();
                            baseItem.Device = device.Display;
                            baseItem.Ip = device.Ip;
                            baseItem.EmpId = st.EmpId;
                            baseItem.StaffName = st.Name;
                            baseItem.CardNo = card;
                            baseItem.Enroll = card;

                            if (string.IsNullOrEmpty(card))
                            {
                                baseItem.Status = "卡号/工号为空，跳过";
                                list.Add(baseItem);
                                continue;
                            }

                            var cardUsers = new List<ZkUser>();
                            foreach (var u in users)
                                if (SameCard(u.EnrollNumber, card)) cardUsers.Add(u);

                            if (cardUsers.Count == 0)
                            {
                                baseItem.Status = "设备内无此卡号" + cardNote;
                                list.Add(baseItem);
                                continue;
                            }

                            var matched = new List<ZkUser>();
                            foreach (var u in cardUsers)
                                if (SameName(u.Name, st.Name)) matched.Add(u);

                            if (matched.Count == 0)
                            {
                                var names = new List<string>();
                                foreach (var u in cardUsers) names.Add(u.Name);
                                baseItem.DeviceUserName = string.Join(" / ", names.ToArray());
                                baseItem.Status = "卡号一致但姓名不同，跳过（防误删）" + cardNote;
                                list.Add(baseItem);
                                continue;
                            }

                            foreach (var u in matched)
                            {
                                var item = new CleanPlanItem();
                                item.Device = device.Display;
                                item.Ip = device.Ip;
                                item.EmpId = st.EmpId;
                                item.StaffName = st.Name;
                                item.CardNo = card;
                                item.Enroll = u.EnrollNumber;
                                item.DeviceUserName = u.Name;
                                item.WillDelete = true;
                                item.Status = matched.Count > 1 ? "将删除（姓名+卡号一致，同名多条）" : "将删除（姓名+卡号一致）" + cardNote;
                                list.Add(item);
                            }
                        }
                        return list;
                    }
                    catch (Exception ex)
                    {
                        var err = new CleanPlanItem();
                        err.Device = device.Display;
                        err.Ip = device.Ip;
                        err.Status = "读取异常：" + ex.Message;
                        list.Add(err);
                        return list;
                    }
                    finally
                    {
                        if (dev != null) dev.Dispose();
                    }
                });

                foreach (var it in items)
                {
                    if (it.Status.StartsWith("设备连接失败") || it.Status.StartsWith("读取异常"))
                    {
                        devFail++;
                        if (onLog != null) onLog(it.Device + "：" + it.Status);
                    }
                    else if (it.WillDelete) willDelete++;
                    else if (it.Status.StartsWith("设备内无")) notFound++;
                    else bad++;
                    if (onItem != null) onItem(it);
                }
            }

            return string.Format("预检完成：待删除 {0} 条，设备内无此卡号 {1} 条，姓名/卡号不符跳过 {2} 条，设备失败 {3} 台",
                willDelete, notFound, bad, devFail);
        }

        /// <summary>
        /// 对设备列表执行清理。onItem 每处理一条回调一次（用于界面和日志）。
        /// 删除条件：设备登记号（卡号）相同，<b>并且</b>设备内姓名与离职名单姓名一致。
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
                            return new Tuple<List<ZkUser>, string>(null,
                                "连接失败，错误码=" + dev.LastErrorCode);
                        }

                        var info = dev.ReadInfo();
                        device.Serial = info.Serial;
                        device.Model = info.ProductCode;
                        device.Firmware = info.Firmware;

                        var users = dev.ListUsers();

                        foreach (var st in staff)
                        {
                            string card = StaffCard(st);
                            string cardNote = string.IsNullOrEmpty(st.CardNo) ? "（卡号为空，改用工号比对）" : "";

                            var item = new CleanLogItem();
                            item.Device = device.Display;
                            item.EmpId = st.EmpId;
                            item.Name = st.Name;

                            if (string.IsNullOrEmpty(card))
                            {
                                item.Result = CleanResult.Skipped;
                                item.Message = "卡号/工号为空，跳过";
                                summary.Skipped++;
                                if (onItem != null) onItem(item);
                                Logger.Info(item.ToLine());
                                continue;
                            }

                            var cardUsers = new List<ZkUser>();
                            foreach (var u in users)
                                if (SameCard(u.EnrollNumber, card)) cardUsers.Add(u);

                            if (cardUsers.Count == 0)
                            {
                                item.Result = CleanResult.NotOnDevice;
                                item.Message = "设备内无此卡号（" + card + "），未删除" + cardNote;
                                summary.NotFound++;
                                if (onItem != null) onItem(item);
                                Logger.Info(item.ToLine());
                                continue;
                            }

                            var matched = new List<ZkUser>();
                            foreach (var u in cardUsers)
                                if (SameName(u.Name, st.Name)) matched.Add(u);

                            if (matched.Count == 0)
                            {
                                var names = new List<string>();
                                foreach (var u in cardUsers) names.Add(u.Name);
                                item.Result = CleanResult.Skipped;
                                item.Message = "卡号 " + card + " 在设备上对应「" + string.Join(" / ", names.ToArray())
                                    + "」，与名单姓名「" + st.Name + "」不一致，跳过（防误删）" + cardNote;
                                summary.Skipped++;
                                if (onItem != null) onItem(item);
                                Logger.Info(item.ToLine());
                                continue;
                            }

                            foreach (var u in matched)
                            {
                                // 每个命中的人单独回调一条，便于 HR 核对；同一名单在同名多条时全部删除
                                var one = new CleanLogItem();
                                one.Device = device.Display;
                                one.EmpId = st.EmpId;
                                one.Name = st.Name;
                                string message;
                                bool ok = dev.DeleteUser(u.EnrollNumber, settings.BackupNumber, out message);
                                if (ok)
                                {
                                    one.Result = CleanResult.Deleted;
                                    one.Message = "已删除：姓名「" + u.Name + "」+ 卡号「" + u.EnrollNumber + "」均与名单一致" + cardNote;
                                    summary.Deleted++;
                                    users.Remove(u);
                                }
                                else
                                {
                                    one.Result = CleanResult.DeleteFailed;
                                    one.Message = "姓名+卡号已匹配，但删除失败：" + message;
                                    summary.Failed++;
                                }
                                if (onItem != null) onItem(one);
                                Logger.Info(one.ToLine());
                            }
                        }

                        return new Tuple<List<ZkUser>, string>(users, null);
                    }
                    catch (Exception ex)
                    {
                        return new Tuple<List<ZkUser>, string>(null, "异常：" + ex.Message);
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
