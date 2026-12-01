using System;
using System.Collections.Generic;
using System.Xml.Serialization;

namespace ZKAttendanceCleaner.Core
{
    /// <summary>一台考勤机 / 门禁设备。</summary>
    [Serializable]
    public class Device
    {
        [XmlAttribute] public string Name { get; set; } = "";
        [XmlAttribute] public string Ip { get; set; } = "";
        [XmlAttribute] public int Port { get; set; } = 4370;
        [XmlAttribute] public string CommPassword { get; set; } = "";
        [XmlAttribute] public string Kind { get; set; } = "考勤机";
        [XmlAttribute] public bool Enabled { get; set; } = true;
        [XmlAttribute] public string Remark { get; set; } = "";

        // 只做展示，不持久化
        [XmlIgnore] public string Serial { get; set; } = "";
        [XmlIgnore] public string Model { get; set; } = "";
        [XmlIgnore] public string Firmware { get; set; } = "";
        [XmlIgnore] public bool Selected { get; set; }
        [XmlIgnore] public string State { get; set; } = "未连接";
        [XmlIgnore] public string LastError { get; set; } = "";
        [XmlIgnore] public int UserCount { get; set; } = -1;
        [XmlIgnore] public int FingerCount { get; set; } = -1;
        [XmlIgnore] public int FaceCount { get; set; } = -1;
        [XmlIgnore] public int AdminCount { get; set; } = -1;

        public string UserCountText { get { return UserCount < 0 ? "-" : UserCount.ToString(); } }
        public string FingerCountText { get { return FingerCount < 0 ? "-" : FingerCount.ToString(); } }
        public string FaceCountText { get { return FaceCount < 0 ? "-" : FaceCount.ToString(); } }
        public string AdminCountText { get { return AdminCount < 0 ? "-" : AdminCount.ToString(); } }

        public string Key
        {
            get { return Ip + ":" + Port; }
        }

        public string Display
        {
            get { return string.IsNullOrEmpty(Name) ? Key : Name + " (" + Key + ")"; }
        }

        public override string ToString()
        {
            return Display;
        }
    }

    [XmlRoot("Devices")]
    public class DeviceList
    {
        [XmlElement("Device")]
        public List<Device> Items { get; set; } = new List<Device>();
    }

    public class Staff
    {
        public string EmpId { get; set; } = "";
        public string Name { get; set; } = "";
        public string CardNo { get; set; } = "";
        public string State { get; set; } = "";
        public string LeaveDate { get; set; } = "";
        public string Password { get; set; } = "";
        public int Privilege { get; set; }
        public bool Enabled { get; set; } = true;

        // 只用于界面展示/上传清单，不写入 XML
        [XmlIgnore] public bool Selected { get; set; } = true;
        [XmlIgnore] public bool OnDevice { get; set; }
        [XmlIgnore] public int LocalFingerprintCount { get; set; }
        [XmlIgnore] public string Department { get; set; } = "";

        public override string ToString()
        {
            return EmpId + " / " + Name;
        }
    }

    /// <summary>从设备读取或写入设备的指纹模板。TmpData 为 SDK 返回的模板字符串。</summary>
    public class FingerprintTemplate
    {
        public string DeviceKey { get; set; } = "";
        public string DeviceName { get; set; } = "";
        public string Ip { get; set; } = "";
        public string EnrollNumber { get; set; } = "";
        public int FingerIndex { get; set; }
        public int Flag { get; set; }
        public string TmpData { get; set; } = "";
        public int TmpLength { get; set; }
        public DateTime CapturedAt { get; set; } = DateTime.Now;
    }

    /// <summary>删除日志：哪台设备删除了谁、成功还是失败。</summary>
    public class DeleteLogRow
    {
        public long Id { get; set; }
        public string BatchId { get; set; } = "";
        public string Device { get; set; } = "";
        public string Ip { get; set; } = "";
        public string Enroll { get; set; } = "";
        public string StaffName { get; set; } = "";
        public string Status { get; set; } = "";
        public string Message { get; set; } = "";
        public DateTime CreatedAt { get; set; } = DateTime.Now;
    }


    public class ZkAttLog
    {
        public string EnrollNumber { get; set; } = "";
        public int VerifyMode { get; set; }
        public int InOutMode { get; set; }
        public int Year { get; set; }
        public int Month { get; set; }
        public int Day { get; set; }
        public int Hour { get; set; }
        public int Minute { get; set; }
        public int Second { get; set; }
        public string WorkCode { get; set; } = "";

        public string TimeText
        {
            get
            {
                try { return new DateTime(Year, Month, Day, Hour, Minute, Second).ToString("yyyy-MM-dd HH:mm:ss"); }
                catch { return "无效时间"; }
            }
        }
    }

