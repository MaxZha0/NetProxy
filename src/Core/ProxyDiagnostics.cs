using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace NetProxy.Core
{
    /// <summary>一次连通性测试的结果。</summary>
    public sealed class TestResult
    {
        public bool Success { get; set; }
        public long ElapsedMs { get; set; }
        public int StatusCode { get; set; }
        public string Body { get; set; }
        public string Error { get; set; }

        /// <summary>压缩空白后的响应正文摘要（最多 80 字符）。</summary>
        public string ShortBody
        {
            get
            {
                if (string.IsNullOrEmpty(Body)) return string.Empty;
                string s = Regex.Replace(Body, @"\s+", " ").Trim();
                if (s.Length > 80) s = s.Substring(0, 80) + "…";
                return s;
            }
        }
    }

    /// <summary>
    /// 代理连通性诊断：探测本机常见代理端口监听状态，
    /// 并分别以“直连 / 系统代理 / 当前输入代理”三种方式请求测试地址。
    /// </summary>
    public static class ProxyDiagnostics
    {
        /// <summary>端口探测所覆盖的常见本地代理端口。</summary>
        public static readonly int[] CommonProxyPorts = { 7890, 7897, 10809, 10808, 1080, 1087, 2080 };

        /// <summary>返回当前正在监听的本机常见代理端口（保持 CommonProxyPorts 中的顺序）。</summary>
        public static List<int> GetListeningCommonPorts()
        {
            var result = new List<int>();
            try
            {
                var listeners = IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners();
                var set = new HashSet<int>();
                foreach (var ep in listeners) set.Add(ep.Port);
                foreach (var port in CommonProxyPorts)
                {
                    if (set.Contains(port)) result.Add(port);
                }
            }
            catch
            {
                // 查询失败时返回空列表
            }
            return result;
        }

        /// <summary>直连测试（不使用任何代理）。</summary>
        public static TestResult TestDirect(Uri url, int timeoutMs)
        {
            return HttpGetViaWebRequest(url, null, false, timeoutMs);
        }

        /// <summary>系统代理测试（走当前 Windows 用户代理设置，包含 PAC）。</summary>
        public static TestResult TestSystem(Uri url, int timeoutMs)
        {
            return HttpGetViaWebRequest(url, null, true, timeoutMs);
        }

        /// <summary>自定义代理测试（HTTP 代理走 WebRequest，SOCKS5 代理走内置握手实现）。</summary>
        public static TestResult TestCustom(Uri url, ProxyConfig config, int timeoutMs)
        {
            if (config == null) throw new ArgumentNullException("config");
            if (config.Scheme == ProxyScheme.Socks5) return Socks5Get(url, config, timeoutMs);
            var proxy = new WebProxy(config.ToUrl()) { BypassProxyOnLocal = false };
            return HttpGetViaWebRequest(url, proxy, false, timeoutMs);
        }

        private static TestResult HttpGetViaWebRequest(Uri url, IWebProxy proxy, bool useSystem, int timeoutMs)
        {
            var sw = Stopwatch.StartNew();
            try
            {
                var request = (HttpWebRequest)WebRequest.Create(url);
                request.Method = "GET";
                request.UserAgent = "NetProxy/" + AppInfo.Version;
                request.Timeout = timeoutMs;
                request.ReadWriteTimeout = timeoutMs;
                request.AllowAutoRedirect = true;
                request.KeepAlive = false;
                request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                if (useSystem) request.Proxy = WebRequest.GetSystemWebProxy();
                else request.Proxy = proxy; // null 表示直连

                using (var response = (HttpWebResponse)request.GetResponse())
                using (var stream = response.GetResponseStream())
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    string body = reader.ReadToEnd();
                    sw.Stop();
                    return new TestResult
                    {
                        Success = true,
                        ElapsedMs = sw.ElapsedMilliseconds,
                        StatusCode = (int)response.StatusCode,
                        Body = body
                    };
                }
            }
            catch (WebException ex)
            {
                sw.Stop();
                string message;
                if (ex.Status == WebExceptionStatus.Timeout)
                {
                    message = "超时（" + timeoutMs + " ms）";
                }
                else if (ex.Response != null)
                {
                    using (var response = ex.Response as HttpWebResponse)
                    {
                        if (response != null)
                        {
                            message = "HTTP " + (int)response.StatusCode + " " + response.StatusDescription;
                        }
                        else
                        {
                            message = ex.Message;
                        }
                    }
                }
                else
                {
                    message = InnermostMessage(ex);
                }
                return new TestResult { Success = false, ElapsedMs = sw.ElapsedMilliseconds, Error = message };
            }
            catch (Exception ex)
            {
                sw.Stop();
                return new TestResult { Success = false, ElapsedMs = sw.ElapsedMilliseconds, Error = InnermostMessage(ex) };
            }
        }

        private static TestResult Socks5Get(Uri url, ProxyConfig config, int timeoutMs)
        {
            var sw = Stopwatch.StartNew();
            string targetHost = url.IdnHost;
            int targetPort = url.Port;
            try
            {
                using (var client = Socks5Connect(config.Host, config.Port, targetHost, targetPort, timeoutMs))
                {
                    Stream stream = client.GetStream();
                    stream.ReadTimeout = timeoutMs;
                    stream.WriteTimeout = timeoutMs;

                    if (url.Scheme == Uri.UriSchemeHttps)
                    {
                        var ssl = new SslStream(stream, false);
                        // SslStream 默认只启用 Ssl3/TLS1.0，现代站点会直接拒绝，需显式启用 TLS 1.2 / 1.3
                        ssl.AuthenticateAsClient(targetHost, null, SslProtocols.Tls12 | (SslProtocols)12288, false);
                        stream = ssl;
                    }

                    string requestText =
                        "GET " + url.PathAndQuery + " HTTP/1.1\r\n" +
                        "Host: " + url.Authority + "\r\n" +
                        "User-Agent: NetProxy/" + AppInfo.Version + "\r\n" +
                        "Accept: */*\r\n" +
                        "Accept-Encoding: identity\r\n" +
                        "Connection: close\r\n\r\n";
                    byte[] requestBytes = Encoding.ASCII.GetBytes(requestText);
                    stream.Write(requestBytes, 0, requestBytes.Length);
                    stream.Flush();

                    byte[] raw = ReadToEnd(stream, 256 * 1024);
                    sw.Stop();
                    return ParseRawHttp(raw, sw.ElapsedMilliseconds);
                }
            }
            catch (Exception ex)
            {
                sw.Stop();
                return new TestResult { Success = false, ElapsedMs = sw.ElapsedMilliseconds, Error = InnermostMessage(ex) };
            }
        }

        private static TcpClient Socks5Connect(string proxyHost, int proxyPort, string targetHost, int targetPort, int timeoutMs)
        {
            var client = new TcpClient();
            try
            {
                IAsyncResult ar = client.BeginConnect(proxyHost, proxyPort, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(timeoutMs))
                {
                    throw new TimeoutException("连接 SOCKS5 代理超时（" + timeoutMs + " ms）");
                }
                client.EndConnect(ar);
                client.ReceiveTimeout = timeoutMs;
                client.SendTimeout = timeoutMs;
                var stream = client.GetStream();
                stream.ReadTimeout = timeoutMs;
                stream.WriteTimeout = timeoutMs;

                // 1. 问候：SOCKS5，仅提供“无认证”方式
                stream.Write(new byte[] { 5, 1, 0 }, 0, 3);
                byte[] greet = ReadExact(stream, 2);
                if (greet[0] != 5) throw new IOException("SOCKS5 代理返回了无效的握手响应");
                if (greet[1] != 0)
                {
                    throw new IOException(greet[1] == 0xFF ? "SOCKS5 代理不接受无认证方式" : "SOCKS5 代理要求用户名密码认证（暂不支持）");
                }

                // 2. CONNECT 请求
                var request = new List<byte> { 5, 1, 0 };
                IPAddress ip;
                if (IPAddress.TryParse(targetHost, out ip))
                {
                    request.Add(ip.AddressFamily == AddressFamily.InterNetworkV6 ? (byte)4 : (byte)1);
                    request.AddRange(ip.GetAddressBytes());
                }
                else
                {
                    byte[] hostBytes = Encoding.ASCII.GetBytes(targetHost);
                    if (hostBytes.Length > 255) throw new IOException("目标主机名过长");
                    request.Add(3);
                    request.Add((byte)hostBytes.Length);
                    request.AddRange(hostBytes);
                }
                request.Add((byte)(targetPort >> 8));
                request.Add((byte)(targetPort & 0xFF));
                byte[] requestBytes = request.ToArray();
                stream.Write(requestBytes, 0, requestBytes.Length);

                // 3. 应答：VER REP RSV ATYP BND.ADDR BND.PORT
                byte[] head = ReadExact(stream, 4);
                if (head[0] != 5) throw new IOException("SOCKS5 代理返回了无效响应");
                if (head[1] != 0) throw new IOException("SOCKS5 代理连接目标失败：" + DescribeSocksReply(head[1]));

                int addrLen;
                switch (head[3])
                {
                    case 1: addrLen = 4; break;
                    case 4: addrLen = 16; break;
                    case 3: addrLen = ReadExact(stream, 1)[0]; break;
                    default: addrLen = 0; break;
                }
                if (addrLen > 0) ReadExact(stream, addrLen);
                ReadExact(stream, 2);
                return client;
            }
            catch
            {
                try { client.Close(); } catch { }
                throw;
            }
        }

        private static byte[] ReadExact(Stream stream, int count)
        {
            var buffer = new byte[count];
            int offset = 0;
            while (offset < count)
            {
                int read = stream.Read(buffer, offset, count - offset);
                if (read <= 0) throw new IOException("代理连接意外关闭");
                offset += read;
            }
            return buffer;
        }

        private static byte[] ReadToEnd(Stream stream, int maxBytes)
        {
            using (var ms = new MemoryStream())
            {
                var buffer = new byte[8192];
                while (ms.Length < maxBytes)
                {
                    int read = stream.Read(buffer, 0, buffer.Length);
                    if (read <= 0) break;
                    ms.Write(buffer, 0, read);
                }
                return ms.ToArray();
            }
        }

        private static TestResult ParseRawHttp(byte[] raw, long elapsedMs)
        {
            string text = Encoding.UTF8.GetString(raw);
            int split = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            if (split < 0)
            {
                return new TestResult { Success = false, ElapsedMs = elapsedMs, Error = "代理返回了无法解析的响应" };
            }

            string header = text.Substring(0, split);
            string body = text.Substring(split + 4);
            string firstLine = header.Split(new[] { "\r\n" }, StringSplitOptions.None)[0];
            string[] parts = firstLine.Split(' ');
            int status = 0;
            if (parts.Length >= 2) int.TryParse(parts[1], out status);

            if (Regex.IsMatch(header, @"Transfer-Encoding\s*:\s*chunked", RegexOptions.IgnoreCase))
            {
                body = DecodeChunked(body);
            }

            if (status == 0)
            {
                return new TestResult { Success = false, ElapsedMs = elapsedMs, Error = "代理返回了无法解析的状态行" };
            }
            bool ok = status >= 200 && status < 400;
            return new TestResult
            {
                Success = ok,
                ElapsedMs = elapsedMs,
                StatusCode = status,
                Body = body,
                Error = ok ? null : "HTTP " + status
            };
        }

        private static string DecodeChunked(string text)
        {
            var sb = new StringBuilder();
            int pos = 0;
            while (pos < text.Length)
            {
                int lineEnd = text.IndexOf("\r\n", pos, StringComparison.Ordinal);
                if (lineEnd < 0) break;
                string sizeLine = text.Substring(pos, lineEnd - pos).Split(';')[0].Trim();
                int size;
                if (!int.TryParse(sizeLine, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out size) || size <= 0) break;
                pos = lineEnd + 2;
                if (pos + size > text.Length) size = text.Length - pos;
                sb.Append(text, pos, size);
                pos += size + 2;
            }
            return sb.ToString();
        }

        private static string DescribeSocksReply(byte code)
        {
            switch (code)
            {
                case 1: return "通用 SOCKS 服务器失败";
                case 2: return "规则不允许连接";
                case 3: return "网络不可达";
                case 4: return "主机不可达";
                case 5: return "连接被拒绝";
                case 6: return "TTL 过期";
                case 7: return "不支持的命令";
                case 8: return "不支持的地址类型";
                default: return "错误码 " + code;
            }
        }

        private static string InnermostMessage(Exception ex)
        {
            Exception current = ex;
            while (current.InnerException != null) current = current.InnerException;
            return current.Message;
        }
    }
}