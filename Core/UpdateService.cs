using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Reflection;
using System.Runtime.InteropServices;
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

        public static string FormatVersion(Version v)
        {
            if (v == null) return "0.0.0";
            return v.Revision > 0 ? v.ToString() : v.ToString(3);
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

        /// <summary>最近一次 HTTP 请求失败原因（用于界面提示）。</summary>
        public static string LastHttpError = "";

        /// <summary>
        /// 查询最新 Release：读取最近 30 个 Release，按版本号选最高者，支持跨版本升级；
        /// 不依赖 GitHub 的 releases/latest 缓存。没有 Release 时回退到最新 tag。
        /// </summary>
        public static ReleaseInfo GetLatest(string source, string token)
        {
            var repo = NormalizeRepo(source);
            LastHttpError = "";
            var listJson = HttpGet("https://api.github.com/repos/" + repo + "/releases?per_page=30", token, "application/vnd.github+json");
            if (listJson != null)
            {
                var ser = new JavaScriptSerializer();
                var arr = ser.Deserialize<List<Dictionary<string, object>>>(listJson);
                ReleaseInfo best = null;
                if (arr != null)
                {
                    foreach (var obj in arr)
                    {
                        if (obj == null) continue;
                        if (IsTrue(obj, "draft") || IsTrue(obj, "prerelease")) continue;
                        var info = ParseReleaseObject(obj);
                        if (info == null || info.Version == null) continue;
                        if (best == null || info.Version > best.Version) best = info;
                    }
                }
                if (best != null) return best;
            }

            // 没有 release 时用 tags 兜底
            var tagsJson = HttpGet("https://api.github.com/repos/" + repo + "/tags", token, "application/vnd.github+json");
            if (tagsJson != null)
            {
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

            throw new Exception("无法读取仓库 " + repo + " 的发布信息" + BuildErrorHint(LastHttpError));
        }

        private static bool IsTrue(Dictionary<string, object> obj, string key)
        {
            object v;
            if (!obj.TryGetValue(key, out v) || v == null) return false;
            if (v is bool) return (bool)v;
            bool b;
            return bool.TryParse(Convert.ToString(v), out b) && b;
        }

        private static string BuildErrorHint(string error)
        {
            var hint = error ?? "";
            if (hint.Contains("401") || hint.Contains("403") || hint.Contains("404"))
                hint += "。无法读取公开的 Release 信息，请确认仓库与 Release 可公开访问。";
            else if (hint.Contains("timed out") || hint.Contains("超时") || hint.Contains("无法解析"))
                hint += "。可能是网络无法访问 api.github.com，请检查代理/防火墙。";
            return hint.Length > 0 ? "：" + hint : "";
        }

        private static ReleaseInfo ParseRelease(string json)
        {
            var ser = new JavaScriptSerializer();
            var obj = ser.Deserialize<Dictionary<string, object>>(json);
            return ParseReleaseObject(obj);
        }

        private static ReleaseInfo ParseReleaseObject(Dictionary<string, object> obj)
        {
            if (obj == null) return null;
            var info = new ReleaseInfo();
            info.Tag = Convert.ToString(obj["tag_name"]);
            info.Name = Convert.ToString(obj["name"]);
            info.Notes = Convert.ToString(obj["body"]);
            info.Version = ParseVersion(info.Tag);

            object assetsObj;
            var assets = obj.TryGetValue("assets", out assetsObj) ? assetsObj as System.Collections.ArrayList : null;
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
                var status = ex.Response as HttpWebResponse;
                LastHttpError = status != null
                    ? "HTTP " + (int)status.StatusCode + " " + status.StatusDescription
                    : ex.Message;
                Logger.Warn("请求 " + url + " 失败：" + LastHttpError);
                return null;
            }
        }

        /// <summary>
        /// 尝试从本机 Windows 凭据管理器读取已保存的 GitHub 令牌
        /// （git 使用 HTTPS 推送后通常会留下 target=git:https://github.com 的凭据）。
        /// 读不到返回空字符串。
        /// </summary>
        public static string TryReadWindowsCredential()
        {
            try
            {
                IntPtr p;
                if (!CredRead("git:https://github.com", 1, 0, out p)) return "";
                try
                {
                    var c = (CREDENTIAL)Marshal.PtrToStructure(p, typeof(CREDENTIAL));
                    var buf = new byte[c.CredentialBlobSize];
                    Marshal.Copy(c.CredentialBlob, buf, 0, buf.Length);
                    var text = Encoding.UTF8.GetString(buf);
                    var sb = new StringBuilder();
                    foreach (var ch in text)
                        if (ch >= 0x21 && ch <= 0x7E) sb.Append(ch);
                    var token = sb.ToString();
                    if (token.StartsWith("password=")) token = token.Substring("password=".Length);
                    return token;
                }
                finally { CredFree(p); }
            }
            catch (Exception ex)
            {
                Logger.Warn("读取本机 GitHub 凭据失败：" + ex.Message);
                return "";
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct CREDENTIAL
        {
            public int Flags;
            public int Type;
            public string TargetName;
            public string Comment;
            public long LastWritten;
            public int CredentialBlobSize;
            public IntPtr CredentialBlob;
            public int Persist;
            public int AttributeCount;
            public IntPtr Attributes;
            public string TargetAlias;
            public string UserName;
        }

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CredRead(string target, int type, int flags, out IntPtr credential);

        [DllImport("advapi32.dll")]
        private static extern void CredFree(IntPtr cred);

        /// <summary>下载安装包到临时目录，返回本地 zip 路径。</summary>
        public static string Download(ReleaseInfo info, string token, Action<int, long> progress)
        {
            // 统一走 API 资产地址（api.github.com 在受限网络下通常可达；github.com 直链常被重置）
            var url = !string.IsNullOrEmpty(info.AssetApiUrl) ? info.AssetApiUrl : info.AssetBrowserUrl;
            if (string.IsNullOrEmpty(url)) throw new Exception("该版本没有 zip 安装包资产");

            var dir = Path.Combine(Path.GetTempPath(), "zk-update");
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, info.AssetName ?? ("zk-" + info.Tag + ".zip"));

            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "ZKAttendanceCleaner-Updater";
            req.Accept = "application/octet-stream";
            req.Timeout = 30000;
            req.ReadWriteTimeout = 60000;
            if (!string.IsNullOrEmpty(token))
                req.Headers["Authorization"] = "Bearer " + token;

            HttpWebResponse resp;
            try
            {
                resp = (HttpWebResponse)req.GetResponse();
            }
            catch (WebException ex)
            {
                var status = ex.Response as HttpWebResponse;
                var detail = status != null ? "HTTP " + (int)status.StatusCode : ex.Message;
                throw new Exception("下载升级包失败（" + detail + "）。请检查网络或确认 Release 资产可公开下载。");
            }

            using (resp)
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
            var extraNames = new[] { "System.Data.SQLite.dll", "SQLite.Interop.dll" };

            using (var zip = System.IO.Compression.ZipFile.OpenRead(zipPath))
            {
                foreach (var entry in zip.Entries)
                {
                    var name = Path.GetFileName(entry.FullName);
                    if (name.Equals(exeName, StringComparison.OrdinalIgnoreCase)
                        || name.Equals(dllName, StringComparison.OrdinalIgnoreCase)
                        || name.Equals("README.md", StringComparison.OrdinalIgnoreCase)
                        || extraNames.Any(x => name.Equals(x, StringComparison.OrdinalIgnoreCase)))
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
            foreach (var extra in extraNames)
            {
                if (File.Exists(Path.Combine(work, extra)))
                    sb.AppendLine("copy /y \"" + Path.Combine(work, extra) + "\" \"" + appDir + "\\" + extra + "\" >> \"" + log + "\" 2>&1");
            }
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
