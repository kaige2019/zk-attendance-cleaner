using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Serialization;

namespace ZKAttendanceCleaner.Core
{
    /// <summary>应用配置（settings.xml）。密码类字段用 RSA 加密后保存。</summary>
    [Serializable]
    public class AppSettings
    {
        public string DbServer { get; set; } = "";
        public string DbUser { get; set; } = "";
        public string DbPasswordCipher { get; set; } = "";
        public string DbName { get; set; } = "";

        public string ExcelPath { get; set; } = "";

        /// <summary>程序启动后是否自动连接全部启用设备，默认开启。</summary>
        public bool AutoConnectOnStartup { get; set; } = true;

        public bool AutoDeleteEnabled { get; set; } = true;
        /// <summary>每天自动执行的时间，默认 19:00（先同步设备时间，再删除离职人员）。</summary>
        public string AutoDeleteTime { get; set; } = "19:00";
        /// <summary>每日任务是否同步设备时间。</summary>
        public bool AutoSyncDeviceTime { get; set; } = true;
        /// <summary>Daily=每天定时；Once=指定日期时间执行一次。</summary>
        public string AutoDeleteMode { get; set; } = "Daily";
        /// <summary>指定执行日期，格式 yyyy-MM-dd（仅 Once 模式使用）。</summary>
        public string AutoDeleteDate { get; set; } = "";
        /// <summary>上次自动执行时间，格式 yyyy-MM-dd HH:mm。</summary>
        public string LastAutoRunDate { get; set; } = "";

        /// <summary>true=按登记号(工号)删除；false=按卡号删除（兼容老设备数据）。</summary>
        public bool DeleteByEnrollNumber { get; set; } = true;

        /// <summary>删除时需要携带的 backup number，12 = 删除该用户全部登记数据。</summary>
        public int BackupNumber { get; set; } = 12;

        /// <summary>扫描网段，多个用逗号分隔；支持 192.168.1. / 192.168.1.0 / 192.168.1.10-60。</summary>
        public string ScanPrefixes { get; set; } = "192.168.1.0,192.168.50.0,192.168.60.0,172.30.0.0,172.40.0.0";

        public int ScanTimeoutMs { get; set; } = 300;

        /// <summary>升级源：owner/repo 或 https://github.com/owner/repo。</summary>
        public string UpdateSource { get; set; } = "kaige2019/zk-attendance-cleaner";
        /// <summary>私有仓库下载升级包所需的访问令牌（加密保存，可留空）。</summary>
        public string UpdateTokenCipher { get; set; } = "";

        [XmlIgnore] public string UpdateToken
        {
            get { return Crypto.DecryptSafe(UpdateTokenCipher); }
            set { UpdateTokenCipher = Crypto.Encrypt(value); }
        }

        [XmlIgnore] public string DbPassword
        {
            get { return Crypto.DecryptSafe(DbPasswordCipher); }
            set { DbPasswordCipher = Crypto.Encrypt(value); }
        }

        public static string DefaultPath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.xml"); }
        }

        public static AppSettings Load(string path = null)
        {
            path = path ?? DefaultPath;
            if (!File.Exists(path)) return new AppSettings();
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    var ser = new XmlSerializer(typeof(AppSettings));
                    return (AppSettings)ser.Deserialize(fs) ?? new AppSettings();
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("读取配置失败，使用默认值：" + ex.Message);
                return new AppSettings();
            }
        }

        public void Save(string path = null)
        {
            path = path ?? DefaultPath;
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                var ser = new XmlSerializer(typeof(AppSettings));
                ser.Serialize(fs, this);
            }
        }
    }

    /// <summary>
    /// 保持与原程序一致的加密方式：RSA + 本机用户密钥容器。
    /// 原程序容器名 "我是一个大帅哥"，此处沿用以便直接迁移旧配置。
    /// </summary>
    public static class Crypto
    {
        private const string ContainerName = "我是一个大帅哥";

        public static string Encrypt(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return "";
            try
            {
                var csp = new CspParameters { KeyContainerName = ContainerName };
                using (var rsa = new RSACryptoServiceProvider(csp))
                {
                    var bytes = Encoding.Default.GetBytes(plain);
                    return Convert.ToBase64String(rsa.Encrypt(bytes, false));
                }
            }
            catch (Exception ex)
            {
                Logger.Error("加密失败：" + ex.Message);
                return "";
            }
        }

        public static string Decrypt(string cipher)
        {
            if (string.IsNullOrEmpty(cipher)) return "";
            var csp = new CspParameters { KeyContainerName = ContainerName };
            using (var rsa = new RSACryptoServiceProvider(csp))
            {
                var rgb = Convert.FromBase64String(cipher);
                return Encoding.Default.GetString(rsa.Decrypt(rgb, false));
            }
        }

        public static string DecryptSafe(string cipher)
        {
            try { return Decrypt(cipher); }
            catch (Exception ex)
            {
                Logger.Warn("解密失败（可能配置来自其它电脑）：" + ex.Message);
                return "";
            }
        }
    }
}