    public class ZkUser
    {
        public string EnrollNumber { get; set; } = "";
        public string Name { get; set; } = "";
        public string CardNo { get; set; } = "";
        public string Password { get; set; } = "";
        public int Privilege { get; set; }
        public bool Enabled { get; set; }
    }

    /// <summary>从设备下载并保存在本地库的人员档案；密码在库内加密。</summary>
    public class DevicePerson
    {
        public string DeviceKey { get; set; } = "";
        public string DeviceName { get; set; } = "";
        public string Ip { get; set; } = "";
        public string EnrollNumber { get; set; } = "";
        public string Name { get; set; } = "";
        public string CardNo { get; set; } = "";
        public string Password { get; set; } = "";
        public int Privilege { get; set; }
        public bool Enabled { get; set; }
        public DateTime FetchedAt { get; set; }

        public string PrivilegeText
        {
            get { return Privilege == 3 ? "管理员" : Privilege == 0 ? "普通" : "权限 " + Privilege; }
        }

        public string PasswordState { get { return string.IsNullOrEmpty(Password) ? "无" : "有（已加密）"; } }
    }

    public class DeviceInfo
    {
        public string Serial { get; set; } = "";
        public string ProductCode { get; set; } = "";
        public string Firmware { get; set; } = "";
        public int UserCount { get; set; } = -1;
    }

    public class DeviceStats
    {
        public int Users { get; set; }
        public int Fingerprints { get; set; }
        public int Faces { get; set; }
        public int Admins { get; set; }

        public string Describe()
        {
            return string.Format("人员 {0}，指纹 {1}，人脸 {2}，管理员 {3}", Users, Fingerprints, Faces, Admins);
        }
    }

    /// <summary>上传人员到设备的结果行。</summary>
    public class UploadResult
    {
        public string Device { get; set; } = "";
        public string EmpId { get; set; } = "";
        public string Name { get; set; } = "";
        public string Result { get; set; } = "";
        public string Message { get; set; } = "";
    }

    /// <summary>清理前预览：设备上哪些登记号会命中离职名单。</summary>
    public class CleanPlanItem
    {
        public string Device { get; set; } = "";
        public string Ip { get; set; } = "";
        public string EmpId { get; set; } = "";
        public string StaffName { get; set; } = "";
        public string CardNo { get; set; } = "";
        public string DeviceUserName { get; set; } = "";
        public string Enroll { get; set; } = "";
        public string Status { get; set; } = "";
        public bool WillDelete { get; set; }
        /// <summary>设备唯一键 ip:port，用于按预检清单直接回连删除。</summary>
        public string DeviceKey { get; set; } = "";
        /// <summary>预检清单中是否勾选要删除。</summary>
        public bool Selected { get; set; }
    }

    public enum CleanResult
    {
        Deleted,
        NotOnDevice,
        DeleteFailed,
        ConnectFailed,
        Skipped,
        Pending
    }

    public class CleanLogItem
    {
        public DateTime Time { get; set; } = DateTime.Now;
        public string Device { get; set; } = "";
        public string EmpId { get; set; } = "";
        public string Name { get; set; } = "";
        public CleanResult Result { get; set; } = CleanResult.Skipped;
        public string Message { get; set; } = "";

        /// <summary>清单待删除行对应的原始预检项；普通结果行为 null。</summary>
        public CleanPlanItem Plan { get; set; }

        /// <summary>是否仍在待删除清单中（执行后置 false，行保留为结果）。</summary>
        public bool IsPending { get; set; }

        private bool _selected;

        /// <summary>结果表勾选状态；待删除行直接与预检项共享勾选。</summary>
        public bool Selected
        {
            get { return Plan != null ? Plan.Selected : _selected; }
            set { _selected = value; if (Plan != null) Plan.Selected = value; }
        }

        public string ToLine()
        {
            return string.Format("{0:yyyy-MM-dd HH:mm:ss}\t{1}\t工号={2}\t姓名={3}\t{4}\t{5}",
                Time, Device, EmpId, Name, Result, Message);
        }

        /// <summary>结果类型（中文，界面“类型”列使用）。</summary>
        public string ResultType
        {
            get
            {
                switch (Result)
                {
                    case CleanResult.Deleted: return "已删除";
                    case CleanResult.NotOnDevice: return "未找到";
                    case CleanResult.DeleteFailed: return "失败";
                    case CleanResult.ConnectFailed: return "设备失败";
                    case CleanResult.Pending: return "待删除";
                    default: return "跳过";
                }
            }
        }

        /// <summary>当前删除匹配方式。</summary>
        public string MatchType
        {
            get { return "姓名"; }
        }
    }
}

