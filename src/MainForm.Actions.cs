using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using NetProxy.Core;
using NetProxy.UI;

namespace NetProxy
{
    /// <summary>主窗口交互逻辑：状态刷新、系统代理应用、WinHTTP 同步、连通性测试等。</summary>
    public partial class MainForm
    {
        // ------------------------------------------------------------------
        // 生命周期与状态刷新
        // ------------------------------------------------------------------
        private async void OnFormLoad(object sender, EventArgs e)
        {
            LoadFieldsFromSettings();
            AppendLog("就绪。当前权限：" + (WinHttpProxyService.IsAdministrator
                ? "管理员"
                : "标准用户（修改 WinHTTP 时会弹出 UAC 请求授权）"));
            UpdatePortProbe();
            RefreshStatus();
            _refreshTimer.Start();
            ScheduleRelayout();
            await RefreshWinHttpAsync();
            ScheduleRelayout();
        }

        /// <summary>把当前系统代理配置载入输入框，作为编辑起点。</summary>
        private void LoadFieldsFromSettings()
        {
            InternetSettings s = InternetSettingsStore.Read();
            ProxyConfig cfg = ProxyConfig.Parse(s.ProxyServer);
            if (cfg != null)
            {
                _schemeBox.SelectedIndex = cfg.Scheme == ProxyScheme.Socks5 ? 1 : 0;
                _hostBox.Text = cfg.Host;
                _portBox.Value = Math.Max(_portBox.Minimum, Math.Min(_portBox.Maximum, cfg.Port));
            }
            else
            {
                _schemeBox.SelectedIndex = 0;
                _hostBox.Text = "127.0.0.1";
                _portBox.Value = 7890;
            }
            _bypassBox.Text = string.IsNullOrEmpty(s.ProxyOverride) ? InternetSettingsStore.DefaultBypass : s.ProxyOverride;
            _pacBox.Text = s.AutoConfigUrl ?? string.Empty;
        }

        private void OnRefreshTimerTick(object sender, EventArgs e)
        {
            RefreshStatus();
        }

        /// <summary>重新读取 WinINET 与环境变量并刷新界面；内容有变化时重建状态列表。</summary>
        private void RefreshStatus()
        {
            InternetSettings s = InternetSettingsStore.Read();
            Dictionary<string, string> env = EnvironmentProxyService.Read();
            string signature = BuildSignature(s, env);

            bool rebuilt = false;
            if (signature != _lastStatusSignature)
            {
                if (_statusRenderedOnce && !_suppressNextChangeLog)
                {
                    AppendLog("检测到代理配置发生变化，已同步显示");
                }
                _suppressNextChangeLog = false;
                _lastStatusSignature = signature;
                RebuildStatusRows(s, env);
                _statusRenderedOnce = true;
                rebuilt = true;
            }

            string now = "更新于 " + DateTime.Now.ToString("HH:mm:ss");
            if (_statusUpdated.Text != now) _statusUpdated.Text = now;
            UpdatePortProbe();
            if (rebuilt) ScheduleRelayout();
        }

        private string BuildSignature(InternetSettings s, Dictionary<string, string> env)
        {
            string winHttp = _winHttpInfo == null ? "<pending>" : _winHttpInfo.Describe();
            return string.Join("|", new[]
            {
                s.ProxyEnabled ? "1" : "0",
                s.ProxyServer ?? string.Empty,
                s.ProxyOverride ?? string.Empty,
                s.AutoConfigUrl ?? string.Empty,
                s.AutoDetect ? "1" : "0",
                winHttp,
                EnvironmentProxyService.Describe(env)
            });
        }

