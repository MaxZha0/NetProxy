using System;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace NetProxy.Core
{
    /// <summary>
    /// WinINET 代理设置（“系统代理”，位于 HKCU\Software\Microsoft\Windows\CurrentVersion\Internet Settings）。
    /// 适用于浏览器、Electron 应用、WinINET / WinHTTP 用户态调用（.NET 的默认 WebRequest 等）。
    /// </summary>
    public static class InternetSettingsStore
    {
        public const string RegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Internet Settings";

        /// <summary>Windows 默认的本地地址绕过列表。</summary>
        public const string DefaultBypass =
            "localhost;127.*;10.*;172.16.*;172.17.*;172.18.*;172.19.*;172.20.*;172.21.*;172.22.*;172.23.*;" +
            "172.24.*;172.25.*;172.26.*;172.27.*;172.28.*;172.29.*;172.30.*;172.31.*;192.168.*;<local>";

        private const int InternetOptionRefresh = 37;
        private const int InternetOptionSettingsChanged = 39;

        [System.Runtime.InteropServices.DllImport("wininet.dll", SetLastError = true)]
        private static extern bool InternetSetOption(IntPtr hInternet, int dwOption, IntPtr lpBuffer, int dwBufferLength);

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, string lParam,
            uint flags, uint timeout, out IntPtr result);

        /// <summary>读取当前用户的 WinINET 代理配置。</summary>
        public static InternetSettings Read()
        {
            var s = new InternetSettings();
            using (var key = Registry.CurrentUser.OpenSubKey(RegistryPath, false))
            {
                if (key == null) return s;
                s.ProxyEnabled = ToInt(key.GetValue("ProxyEnable")) != 0;
                s.ProxyServer = (key.GetValue("ProxyServer") as string ?? string.Empty).Trim();
                s.ProxyOverride = (key.GetValue("ProxyOverride") as string ?? string.Empty).Trim();
                s.AutoConfigUrl = (key.GetValue("AutoConfigURL") as string ?? string.Empty).Trim();
                s.AutoDetect = ToInt(key.GetValue("AutoDetect")) != 0;
            }
            return s;
        }

        /// <summary>写入代理服务器与绕过列表，并设置系统代理开关。</summary>
        public static void ApplyProxy(string proxyServer, string bypass, bool enable)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(RegistryPath))
            {
                if (key == null) throw new InvalidOperationException("无法打开 Internet Settings 注册表项");
                key.SetValue("ProxyServer", proxyServer ?? string.Empty, RegistryValueKind.String);
                key.SetValue("ProxyOverride", bypass ?? string.Empty, RegistryValueKind.String);
                key.SetValue("ProxyEnable", enable ? 1 : 0, RegistryValueKind.DWord);
            }
            NotifyChange();
        }

        /// <summary>仅切换系统代理开关（保留已保存的代理地址）。</summary>
        public static void SetEnabled(bool enable)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(RegistryPath))
            {
                if (key == null) throw new InvalidOperationException("无法打开 Internet Settings 注册表项");
                key.SetValue("ProxyEnable", enable ? 1 : 0, RegistryValueKind.DWord);
            }
            NotifyChange();
        }

        /// <summary>设置 PAC（自动配置脚本）地址。</summary>
        public static void SetPac(string url)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(RegistryPath))
            {
                if (key == null) throw new InvalidOperationException("无法打开 Internet Settings 注册表项");
                key.SetValue("AutoConfigURL", url, RegistryValueKind.String);
            }
            NotifyChange();
        }

        /// <summary>清除 PAC（自动配置脚本）地址。</summary>
        public static void ClearPac()
        {
            using (var key = Registry.CurrentUser.CreateSubKey(RegistryPath))
            {
                key?.DeleteValue("AutoConfigURL", false);
            }
            NotifyChange();
        }

        /// <summary>通知 WinINET 及各窗口设置已变化，使新配置立即生效。</summary>
        public static void NotifyChange()
        {
            try
            {
                InternetSetOption(IntPtr.Zero, InternetOptionSettingsChanged, IntPtr.Zero, 0);
                InternetSetOption(IntPtr.Zero, InternetOptionRefresh, IntPtr.Zero, 0);
                IntPtr result;
                SendMessageTimeout(new IntPtr(0xFFFF), 0x001A /* WM_SETTINGCHANGE */, IntPtr.Zero,
                    "Software\\Microsoft\\Windows\\CurrentVersion\\Internet Settings", 0x0002, 1000, out result);
            }
            catch
            {
                // 通知失败不影响注册表写入结果
            }
        }

        private static int ToInt(object value)
        {
            if (value == null) return 0;
            try { return Convert.ToInt32(value); } catch { return 0; }
        }
    }

    /// <summary>WinINET 代理配置快照。</summary>
    public sealed class InternetSettings
    {
        public bool ProxyEnabled { get; set; }
        public string ProxyServer { get; set; }
        public string ProxyOverride { get; set; }
        public string AutoConfigUrl { get; set; }
        public bool AutoDetect { get; set; }

        public InternetSettings()
        {
            ProxyServer = string.Empty;
            ProxyOverride = string.Empty;
            AutoConfigUrl = string.Empty;
        }

        /// <summary>面向用户的系统代理状态描述。</summary>
        public string DescribeProxyServer()
        {
            if (string.IsNullOrEmpty(ProxyServer)) return "未设置";
            return ProxyServer;
        }
    }
}