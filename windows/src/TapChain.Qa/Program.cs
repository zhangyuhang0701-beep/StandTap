using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;

namespace TapChain.Qa
{
    internal static class Program
    {
        [StructLayout(LayoutKind.Sequential)] private struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }        [StructLayout(LayoutKind.Sequential)] private struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public UIntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public UIntPtr extra; }
        [StructLayout(LayoutKind.Explicit)] private struct INPUTUNION { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
        [StructLayout(LayoutKind.Sequential)] private struct INPUT { public uint type; public INPUTUNION u; }

        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] private static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int cmd);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool attach);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder sb, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hWnd, out RECT r);
        [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hWnd, ref POINT p);

        private static int Main(string[] args)
        {
            SetProcessDPIAware();
            if (args.Length == 0) { Console.WriteLine("no command"); return 2; }
            try
            {
                string cmd = args[0].ToLowerInvariant();
                if (cmd == "info") return Info(args.Length > 1 ? int.Parse(args[1]) : 0);
                if (cmd == "client") { ClientInfo((IntPtr)long.Parse(args[1])); return 0; }
                if (cmd == "screenshotclient") { ScreenshotClient((IntPtr)long.Parse(args[1]), args[2]); return 0; }
                if (cmd == "foreground") return Foreground(args.Length > 1 ? int.Parse(args[1]) : 0);
                if (cmd == "topmost") { SetWindowPos((IntPtr)long.Parse(args[1]), new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0040); Console.WriteLine("topmost"); return 0; }
                if (cmd == "minimizeall") { MinimizeOthers(); return 0; }
                if (cmd == "click") { Click(int.Parse(args[1]), int.Parse(args[2])); return 0; }
                if (cmd == "move") { MoveTo(int.Parse(args[1]), int.Parse(args[2])); return 0; }
                if (cmd == "drag") { Drag(int.Parse(args[1]), int.Parse(args[2]), int.Parse(args[3]), int.Parse(args[4]), int.Parse(args[5]), int.Parse(args[6]), args.Length > 7 ? double.Parse(args[7], CultureInfo.InvariantCulture) : 0); return 0; }
                if (cmd == "type") { TypeText(args[1]); return 0; }
                if (cmd == "key") { SendVk((ushort)Enum.Parse(typeof(Vk), args[1], true)); return 0; }
                if (cmd == "hotkey") { Hotkey(); return 0; }
                if (cmd == "selectall") { SelectAll(); return 0; }
                if (cmd == "paste") { Paste(); return 0; }
                if (cmd == "screenshot") { Screenshot(args); return 0; }
                if (cmd == "cursor") { POINT p; GetCursorPos(out p); Console.WriteLine(p.X + "," + p.Y); return 0; }
                Console.WriteLine("unknown command"); return 2;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }

        private enum Vk : ushort { Enter = 0x0D, Esc = 0x1B, Tab = 0x09, Back = 0x08, Delete = 0x2E, Home = 0x24, End = 0x23, F5 = 0x74, T = 0x54, Control = 0x11, Menu = 0x12, A = 0x41, V = 0x56 }

        private static int Info(int pid)
        {
            Process[] ps = pid > 0 ? new[] { Process.GetProcessById(pid) } : Process.GetProcessesByName("TapChain");
            foreach (Process p in ps)
            {
                IntPtr h = p.MainWindowHandle;
                RECT r; GetWindowRect(h, out r);
                var sb = new System.Text.StringBuilder(512); GetWindowText(h, sb, 512);
                Console.WriteLine("pid=" + p.Id + " hwnd=" + h + " visible=" + IsWindowVisible(h) + " rect=" + r.L + "," + r.T + "," + r.R + "," + r.B + " title=" + sb);
            }
            return 0;
        }

        private static void ClientInfo(IntPtr hwnd)
        {
            RECT r; GetClientRect(hwnd, out r);
            POINT p = new POINT(); ClientToScreen(hwnd, ref p);
            Console.WriteLine("origin=" + p.X + "," + p.Y + " size=" + (r.R - r.L) + "x" + (r.B - r.T));
        }

        private static void ScreenshotClient(IntPtr hwnd, string path)
        {
            RECT r; GetClientRect(hwnd, out r);
            POINT p = new POINT(); ClientToScreen(hwnd, ref p);
            int w = r.R - r.L, h = r.B - r.T;
            using (Bitmap bmp = new Bitmap(Math.Max(1, w), Math.Max(1, h), PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(p.X, p.Y, 0, 0, new Size(w, h), CopyPixelOperation.SourceCopy);
                bmp.Save(path, ImageFormat.Png);
            }
            Console.WriteLine("saved-client " + path + " origin=" + p.X + "," + p.Y + " " + w + "x" + h);
        }

        private static int Foreground(int pid)
        {
            Process p = pid > 0 ? Process.GetProcessById(pid) : Process.GetProcessesByName("TapChain")[0];
            IntPtr h = p.MainWindowHandle;
            ShowWindow(h, 9);
            ShowWindow(h, 5);
            uint fgPid;
            uint fgThread = GetWindowThreadProcessId(GetForegroundWindow(), out fgPid);
            uint cur = GetCurrentThreadId();
            AttachThreadInput(cur, fgThread, true);
            BringWindowToTop(h);
            SetForegroundWindow(h);
            Thread.Sleep(120);
            AttachThreadInput(cur, fgThread, false);
            RECT r; GetWindowRect(h, out r);
            Console.WriteLine("foreground hwnd=" + h + " rect=" + r.L + "," + r.T + "," + r.R + "," + r.B + " isForeground=" + (GetForegroundWindow() == h));
            return 0;
        }

        private static void MoveTo(int x, int y)
        {
            SetCursorPos(x, y);
            Thread.Sleep(25);
        }

        private static INPUT Mouse(uint flags, int dx, int dy)
        {
            return new INPUT { type = 0, u = new INPUTUNION { mi = new MOUSEINPUT { dx = dx, dy = dy, dwFlags = flags } } };
        }

        private static void SendMouse(uint flags) { SendInput(1, new[] { Mouse(flags, 0, 0) }, Marshal.SizeOf(typeof(INPUT))); }

        private static void Click(int x, int y)
        {
            MoveTo(x, y);
            SendMouse(0x0002);
            Thread.Sleep(20);
            SendMouse(0x0004);
            Thread.Sleep(60);
        }

        private static void Drag(int x1, int y1, int x2, int y2, int durationMs, int steps, double bend)
        {
            MoveTo(x1, y1);
            SendMouse(0x0002);
            try
            {
                steps = Math.Max(2, steps);
                double dx = x2 - x1, dy = y2 - y1;
                double len = Math.Max(1, Math.Sqrt(dx * dx + dy * dy));
                double nx = -dy / len, ny = dx / len;
                Stopwatch sw = Stopwatch.StartNew();
                for (int i = 1; i <= steps; i++)
                {
                    double u = i / (double)steps;
                    double target = durationMs * u;
                    while (sw.Elapsed.TotalMilliseconds < target) Thread.Sleep(1);
                    double off = bend * Math.Sin(Math.PI * u);
                    int px = (int)Math.Round(x1 + dx * u + nx * off);
                    int py = (int)Math.Round(y1 + dy * u + ny * off);
                    SetCursorPos(px, py);
                }
                Thread.Sleep(20);
            }
            finally { SendMouse(0x0004); }
            Thread.Sleep(40);
        }

        private static void SendVk(ushort vk)
        {
            INPUT down = new INPUT { type = 1, u = new INPUTUNION { ki = new KEYBDINPUT { wVk = vk, wScan = 0, dwFlags = 0 } } };
            INPUT up = new INPUT { type = 1, u = new INPUTUNION { ki = new KEYBDINPUT { wVk = vk, wScan = 0, dwFlags = 2 } } };
            SendInput(1, new[] { down }, Marshal.SizeOf(typeof(INPUT)));
            Thread.Sleep(25);
            SendInput(1, new[] { up }, Marshal.SizeOf(typeof(INPUT)));
            Thread.Sleep(45);
        }

        private static void TypeText(string text)
        {
            foreach (char ch in text)
            {
                INPUT down = new INPUT { type = 1, u = new INPUTUNION { ki = new KEYBDINPUT { wVk = 0, wScan = ch, dwFlags = 4 } } };
                INPUT up = new INPUT { type = 1, u = new INPUTUNION { ki = new KEYBDINPUT { wVk = 0, wScan = ch, dwFlags = 6 } } };
                SendInput(1, new[] { down }, Marshal.SizeOf(typeof(INPUT)));
                SendInput(1, new[] { up }, Marshal.SizeOf(typeof(INPUT)));
                Thread.Sleep(25);
            }
        }

        private static void Hotkey()
        {
            INPUT[] seq =
            {
                new INPUT { type = 1, u = new INPUTUNION { ki = new KEYBDINPUT { wVk = 0x11 } } },
                new INPUT { type = 1, u = new INPUTUNION { ki = new KEYBDINPUT { wVk = 0x12 } } },
                new INPUT { type = 1, u = new INPUTUNION { ki = new KEYBDINPUT { wVk = 0x54 } } },
                new INPUT { type = 1, u = new INPUTUNION { ki = new KEYBDINPUT { wVk = 0x54, dwFlags = 2 } } },
                new INPUT { type = 1, u = new INPUTUNION { ki = new KEYBDINPUT { wVk = 0x12, dwFlags = 2 } } },
                new INPUT { type = 1, u = new INPUTUNION { ki = new KEYBDINPUT { wVk = 0x11, dwFlags = 2 } } }
            };
            SendInput((uint)seq.Length, seq, Marshal.SizeOf(typeof(INPUT)));
            Thread.Sleep(80);
        }

        private static void MinimizeOthers()
        {
            EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (!IsWindowVisible(h)) return true;
                var sb = new System.Text.StringBuilder(256);
                GetWindowText(h, sb, 256);
                if (sb.Length == 0) return true;
                uint pid; GetWindowThreadProcessId(h, out pid);
                try
                {
                    Process p = Process.GetProcessById((int)pid);
                    if (string.Equals(p.ProcessName, "TapChain", StringComparison.OrdinalIgnoreCase)) return true;
                }
                catch { return true; }
                ShowWindow(h, 6);
                return true;
            }, IntPtr.Zero);
            Console.WriteLine("minimized");
        }

        private static void SelectAll()
        {
            INPUT[] seq =
            {
                new INPUT { type = 1, u = new INPUTUNION { ki = new KEYBDINPUT { wVk = 0x11 } } },
                new INPUT { type = 1, u = new INPUTUNION { ki = new KEYBDINPUT { wVk = 0x41 } } },
                new INPUT { type = 1, u = new INPUTUNION { ki = new KEYBDINPUT { wVk = 0x41, dwFlags = 2 } } },
                new INPUT { type = 1, u = new INPUTUNION { ki = new KEYBDINPUT { wVk = 0x11, dwFlags = 2 } } }
            };
            SendInput((uint)seq.Length, seq, Marshal.SizeOf(typeof(INPUT)));
            Thread.Sleep(80);
        }

        private static void Paste()
        {
            INPUT[] seq =
            {
                new INPUT { type = 1, u = new INPUTUNION { ki = new KEYBDINPUT { wVk = 0x11 } } },
                new INPUT { type = 1, u = new INPUTUNION { ki = new KEYBDINPUT { wVk = 0x56 } } },
                new INPUT { type = 1, u = new INPUTUNION { ki = new KEYBDINPUT { wVk = 0x56, dwFlags = 2 } } },
                new INPUT { type = 1, u = new INPUTUNION { ki = new KEYBDINPUT { wVk = 0x11, dwFlags = 2 } } }
            };
            SendInput((uint)seq.Length, seq, Marshal.SizeOf(typeof(INPUT)));
            Thread.Sleep(80);
        }

        private static void Screenshot(string[] args)
        {
            string path = args[1];
            int x = 0, y = 0, w = GetSystemMetrics(0), h = GetSystemMetrics(1);
            if (args.Length >= 6)
            {
                x = int.Parse(args[2]); y = int.Parse(args[3]); w = int.Parse(args[4]); h = int.Parse(args[5]);
            }
            else if (args.Length >= 3 && args[2] == "window")
            {
                IntPtr hwnd = (IntPtr)long.Parse(args[3]);
                RECT r; GetWindowRect(hwnd, out r);
                x = r.L; y = r.T; w = r.R - r.L; h = r.B - r.T;
            }
            using (Bitmap bmp = new Bitmap(Math.Max(1, w), Math.Max(1, h), PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(x, y, 0, 0, new Size(w, h), CopyPixelOperation.SourceCopy);
                bmp.Save(path, ImageFormat.Png);
            }
            Console.WriteLine("saved " + path + " " + w + "x" + h);
        }

        [DllImport("user32.dll")] private static extern int GetSystemMetrics(int n);
    }
}