        /// <summary>查询 WinHTTP 代理并刷新显示（netsh 调用放在后台线程）。</summary>
        private async Task RefreshWinHttpAsync()
        {
            if (!_winHttpLabel.IsDisposed) _winHttpLabel.Text = "正在查询…";
            UpdateWinHttpToggleText();
            WinHttpProxyInfo info = await Task.Run(() => WinHttpProxyService.Query());
            _winHttpInfo = info;
            if (_winHttpLabel.IsDisposed) return;
            _winHttpLabel.Text = info.Describe();
            if (!info.Available) _winHttpLabel.ForeColor = Theme.Danger;
            else if (!info.IsDirect) _winHttpLabel.ForeColor = Theme.Warn;
            else _winHttpLabel.ForeColor = Theme.Text;
            _toolTip.SetToolTip(_winHttpLabel, string.IsNullOrEmpty(info.RawOutput) ? info.Describe() : info.RawOutput);
            UpdateWinHttpToggleText();
            ForceLayoutUp();
            _suppressNextChangeLog = true;
            RefreshStatus();
            _suppressNextChangeLog = false;
            ScheduleRelayout();
        }

        // ------------------------------------------------------------------
        // 布局均衡：WinHTTP 折叠行、右列日志卡片底部与左列对齐、窗口高度贴合内容
        // ------------------------------------------------------------------
        private void ToggleWinHttp()
        {
            _winHttpExpanded = !_winHttpExpanded;
            if (_winHttpBody != null) _winHttpBody.Visible = _winHttpExpanded;
            UpdateWinHttpToggleText();
            ForceLayoutUp();
            ScheduleRelayout();
        }

        /// <summary>从 WinHTTP 内容区向上逐级重排，确保卡片、分栏、网格的高度同步更新。</summary>
        private void ForceLayoutUp()
        {
            Control c = _winHttpBody;
            while (c != null && c != this)
            {
                c.PerformLayout();
                c = c.Parent;
            }
        }

        /// <summary>更新 WinHTTP 折叠行文字：收起时显示一行摘要，展开时显示“收起”。</summary>
        private void UpdateWinHttpToggleText()
        {
            if (_winHttpToggle == null || _winHttpToggle.IsDisposed) return;
            string text;
            if (_winHttpExpanded)
            {
                text = "▾ 收起 WinHTTP 设置";
            }
            else
            {
                string status = _winHttpInfo == null ? "正在查询…" : OneLine(_winHttpInfo.Describe());
                text = "▸ " + Shorten(status, 40) + " · 点击展开设置";
            }
            _winHttpToggle.Text = text;
            _winHttpToggle.LinkArea = new LinkArea(0, text.Length);
        }

        private static string OneLine(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            return text.Replace("\r", " ").Replace("\n", " ").Trim();
        }

        /// <summary>合并短时间内的多次重排请求，在消息循环中统一执行。</summary>
        private void ScheduleRelayout()
        {
            if (_relayoutScheduled || IsDisposed || !IsHandleCreated) return;
            _relayoutScheduled = true;
            BeginInvoke((Action)(() =>
            {
                _relayoutScheduled = false;
                if (IsDisposed) return;
                ApplyBalancedLayout();
            }));
        }

        private void ApplyBalancedLayout()
        {
            if (_scroll == null || _contentGrid == null || _leftColumn == null || _rightColumn == null) return;
            for (int round = 0; round < 3; round++)
            {
                ForceLayoutUp();
                _contentGrid.PerformLayout();
                _leftColumn.PerformLayout();
                _rightColumn.PerformLayout();
                int beforeLeft = _leftColumn.Height;
                int beforeRight = _rightColumn.Height;
                BalanceColumns();
                _leftColumn.PerformLayout();
                _rightColumn.PerformLayout();
                _contentGrid.PerformLayout();
                FitHeightToContent();
                if (beforeLeft == _leftColumn.Height && beforeRight == _rightColumn.Height && round > 0) break;
            }
        }

