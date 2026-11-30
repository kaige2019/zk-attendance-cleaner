using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Serialization;

namespace ZKAttendanceCleaner.Core
{
    /// <summary>设备列表的本地持久化（devices.xml，与 exe 同目录）。</summary>
    public static class DeviceStore
    {
        public static string DefaultPath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "devices.xml"); }
        }

        public static List<Device> Load(string path = null)
        {
            path = path ?? DefaultPath;
            if (!File.Exists(path)) return new List<Device>();
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    var ser = new XmlSerializer(typeof(DeviceList));
                    var list = (DeviceList)ser.Deserialize(fs);
                    return list.Items ?? new List<Device>();
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("读取设备列表失败：" + ex.Message);
                return new List<Device>();
            }
        }

        public static void Save(IEnumerable<Device> devices, string path = null)
        {
            path = path ?? DefaultPath;
            var list = new DeviceList();
            list.Items.AddRange(devices);
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                var ser = new XmlSerializer(typeof(DeviceList));
                ser.Serialize(fs, list);
            }
        }
    }
}
