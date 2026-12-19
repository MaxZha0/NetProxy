using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using NetProxy.Core;
using NetProxy.UI;

namespace NetProxy
{
    /// <summary>主窗口：负责界面布局与控件创建，交互逻辑见 MainForm.Actions.cs。</summary>
    public partial class MainForm : Form
    {
        private const string DefaultTestUrl = "https://myip.ipip.net";

        // 整体布局
        private Panel _scroll;
        private TableLayoutPanel _contentGrid;
        private TableLayoutPanel _leftColumn;
        private TableLayoutPanel _rightColumn;

        // 当前代理状态卡片
        private Label _headlineDot;
        private Label _headline;
        private TableLayoutPanel _statusRows;
        private Label _statusUpdated;

        // 系统代理卡片
        private ComboBox _schemeBox;
        private TextBox _hostBox;
        private NumericUpDown _portBox;
        private TextBox _bypassBox;
        private Label _portProbeLabel;
        private TextBox _pacBox;

        // WinHTTP 卡片
        private Label _winHttpLabel;
        private Button _btnWinHttpSync;
        private Button _btnWinHttpReset;
        private LinkLabel _winHttpToggle;
        private TableLayoutPanel _winHttpBody;
        private bool _winHttpExpanded;

        // 连通性测试卡片
        private ComboBox _testUrlBox;
        private Button _btnTest;
        private Label _testDirectLabel;
        private Label _testSystemLabel;
        private Label _testCustomLabel;

        // 环境变量卡片
        private Label _envLabel;

        // 日志卡片
        private CardPanel _logCard;
        private RichTextBox _logBox;

        // 状态与辅助
        private readonly Timer _refreshTimer = new Timer();
        private readonly ToolTip _toolTip = new ToolTip();
        private WinHttpProxyInfo _winHttpInfo;
        private string _lastStatusSignature = string.Empty;
        private bool _statusRenderedOnce;
        private bool _suppressNextChangeLog;

        // 布局均衡状态
        private bool _balancing;
        private bool _fitting;
        private bool _autoFitHeight = true;
        private bool _relayoutScheduled;
        private int _lastClientHeight;

        public MainForm()
        {
            Text = AppInfo.AppTitle;
            Font = Theme.Font(9f);
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1100, 940);
            MinimumSize = new Size(960, 640);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            DoubleBuffered = true;
            Icon = LoadAppIcon();

            _toolTip.AutoPopDelay = 10000;
            _toolTip.InitialDelay = 400;
            _toolTip.ReshowDelay = 100;
            _toolTip.ShowAlways = true;

            BuildUi();

            _refreshTimer.Interval = 3000;
            _refreshTimer.Tick += OnRefreshTimerTick;
            Load += OnFormLoad;
            Shown += (s, e) => ScheduleRelayout();
            Resize += OnFormResize;
            FormClosed += (s, e) => { _refreshTimer.Stop(); _refreshTimer.Dispose(); _toolTip.Dispose(); };
        }