        /// <summary>调整操作日志框高度，使日志卡片下边栏与左列底部齐平。</summary>
        private void BalanceColumns()
        {
            if (_balancing || _leftColumn == null || _rightColumn == null || _logCard == null || _logBox == null) return;
            if (_leftColumn.Width <= 0 || _leftColumn.Height <= 0) return;
            _balancing = true;
            try
            {
                for (int pass = 0; pass < 3; pass++)
                {
                    int delta = _leftColumn.Height - _rightColumn.Height;
                    if (Math.Abs(delta) <= 1) break;
                    int target = _logBox.Height + delta;
                    if (target < 96) target = 96;
                    if (target == _logBox.Height) break;
                    _logBox.Height = target;
                    _logCard.PerformLayout();
                    _rightColumn.PerformLayout();
                    _contentGrid.PerformLayout();
                }
            }
            finally
            {
                _balancing = false;
            }
        }

        /// <summary>窗口高度贴合内容，避免页面底部出现大片留白；用户手动改过高度后不再自动调整。</summary>
        private void FitHeightToContent()
        {
            if (_fitting || !_autoFitHeight || _scroll == null || _contentGrid == null || WindowState != FormWindowState.Normal) return;
            if (_leftColumn == null || _rightColumn == null) return;
            int contentHeight = Math.Max(_contentGrid.Height, Math.Max(_leftColumn.Height, _rightColumn.Height));
            int headerHeight = _header != null ? _header.Height : 0;
            int desiredClientHeight = headerHeight + _contentGrid.Top + contentHeight + 12;
            int chrome = Height - ClientSize.Height;
            Rectangle work = Screen.FromControl(this).WorkingArea;
            int maxClientHeight = work.Height - chrome - 8;
            if (maxClientHeight < 320) maxClientHeight = 320;
            int newClientHeight = Math.Min(desiredClientHeight, maxClientHeight);
            if (newClientHeight < 320) newClientHeight = 320;
            if (ClientSize.Height != newClientHeight)
            {
                _fitting = true;
                try
                {
                    ClientSize = new System.Drawing.Size(ClientSize.Width, newClientHeight);
                }
                finally
                {
                    _fitting = false;
                }
            }
            _lastClientHeight = ClientSize.Height;
        }

        /// <summary>用户手动拖动窗口改变高度后，停止自动贴合内容。</summary>
        private void OnFormResize(object sender, EventArgs e)
        {
            if (_fitting || _balancing) return;
            if (WindowState != FormWindowState.Normal)
            {
                _autoFitHeight = false;
                return;
            }
            if (_lastClientHeight > 0 && Math.Abs(ClientSize.Height - _lastClientHeight) > 1)
            {
                _autoFitHeight = false;
            }
        }

