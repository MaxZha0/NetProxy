using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace NetProxy.UI
{
    /// <summary>
    /// 圆角白底卡片容器：自行绘制背景、描边、标题与右上角提示文字。
    /// 内容放在 <see cref="Content"/> 中，卡片高度会随内容自动增长。
    /// </summary>
    public sealed class CardPanel : Panel
    {
        // 复用字体对象，避免每次重绘都创建新的 GDI 字体句柄
        private static readonly Font TitleFont = Theme.Font(10.5f, FontStyle.Bold);
        private static readonly Font HintFont = Theme.Font(8.5f);

        public string Title { get; private set; }
        public string Hint { get; private set; }

        /// <summary>卡片内容区（白底、自动高度的单列 TableLayoutPanel）。</summary>
        public TableLayoutPanel Content { get; private set; }

        public CardPanel(string title, string hint = null)
        {
            Title = title;
            Hint = hint;
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Theme.Bg;
            Padding = new Padding(18, 46, 18, 16);
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;

            Content = new TableLayoutPanel
            {
                ColumnCount = 1,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Top,
                BackColor = Theme.Card,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            Content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            Controls.Add(Content);
        }

        /// <summary>向内容区追加一行，返回行号。</summary>
        public int AddRow(Control control, Padding? margin = null)
        {
            int row = Content.RowCount;
            while (Content.RowStyles.Count <= row) Content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            control.Margin = margin ?? new Padding(0, 0, 0, 8);
            Content.Controls.Add(control, 0, row);
            Content.RowCount = row + 1;
            return row;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = CreateRoundedRect(rect, 10))
            using (var fill = new SolidBrush(Theme.Card))
            using (var border = new Pen(Theme.Border))
            {
                g.FillPath(fill, path);
                g.DrawPath(border, path);
            }

            TextRenderer.DrawText(g, Title, TitleFont, new Point(18, 15), Theme.Text,
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);

            if (!string.IsNullOrEmpty(Hint))
            {
                var hintRect = new Rectangle(18, 16, Width - 36, 22);
                TextRenderer.DrawText(g, Hint, HintFont, hintRect, Theme.SubText,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            }
        }

        private static GraphicsPath CreateRoundedRect(Rectangle bounds, int radius)
        {
            int d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}