using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using TapChain.Core;

namespace TapChain.App
{
    public sealed class WinMouseDriver : IInputDriver
    {
        private static readonly int InputSize = Marshal.SizeOf(typeof(Native.INPUT));
        private static int _heldButton;

        public void Click(int x, int y, CancellationToken cancellationToken)
        {
            // Click mode uses UI Automation background control patterns. There is
            // intentionally no cursor-moving click implementation here, so it
            // cannot be used as a fallback that steals the user's mouse.
            throw new InvalidOperationException("点击模式仅使用 Windows UI Automation 后台控件操作，不使用鼠标模拟。");
        }

        public void Drag(SwipeBox box, SwipeGesture gesture, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (gesture == null || gesture.Samples == null || gesture.Samples.Count < 2) return;
            int duration = Math.Max(30, Math.Min(10000, gesture.DurationMs));
            FloatPoint start = gesture.SampleAt(box, 0);
            SendAbsoluteMove((int)Math.Round(start.X), (int)Math.Round(start.Y));
            Thread.Sleep(10);
            cancellationToken.ThrowIfCancellationRequested();

            bool down = false;
            try
            {
                SendButton(Native.MOUSEEVENTF_LEFTDOWN, true);
                down = true;
                Interlocked.Exchange(ref _heldButton, 1);
                System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
                int nextMoveMs = 8;
                FloatPoint last = start;
                while (!cancellationToken.IsCancellationRequested)
                {
                    double elapsed = clock.Elapsed.TotalMilliseconds;
                    if (elapsed >= duration) break;
                    FloatPoint p = gesture.SampleAt(box, elapsed);
                    int px = (int)Math.Round(p.X), py = (int)Math.Round(p.Y);
                    if (px != (int)Math.Round(last.X) || py != (int)Math.Round(last.Y))
                    {
                        SendAbsoluteMove(px, py);
                        last = p;
                    }
                    int wait = Math.Max(2, nextMoveMs - (int)clock.Elapsed.TotalMilliseconds);
                    nextMoveMs += 8;
                    for (int slept = 0; slept < wait && !cancellationToken.IsCancellationRequested; slept += 3)
                        Thread.Sleep(Math.Min(3, wait - slept));
                }
                if (!cancellationToken.IsCancellationRequested)
                {
                    FloatPoint end = gesture.SampleAt(box, duration);
                    int ex = (int)Math.Round(end.X), ey = (int)Math.Round(end.Y);
                    if (ex != (int)Math.Round(last.X) || ey != (int)Math.Round(last.Y))
                        SendAbsoluteMove(ex, ey);
                    // Give the target one frame to receive the final move before release.
                    Thread.Sleep(12);
                }
            }
            finally
            {
                if (down)
                {
                    SendButton(Native.MOUSEEVENTF_LEFTUP, false);
                    Interlocked.Exchange(ref _heldButton, 0);
                }
            }
            cancellationToken.ThrowIfCancellationRequested();
        }

        public static void ReleaseLeftButton()
        {
            try
            {
                SendButton(Native.MOUSEEVENTF_LEFTUP, false);
            }
            catch
            {
                // Best-effort cleanup on exit. No input is sent again afterwards.
            }
            Interlocked.Exchange(ref _heldButton, 0);
        }

        private static void SendAbsoluteMove(int x, int y)
        {
            int vx = Native.GetSystemMetrics(Native.SM_XVIRTUALSCREEN);
            int vy = Native.GetSystemMetrics(Native.SM_YVIRTUALSCREEN);
            int vw = Math.Max(1, Native.GetSystemMetrics(Native.SM_CXVIRTUALSCREEN));
            int vh = Math.Max(1, Native.GetSystemMetrics(Native.SM_CYVIRTUALSCREEN));
            int nx = (int)Math.Round((x - vx) * 65535.0 / Math.Max(1, vw - 1));
            int ny = (int)Math.Round((y - vy) * 65535.0 / Math.Max(1, vh - 1));
            Native.INPUT input = new Native.INPUT
            {
                type = 0,
                u = new Native.INPUTUNION
                {
                    mi = new Native.MOUSEINPUT
                    {
                        dx = nx,
                        dy = ny,
                        dwFlags = Native.MOUSEEVENTF_MOVE | Native.MOUSEEVENTF_ABSOLUTE | Native.MOUSEEVENTF_VIRTUALDESK
                    }
                }
            };
            Send(input);
        }

        private static void SendButton(uint flag, bool requireSuccess)
        {
            Native.INPUT input = new Native.INPUT
            {
                type = 0,
                u = new Native.INPUTUNION
                {
                    mi = new Native.MOUSEINPUT { dwFlags = flag }
                }
            };
            uint sent = Native.SendInput(1, new[] { input }, InputSize);
            if (sent != 1 && requireSuccess)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows 拒绝了模拟鼠标输入。");
        }

        private static void Send(Native.INPUT input)
        {
            uint sent = Native.SendInput(1, new[] { input }, InputSize);
            if (sent != 1)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows 拒绝了模拟鼠标移动。");
        }
    }
}