        private void RebuildStatusRows(InternetSettings s, Dictionary<string, string> env)
        {
            _statusRows.SuspendLayout();
            while (_statusRows.Controls.Count > 0)
            {
                Control c = _statusRows.Controls[0];
                _statusRows.Controls.RemoveAt(0);
                c.Dispose();
            }
            _statusRows.RowStyles.Clear();
            _statusRows.RowCount = 0;

            // 顶部一句话结论
            string headText;
            System.Drawing.Color headColor;
            if (s.ProxyEnabled && !string.IsNullOrWhiteSpace(s.ProxyServer))
            {
                headText = "系统代理已开启  →  " + Shorten(s.ProxyServer, 52);
                headColor = Theme.Success;
            }
            else if (s.ProxyEnabled)
            {
                headText = "系统代理已开启 · 但未填写代理地址";
                headColor = Theme.Warn;
            }
            else if (!string.IsNullOrWhiteSpace(s.AutoConfigUrl))
            {
                headText = "系统代理未开启 · 使用 PAC 自动配置";
                headColor = Theme.Accent;
            }
            else
            {
                headText = "系统代理未开启 · 当前直连";
                headColor = Theme.SubText;
            }
            _headlineDot.ForeColor = headColor;
            _headline.Text = headText;
            _toolTip.SetToolTip(_headline, headText);

            AddStatusRow("系统代理", s.ProxyEnabled ? "已启用" : "未启用",
                s.ProxyEnabled ? (System.Drawing.Color?)Theme.Success : Theme.SubText);

            bool hasServer = !string.IsNullOrWhiteSpace(s.ProxyServer);
            AddStatusRow("代理服务器", hasServer ? s.ProxyServer : "—",
                hasServer ? (System.Drawing.Color?)null : Theme.SubText, hasServer);

            string bypassText;
            System.Drawing.Color? bypassColor;
            string bypassTooltip = null;
            string rawBypass = (s.ProxyOverride ?? string.Empty).Trim();
            if (rawBypass.Length == 0) { bypassText = "—"; bypassColor = Theme.SubText; }
            else if (IsDefaultBypass(rawBypass)) { bypassText = "Windows 默认（本地地址 + 内网网段）"; bypassColor = null; bypassTooltip = rawBypass; }
            else
            {
                bypassText = SummarizeBypass(rawBypass);
                bypassColor = null;
                bypassTooltip = rawBypass;
            }
            AddStatusRow("绕过列表", bypassText, bypassColor, false, bypassTooltip);

            bool hasPac = !string.IsNullOrWhiteSpace(s.AutoConfigUrl);
            AddStatusRow("PAC 脚本", hasPac ? s.AutoConfigUrl : "未配置", hasPac ? (System.Drawing.Color?)null : Theme.SubText);
            AddStatusRow("自动检测设置", s.AutoDetect ? "已开启" : "未开启", s.AutoDetect ? (System.Drawing.Color?)null : Theme.SubText);

            string winHttpText;
            System.Drawing.Color? winHttpColor;
            if (_winHttpInfo == null) { winHttpText = "查询中…"; winHttpColor = Theme.SubText; }
            else if (!_winHttpInfo.Available) { winHttpText = _winHttpInfo.Describe(); winHttpColor = Theme.Danger; }
            else if (_winHttpInfo.IsDirect) { winHttpText = _winHttpInfo.Describe(); winHttpColor = Theme.SubText; }
            else { winHttpText = _winHttpInfo.Describe(); winHttpColor = Theme.Warn; }
            AddStatusRow("WinHTTP", winHttpText, winHttpColor, _winHttpInfo != null && _winHttpInfo.Available && !_winHttpInfo.IsDirect);

            string envText = EnvironmentProxyService.Describe(env);
            bool envSet = envText != "未设置";
            AddStatusRow("环境变量", envText, envSet ? (System.Drawing.Color?)null : Theme.SubText);
            _envLabel.Text = envText;
            _envLabel.ForeColor = envSet ? Theme.Text : Theme.SubText;

            _statusRows.ResumeLayout(true);
            _statusRows.PerformLayout();
            if (_statusRows.Parent != null) _statusRows.Parent.PerformLayout();
        }

        private void AddStatusRow(string name, string value, System.Drawing.Color? color = null, bool bold = false, string tooltip = null)
        {
            int row = _statusRows.RowCount;
            _statusRows.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var nameLabel = new Label
            {
                Text = name,
                AutoSize = true,
                Font = Theme.Font(9f),
                ForeColor = Theme.SubText,
                BackColor = Theme.Card,
                Margin = new Padding(0, 4, 8, 4),
                Anchor = AnchorStyles.Left
            };
            string shown = string.IsNullOrEmpty(value) ? "—" : value;
            var valueLabel = new Label
            {
                Text = shown,
                AutoSize = true,
                Dock = DockStyle.Fill,
                Font = Theme.Font(9.2f, bold ? System.Drawing.FontStyle.Bold : System.Drawing.FontStyle.Regular),
                ForeColor = color ?? Theme.Text,
                BackColor = Theme.Card,
                Margin = new Padding(0, 4, 0, 4)
            };
            _toolTip.SetToolTip(valueLabel, string.IsNullOrEmpty(tooltip) ? shown : tooltip);
            _statusRows.Controls.Add(nameLabel, 0, row);
            _statusRows.Controls.Add(valueLabel, 1, row);
            _statusRows.RowCount = row + 1;
        }

