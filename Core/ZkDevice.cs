using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;

namespace ZKAttendanceCleaner.Core
{
    /// <summary>
    /// 中控设备封装。zkemkeeper 是 COM 组件，必须在 STA 线程上创建和调用，
    /// 所以对外提供 RunSta 帮助方法，所有调用都丢到独立 STA 线程执行。
    /// </summary>
    public class ZkDevice : IDisposable
    {
        private zkemkeeper.CZKEMClass _zk;
        private int _machine = 1;
        private bool _connected;

        public bool Connected { get { return _connected; } }
        public int LastErrorCode { get; private set; }

        private static bool PortOpen(string ip, int port, int timeoutMs)
        {
            System.Net.Sockets.TcpClient c = null;
            try
            {
                c = new System.Net.Sockets.TcpClient();
                var ar = c.BeginConnect(ip, port, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(timeoutMs, false)) return false;
                c.EndConnect(ar);
                return true;
            }
            catch { return false; }
            finally { if (c != null) { try { c.Close(); } catch { } } }
        }

        public ZkDevice()
        {
            _zk = new zkemkeeper.CZKEMClass();
        }

        public bool Connect(string ip, int port, string commPassword)
        {
            if (!PortOpen(ip, port, 600))
            {
                LastErrorCode = -2; // 端口不可达：先做 TCP 探测，避免 SDK 在死 IP 上阻塞几十秒
                Logger.Warn("连接 " + ip + ":" + port + " 失败：TCP 端口不可达");
                return false;
            }

            try
            {
                // 官方 Standalone SDK 6.3.1.52 的 Interop 没有 SetCommuTimeOut；
                // 连接超时统一由外层 RunStaBounded + TCP 预探测控制。
                if (!string.IsNullOrEmpty(commPassword))
                {
                    int pwd;
                    if (int.TryParse(commPassword, out pwd)) _zk.SetCommPassword(pwd);
                }

                _connected = _zk.Connect_Net(ip, port);
                if (_connected)
                {
                    _machine = 1;
                    _zk.RegEvent(_machine, 65535);
                    // SetCommuTimeOut 在官方 6.3.1.52 Interop 中不存在，读取超时由外层控制
                }
                else
                {
                    int code = 0;
                    _zk.GetLastError(ref code);
                    LastErrorCode = code;
                }
                return _connected;
            }
            catch (Exception ex)
            {
                LastErrorCode = -1;
                Logger.Error("连接 " + ip + ":" + port + " 异常：" + ex.Message);
                return false;
            }
        }

        public DeviceInfo ReadInfo()
        {
            var info = new DeviceInfo();
            if (!_connected) return info;

            string s = "";
            if (_zk.GetSerialNumber(_machine, out s)) info.Serial = s;
            s = "";
            if (_zk.GetProductCode(_machine, out s)) info.ProductCode = s;
            s = "";
            if (_zk.GetFirmwareVersion(_machine, ref s)) info.Firmware = s;

            return info;
        }

        /// <summary>读取设备上的全部人员（SSR_GetAllUserInfo 逐条迭代）。</summary>
        public List<ZkUser> ListUsers()
        {
            var list = new List<ZkUser>();
            if (!_connected) return list;

            string enroll = "";
            string name = "";
            string pwd = "";
            int privilege = 0;
            bool enabled = false;

            // SSR_GetAllUserInfo 需要每次都传入新变量，SDK 内部按序号迭代
            while (_zk.SSR_GetAllUserInfo(_machine, out enroll, out name, out pwd, out privilege, out enabled))
            {
                var u = new ZkUser();
                u.EnrollNumber = enroll;
                u.Name = SanitizeName(FixNameEncoding(name));
                string card = "";
                try { _zk.GetStrCardNumber(out card); } catch { card = ""; }
                u.CardNo = string.Equals(card, "0", StringComparison.Ordinal) ? "" : (card ?? "").Trim();
                u.Password = pwd;
                u.Privilege = privilege;
                u.Enabled = enabled;
                list.Add(u);
                enroll = "";
                name = "";
                pwd = "";
                privilege = 0;
                enabled = false;
            }
            return list;
        }

        /// <summary>
        /// 部分设备/系统组合下，SDK 把 GBK 字节当成 Latin-1 字符返回（显示成 ÉÎÁó 之类）。
        /// 这里检测"全是 0x80~0xFF 单字节字符"的字符串，按 GBK(936) 重新解码；正常中文原样返回。
        /// </summary>
        public static string FixNameEncoding(string name)
        {
            if (string.IsNullOrEmpty(name)) return name ?? "";
            bool hasHigh = false;
            foreach (var ch in name)
            {
                if (ch > 0xFF) return name; // 已经是正常 Unicode 中文，直接返回
                if (ch >= 0x80) hasHigh = true;
            }
            if (!hasHigh) return name;
            try
            {
                var bytes = new byte[name.Length];
                for (int i = 0; i < name.Length; i++) bytes[i] = (byte)name[i];
                var fixedText = Encoding.GetEncoding(936).GetString(bytes).TrimEnd('\0');
                return fixedText;
            }
            catch
            {
                return name;
            }
        }

