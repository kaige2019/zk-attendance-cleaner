using System;
using System.Collections.Generic;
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

        public ZkDevice()
        {
            _zk = new zkemkeeper.CZKEMClass();
        }

        public bool Connect(string ip, int port, string commPassword)
        {
            try
            {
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
                u.Name = name;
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



