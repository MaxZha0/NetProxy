using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace NetProxy.Core
{
    /// <summary>
    /// 当前用户的环境变量代理（HKCU\Environment）：HTTP_PROXY / HTTPS_PROXY / ALL_PROXY / NO_PROXY。
    /// 修改后通过 WM_SETTINGCHANGE 广播，新启动的终端和程序会继承新值；已运行的程序不受影响。
    /// </summary>
    public static class EnvironmentProxyService
    {
        /// <summary>受管理的环境变量名（注册表值名不区分大小写）。</summary>
        public static readonly string[] ManagedNames = { "HTTP_PROXY", "HTTPS_PROXY", "ALL_PROXY", "NO_PROXY" };

        /// <summary>写入 NO_PROXY 的默认值，避免本机回环地址走代理。</summary>
        public const string DefaultNoProxy = "localhost,127.0.0.1,::1";

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, string lParam,
            uint flags, uint timeout, out IntPtr result);

        /// <summary>读取当前用户环境变量中的代理设置（只返回已设置的项）。</summary>
        public static Dictionary<string, string> Read()
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey("Environment", false))
                {
                    if (key == null) return result;
                    foreach (var name in ManagedNames)
                    {
                        var value = key.GetValue(name) as string;
                        if (!string.IsNullOrWhiteSpace(value)) result[name] = value.Trim();
                    }
                }
            }
            catch
            {
                // 读取失败时返回已读取到的部分
            }
            return result;
        }

        /// <summary>把代理配置写入当前用户环境变量。</summary>
        public static void Apply(ProxyConfig config)
        {
            if (config == null) throw new ArgumentNullException("config");
            string url = config.ToUrl();
            using (var key = Registry.CurrentUser.CreateSubKey("Environment"))
            {
                if (key == null) throw new InvalidOperationException("无法打开 Environment 注册表项");
                key.SetValue("HTTP_PROXY", url, RegistryValueKind.String);
                key.SetValue("HTTPS_PROXY", url, RegistryValueKind.String);
                key.SetValue("ALL_PROXY", url, RegistryValueKind.String);
                key.SetValue("NO_PROXY", DefaultNoProxy, RegistryValueKind.String);
            }
            BroadcastEnvironmentChange();
        }

        /// <summary>清除当前用户环境变量中的代理设置。</summary>
        public static void Clear()
        {
            using (var key = Registry.CurrentUser.OpenSubKey("Environment", true))
            {
                if (key != null)
                {
                    foreach (var name in ManagedNames)
                    {
                        key.DeleteValue(name, false);
                    }
                }
            }
            BroadcastEnvironmentChange();
        }

        /// <summary>把环境变量字典格式化为可读文本。</summary>
        public static string Describe(Dictionary<string, string> values)
        {
            if (values == null || values.Count == 0) return "未设置";
            var sb = new StringBuilder();
            foreach (var name in ManagedNames)
            {
                string value;
                if (!values.TryGetValue(name, out value)) continue;
                if (sb.Length > 0) sb.AppendLine();
                sb.Append(name).Append(" = ").Append(value);
            }
            return sb.Length == 0 ? "未设置" : sb.ToString();
        }

        private static void BroadcastEnvironmentChange()
        {
            try
            {
                IntPtr result;
                SendMessageTimeout(new IntPtr(0xFFFF), 0x001A /* WM_SETTINGCHANGE */, IntPtr.Zero,
                    "Environment", 0x0002, 1000, out result);
            }
            catch
            {
                // 广播失败不影响注册表写入结果
            }
        }
    }
}