        /// <summary>
        /// 设备返回的姓名字段后面常带残留字节（解码后表现为 \0 之后一堆乱码字符），
        /// 统一在第一个控制字符处截断，避免清单/CSV 里出现尾巴乱码。
        /// </summary>
        public static string SanitizeName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            var sb = new StringBuilder(name.Length);
            foreach (var ch in name)
            {
                if (ch < 0x20 || ch == 0x7F) break;
                sb.Append(ch);
            }
            return sb.ToString().Trim();
        }

        /// <summary>
        /// 统计设备人员/指纹/人脸/管理员数量。
        /// 优先用 GetDeviceStatus 一次取四个总数（实测 14 人设备约 0.1 秒）；
        /// 老设备不支持时退回逐人逐指纹探测。
        /// </summary>
        public DeviceStats GetStats(out string message)
        {
            message = "";
            var stats = new DeviceStats();
            if (!_connected) { message = "未连接"; return stats; }

            try
            {
                // ZK 标准状态码：1=管理员 2=指纹 3=人员 4=人脸
                int users = 0, fingers = 0, faces = 0, admins = 0;
                bool okUsers = _zk.GetDeviceStatus(_machine, 3, ref users);
                bool okFingers = _zk.GetDeviceStatus(_machine, 2, ref fingers);
                bool okFaces = _zk.GetDeviceStatus(_machine, 4, ref faces);
                bool okAdmins = _zk.GetDeviceStatus(_machine, 1, ref admins);
                if (okUsers && okFingers)
                {
                    stats.Users = users;
                    stats.Fingerprints = fingers;
                    stats.Faces = okFaces ? faces : 0;
                    stats.Admins = okAdmins ? admins : 0;
                    message = "快速统计：" + stats.Describe();
                    Logger.Info("快速统计 " + stats.Describe());
                    return stats;
                }

                // 兼容旧固件：逐人读取，统计人数/管理员，再逐指纹索引探测
                var list = ListUsers();
                foreach (var u in list)
                {
                    if (string.IsNullOrEmpty(u.EnrollNumber)) continue;
                    stats.Users++;
                    if (u.Privilege > 0) stats.Admins++;

                    for (int i = 0; i < 10; i++)
                    {
                        try
                        {
                            int flag = 0, len = 0;
                            string tmp = "";
                            if (_zk.GetUserTmpExStr(_machine, u.EnrollNumber, i, out flag, out tmp, out len) && len > 0)
                                stats.Fingerprints++;
                        }
                        catch { }
                    }

                    try
                    {
                        string face = "";
                        int faceLen = 0;
                        if (_zk.GetUserFaceStr(_machine, u.EnrollNumber, 0, ref face, ref faceLen) && faceLen > 0)
                            stats.Faces++;
                    }
                    catch { }
                }
                message = "逐人统计：" + stats.Describe();
                return stats;
            }
            catch (Exception ex)
            {
                message = "统计异常：" + ex.Message;
                return stats;
            }
        }

        /// <summary>把设备时间同步为本机当前时间，并读回校验。</summary>
        public bool SyncTime(out string message)
        {
            message = "";
            if (!_connected) { message = "未连接"; return false; }
            try
            {
                if (!_zk.SetDeviceTime(_machine))
                {
                    int code = 0;
                    _zk.GetLastError(ref code);
                    LastErrorCode = code;
                    message = "设置时间失败，错误码=" + code;
                    return false;
                }
                int y = 0, mo = 0, d = 0, h = 0, mi = 0, s = 0;
                _zk.GetDeviceTime(_machine, ref y, ref mo, ref d, ref h, ref mi, ref s);
                message = string.Format("设备时间已同步：{0:0000}-{1:00}-{2:00} {3:00}:{4:00}:{5:00}", y, mo, d, h, mi, s);
                return true;
            }
            catch (Exception ex)
            {
                message = "同步时间异常：" + ex.Message;
                return false;
            }
        }

