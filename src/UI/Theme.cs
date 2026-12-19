using System;
using System.Drawing;
using System.Windows.Forms;

namespace NetProxy.UI
{
    /// <summary>界面配色、字体与常用控件工厂，集中管理视觉风格。</summary>
    public static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(243, 245, 249);
        public static readonly Color Card = Color.White;
        public static readonly Color Border = Color.FromArgb(226, 230, 237);
        public static readonly Color Divider = Color.FromArgb(236, 239, 244);
        public static readonly Color Text = Color.FromArgb(31, 41, 55);
        public static readonly Color SubText = Color.FromArgb(107, 114, 128);
        public static readonly Color Accent = Color.FromArgb(37, 99, 235);
        public static readonly Color AccentHover = Color.FromArgb(29, 78, 216);
        public static readonly Color AccentPressed = Color.FromArgb(30, 64, 175);
        public static readonly Color AccentSoft = Color.FromArgb(239, 246, 255);
        public static readonly Color Success = Color.FromArgb(22, 163, 74);
        public static readonly Color Danger = Color.FromArgb(220, 38, 38);
        public static readonly Color Warn = Color.FromArgb(180, 83, 9);
        public static readonly Color Soft = Color.FromArgb(246, 248, 251);
        public static readonly Color LogBg = Color.FromArgb(250, 251, 252);

        private static readonly string FamilyName = ResolveFontFamily();

        /// <summary>按字号与字重创建界面字体（默认使用微软雅黑 UI）。</summary>
        public static Font Font(float size, FontStyle style = FontStyle.Regular)
        {
            return new Font(FamilyName, size, style);
        }

        private static string ResolveFontFamily()
        {
            foreach (var name in new[] { "Microsoft YaHei UI", "Microsoft YaHei", "Segoe UI" })
            {
                try
                {
                    using (var family = new FontFamily(name)) { return family.Name; }
                }
                catch
                {
                    // 尝试下一个候选字体
                }
            }
            return SystemFonts.MessageBoxFont.FontFamily.Name;
        }

        /// <summary>主按钮：蓝底白字。</summary>
        public static Button PrimaryButton(string text)
        {
            var b = BaseButton(text);
            b.Font = Font(9f);
            b.MinimumSize = new Size(88, 32);
            b.Padding = new Padding(12, 0, 12, 0);
            b.BackColor = Accent;
            b.ForeColor = Color.White;
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = AccentHover;
            b.FlatAppearance.MouseDownBackColor = AccentPressed;
            return b;
        }

        /// <summary>次按钮：白底灰边。</summary>
        public static Button SecondaryButton(string text)
        {
            var b = BaseButton(text);
            b.Font = Font(9f);
            b.MinimumSize = new Size(76, 32);
            b.Padding = new Padding(12, 0, 12, 0);
            b.BackColor = Color.White;
            b.ForeColor = Text;
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = Color.FromArgb(209, 215, 224);
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(243, 246, 251);
            b.FlatAppearance.MouseDownBackColor = Color.FromArgb(233, 238, 246);
            return b;
        }

        /// <summary>紧凑小按钮：用于 PAC 等辅助操作。</summary>
        public static Button SmallButton(string text)
        {
            var b = BaseButton(text);
            b.Font = Font(8.5f);
            b.MinimumSize = new Size(48, 27);
            b.Padding = new Padding(8, 0, 8, 0);
            b.Margin = new Padding(0, 0, 6, 0);
            b.BackColor = Soft;
            b.ForeColor = Text;
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = Color.FromArgb(219, 225, 233);
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(235, 240, 247);
            b.FlatAppearance.MouseDownBackColor = Color.FromArgb(226, 233, 243);
            return b;
        }

        private static Button BaseButton(string text)
        {
            return new Button
            {
                Text = text,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlatStyle = FlatStyle.Flat,
                UseVisualStyleBackColor = false,
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, 8, 0),
                TabStop = false
            };
        }
    }
}