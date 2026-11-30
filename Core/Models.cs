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
        [XmlIgnore] public string State { get; set; } = "未连接";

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

        public override string ToString()
        {
            return EmpId + " / " + Name;
        }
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
        public string Password { get; set; } = "";
        public int Privilege { get; set; }
        public bool Enabled { get; set; }
    }

    public class DeviceInfo
    {
        public string Serial { get; set; } = "";
        public string ProductCode { get; set; } = "";
        public string Firmware { get; set; } = "";
        public int UserCount { get; set; } = -1;
    }

    public enum CleanResult
    {
        Deleted,
        NotOnDevice,
        DeleteFailed,
        ConnectFailed,
        Skipped
    }

    public class CleanLogItem
    {
        public DateTime Time { get; set; } = DateTime.Now;
        public string Device { get; set; } = "";
        public string EmpId { get; set; } = "";
        public string Name { get; set; } = "";
        public CleanResult Result { get; set; } = CleanResult.Skipped;
        public string Message { get; set; } = "";

        public string ToLine()
        {
            return string.Format("{0:yyyy-MM-dd HH:mm:ss}\t{1}\t工号={2}\t姓名={3}\t{4}\t{5}",
                Time, Device, EmpId, Name, Result, Message);
        }
    }
}