        private static Icon LoadAppIcon()
        {
            try
            {
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("NetProxy.app.ico"))
                {
                    if (stream != null) return new Icon(stream);
                }
            }
            catch
            {
                // 图标加载失败时使用系统默认图标
            }
            return null;
        }

        private void BuildUi()
        {
            _scroll = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                BackColor = Theme.Bg,
                Padding = Padding.Empty
            };

            _contentGrid = new TableLayoutPanel
            {
                ColumnCount = 2,
                RowCount = 1,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BackColor = Theme.Bg,
                Location = new Point(10, 10),
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            _contentGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 525f));
            _contentGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 525f));
            _contentGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            _leftColumn = NewColumn();
            _leftColumn.Controls.Add(BuildStatusCard(), 0, 0);
            _leftColumn.Controls.Add(BuildSystemCard(), 0, 1);
            _leftColumn.Controls.Add(BuildWinHttpCard(), 0, 2);

            _rightColumn = NewColumn();
            _rightColumn.Controls.Add(BuildTestCard(), 0, 0);
            _rightColumn.Controls.Add(BuildEnvCard(), 0, 1);
            _rightColumn.Controls.Add(BuildLogCard(), 0, 2);

            _contentGrid.Controls.Add(_leftColumn, 0, 0);
            _contentGrid.Controls.Add(_rightColumn, 1, 0);

            _scroll.Controls.Add(_contentGrid);
            _scroll.Resize += (s, e) => { RelayoutColumns(); ScheduleRelayout(); };

            Controls.Add(_scroll);
            Controls.Add(BuildHeader());
        }

        private static TableLayoutPanel NewColumn()
        {
            var col = new TableLayoutPanel
            {
                ColumnCount = 1,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Theme.Bg,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            col.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            return col;
        }

        private Panel _header;
        private FlowLayoutPanel _headerButtons;

        private Panel BuildHeader()
        {
            _header = new Panel
            {
                Dock = DockStyle.Top,
                Height = 68,
                BackColor = Color.White,
                Padding = Padding.Empty
            };
            _header.Paint += (s, e) =>
            {
                using (var pen = new Pen(Theme.Border))
                {
                    e.Graphics.DrawLine(pen, 0, _header.Height - 1, _header.Width, _header.Height - 1);
                }
            };

            var title = new Label
            {
                Text = AppInfo.AppTitle,
                AutoSize = true,
                Font = Theme.Font(13.5f, FontStyle.Bold),
                ForeColor = Theme.Text,
                BackColor = Color.White,
                Location = new Point(20, 11)
            };
            var subtitle = new Label
            {
                Text = "查看并管理当前用户的 WinINET / WinHTTP / 环境变量代理",
                AutoSize = true,
                Font = Theme.Font(8.5f),
                ForeColor = Theme.SubText,
                BackColor = Color.White,
                Location = new Point(22, 40)
            };

            _headerButtons = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Color.White,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            var btnOpen = Theme.SecondaryButton("打开 Windows 代理设置");
            btnOpen.Margin = new Padding(0, 0, 8, 0);
            btnOpen.Click += OnOpenWindowsSettings;
            var btnRefresh = Theme.PrimaryButton("刷新");
            btnRefresh.Margin = Padding.Empty;
            btnRefresh.Click += OnRefreshClick;
            _headerButtons.Controls.Add(btnOpen);
            _headerButtons.Controls.Add(btnRefresh);
            _headerButtons.SizeChanged += (s, e) => PositionHeaderButtons();

            _header.Controls.Add(title);
            _header.Controls.Add(subtitle);
            _header.Controls.Add(_headerButtons);
            _header.Resize += (s, e) => PositionHeaderButtons();
            return _header;
        }

        private void PositionHeaderButtons()
        {
            if (_header == null || _headerButtons == null) return;
            _headerButtons.Location = new Point(
                Math.Max(20, _header.ClientSize.Width - _headerButtons.Width - 18),
                Math.Max(0, (_header.Height - _headerButtons.Height) / 2));
        }

        private void RelayoutColumns()
        {
            if (_scroll == null || _contentGrid == null) return;
            int available = _scroll.ClientSize.Width - 30;
            if (available < 400) available = 400;
            int colWidth = Math.Max(450, (available - 6) / 2);
            if ((int)_contentGrid.ColumnStyles[0].Width == colWidth) return;
            _contentGrid.SuspendLayout();
            _contentGrid.ColumnStyles[0].Width = colWidth;
            _contentGrid.ColumnStyles[1].Width = colWidth;
            _contentGrid.ResumeLayout(true);
        }

        private static CardPanel NewCard(string title, string hint = null)
        {
            var card = new CardPanel(title, hint)
            {
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                Margin = new Padding(8, 0, 8, 14)
            };
            return card;
        }

        private static Label FieldLabel(string text)
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                Font = Theme.Font(9f),
                ForeColor = Theme.SubText,
                BackColor = Theme.Card,
                Margin = new Padding(0, 0, 8, 0),
                Anchor = AnchorStyles.Left
            };
        }

        private static Label ValueLabel(string text = "—")
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                Dock = DockStyle.Fill,
                Font = Theme.Font(9f),
                ForeColor = Theme.Text,
                BackColor = Theme.Card,
                Margin = Padding.Empty
            };
        }

        private static TextBox MakeTextBox()
        {
            return new TextBox
            {
                AutoSize = false,
                Height = 27,
                BorderStyle = BorderStyle.FixedSingle,
                Font = Theme.Font(9.5f),
                BackColor = Color.White,
                ForeColor = Theme.Text,
                Margin = Padding.Empty
            };
        }

        private static TableLayoutPanel MakeRow(params float[] columns)
        {
            // columns：正数表示百分比，负数表示固定像素宽度的绝对值，NaN 表示按内容自适应
            var row = new TableLayoutPanel
            {
                ColumnCount = columns.Length,
                RowCount = 1,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Top,
                BackColor = Theme.Card,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            foreach (var c in columns)
            {
                if (float.IsNaN(c)) row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                else if (c > 0) row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, c));
                else row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, -c));
            }
            row.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            return row;
        }

        // ------------------------------------------------------------------
        // 卡片 1：当前代理状态
        // ------------------------------------------------------------------
        private CardPanel BuildStatusCard()
        {
            var card = NewCard("当前代理状态", "每 3 秒自动刷新");

            var head = MakeRow(-24f, 100f);
            head.Margin = new Padding(0, 0, 0, 6);
            _headlineDot = new Label
            {
                Text = "●",
                AutoSize = true,
                Font = Theme.Font(13f),
                ForeColor = Theme.SubText,
                BackColor = Theme.Card,
                Margin = new Padding(0, 2, 0, 0),
                Anchor = AnchorStyles.Left
            };
            _headline = new Label
            {
                Text = "正在读取代理状态…",
                AutoSize = true,
                Dock = DockStyle.Fill,
                Font = Theme.Font(11.5f, FontStyle.Bold),
                ForeColor = Theme.Text,
                BackColor = Theme.Card,
                Margin = new Padding(0, 2, 0, 2)
            };
            head.Controls.Add(_headlineDot, 0, 0);
            head.Controls.Add(_headline, 1, 0);
            card.AddRow(head, new Padding(0, 0, 0, 4));

            _statusRows = new TableLayoutPanel
            {
                ColumnCount = 2,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Top,
                BackColor = Theme.Card,
                Margin = new Padding(0, 0, 0, 0),
                Padding = Padding.Empty
            };
            _statusRows.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100f));
            _statusRows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            card.AddRow(_statusRows, new Padding(0, 2, 0, 6));

            var foot = MakeRow(float.NaN, 100f);
            var btnCopy = Theme.SecondaryButton("复制状态摘要");
            btnCopy.Margin = new Padding(0, 0, 8, 0);
            btnCopy.Click += OnCopySummary;
            _statusUpdated = new Label
            {
                Text = string.Empty,
                AutoSize = false,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleRight,
                Font = Theme.Font(8.5f),
                ForeColor = Theme.SubText,
                BackColor = Theme.Card,
                Margin = Padding.Empty
            };
            foot.Controls.Add(btnCopy, 0, 0);
            foot.Controls.Add(_statusUpdated, 1, 0);
            card.AddRow(foot, new Padding(0, 2, 0, 0));

            return card;
        }

        // ------------------------------------------------------------------
        // 卡片 2：系统代理（WinINET）
        // ------------------------------------------------------------------
        private CardPanel BuildSystemCard()
        {
            var card = NewCard("系统代理（WinINET）", "当前用户 · 浏览器与桌面应用");

            // 第一行：协议 / 地址 / 端口
            var grid = MakeRow(float.NaN, -132f, float.NaN, 100f, float.NaN, -86f);
            grid.Margin = new Padding(0, 0, 0, 8);

            _schemeBox = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                FlatStyle = FlatStyle.Flat,
                Font = Theme.Font(9f),
                BackColor = Color.White,
                Margin = new Padding(0, 0, 12, 0),
                Anchor = AnchorStyles.Left | AnchorStyles.Right
            };
            _schemeBox.Items.AddRange(new object[] { "HTTP / HTTPS", "SOCKS5" });
            _schemeBox.SelectedIndex = 0;

            _hostBox = MakeTextBox();
            _hostBox.Margin = new Padding(0, 0, 12, 0);
            _hostBox.Anchor = AnchorStyles.Left | AnchorStyles.Right;

            _portBox = new NumericUpDown
            {
                Minimum = 1,
                Maximum = 65535,
                Value = 7890,
                BorderStyle = BorderStyle.FixedSingle,
                Font = Theme.Font(9.5f),
                BackColor = Color.White,
                ForeColor = Theme.Text,
                Margin = Padding.Empty,
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                TextAlign = HorizontalAlignment.Left
            };

            grid.Controls.Add(FieldLabel("协议"), 0, 0);
            grid.Controls.Add(_schemeBox, 1, 0);
            grid.Controls.Add(FieldLabel("地址"), 2, 0);
            grid.Controls.Add(_hostBox, 3, 0);
            grid.Controls.Add(FieldLabel("端口"), 4, 0);
            grid.Controls.Add(_portBox, 5, 0);
            card.AddRow(grid, new Padding(0, 0, 0, 8));

            // 第二行：绕过列表
            var bypassRow = MakeRow(float.NaN, 100f);
            _bypassBox = MakeTextBox();
            _bypassBox.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            bypassRow.Controls.Add(FieldLabel("绕过列表"), 0, 0);
            bypassRow.Controls.Add(_bypassBox, 1, 0);
            card.AddRow(bypassRow, new Padding(0, 0, 0, 8));

            // 第三行：端口探测提示
            _portProbeLabel = new Label
            {
                Text = "正在探测本机常见代理端口…",
                AutoSize = true,
                Dock = DockStyle.Fill,
                Font = Theme.Font(8.5f),
                ForeColor = Theme.SubText,
                BackColor = Theme.Card,
                Margin = new Padding(0, 0, 0, 10)
            };
            card.AddRow(_portProbeLabel, new Padding(0, 0, 0, 8));

            // 第五行：操作按钮
            var actions = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false,
                BackColor = Theme.Card,
                Margin = new Padding(0, 0, 0, 12),
                Padding = Padding.Empty
            };
            var btnApply = Theme.PrimaryButton("应用并启用");
            btnApply.Click += OnApplySystemProxy;
            var btnDisable = Theme.SecondaryButton("关闭系统代理");
            btnDisable.Margin = Padding.Empty;
            btnDisable.Click += OnDisableSystemProxy;
            actions.Controls.Add(btnApply);
            actions.Controls.Add(btnDisable);
            card.AddRow(actions, new Padding(0, 0, 0, 12));

            // 第六行：PAC 自动配置脚本
            var pacRow = MakeRow(float.NaN, 100f, float.NaN, float.NaN);
            _pacBox = MakeTextBox();
            _pacBox.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            _pacBox.Margin = new Padding(0, 0, 8, 0);
            var btnSetPac = Theme.SmallButton("设置");
            btnSetPac.Margin = new Padding(0, 0, 6, 0);
            btnSetPac.Click += OnSetPac;
            var btnClearPac = Theme.SmallButton("清除");
            btnClearPac.Margin = Padding.Empty;
            btnClearPac.Click += OnClearPac;
            pacRow.Controls.Add(FieldLabel("PAC 脚本"), 0, 0);
            pacRow.Controls.Add(_pacBox, 1, 0);
            pacRow.Controls.Add(btnSetPac, 2, 0);
            pacRow.Controls.Add(btnClearPac, 3, 0);
            card.AddRow(pacRow, new Padding(0, 0, 0, 0));

            _toolTip.SetToolTip(_schemeBox, "HTTP / HTTPS：写入 host:port（同时用于 http 与 https）；\nSOCKS5：写入 socks=host:port。");
            _toolTip.SetToolTip(_hostBox, "代理服务器地址，例如 127.0.0.1 或局域网 IP。");
            _toolTip.SetToolTip(_portBox, "代理服务器端口，例如 Clash 默认 7890。");
            _toolTip.SetToolTip(_bypassBox, "不走代理的地址，用分号分隔；支持通配符 * 和 <local>（表示不含点的主机名）。");
            _toolTip.SetToolTip(_pacBox, "PAC（代理自动配置脚本）地址，例如 http://127.0.0.1:7890/pac；留空后点“设置”等同于清除。");

            return card;
        }

        // ------------------------------------------------------------------
        // 卡片 3：WinHTTP 代理
        // ------------------------------------------------------------------
        private CardPanel BuildWinHttpCard()
        {
            var card = NewCard("WinHTTP 代理", "本机级 · 需要管理员权限");

            // 折叠状态只保留一行可点击的摘要链接
            _winHttpToggle = new LinkLabel
            {
                AutoSize = true,
                Text = "▸ 正在查询… · 点击展开设置",
                Font = Theme.Font(9.2f),
                LinkColor = Theme.Accent,
                ActiveLinkColor = Theme.AccentPressed,
                VisitedLinkColor = Theme.Accent,
                LinkBehavior = LinkBehavior.HoverUnderline,
                BackColor = Theme.Card,
                Cursor = Cursors.Hand,
                Margin = Padding.Empty,
                TabStop = false
            };
            _winHttpToggle.LinkArea = new LinkArea(0, _winHttpToggle.Text.Length);
            _winHttpToggle.LinkClicked += (s, e) => ToggleWinHttp();
            card.AddRow(_winHttpToggle, new Padding(0, 0, 0, 0));

            _winHttpBody = new TableLayoutPanel
            {
                ColumnCount = 1,
                RowCount = 3,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Top,
                BackColor = Theme.Card,
                Visible = false,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            _winHttpBody.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            _winHttpBody.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _winHttpBody.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _winHttpBody.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            _winHttpLabel = ValueLabel("正在查询…");
            _winHttpLabel.Margin = new Padding(0, 0, 0, 4);
            _winHttpBody.Controls.Add(_winHttpLabel, 0, 0);

            var note = new Label
            {
                Text = "WinHTTP 供 Windows 服务、系统更新等使用。修改时会自动弹出 UAC 请求管理员授权，也可将上面填写的代理同步过去。",
                AutoSize = true,
                Dock = DockStyle.Fill,
                Font = Theme.Font(8.5f),
                ForeColor = Theme.SubText,
                BackColor = Theme.Card,
                Margin = new Padding(0, 0, 0, 10)
            };
            _winHttpBody.Controls.Add(note, 0, 1);

            var actions = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true,
                BackColor = Theme.Card,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            _btnWinHttpSync = Theme.SecondaryButton("将上方地址设为 WinHTTP 代理");
            _btnWinHttpSync.Click += OnSyncWinHttp;
            _btnWinHttpReset = Theme.SecondaryButton("重置为直连");
            _btnWinHttpReset.Margin = Padding.Empty;
            _btnWinHttpReset.Click += OnResetWinHttp;
            actions.Controls.Add(_btnWinHttpSync);
            actions.Controls.Add(_btnWinHttpReset);
            _winHttpBody.Controls.Add(actions, 0, 2);

            card.AddRow(_winHttpBody, new Padding(0, 8, 0, 0));

            return card;
        }

        // ------------------------------------------------------------------
        // 卡片 4：连通性测试
        // ------------------------------------------------------------------
        private CardPanel BuildTestCard()
        {
            var card = NewCard("连通性测试", "对比直连 / 系统代理 / 当前输入代理");

            var urlRow = MakeRow(float.NaN, 100f);
            _testUrlBox = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDown,
                FlatStyle = FlatStyle.Flat,
                Font = Theme.Font(9.5f),
                BackColor = Color.White,
                ForeColor = Theme.Text,
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Margin = Padding.Empty
            };
            _testUrlBox.Items.AddRange(new object[]
            {
                "https://myip.ipip.net",
                "https://ifconfig.me/ip",
                "https://www.cloudflare.com/cdn-cgi/trace",
                "https://www.baidu.com"
            });
            _testUrlBox.Text = DefaultTestUrl;
            urlRow.Controls.Add(FieldLabel("测试地址"), 0, 0);
            urlRow.Controls.Add(_testUrlBox, 1, 0);
            card.AddRow(urlRow, new Padding(0, 0, 0, 10));

            var actionRow = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true,
                BackColor = Theme.Card,
                Margin = new Padding(0, 0, 0, 10),
                Padding = Padding.Empty
            };
            _btnTest = Theme.PrimaryButton("开始测试");
            _btnTest.Click += OnTestClick;
            actionRow.Controls.Add(_btnTest);
            actionRow.Controls.Add(new Label
            {
                Text = "并行发起三种请求，返回对应出口 IP 与耗时",
                AutoSize = true,
                Font = Theme.Font(8.5f),
                ForeColor = Theme.SubText,
                BackColor = Theme.Card,
                Margin = new Padding(4, 8, 0, 0)
            });
            card.AddRow(actionRow, new Padding(0, 0, 0, 10));

            var tests = new TableLayoutPanel
            {
                ColumnCount = 2,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Top,
                BackColor = Theme.Card,
                Margin = new Padding(0, 0, 0, 8),
                Padding = Padding.Empty
            };
            tests.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96f));
            tests.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            _testDirectLabel = AddTestRow(tests, 0, "直连");
            _testSystemLabel = AddTestRow(tests, 1, "系统代理");
            _testCustomLabel = AddTestRow(tests, 2, "当前输入代理");
            card.AddRow(tests, new Padding(0, 0, 0, 8));

            var note = new Label
            {
                Text = "结果中的 IP 即该路径的出口 IP；若“系统代理”或“当前输入代理”与“直连”结果不同，说明代理已生效。SOCKS5 测试使用内置握手实现。",
                AutoSize = true,
                Dock = DockStyle.Fill,
                Font = Theme.Font(8.5f),
                ForeColor = Theme.SubText,
                BackColor = Theme.Card,
                Margin = Padding.Empty
            };
            card.AddRow(note, new Padding(0, 0, 0, 0));

            _toolTip.SetToolTip(_testUrlBox, "默认使用 myip.ipip.net，返回出口 IP 与归属地；也可换成任意 http/https 地址。");
            return card;
        }

        private static Label AddTestRow(TableLayoutPanel grid, int row, string name)
        {
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var nameLabel = new Label
            {
                Text = name,
                AutoSize = true,
                Font = Theme.Font(9f, FontStyle.Bold),
                ForeColor = Theme.Text,
                BackColor = Theme.Card,
                Margin = new Padding(0, 4, 8, 4),
                Anchor = AnchorStyles.Left
            };
            var valueLabel = new Label
            {
                Text = "尚未测试",
                AutoSize = false,
                Height = 22,
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = Theme.Font(9f),
                ForeColor = Theme.SubText,
                BackColor = Theme.Card,
                Margin = new Padding(0, 3, 0, 3)
            };
            grid.Controls.Add(nameLabel, 0, row);
            grid.Controls.Add(valueLabel, 1, row);
            grid.RowCount = row + 1;
            return valueLabel;
        }

        // ------------------------------------------------------------------
        // 卡片 5：环境变量代理
        // ------------------------------------------------------------------
        private CardPanel BuildEnvCard()
        {
            var card = NewCard("环境变量代理", "当前用户 · 终端与开发工具");

            _envLabel = new Label
            {
                Text = "读取中…",
                AutoSize = true,
                Dock = DockStyle.Fill,
                Font = Theme.Font(8.8f),
                ForeColor = Theme.Text,
                BackColor = Theme.Card,
                Margin = Padding.Empty
            };
            card.AddRow(_envLabel, new Padding(0, 0, 0, 10));

            var actions = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true,
                BackColor = Theme.Card,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            var btnApply = Theme.SecondaryButton("写入当前输入代理");
            btnApply.Click += OnEnvApply;
            var btnClear = Theme.SecondaryButton("清除环境变量代理");
            btnClear.Margin = Padding.Empty;
            btnClear.Click += OnEnvClear;
            actions.Controls.Add(btnApply);
            actions.Controls.Add(btnClear);
            card.AddRow(actions, new Padding(0, 0, 0, 8));

            var note = new Label
            {
                Text = "写入 HTTP_PROXY / HTTPS_PROXY / ALL_PROXY / NO_PROXY（HKCU\\Environment）。仅对之后新启动的终端和程序生效，已经打开的终端需要重开。",
                AutoSize = true,
                Dock = DockStyle.Fill,
                Font = Theme.Font(8.5f),
                ForeColor = Theme.SubText,
                BackColor = Theme.Card,
                Margin = Padding.Empty
            };
            card.AddRow(note, new Padding(0, 0, 0, 0));

            return card;
        }

        // ------------------------------------------------------------------
        // 卡片 6：操作日志
        // ------------------------------------------------------------------
        private CardPanel BuildLogCard()
        {
            var card = NewCard("操作日志", "仅保留最近记录");
            _logCard = card;

            _logBox = new RichTextBox
            {
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                BackColor = Theme.LogBg,
                ForeColor = Color.FromArgb(55, 65, 81),
                Font = Theme.Font(8.5f),
                DetectUrls = false,
                Multiline = true,
                WordWrap = true,
                ScrollBars = RichTextBoxScrollBars.Vertical,
                TabStop = false,
                Height = 160,
                Width = 300,
                Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top
            };
            card.AddRow(_logBox, Padding.Empty);

            return card;
        }

        /// <summary>供截图自检使用：主动触发一次连通性测试。</summary>
        internal void StartTestForDebug()
        {
            OnTestClick(null, EventArgs.Empty);
        }

        /// <summary>供截图自检使用：展开 WinHTTP 折叠卡片。</summary>
        internal void ToggleWinHttpForDebug()
        {
            ToggleWinHttp();
        }
    }
}