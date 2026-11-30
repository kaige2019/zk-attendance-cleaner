using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml.Serialization;

namespace ZKAttendanceCleaner.Core
{
    [Serializable]
    public class BackupUser
    {
        [XmlAttribute] public string EnrollNumber { get; set; } = "";
        [XmlAttribute] public string Name { get; set; } = "";
        [XmlAttribute] public string Password { get; set; } = "";
        [XmlAttribute] public int Privilege { get; set; }
        [XmlAttribute] public bool Enabled { get; set; } = true;
    }

    [XmlRoot("DeviceBackup")]
    public class DeviceBackup
    {
        [XmlAttribute] public string Ip { get; set; } = "";
        [XmlAttribute] public int Port { get; set; }
        [XmlAttribute] public string Name { get; set; } = "";
        [XmlAttribute] public string Serial { get; set; } = "";
        [XmlAttribute] public string Model { get; set; } = "";
        [XmlAttribute] public string Firmware { get; set; } = "";
        [XmlAttribute] public string BackupTime { get; set; } = "";
        [XmlElement("User")] public List<BackupUser> Users { get; set; } = new List<BackupUser>();
    }

    /// <summary>备份内容：settings.xml + devices.xml + 每台设备的人员清单（可选考勤记录 CSV）。</summary>
    public static class BackupService
    {
        public static string DefaultBackupFile
        {
            get
            {
                var dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "backup");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return Path.Combine(dir, "zk-backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip");
            }
        }

        public static string Backup(IList<Device> devices, bool includeAttLog, Action<string> log)
        {
            var zipPath = DefaultBackupFile;
            var tmp = Path.Combine(Path.GetTempPath(), "zk-bkp-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                var cfgDir = Path.Combine(tmp, "config");
                Directory.CreateDirectory(cfgDir);
                CopyIfExists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.xml"), Path.Combine(cfgDir, "settings.xml"));
                CopyIfExists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "devices.xml"), Path.Combine(cfgDir, "devices.xml"));

                int okDevices = 0, totalUsers = 0;
                foreach (var dev in devices)
                {
                    if (!dev.Enabled) continue;
                    var safeName = SafeName(dev.Ip) + "_" + SafeName(dev.Port.ToString());
                    var devDir = Path.Combine(tmp, "devices", safeName);
                    Directory.CreateDirectory(devDir);

                    var backup = ZkDevice.RunSta(() =>
                    {
                        ZkDevice zk = null;
                        var b = new DeviceBackup();
                        b.Ip = dev.Ip; b.Port = dev.Port; b.Name = dev.Name;
                        b.BackupTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                        try
                        {
                            zk = new ZkDevice();
                            if (!zk.Connect(dev.Ip, dev.Port, dev.CommPassword))
                            {
                                b.Firmware = "连接失败，错误码=" + zk.LastErrorCode;
                                return b;
                            }
                            var info = zk.ReadInfo();
                            b.Serial = info.Serial; b.Model = info.ProductCode; b.Firmware = info.Firmware;

                            foreach (var u in zk.ListUsers())
                            {
                                var bu = new BackupUser();
                                bu.EnrollNumber = u.EnrollNumber; bu.Name = u.Name;
                                bu.Password = u.Password; bu.Privilege = u.Privilege; bu.Enabled = u.Enabled;
                                b.Users.Add(bu);
                            }

                            if (includeAttLog)
                            {
                                string msg;
                                var logs = zk.ReadAttLogs(out msg);
                                if (logs.Count > 0)
                                {
                                    var sb = new StringBuilder();
                                    sb.AppendLine("登记号,验证方式,进出状态,时间,工作代码");
                                    foreach (var l in logs)
                                        sb.AppendLine(string.Join(",", l.EnrollNumber, l.VerifyMode, l.InOutMode, l.TimeText, l.WorkCode));
                                    File.WriteAllText(Path.Combine(devDir, "attlog.csv"), sb.ToString(), new UTF8Encoding(true));
                                }
                                if (!string.IsNullOrEmpty(msg)) Logger.Warn(dev.Ip + " 考勤记录：" + msg);
                            }
                            return b;
                        }
                        catch (Exception ex)
                        {
                            b.Firmware = "异常：" + ex.Message;
                            return b;
                        }
                        finally
                        {
                            if (zk != null) zk.Dispose();
                        }
                    });

                    using (var fs = new FileStream(Path.Combine(devDir, "users.xml"), FileMode.Create))
                    {
                        new XmlSerializer(typeof(DeviceBackup)).Serialize(fs, backup);
                    }
                    if (!string.IsNullOrEmpty(backup.Serial)) okDevices++;
                    totalUsers += backup.Users.Count;
                    if (log != null) log(dev.Ip + " 备份 " + backup.Users.Count + " 人" + (string.IsNullOrEmpty(backup.Serial) ? "（" + backup.Firmware + "）" : ""));
                }

