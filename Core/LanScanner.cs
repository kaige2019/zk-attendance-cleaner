using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Threading;

namespace ZKAttendanceCleaner.Core
{
    public class ScanHit
    {
        public string Ip { get; set; }
        public int Port { get; set; }
        public bool Verified { get; set; }
        public DeviceInfo Info { get; set; }
    }

    /// <summary>
    /// 局域网扫描：先快速探测 TCP 端口是否开放（默认 4370），
    /// 再用 zkemkeeper 校验是否确为中控设备并读取序列号。
    /// </summary>
    public static class LanScanner
    {
        public const int DefaultPort = 4370;

        /// <summary>取本机所有 IPv4 网卡的 /24 前缀，如 192.168.1.</summary>
        public static List<string> LocalPrefixes()
        {
            var result = new List<string>();
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        var ip = ua.Address.ToString();
                        if (ip.StartsWith("169.254.")) continue;
                        var parts = ip.Split('.');
                        var prefix = parts[0] + "." + parts[1] + "." + parts[2] + ".";
                        if (!result.Contains(prefix)) result.Add(prefix);
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("获取本机网段失败：" + ex.Message);
            }
            if (result.Count == 0) result.Add("192.168.1.");
            return result;
        }

        /// <summary>
        /// 支持一次填多个网段：逗号/分号/空格分隔。
        /// 每个网段可以是 192.168.1. 、192.168.1.0（按 /24 处理）、或 192.168.1.10-60。
        /// </summary>
        public static List<string> ExpandPrefixes(string text)
        {
            var all = new List<string>();
            var seen = new HashSet<string>();
            if (string.IsNullOrWhiteSpace(text)) return all;

            var tokens = Regex.Split(text.Trim(), @"[\s,，;；]+");
            foreach (var raw in tokens)
            {
                var token = raw.Trim();
                if (token.Length == 0) continue;

                // 把 192.168.1.0 这种“网络地址”写法归一成 192.168.1.
                var parts = token.Split('.');
                IPAddress addr;
                if (parts.Length == 4 && parts[3] != "0" && IPAddress.TryParse(token, out addr))
                {
                    if (seen.Add(token)) all.Add(token);
                    continue;
                }
                if (parts.Length == 4 && parts[3] == "0")
                    token = parts[0] + "." + parts[1] + "." + parts[2] + ".";

                foreach (var ip in ExpandPrefix(token))
                {
                    if (seen.Add(ip)) all.Add(ip);
                }
            }
            return all;
        }

        public static List<string> ExpandPrefix(string prefix)
        {
            var list = new List<string>();
            if (string.IsNullOrWhiteSpace(prefix)) return list;
            prefix = prefix.Trim();
            if (!prefix.EndsWith(".")) prefix += ".";
            var head = prefix;
            // 支持 192.168.1. 或 192.168.1.10-50
            var dash = prefix.IndexOf('-');
            int start = 1, end = 254;
            if (dash > 0)
            {
                head = prefix.Substring(0, prefix.LastIndexOf('.') + 1);
                var range = prefix.Substring(head.Length);
                var seg = range.Split('-');
                int.TryParse(seg[0], out start);
                int.TryParse(seg.Length > 1 ? seg[1] : "", out end);
                if (start < 1) start = 1;
                if (end > 254) end = 254;
            }
            for (int i = start; i <= end; i++) list.Add(head + i);
            return list;
        }

        /// <summary>探测单个 IP 的端口是否开放。</summary>
        public static bool PortOpen(string ip, int port, int timeoutMs)
        {
            using (var client = new TcpClient())
            {
                try
                {
                    var ar = client.BeginConnect(ip, port, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(timeoutMs, false)) return false;
                    client.EndConnect(ar);
                    return client.Connected;
                }
                catch
                {
                    return false;
                }
            }
        }

        /// <summary>
        /// 扫描整段 IP。onProgress(已扫数量, 总数)，onFound(IP)。
        /// </summary>
        public static List<string> ScanHosts(IList<string> ips, int port, int timeoutMs,
            int concurrency, Action<int, int> onProgress, Action<string> onFound,
            CancellationToken token)
        {
            var open = new List<string>();
            int done = 0;
            int total = ips.Count;
            if (concurrency < 1) concurrency = 32;

            try
            {
                System.Threading.Tasks.Parallel.ForEach(
                    ips,
                    new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = concurrency },
                    ip =>
                    {
                        if (token.IsCancellationRequested) return;
                        if (PortOpen(ip, port, timeoutMs))
                        {
                            lock (open) { open.Add(ip); }
                            if (onFound != null) onFound(ip);
                        }
                        int d = Interlocked.Increment(ref done);
                        if (onProgress != null) onProgress(d, total);
                    });
            }
            catch (OperationCanceledException) { }

            open.Sort((a, b) => CompareIp(a, b));
            return open;
        }

        public static int CompareIp(string a, string b)
        {
            try
            {
                var x = IPAddress.Parse(a).GetAddressBytes();
                var y = IPAddress.Parse(b).GetAddressBytes();
                for (int i = 0; i < 4; i++)
                {
                    if (x[i] != y[i]) return x[i] < y[i] ? -1 : 1;
                }
                return 0;
            }
            catch
            {
                return string.Compare(a, b, StringComparison.Ordinal);
            }
        }
    }
}