        /// <summary>绕过列表可能很长，状态卡片中只展示前几项，完整内容放在悬停提示里。</summary>
        private static string SummarizeBypass(string raw)
        {
            string[] parts = raw.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            int count = 0;
            var preview = new List<string>();
            foreach (string part in parts)
            {
                string item = part.Trim();
                if (item.Length == 0) continue;
                count++;
                if (preview.Count < 3) preview.Add(item);
            }
            if (count <= 3) return raw;
            return "共 " + count + " 项：" + string.Join("；", preview) + " …";
        }

        private void UpdatePortProbe()
        {
            if (_portProbeLabel == null || _portProbeLabel.IsDisposed) return;
            List<int> ports = ProxyDiagnostics.GetListeningCommonPorts();
            string text;
            System.Drawing.Color color;
            if (ports.Count == 0)
            {
                text = "未发现常见本地代理端口在监听（7890 / 7897 / 10809 / 10808 / 1080 / 1087 / 2080）";
                color = Theme.SubText;
            }
            else
            {
                text = "检测到本机正在监听：" + string.Join("、", ports);
                color = Theme.Success;
            }
            if (_portProbeLabel.Text != text)
            {
                _portProbeLabel.Text = text;
                _portProbeLabel.ForeColor = color;
                _toolTip.SetToolTip(_portProbeLabel, "根据本机 TCP 监听端口判断，仅供选择快捷代理地址时参考，不代表该端口一定是代理服务。");
            }
        }

        private static bool IsDefaultBypass(string bypass)
        {
            return string.Equals((bypass ?? string.Empty).Trim(), InternetSettingsStore.DefaultBypass, StringComparison.OrdinalIgnoreCase);
        }

        private static string Shorten(string text, int max)
        {
            if (string.IsNullOrEmpty(text) || text.Length <= max) return text;
            return text.Substring(0, max) + "…";
        }

        // ------------------------------------------------------------------
        // 表单读取与校验
        // ------------------------------------------------------------------
        private bool TryReadFormConfig(out ProxyConfig config, out string error)
        {
            config = null;
            string host = (_hostBox.Text ?? string.Empty).Trim();
            if (host.Length == 0) { error = "请填写代理地址（例如 127.0.0.1）"; return false; }
            if (host.IndexOfAny(new[] { ' ', '\t', '/', '\\', ';' }) >= 0) { error = "代理地址格式不正确"; return false; }
            int port = (int)_portBox.Value;
            ProxyScheme scheme = _schemeBox.SelectedIndex == 1 ? ProxyScheme.Socks5 : ProxyScheme.Http;
            config = new ProxyConfig(scheme, host, port);
            if (!config.IsValid(out error)) return false;
            error = null;
            return true;
        }