        /// <summary>清空设备上的考勤记录（打卡流水）。</summary>
        public bool ClearAttLog(out string message)
        {
            message = "";
            if (!_connected) { message = "未连接"; return false; }
            try
            {
                bool ok = _zk.ClearGLog(_machine);
                if (ok) _zk.RefreshData(_machine);
                else
                {
                    int code = 0;
                    _zk.GetLastError(ref code);
                    LastErrorCode = code;
                    message = "SDK 返回失败，错误码=" + code;
                }
                return ok;
            }
            catch (Exception ex)
            {
                message = "异常：" + ex.Message;
                return false;
            }
        }

        /// <summary>逐个删除设备上的全部人员（每个用户走 SSR_DeleteEnrollData 备份号 12）。</summary>
        public int ClearAllUsers(Action<string> onDeleted, out string message)
        {
            message = "";
            if (!_connected) { message = "未连接"; return 0; }
            int count = 0;
            try
            {
                var users = ListUsers();
                foreach (var u in users)
                {
                    if (_zk.SSR_DeleteEnrollData(_machine, u.EnrollNumber, 12))
                    {
                        count++;
                        if (onDeleted != null) onDeleted(u.EnrollNumber);
                    }
                }
                _zk.RefreshData(_machine);
                message = "已删除 " + count + "/" + users.Count + " 人";
                return count;
            }
            catch (Exception ex)
            {
                message = "异常：" + ex.Message;
                return count;
            }
        }

        /// <summary>读取设备考勤记录。</summary>
        public List<ZkAttLog> ReadAttLogs(out string message)
        {
            message = "";
            var list = new List<ZkAttLog>();
            if (!_connected) { message = "未连接"; return list; }

            try
            {
                if (!_zk.ReadGeneralLogData(_machine))
                {
                    int code = 0;
                    _zk.GetLastError(ref code);
                    message = "读取失败，错误码=" + code;
                    return list;
                }

                string enroll = "";
                int verify = 0, inout = 0, y = 0, m = 0, d = 0, h = 0, mi = 0, s = 0, wc = 0;
                while (_zk.SSR_GetGeneralLogData(_machine, out enroll, out verify, out inout,
                    out y, out m, out d, out h, out mi, out s, ref wc))
                {
                    var log = new ZkAttLog();
                    log.EnrollNumber = enroll;
                    log.VerifyMode = verify;
                    log.InOutMode = inout;
                    log.Year = y; log.Month = m; log.Day = d;
                    log.Hour = h; log.Minute = mi; log.Second = s;
                    log.WorkCode = wc.ToString();
                    list.Add(log);
                }
            }
            catch (Exception ex)
            {
                message = "异常：" + ex.Message;
            }
            return list;
        }

        /// <summary>刷新 SDK 本地缓存（批量写入人员后让后续读取拿到最新数据）。</summary>
        public void RefreshDataInternal()
        {
            if (!_connected) return;
            try { _zk.RefreshData(_machine); } catch { }
        }

        /// <summary>把一条人员信息写回设备（姓名/密码/权限/启用），用于恢复。</summary>
        public bool WriteUser(string enrollNumber, string name, string password, int privilege, bool enabled, out string message)
        {
            message = "";
            if (!_connected) { message = "未连接"; return false; }
            try
            {
                bool ok = _zk.SSR_SetUserInfo(_machine, enrollNumber, name ?? "", password ?? "", privilege, enabled);
                if (!ok)
                {
                    int code = 0;
                    _zk.GetLastError(ref code);
                    LastErrorCode = code;
                    message = "写入失败，错误码=" + code;
                }
                return ok;
            }
            catch (Exception ex)
            {
                message = "异常：" + ex.Message;
                return false;
            }
        }

        public bool DeleteUser(string enrollNumber, int backupNumber, out string message)
        {
            message = "";
            if (!_connected)
            {
                message = "未连接";
                return false;
            }

            bool ok = false;
            try
            {
                ok = _zk.SSR_DeleteEnrollData(_machine, enrollNumber, backupNumber);
                if (!ok)
                {
                    int code = 0;
                    _zk.GetLastError(ref code);
                    LastErrorCode = code;
                    message = "SDK 返回失败，错误码=" + code;
                }
                else
                {
                    _zk.RefreshData(_machine);
                }
            }
            catch (Exception ex)
            {
                message = "异常：" + ex.Message;
                ok = false;
            }
            return ok;
        }

