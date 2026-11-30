using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Security;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;

namespace ZKAttendanceCleaner.Core
{
    public class ReleaseInfo
    {
        public string Tag { get; set; }
        public string Name { get; set; }
        public string Notes { get; set; }
        public string AssetName { get; set; }
        public string AssetApiUrl { get; set; }
        public string AssetBrowserUrl { get; set; }
        public long AssetSize { get; set; }
        public Version Version { get; set; }

        public bool HasAsset
        {
            get { return !string.IsNullOrEmpty(AssetApiUrl) || !string.IsNullOrEmpty(AssetBrowserUrl); }
        }
    }

    /// <summary>
    /// 升级检查：从 GitHub 仓库的 Releases 读取最新版本，比较程序版本后可下载安装包。
    /// 升级源可以是 "owner/repo"、"https://github.com/owner/repo" 或 api 地址。
    /// </summary>
    public static class UpdateService
    {
        public const string DefaultSource = "kaige2019/zk-attendance-cleaner";

        static UpdateService()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            ServicePointManager.DefaultConnectionLimit = 4;
        }

        public static Version LocalVersion
        {
            get
            {
                try
                {
                    var v = Assembly.GetExecutingAssembly().GetName().Version;
                    return v;
                }
                catch { return new Version(0, 0, 0, 0); }
            }
        }

        /// <summary>把用户填的升级源归一成 owner/repo。</summary>
        public static string NormalizeRepo(string source)
        {
            var s = (source ?? "").Trim();
            if (s.Length == 0) s = DefaultSource;
            s = s.Replace("https://api.github.com/repos/", "")
                 .Replace("https://github.com/", "")
                 .Replace("http://github.com/", "")
                 .Trim('/');
            if (s.EndsWith(".git")) s = s.Substring(0, s.Length - 4);
            return s;
        }

        /// <summary>查询最新 Release；若仓库没有 Release，则回退到最新 tag。</summary>
        public static ReleaseInfo GetLatest(string source, string token)
        {
            var repo = NormalizeRepo(source);
            var json = HttpGet("https://api.github.com/repos/" + repo + "/releases/latest", token, "application/vnd.github+json");
            if (json != null)
            {
                return ParseRelease(json);
            }

            // 没有 release 时用 tags 兜底
            var tagsJson = HttpGet("https://api.github.com/repos/" + repo + "/tags", token, "application/vnd.github+json");
            if (tagsJson == null) throw new Exception("无法读取仓库 " + repo + " 的发布信息，请检查升级源或访问令牌");

            var ser = new JavaScriptSerializer();
            var arr = ser.Deserialize<List<Dictionary<string, object>>>(tagsJson);
            if (arr == null || arr.Count == 0) throw new Exception("仓库没有任何 tag，无法检查新版本");

            var first = arr[0];
            var info = new ReleaseInfo();
            info.Tag = Convert.ToString(first["name"]);
            info.Name = info.Tag;
            info.Version = ParseVersion(info.Tag);
            info.Notes = "该版本来自 tag，未附带安装包资产。";
            return info;
        }

        private static ReleaseInfo ParseRelease(string json)
        {
            var ser = new JavaScriptSerializer();
            var obj = ser.Deserialize<Dictionary<string, object>>(json);
            var info = new ReleaseInfo();
            info.Tag = Convert.ToString(obj["tag_name"]);
            info.Name = Convert.ToString(obj["name"]);
            info.Notes = Convert.ToString(obj["body"]);
            info.Version = ParseVersion(info.Tag);

            var assets = obj["assets"] as System.Collections.ArrayList;
            if (assets != null)
            {
                foreach (var a in assets)
                {
                    var asset = a as Dictionary<string, object>;
                    if (asset == null) continue;
                    var name = Convert.ToString(asset["name"]);
                    if (!name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) continue;
                    info.AssetName = name;
                    info.AssetApiUrl = Convert.ToString(asset["url"]);
                    info.AssetBrowserUrl = Convert.ToString(asset["browser_download_url"]);
                    long size = 0;
                    long.TryParse(Convert.ToString(asset["size"]), out size);
                    info.AssetSize = size;
                    break;
                }
            }
            return info;
        }