        private void ShowWarning(string message)
        {
            AppendLog(message);
            MessageBox.Show(this, message, AppInfo.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private void ShowError(string action, Exception ex)
        {
            AppendLog(action + "失败：" + ex.Message);
            MessageBox.Show(this, action + "失败：" + ex.Message, AppInfo.AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        // ------------------------------------------------------------------
        // 系统代理（WinINET）
        // ------------------------------------------------------------------
        private void OnApplySystemProxy(object sender, EventArgs e)
        {
            ProxyConfig cfg;
            string error;
            if (!TryReadFormConfig(out cfg, out error)) { ShowWarning(error); return; }
            try
            {
                string bypass = (_bypassBox.Text ?? string.Empty).Trim();
                InternetSettingsStore.ApplyProxy(cfg.ToWinInetValue(), bypass, true);
                AppendLog("已应用并启用系统代理：" + cfg.SchemeName + " " + cfg.HostPort +
                          (bypass.Length == 0 ? "（未设置绕过列表）" : "（绕过 " + CountBypassEntries(bypass) + " 项）"));
                RefreshStatus();
            }
            catch (Exception ex)
            {
                ShowError("应用系统代理", ex);
            }
        }

        private void OnDisableSystemProxy(object sender, EventArgs e)
        {
            try
            {
                InternetSettingsStore.SetEnabled(false);
                AppendLog("已关闭系统代理（已保存的代理地址仍保留）");
                RefreshStatus();
            }
            catch (Exception ex)
            {
                ShowError("关闭系统代理", ex);
            }
        }

        private void OnSetPac(object sender, EventArgs e)
        {
            string text = (_pacBox.Text ?? string.Empty).Trim();
            if (text.Length == 0)
            {
                OnClearPac(sender, e);
                return;
            }
            Uri uri;
            if (!Uri.TryCreate(text, UriKind.Absolute, out uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                ShowWarning("PAC 地址需为 http:// 或 https:// 开头的完整 URL");
                return;
            }
            try
            {
                InternetSettingsStore.SetPac(text);
                _pacBox.Text = text;
                AppendLog("已设置 PAC 自动配置脚本：" + text);
                RefreshStatus();
            }
            catch (Exception ex)
            {
                ShowError("设置 PAC 脚本", ex);
            }
        }

        private void OnClearPac(object sender, EventArgs e)
        {
            try
            {
                InternetSettingsStore.ClearPac();
                _pacBox.Text = string.Empty;
                AppendLog("已清除 PAC 自动配置脚本");
                RefreshStatus();
            }
            catch (Exception ex)
            {
                ShowError("清除 PAC 脚本", ex);
            }
        }

        private static int CountBypassEntries(string bypass)
        {
            int count = 0;
            foreach (string part in bypass.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (part.Trim().Length > 0) count++;
            }
            return count;
        }

        // ------------------------------------------------------------------
        // WinHTTP
        // ------------------------------------------------------------------
        private async void OnSyncWinHttp(object sender, EventArgs e)
        {
            ProxyConfig cfg;
            string error;
            if (!TryReadFormConfig(out cfg, out error)) { ShowWarning(error); return; }

            string proxyArg = cfg.ToWinInetValue();
            string bypass = (_bypassBox.Text ?? string.Empty).Trim();
            _btnWinHttpSync.Enabled = false;
            _btnWinHttpReset.Enabled = false;
            AppendLog("正在设置 WinHTTP 代理：" + proxyArg + (WinHttpProxyService.IsAdministrator ? string.Empty : "（如弹出 UAC 请确认）"));
            try
            {
                string message = null;
                bool ok = await Task.Run(() =>
                {
                    string m;
                    bool r = WinHttpProxyService.SetProxy(proxyArg, bypass, out m);
                    message = m;
                    return r;
                });
                AppendLog(ok ? "WinHTTP：" + message : "WinHTTP 设置未完成：" + message);
            }
            finally
            {
                if (!_btnWinHttpSync.IsDisposed) _btnWinHttpSync.Enabled = true;
                if (!_btnWinHttpReset.IsDisposed) _btnWinHttpReset.Enabled = true;
            }
            if (!IsDisposed) await RefreshWinHttpAsync();
        }

        private async void OnResetWinHttp(object sender, EventArgs e)
        {
            _btnWinHttpSync.Enabled = false;
            _btnWinHttpReset.Enabled = false;
            AppendLog("正在将 WinHTTP 重置为直连" + (WinHttpProxyService.IsAdministrator ? "…" : "（如弹出 UAC 请确认）"));
            try
            {
                string message = null;
                bool ok = await Task.Run(() =>
                {
                    string m;
                    bool r = WinHttpProxyService.ResetProxy(out m);
                    message = m;
                    return r;
                });
                AppendLog(ok ? "WinHTTP：" + message : "WinHTTP 重置未完成：" + message);
            }
            finally
            {
                if (!_btnWinHttpSync.IsDisposed) _btnWinHttpSync.Enabled = true;
                if (!_btnWinHttpReset.IsDisposed) _btnWinHttpReset.Enabled = true;
            }
            if (!IsDisposed) await RefreshWinHttpAsync();
        }

        // ------------------------------------------------------------------
        // 连通性测试
        // ------------------------------------------------------------------
        private async void OnTestClick(object sender, EventArgs e)
        {
            if (!_btnTest.Enabled) return;
            string raw = (_testUrlBox.Text ?? string.Empty).Trim();
            if (raw.Length == 0) raw = DefaultTestUrl;
            if (raw.IndexOf("://", StringComparison.Ordinal) < 0) raw = "https://" + raw;
            Uri uri;
            if (!Uri.TryCreate(raw, UriKind.Absolute, out uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                ShowWarning("测试地址需为 http:// 或 https:// 开头的完整 URL");
                return;
            }
            _testUrlBox.Text = raw;

            ProxyConfig cfg;
            string cfgError;
            bool cfgOk = TryReadFormConfig(out cfg, out cfgError);

            _btnTest.Enabled = false;
            _btnTest.Text = "测试中…";
            SetTestLabel(_testDirectLabel, "测试中…", Theme.SubText, null);
            SetTestLabel(_testSystemLabel, "测试中…", Theme.SubText, null);
            if (cfgOk) SetTestLabel(_testCustomLabel, "测试中…", Theme.SubText, null);
            else SetTestLabel(_testCustomLabel, "未测试 · " + cfgError, Theme.Danger, cfgError);
            AppendLog("开始连通性测试：" + raw);

            const int timeoutMs = 8000;
            Task<TestResult> tDirect = Task.Run(() => SafeTest(() => ProxyDiagnostics.TestDirect(uri, timeoutMs)));
            Task<TestResult> tSystem = Task.Run(() => SafeTest(() => ProxyDiagnostics.TestSystem(uri, timeoutMs)));
            Task<TestResult> tCustom = cfgOk
                ? Task.Run(() => SafeTest(() => ProxyDiagnostics.TestCustom(uri, cfg, timeoutMs)))
                : Task.FromResult<TestResult>(null);
            try
            {
                await Task.WhenAll(tDirect, tSystem, tCustom);

                if (IsDisposed) return;
                ApplyTestResult("直连", _testDirectLabel, tDirect.Result);
                ApplyTestResult("系统代理", _testSystemLabel, tSystem.Result);
                if (cfgOk) ApplyTestResult("当前输入代理 " + cfg.SchemeName + " " + cfg.HostPort, _testCustomLabel, tCustom.Result);
            }
            catch (Exception ex)
            {
                AppendLog("测试过程出错：" + ex.Message);
            }
            finally
            {
                if (!_btnTest.IsDisposed)
                {
                    _btnTest.Text = "开始测试";
                    _btnTest.Enabled = true;
                }
            }
        }

        private static TestResult SafeTest(Func<TestResult> action)
        {
            try { return action(); }
            catch (Exception ex) { return new TestResult { Success = false, Error = ex.Message }; }
        }

        private void ApplyTestResult(string name, Label label, TestResult result)
        {
            string text;
            string tooltip;
            System.Drawing.Color color;
            if (result.Success)
            {
                text = "成功 · " + result.ElapsedMs + " ms";
                if (!string.IsNullOrEmpty(result.ShortBody)) text += " · " + result.ShortBody;
                tooltip = "HTTP " + result.StatusCode + " · " + result.ElapsedMs + " ms\r\n响应：" + (result.ShortBody.Length == 0 ? "（空）" : result.ShortBody);
                color = Theme.Success;
            }
            else
            {
                text = "失败 · " + (string.IsNullOrEmpty(result.Error) ? "未知错误" : result.Error) + " · " + result.ElapsedMs + " ms";
                tooltip = text;
                color = Theme.Danger;
            }
            SetTestLabel(label, text, color, tooltip);
            AppendLog("测试[" + name + "] " + text);
        }

        private void SetTestLabel(Label label, string text, System.Drawing.Color color, string tooltip)
        {
            label.Text = text;
            label.ForeColor = color;
            _toolTip.SetToolTip(label, string.IsNullOrEmpty(tooltip) ? text : tooltip);
        }

        // ------------------------------------------------------------------
        // 环境变量代理
        // ------------------------------------------------------------------
        private void OnEnvApply(object sender, EventArgs e)
        {
            ProxyConfig cfg;
            string error;
            if (!TryReadFormConfig(out cfg, out error)) { ShowWarning(error); return; }
            try
            {
                EnvironmentProxyService.Apply(cfg);
                AppendLog("已写入环境变量代理：" + cfg.ToUrl() + "（仅对之后新启动的终端和程序生效）");
                RefreshStatus();
            }
            catch (Exception ex)
            {
                ShowError("写入环境变量代理", ex);
            }
        }

        private void OnEnvClear(object sender, EventArgs e)
        {
            try
            {
                EnvironmentProxyService.Clear();
                AppendLog("已清除环境变量代理（HTTP_PROXY / HTTPS_PROXY / ALL_PROXY / NO_PROXY）");
                RefreshStatus();
            }
            catch (Exception ex)
            {
                ShowError("清除环境变量代理", ex);
            }
        }

        // ------------------------------------------------------------------
        // 其他操作
        // ------------------------------------------------------------------
        private void OnRefreshClick(object sender, EventArgs e)
        {
            RefreshStatus();
            AppendLog("已刷新代理状态");
        }

        private void OnCopySummary(object sender, EventArgs e)
        {
            try
            {
                InternetSettings s = InternetSettingsStore.Read();
                Dictionary<string, string> env = EnvironmentProxyService.Read();
                var sb = new StringBuilder();
                sb.AppendLine("NetProxy 状态摘要（" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "）");
                sb.AppendLine("系统代理（WinINET）：" + (s.ProxyEnabled ? "已启用" : "未启用"));
                sb.AppendLine("代理服务器：" + (string.IsNullOrEmpty(s.ProxyServer) ? "未设置" : s.ProxyServer));
                sb.AppendLine("绕过列表：" + (string.IsNullOrEmpty(s.ProxyOverride)
                    ? "未设置"
                    : (IsDefaultBypass(s.ProxyOverride) ? "Windows 默认（本地地址 + 内网网段）" : s.ProxyOverride)));
                sb.AppendLine("PAC 脚本：" + (string.IsNullOrWhiteSpace(s.AutoConfigUrl) ? "未配置" : s.AutoConfigUrl));
                sb.AppendLine("自动检测设置：" + (s.AutoDetect ? "已开启" : "未开启"));
                sb.AppendLine("WinHTTP 代理：" + (_winHttpInfo == null ? "查询中" : _winHttpInfo.Describe()));
                sb.Append("环境变量代理：" + EnvironmentProxyService.Describe(env).Replace("\r\n", "；").Replace("\n", "；"));
                Clipboard.SetText(sb.ToString());
                AppendLog("已复制状态摘要到剪贴板");
            }
            catch (Exception ex)
            {
                ShowError("复制状态摘要", ex);
            }
        }

        private void OnOpenWindowsSettings(object sender, EventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo("ms-settings:network-proxy") { UseShellExecute = true });
                AppendLog("已打开 Windows 设置 → 网络和 Internet → 代理");
            }
            catch (Exception ex)
            {
                AppendLog("打开 Windows 代理设置失败：" + ex.Message);
                try
                {
                    Process.Start(new ProcessStartInfo("rundll32.exe", "shell32.dll,Control_RunDLL inetcpl.cpl,,4") { UseShellExecute = true });
                }
                catch
                {
                    // 两种方式都失败时只保留日志
                }
            }
        }

        /// <summary>向日志框追加一条带时间戳的记录，并自动滚动到底部。</summary>
        private void AppendLog(string message)
        {
            if (_logBox == null || _logBox.IsDisposed) return;
            string line = "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + message + Environment.NewLine;
            _logBox.AppendText(line);
            if (_logBox.TextLength > 16000)
            {
                _logBox.Select(0, _logBox.TextLength - 8000);
                _logBox.SelectedText = string.Empty;
            }
            _logBox.SelectionStart = _logBox.TextLength;
            _logBox.ScrollToCaret();
        }
    }
}