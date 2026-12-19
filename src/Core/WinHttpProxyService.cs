using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;

namespace NetProxy.Core
{
    /// <summary>WinHTTP 代理状态查询结果。</summary>
    public sealed class WinHttpProxyInfo
    {
        public bool Available { get; set; }
        public bool IsDirect { get; set; }
        public string ProxyServer { get; set; }
        public string BypassList { get; set; }
        public string RawOutput { get; set; }
        public string Error { get; set; }

        public WinHttpProxyInfo()
        {
            ProxyServer = string.Empty;
            BypassList = string.Empty;
            RawOutput = string.Empty;
        }

        /// <summary>用于界面展示的描述文本。</summary>
        public string Describe()
        {
            if (!Available) return "查询失败：" + Error;
            if (IsDirect) return "直连（未配置代理）";
            string text = ProxyServer;
            if (!string.IsNullOrEmpty(BypassList)) text += "    绕过：" + BypassList;
            return text;
        }
    }

    /// <summary>
    /// WinHTTP（本机级）代理设置，通过 netsh winhttp 读写。
    /// 写入与重置需要管理员权限：程序以 --elevated-winhttp-* 参数重新启动自身并请求 UAC 提权，
    /// 子进程执行 netsh 并把结果写入临时文件回传给父进程。
    /// </summary>
    public static class WinHttpProxyService
    {
        public const string ElevatedSetSwitch = "--elevated-winhttp-set";
        public const string ElevatedResetSwitch = "--elevated-winhttp-reset";

        /// <summary>当前进程是否以管理员身份运行。</summary>
        public static bool IsAdministrator
        {
            get
            {
                try
                {
                    using (var identity = WindowsIdentity.GetCurrent())
                    {
                        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
                    }
                }
                catch { return false; }
            }
        }

        private static string NetshPath
        {
            get
            {
                string sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
                string path = Path.Combine(sys, "netsh.exe");
                return File.Exists(path) ? path : "netsh.exe";
            }
        }

        /// <summary>查询本机 WinHTTP 代理（netsh winhttp show proxy）。</summary>
        public static WinHttpProxyInfo Query()
        {
            var info = new WinHttpProxyInfo();
            try
            {
                string output;
                int code = RunNetsh("winhttp show proxy", out output);
                info.RawOutput = output;
                if (code != 0)
                {
                    info.Available = false;
                    info.Error = FirstLineOrDefault(output, "netsh 返回错误码 " + code);
                    return info;
                }
                info.Available = true;

                // 兼容英文与中文输出
                if (Regex.IsMatch(output, "Direct access|直接访问|没有代理服务器|no proxy server", RegexOptions.IgnoreCase))
                {
                    info.IsDirect = true;
                    return info;
                }

                var proxyMatch = Regex.Match(output, @"(?:Proxy Server\(s\)|代理服务器)\s*[:：]\s*(.+)", RegexOptions.IgnoreCase);
                if (proxyMatch.Success)
                {
                    info.IsDirect = false;
                    info.ProxyServer = proxyMatch.Groups[1].Value.Trim();
                }
                else
                {
                    info.IsDirect = true;
                }

                var bypassMatch = Regex.Match(output, @"(?:Bypass List|绕过列表)\s*[:：]\s*(.+)", RegexOptions.IgnoreCase);
                if (bypassMatch.Success) info.BypassList = bypassMatch.Groups[1].Value.Trim();
                return info;
            }
            catch (Exception ex)
            {
                info.Available = false;
                info.Error = ex.Message;
                return info;
            }
        }

        /// <summary>
        /// 设置 WinHTTP 代理（必要时弹出 UAC）。proxyArg 例如 "127.0.0.1:7890" 或 "socks=127.0.0.1:1080"。
        /// </summary>
        public static bool SetProxy(string proxyArg, string bypassList, out string message)
        {
            if (IsAdministrator) return RunSetDirect(proxyArg, bypassList, out message);
            return RunElevatedCore(new[] { ElevatedSetSwitch, Encode(proxyArg), Encode(bypassList ?? string.Empty) }, out message);
        }

        /// <summary>重置 WinHTTP 为直连（必要时弹出 UAC）。</summary>
        public static bool ResetProxy(out string message)
        {
            if (IsAdministrator) return RunResetDirect(out message);
            return RunElevatedCore(new[] { ElevatedResetSwitch }, out message);
        }

        private static bool RunElevatedCore(string[] args, out string message)
        {
            string resultFile = Path.Combine(Path.GetTempPath(), "netproxy_winhttp_" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                string exePath = Process.GetCurrentProcess().MainModule.FileName;
                var sb = new StringBuilder();
                foreach (var a in args)
                {
                    if (sb.Length > 0) sb.Append(' ');
                    sb.Append('"').Append(a).Append('"');
                }
                sb.Append(" \"").Append(Encode(resultFile)).Append('"');

                var psi = new ProcessStartInfo
                {
                    FileName = exePath,
                    Arguments = sb.ToString(),
                    UseShellExecute = true,
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden
                };

                Process proc;
                try
                {
                    proc = Process.Start(psi);
                }
                catch (System.ComponentModel.Win32Exception ex)
                {
                    // 1223 = 用户取消了 UAC 授权
                    message = ex.NativeErrorCode == 1223 ? "已取消管理员授权" : "无法启动提权进程：" + ex.Message;
                    return false;
                }

                if (proc == null) { message = "无法启动提权进程"; return false; }
                proc.WaitForExit();
                string detail = ReadAndDelete(resultFile);
                if (proc.ExitCode == 0)
                {
                    message = string.IsNullOrEmpty(detail) ? "操作成功" : detail;
                    return true;
                }
                message = string.IsNullOrEmpty(detail) ? "netsh 执行失败（退出码 " + proc.ExitCode + "）" : detail;
                return false;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return false;
            }
            finally
            {
                try { if (File.Exists(resultFile)) File.Delete(resultFile); } catch { }
            }
        }