        public static Version ParseVersion(string tag)
        {
            var s = (tag ?? "").Trim().TrimStart('v', 'V');
            var sb = new StringBuilder();
            foreach (var ch in s)
            {
                if (char.IsDigit(ch) || ch == '.') sb.Append(ch);
                else break;
            }
            try
            {
                var text = sb.ToString().Trim('.');
                if (text.Length == 0) return new Version(0, 0, 0, 0);
                var v = Version.Parse(text);
                // 补齐到 4 段，便于比较
                return new Version(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));
            }
            catch
            {
                return new Version(0, 0, 0, 0);
            }
        }

        private static string HttpGet(string url, string token, string accept)
        {
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "ZKAttendanceCleaner-Updater";
                req.Accept = accept;
                req.Timeout = 20000;
                req.ReadWriteTimeout = 30000;
                if (!string.IsNullOrEmpty(token))
                    req.Headers["Authorization"] = "Bearer " + token;
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    return sr.ReadToEnd();
                }
            }
            catch (WebException ex)
            {
                Logger.Warn("请求 " + url + " 失败：" + ex.Message);
                return null;
            }
        }

        /// <summary>下载安装包到临时目录，返回本地 zip 路径。</summary>
        public static string Download(ReleaseInfo info, string token, Action<int, long> progress)
        {
            var url = info.AssetBrowserUrl;
            if (!string.IsNullOrEmpty(token) && !string.IsNullOrEmpty(info.AssetApiUrl))
                url = info.AssetApiUrl;
            if (string.IsNullOrEmpty(url)) throw new Exception("该版本没有 zip 安装包资产");

            var dir = Path.Combine(Path.GetTempPath(), "zk-update");
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, info.AssetName ?? ("zk-" + info.Tag + ".zip"));

            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "ZKAttendanceCleaner-Updater";
            req.Timeout = 30000;
            req.ReadWriteTimeout = 60000;
            if (!string.IsNullOrEmpty(token))
            {
                req.Headers["Authorization"] = "Bearer " + token;
                req.Accept = "application/octet-stream";
            }
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var rs = resp.GetResponseStream())
            using (var fs = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                var total = resp.ContentLength;
                var buf = new byte[8192];
                long read = 0;
                int n;
                while ((n = rs.Read(buf, 0, buf.Length)) > 0)
                {
                    fs.Write(buf, 0, n);
                    read += n;
                    if (progress != null) progress((int)(total > 0 ? read * 100 / total : 0), read);
                }
            }
            Logger.Info("升级包已下载：" + file + "（" + new FileInfo(file).Length + " 字节）");
            return file;
        }

        /// <summary>解压并生成替换脚本，然后退出程序由脚本完成替换和重启。</summary>
        public static void ApplyAndRestart(string zipPath)
        {
            var appDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            var work = Path.Combine(Path.GetTempPath(), "zk-update", "extract");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Directory.CreateDirectory(work);

            var exeName = Path.GetFileName(Application1.ExePath);
            var dllName = "Interop.zkemkeeper.dll";

            using (var zip = System.IO.Compression.ZipFile.OpenRead(zipPath))
            {
                foreach (var entry in zip.Entries)
                {
                    var name = Path.GetFileName(entry.FullName);
                    if (name.Equals(exeName, StringComparison.OrdinalIgnoreCase)
                        || name.Equals(dllName, StringComparison.OrdinalIgnoreCase)
                        || name.Equals("README.md", StringComparison.OrdinalIgnoreCase))
                    {
                        var target = Path.Combine(work, name);
                        entry.ExtractToFile(target, true);
                    }
                }
            }

            var bat = Path.Combine(Path.GetTempPath(), "zk-update", "apply-update.bat");
            var log = Path.Combine(Path.GetTempPath(), "zk-update", "apply-update.log");
            var sb = new StringBuilder();
            sb.AppendLine("@echo off");
            sb.AppendLine("chcp 65001 >nul");
            sb.AppendLine("echo [%date% %time%] 开始升级 > \"" + log + "\"");
            sb.AppendLine("timeout /t 2 /nobreak >nul");
            sb.AppendLine("taskkill /f /im \"" + exeName + "\" >> \"" + log + "\" 2>&1");
            sb.AppendLine("timeout /t 2 /nobreak >nul");
            sb.AppendLine("copy /y \"" + Path.Combine(work, exeName) + "\" \"" + appDir + "\\" + exeName + "\" >> \"" + log + "\" 2>&1");
            if (File.Exists(Path.Combine(work, dllName)))
                sb.AppendLine("copy /y \"" + Path.Combine(work, dllName) + "\" \"" + appDir + "\\" + dllName + "\" >> \"" + log + "\" 2>&1");
            if (File.Exists(Path.Combine(work, "README.md")))
                sb.AppendLine("copy /y \"" + Path.Combine(work, "README.md") + "\" \"" + appDir + "\\README.md\" >> \"" + log + "\" 2>&1");
            sb.AppendLine("start \"\" \"" + Path.Combine(appDir, exeName) + "\"");
            sb.AppendLine("echo 升级完成 >> \"" + log + "\"");
            sb.AppendLine("del \"%~f0\"");
            File.WriteAllText(bat, sb.ToString(), Encoding.Default);

            var psi = new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c \"" + bat + "\"");
            psi.CreateNoWindow = true;
            psi.UseShellExecute = false;
            System.Diagnostics.Process.Start(psi);
        }
    }

    /// <summary>避免直接引用 Application 造成头文件循环，这里只取当前 exe 路径。</summary>
    internal static class Application1
    {
        public static string ExePath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ZKAttendanceCleaner.exe"); }
        }
    }
}