                var manifest = new StringBuilder();
                manifest.AppendLine("ZKAttendanceCleaner backup");
                manifest.AppendLine("time=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                manifest.AppendLine("devices=" + okDevices);
                manifest.AppendLine("users=" + totalUsers);
                File.WriteAllText(Path.Combine(tmp, "manifest.txt"), manifest.ToString(), Encoding.UTF8);

                ZipFile.CreateFromDirectory(tmp, zipPath);
                Logger.Info("备份完成：" + zipPath + "，设备 " + okDevices + " 台，人员 " + totalUsers + " 人");
                return zipPath;
            }
            finally
            {
                try { Directory.Delete(tmp, true); } catch { }
            }
        }

        /// <summary>恢复配置（settings.xml / devices.xml）。返回是否成功。</summary>
        public static bool RestoreConfig(string zipPath, out string message)
        {
            message = "";
            try
            {
                using (var zip = ZipFile.OpenRead(zipPath))
                {
                    var settingsEntry = FindEntry(zip, "config/settings.xml");
                    var devicesEntry = FindEntry(zip, "config/devices.xml");
                    if (settingsEntry == null && devicesEntry == null)
                    {
                        message = "备份里没有配置文件";
                        return false;
                    }

                    var appDir = AppDomain.CurrentDomain.BaseDirectory;
                    var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
                    if (settingsEntry != null)
                    {
                        var target = Path.Combine(appDir, "settings.xml");
                        if (File.Exists(target)) File.Copy(target, target + ".bak-" + stamp, true);
                        settingsEntry.ExtractToFile(target, true);
                    }
                    if (devicesEntry != null)
                    {
                        var target = Path.Combine(appDir, "devices.xml");
                        if (File.Exists(target)) File.Copy(target, target + ".bak-" + stamp, true);
                        devicesEntry.ExtractToFile(target, true);
                    }
                }
                message = "配置已恢复（原文件已备份为 .bak 后缀）";
                return true;
            }
            catch (Exception ex)
            {
                message = "恢复失败：" + ex.Message;
                return false;
            }
        }

        /// <summary>把备份中的人员清单写回设备（按 IP 匹配当前设备列表）。</summary>
        public static string RestoreUsers(string zipPath, IList<Device> devices, Action<string> log)
        {
            var sb = new StringBuilder();
            int devOk = 0, devFail = 0, userOk = 0;
            try
            {
                using (var zip = ZipFile.OpenRead(zipPath))
                {
                    foreach (var entry in zip.Entries)
                    {
                        if (!entry.FullName.EndsWith("/users.xml", StringComparison.OrdinalIgnoreCase)) continue;
                        DeviceBackup backup;
                        using (var s = entry.Open())
                        {
                            backup = (DeviceBackup)new XmlSerializer(typeof(DeviceBackup)).Deserialize(s);
                        }

                        var target = FindDevice(devices, backup.Ip, backup.Port);
                        if (target == null)
                        {
                            devFail++;
                            var skipMsg = backup.Ip + "：当前设备列表中没有该 IP，跳过";
                            sb.AppendLine(skipMsg); if (log != null) log(skipMsg);
                            continue;
                        }

                        var result = ZkDevice.RunSta(() =>
                        {
                            ZkDevice zk = null;
                            var pair = new int[2];
                            try
                            {
                                zk = new ZkDevice();
                                if (!zk.Connect(target.Ip, target.Port, target.CommPassword)) return pair;
                                foreach (var u in backup.Users)
                                {
                                    string msg;
                                    if (zk.WriteUser(u.EnrollNumber, u.Name, u.Password, u.Privilege, u.Enabled, out msg)) pair[0]++;
                                    else Logger.Warn(backup.Ip + " 写入 " + u.EnrollNumber + " 失败：" + msg);
                                }
                                pair[1] = 1;
                                return pair;
                            }
                            catch (Exception ex)
                            {
                                Logger.Error(backup.Ip + " 恢复异常：" + ex.Message);
                                return pair;
                            }
                            finally
                            {
                                if (zk != null) zk.Dispose();
                            }
                        });

                        if (result[1] == 1) devOk++; else devFail++;
                        userOk += result[0];
                        var line = backup.Ip + "：写入 " + result[0] + "/" + backup.Users.Count + " 人";
                        sb.AppendLine(line); if (log != null) log(line);
                    }
                }
            }
            catch (Exception ex)
            {
                sb.AppendLine("恢复失败：" + ex.Message);
            }

            var summary = "恢复人员完成：成功设备 " + devOk + "，失败 " + devFail + "，写入人员 " + userOk + " 人";
            sb.AppendLine(summary);
            Logger.Info(summary);
            return sb.ToString();
        }

        private static Device FindDevice(IList<Device> devices, string ip, int port)
        {
            foreach (var d in devices)
                if (string.Equals(d.Ip, ip, StringComparison.OrdinalIgnoreCase)
                    && (port == 0 || d.Port == port)) return d;
            return null;
        }

        private static ZipArchiveEntry FindEntry(ZipArchive zip, string path)
        {
            foreach (var e in zip.Entries)
                if (string.Equals(e.FullName.Replace('\\', '/'), path, StringComparison.OrdinalIgnoreCase)) return e;
            return null;
        }

        private static void CopyIfExists(string src, string dst)
        {
            if (File.Exists(src)) File.Copy(src, dst, true);
        }

        private static string SafeName(string s)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s;
        }
    }
}
