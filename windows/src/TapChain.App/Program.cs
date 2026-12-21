using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace TapChain.App
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
            {
                WinMouseDriver.ReleaseLeftButton();
                MessageBox.Show(Texts.T("TapChain 遇到错误并已停止输入：\r\n", "TapChain hit an error and stopped input:\r\n") + e.Exception.Message,
                    "TapChain", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };

            AppSettings settings = AppSettings.Load();
            Texts.Mode = settings.Language;

            bool testPad = false;
            bool bgTestA = false;
            bool bgTestB = false;
            string logPath = null;
            string bgLogPath = null;
            Rectangle? rect = null;
            Rectangle? bgRect = null;
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--testpad", StringComparison.OrdinalIgnoreCase)) testPad = true;
                else if (string.Equals(args[i], "--bgtest-a", StringComparison.OrdinalIgnoreCase)) bgTestA = true;
                else if (string.Equals(args[i], "--bgtest-b", StringComparison.OrdinalIgnoreCase)) bgTestB = true;
                else if (string.Equals(args[i], "--testpad-log", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) logPath = args[++i];
                else if (string.Equals(args[i], "--bgtest-log", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) bgLogPath = args[++i];
                else if (string.Equals(args[i], "--testpad-rect", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    rect = ParseRect(args[++i]);
                }
                else if (string.Equals(args[i], "--bgtest-rect", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    bgRect = ParseRect(args[++i]);
                }
            }

            if (bgTestA || bgTestB)
            {
                Icon bgIcon = LoadIcon();
                if (bgTestA) Application.Run(new BackgroundTargetForm(bgLogPath, bgRect, bgIcon));
                else Application.Run(new BackgroundTextForm(bgLogPath, bgRect, bgIcon));
                return 0;
            }
            if (testPad)
            {
                Icon icon = LoadIcon();
                Application.Run(new TestPadForm(logPath, rect, icon));
                return 0;
            }

            bool created = false;
            Mutex mutex = new Mutex(true, "Local\\TapChain.Windows.SingleInstance", out created);
            if (!created)
            {
                MessageBox.Show(Texts.T("TapChain 已经在运行。请查看任务栏通知区域（系统托盘）中的图标。", "TapChain is already running. Check its icon in the notification area (system tray)."),
                    "TapChain", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 0;
            }
            try
            {
                Application.Run(new AppHost());
            }
            finally
            {
                WinMouseDriver.ReleaseLeftButton();
                try { if (created) mutex.ReleaseMutex(); } catch { }
                mutex.Dispose();
            }
            return 0;
        }

        private static Rectangle? ParseRect(string text)
        {
            string[] p = (text ?? string.Empty).Split(',');
            int x, y, w, h;
            if (p.Length == 4 && int.TryParse(p[0], out x) && int.TryParse(p[1], out y) && int.TryParse(p[2], out w) && int.TryParse(p[3], out h) && w > 0 && h > 0)
                return new Rectangle(x, y, w, h);
            return null;
        }

        private static Icon LoadIcon()
        {
            try
            {
                Icon icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (icon != null) return icon;
            }
            catch { }
            return (Icon)SystemIcons.Application.Clone();
        }
    }
}
