using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Net;
using System.Threading;
using System.Windows.Forms;
using NetProxy.Core;

namespace NetProxy
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            // 提权子进程模式：只执行 WinHTTP 操作后立即退出
            if (args.Length > 0)
            {
                if (args[0] == WinHttpProxyService.ElevatedSetSwitch) return WinHttpProxyService.ElevatedSetMain(args);
                if (args[0] == WinHttpProxyService.ElevatedResetSwitch) return WinHttpProxyService.ElevatedResetMain(args);
            }

            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // 界面截图自检：NetProxy.exe --screenshot out.png [test|expand]
            if (args.Length >= 2 && args[0] == "--screenshot")
            {
                return RunScreenshot(args[1], args.Length >= 3 ? args[2] : null);
            }

            Application.Run(new MainForm());
            return 0;
        }

        private static int RunScreenshot(string path, string mode)
        {
            // 截图自检模式不走 Application.Run，需要手动安装 WinForms 同步上下文，
            // 这样 async/await 的续体才会像真实运行时一样回到 UI 线程。
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            using (var form = new MainForm())
            {
                form.StartPosition = FormStartPosition.Manual;
                form.Location = new Point(30, 30);
                form.Show();
                Pump(1800);
                if (mode == "expand")
                {
                    form.ToggleWinHttpForDebug();
                    Pump(600);
                }
                else if (mode == "test")
                {
                    form.StartTestForDebug();
                    Pump(11500);
                }
                using (var bmp = new Bitmap(form.Width, form.Height))
                {
                    form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                    bmp.Save(path, ImageFormat.Png);
                }
                form.Close();
            }
            return 0;
        }

        private static void Pump(int milliseconds)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < milliseconds)
            {
                Application.DoEvents();
                Thread.Sleep(15);
            }
        }
    }
}