        /// <summary>按登记号精确判断人员是否存在。</summary>
        public bool HasUser(string enrollNumber)
        {
            if (!_connected) return false;
            string name = "";
            string pwd = "";
            int privilege = 0;
            bool enabled = false;
            try
            {
                return _zk.GetUserInfo(_machine, ToInt(enrollNumber), ref name, ref pwd, ref privilege, ref enabled);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>读取一名人员全部指纹模板（10 个指纹位）。</summary>
        public List<FingerprintTemplate> ReadFingerprints(string enrollNumber, out string message)
        {
            message = "";
            var list = new List<FingerprintTemplate>();
            if (!_connected) { message = "未连接"; return list; }
            if (string.IsNullOrEmpty(enrollNumber)) { message = "登记号为空"; return list; }
            for (int i = 0; i < 10; i++)
            {
                try
                {
                    int flag = 0, len = 0;
                    string tmp = "";
                    if (_zk.GetUserTmpExStr(_machine, enrollNumber, i, out flag, out tmp, out len) && len > 0
                        && !string.IsNullOrEmpty(tmp))
                    {
                        list.Add(new FingerprintTemplate
                        {
                            EnrollNumber = enrollNumber,
                            FingerIndex = i,
                            Flag = flag,
                            TmpData = tmp,
                            TmpLength = len,
                            CapturedAt = DateTime.Now
                        });
                    }
                }
                catch { }
            }
            message = "读取到 " + list.Count + " 枚指纹";
            return list;
        }

        /// <summary>读取设备全部人员的指纹模板；指纹位 0~9。</summary>
        public List<FingerprintTemplate> ReadAllFingerprints(Action<string> log, out string message)
        {
            message = "";
            var all = new List<FingerprintTemplate>();
            if (!_connected) { message = "未连接"; return all; }
            var users = ListUsers();
            foreach (var u in users)
            {
                if (string.IsNullOrEmpty(u.EnrollNumber)) continue;
                string msg;
                var fps = ReadFingerprints(u.EnrollNumber, out msg);
                foreach (var f in fps)
                {
                    f.EnrollNumber = u.EnrollNumber;
                    all.Add(f);
                }
                if (log != null) log(u.EnrollNumber + " " + u.Name + "：" + fps.Count + " 枚");
            }
            message = "共读取 " + all.Count + " 枚指纹（" + users.Count + " 人）";
            return all;
        }

        /// <summary>把本地指纹模板写入设备。Flag 使用源设备返回的标志。</summary>
        public bool WriteFingerprint(string enrollNumber, int fingerIndex, int flag, string tmpData, out string message)
        {
            message = "";
            if (!_connected) { message = "未连接"; return false; }
            if (string.IsNullOrEmpty(enrollNumber) || string.IsNullOrEmpty(tmpData))
            {
                message = "登记号或指纹模板为空";
                return false;
            }
            try
            {
                bool ok = _zk.SetUserTmpExStr(_machine, enrollNumber, fingerIndex, flag, tmpData);
                if (!ok)
                {
                    // 兼容旧固件：没有 Ex 接口时退回 SSR_SetUserTmpStr
                    try { ok = _zk.SSR_SetUserTmpStr(_machine, enrollNumber, fingerIndex, tmpData); }
                    catch { ok = false; }
                }
                if (!ok)
                {
                    int code = 0;
                    _zk.GetLastError(ref code);
                    LastErrorCode = code;
                    message = "写入指纹失败，错误码=" + code;
                }
                return ok;
            }
            catch (Exception ex)
            {
                message = "写入指纹异常：" + ex.Message;
                return false;
            }
        }

        public void Disconnect()
        {
            try
            {
                if (_connected) _zk.Disconnect();
            }
            catch { }
            _connected = false;
        }

        public void Dispose()
        {
            Disconnect();
            _zk = null;
        }

        private static int ToInt(string s)
        {
            int v;
            return int.TryParse(s, out v) ? v : 0;
        }

        /// <summary>在独立 STA 线程执行委托，返回结果。COM 调用必须这样包一层。</summary>
        public static T RunSta<T>(Func<T> func)
        {
            T result = default(T);
            Exception error = null;

            var thread = new Thread(() =>
            {
                try { result = func(); }
                catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
            thread.Join();

            if (error != null) throw error;
            return result;
        }

        public static bool IsZkDevice(string ip, int port, string commPassword, out DeviceInfo info)
        {
            info = null;
            var result = RunSta(() =>
            {
                DeviceInfo found = null;
                ZkDevice dev = null;
                try
                {
                    dev = new ZkDevice();
                    if (!dev.Connect(ip, port, commPassword)) return (DeviceInfo)null;
                    var i = dev.ReadInfo();
                    // 能读到序列号或型号才认为是中控设备
                    if (string.IsNullOrEmpty(i.Serial) && string.IsNullOrEmpty(i.ProductCode)) return (DeviceInfo)null;
                    found = i;
                    return found;
                }
                catch
                {
                    return (DeviceInfo)null;
                }
                finally
                {
                    if (dev != null) dev.Dispose();
                }
            });

            info = result;
            return info != null;
        }
    }
}