        /// <summary>提权子进程入口：设置 WinHTTP 代理。</summary>
        public static int ElevatedSetMain(string[] args)
        {
            // args: switch, b64(proxy), b64(bypass), b64(resultFile)
            string resultFile = args.Length > 3 ? Decode(args[3]) : null;
            try
            {
                string proxy = args.Length > 1 ? Decode(args[1]) : string.Empty;
                string bypass = args.Length > 2 ? Decode(args[2]) : string.Empty;
                string message;
                bool ok = RunSetDirect(proxy, bypass, out message);
                WriteResult(resultFile, message);
                return ok ? 0 : 1;
            }
            catch (Exception ex)
            {
                WriteResult(resultFile, "提权子进程执行异常：" + ex.Message);
                return 1;
            }
        }

        /// <summary>提权子进程入口：重置 WinHTTP 代理。</summary>
        public static int ElevatedResetMain(string[] args)
        {
            string resultFile = args.Length > 1 ? Decode(args[1]) : null;
            try
            {
                string message;
                bool ok = RunResetDirect(out message);
                WriteResult(resultFile, message);
                return ok ? 0 : 1;
            }
            catch (Exception ex)
            {
                WriteResult(resultFile, "提权子进程执行异常：" + ex.Message);
                return 1;
            }
        }

        private static bool RunSetDirect(string proxyArg, string bypassList, out string message)
        {
            if (string.IsNullOrWhiteSpace(proxyArg)) { message = "代理地址不能为空"; return false; }
            string args = "winhttp set proxy proxy-server=\"" + proxyArg.Replace("\"", "") + "\"";
            if (!string.IsNullOrWhiteSpace(bypassList))
            {
                args += " bypass-list=\"" + bypassList.Replace("\"", "") + "\"";
            }
            string output;
            int code = RunNetsh(args, out output);
            if (code == 0)
            {
                message = "已设置 WinHTTP 代理：" + proxyArg;
                return true;
            }
            message = FirstLineOrDefault(output, "netsh 返回错误码 " + code);
            return false;
        }

        private static bool RunResetDirect(out string message)
        {
            string output;
            int code = RunNetsh("winhttp reset proxy", out output);
            if (code == 0)
            {
                message = "已将 WinHTTP 重置为直连";
                return true;
            }
            message = FirstLineOrDefault(output, "netsh 返回错误码 " + code);
            return false;
        }

        private static int RunNetsh(string arguments, out string output)
        {
            var psi = new ProcessStartInfo
            {
                FileName = NetshPath,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = GetConsoleEncoding(),
                StandardErrorEncoding = GetConsoleEncoding()
            };
            var sb = new StringBuilder();
            using (var proc = new Process { StartInfo = psi })
            {
                proc.OutputDataReceived += (s, e) => { if (e.Data != null) sb.AppendLine(e.Data); };
                proc.ErrorDataReceived += (s, e) => { if (e.Data != null) sb.AppendLine(e.Data); };
                proc.Start();
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
                if (!proc.WaitForExit(15000))
                {
                    try { proc.Kill(); } catch { }
                    output = "netsh 执行超时";
                    return -1;
                }
                proc.WaitForExit();
                output = sb.ToString().Trim();
                return proc.ExitCode;
            }
        }

        private static Encoding GetConsoleEncoding()
        {
            try { return Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage); }
            catch { return Encoding.Default; }
        }

        private static string FirstLineOrDefault(string text, string fallback)
        {
            if (string.IsNullOrWhiteSpace(text)) return fallback;
            foreach (var line in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var t = line.Trim();
                if (t.Length > 0) return t;
            }
            return fallback;
        }

        private static void WriteResult(string file, string message)
        {
            if (string.IsNullOrEmpty(file)) return;
            try { File.WriteAllText(file, message ?? string.Empty, Encoding.UTF8); } catch { }
        }

        private static string ReadAndDelete(string file)
        {
            try
            {
                if (!File.Exists(file)) return string.Empty;
                string text = File.ReadAllText(file, Encoding.UTF8).Trim();
                return text;
            }
            catch { return string.Empty; }
            finally
            {
                try { if (File.Exists(file)) File.Delete(file); } catch { }
            }
        }

        private static string Encode(string text)
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(text ?? string.Empty));
        }

        private static string Decode(string text)
        {
            try { return Encoding.UTF8.GetString(Convert.FromBase64String(text)); }
            catch { return string.Empty; }
        }
    }
}