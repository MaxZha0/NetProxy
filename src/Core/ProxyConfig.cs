using System;

namespace NetProxy.Core
{
    /// <summary>
    /// 系统级 / 用户级代理设置的只读与读写入口。
    /// 分为三类互不相同的配置：
    ///   1. WinINET（当前用户，HKCU）：浏览器、Electron 应用等使用的“系统代理”；
    ///   2. WinHTTP（本机，HKLM）：Windows 服务、更新等使用的代理，需管理员权限；
    ///   3. 环境变量（当前用户，HKCU\Environment）：命令行 / 开发工具使用的代理。
    /// </summary>
    public static class AppInfo
    {
        public const string AppName = "NetProxy";
        public const string AppTitle = "NetProxy · 网络代理助手";
        public const string Version = "1.0.0";
    }

    /// <summary>代理协议类型。</summary>
    public enum ProxyScheme
    {
        /// <summary>HTTP / HTTPS 代理（本地 HTTP 代理同时可隧道 HTTPS）。</summary>
        Http,
        /// <summary>SOCKS5 代理（WinINET 通过 socks= 声明）。</summary>
        Socks5
    }

    /// <summary>解析后的代理地址（主机 + 端口 + 协议）。</summary>
    public sealed class ProxyConfig
    {
        public ProxyScheme Scheme { get; set; }
        public string Host { get; set; }
        public int Port { get; set; }

        public ProxyConfig() { Host = "127.0.0.1"; Port = 7890; Scheme = ProxyScheme.Http; }

        public ProxyConfig(ProxyScheme scheme, string host, int port)
        {
            Scheme = scheme; Host = host; Port = port;
        }

        /// <summary>主机端口形式的可读地址，例如 127.0.0.1:7890。</summary>
        public string HostPort => Host + ":" + Port;

        /// <summary>协议名，HTTP 或 SOCKS5。</summary>
        public string SchemeName => Scheme == ProxyScheme.Socks5 ? "SOCKS5" : "HTTP";

        /// <summary>写入 WinINET ProxyServer 的值。HTTP 代理写 host:port（对所有协议生效），SOCKS5 写 socks=host:port。</summary>
        public string ToWinInetValue()
        {
            return Scheme == ProxyScheme.Socks5 ? "socks=" + HostPort : HostPort;
        }

        /// <summary>环境变量中使用的 URL 形式，例如 http://127.0.0.1:7890。</summary>
        public string ToUrl()
        {
            return (Scheme == ProxyScheme.Socks5 ? "socks5" : "http") + "://" + HostPort;
        }

        /// <summary>校验主机与端口是否合法。</summary>
        public bool IsValid(out string error)
        {
            if (string.IsNullOrWhiteSpace(Host)) { error = "代理地址不能为空"; return false; }
            if (Host.IndexOf(' ') >= 0) { error = "代理地址中不能包含空格"; return false; }
            if (Port < 1 || Port > 65535) { error = "端口必须在 1 ~ 65535 之间"; return false; }
            error = null; return true;
        }

        /// <summary>
        /// 解析 WinINET 的 ProxyServer 字符串。支持 "host:port" 以及
        /// "http=host:port;https=host:port;socks=host:port" 这类按协议写法。
        /// 无法解析时返回 null。
        /// </summary>
        public static ProxyConfig Parse(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            raw = raw.Trim();

            string http = null, socks = null;
            if (raw.IndexOf('=') >= 0)
            {
                foreach (var part in raw.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var kv = part.Split(new[] { '=' }, 2);
                    if (kv.Length != 2) continue;
                    var key = kv[0].Trim().ToLowerInvariant();
                    var val = kv[1].Trim();
                    if (key == "http" || key == "https") { if (http == null) http = val; }
                    else if (key == "socks") { if (socks == null) socks = val; }
                }
            }
            else
            {
                http = raw;
            }

            ProxyConfig cfg;
            if (http != null && TryParseHostPort(http, out cfg)) return cfg;
            if (socks != null && TryParseHostPort(socks, out cfg)) { cfg.Scheme = ProxyScheme.Socks5; return cfg; }
            return null;
        }

        private static bool TryParseHostPort(string s, out ProxyConfig cfg)
        {
            cfg = null;
            if (string.IsNullOrWhiteSpace(s)) return false;
            s = s.Trim();
            int schemeIdx = s.IndexOf("://", StringComparison.Ordinal);
            if (schemeIdx >= 0) s = s.Substring(schemeIdx + 3);
            int slash = s.IndexOf('/');
            if (slash >= 0) s = s.Substring(0, slash);

            int idx = s.LastIndexOf(':');
            if (idx <= 0 || idx == s.Length - 1) return false;
            string host = s.Substring(0, idx).Trim('[', ']');
            int port;
            if (!int.TryParse(s.Substring(idx + 1), out port)) return false;
            if (port < 1 || port > 65535 || host.Length == 0) return false;
            cfg = new ProxyConfig(ProxyScheme.Http, host, port);
            return true;
        }
    }
}