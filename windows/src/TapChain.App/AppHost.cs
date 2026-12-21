using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace TapChain.App
{
    internal sealed class AppHost : ApplicationContext
    {
        private const int HotkeyId = 0x5450;
        private readonly AppSettings _settings;
        private readonly Icon _appIcon;
        private readonly MainForm _main;
        private readonly NotificationBarForm _bar;
        private readonly NotifyIcon _tray;
        private readonly ToolStripMenuItem _openItem;
        private readonly ToolStripMenuItem _pauseItem;
        private readonly ToolStripMenuItem _emergencyItem;
        private readonly ToolStripMenuItem _exitItem;
        private IModeSession _active;
        private bool _hotkeyRegistered;
        private bool _exiting;

        public bool HotkeyRegistered { get { return _hotkeyRegistered; } }
        public NotificationBarForm Bar { get { return _bar; } }

        public AppHost()
        {
            _settings = AppSettings.Load();
            Texts.Mode = _settings.Language;
            _appIcon = LoadAppIcon();
            _main = new MainForm(this, _settings, _appIcon);
            MainForm = _main;

            _bar = new NotificationBarForm(
                delegate { IModeSession s = _active; if (s != null) s.HandleBarPause(); },
                delegate { IModeSession s = _active; if (s != null) s.HandleBarClose(); },
                delegate { IModeSession s = _active; if (s != null) s.HandleBarEmergency(); });
            _bar.PrepareAtDefaultPosition();

            _openItem = new ToolStripMenuItem();
            _pauseItem = new ToolStripMenuItem();
            _emergencyItem = new ToolStripMenuItem();
            _exitItem = new ToolStripMenuItem();
            _openItem.Click += delegate { ReturnHomeFromTray(); };
            _pauseItem.Click += delegate { IModeSession s = _active; if (s != null) s.HandleBarPause(); };
            _emergencyItem.Click += delegate { EmergencyStopFromHotkey(); };
            _exitItem.Click += delegate { ExitApplication(); };

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add(_openItem);
            menu.Items.Add(_pauseItem);
            menu.Items.Add(_emergencyItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(_exitItem);
            _tray = new NotifyIcon
            {
                Icon = _appIcon,
                Visible = true,
                ContextMenuStrip = menu
            };
            _tray.DoubleClick += delegate { ReturnHomeFromTray(); };

            IntPtr handle = _main.Handle;
            _hotkeyRegistered = Native.RegisterHotKey(handle, HotkeyId, Native.MOD_CONTROL | Native.MOD_ALT, (uint)Keys.T);
            _main.FormClosed += delegate { ExitThread(); };
            UpdateTrayText();
            _main.Show();
        }

        private static Icon LoadAppIcon()
        {
            try
            {
                Icon icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (icon != null) return icon;
            }
            catch { }
            return (Icon)SystemIcons.Application.Clone();
        }

        private void UpdateTrayText()
        {
            _openItem.Text = _active == null ? Texts.T("打开 TapChain", "Open TapChain") : Texts.T("返回主页（关闭当前模式）", "Return home (close mode)");
            _pauseItem.Text = Texts.T("暂停当前任务", "Pause current task");
            _emergencyItem.Text = Texts.T("紧急停止 (Ctrl+Alt+T)", "Emergency Stop (Ctrl+Alt+T)");
            _exitItem.Text = Texts.T("退出 TapChain", "Exit TapChain");
            _pauseItem.Enabled = _active != null && _active.IsRunning;
            _emergencyItem.Enabled = _active != null;
            string tip = _active == null ? "TapChain"
                : _active.IsRunning ? Texts.T("TapChain — 任务运行中", "TapChain — running") : Texts.T("TapChain — 已就绪", "TapChain — ready");
            _tray.Text = tip.Length > 60 ? tip.Substring(0, 60) : tip;
        }

        public void RefreshTray()
        {
            UpdateTrayText();
        }

        public void SaveSettings()
        {
            Texts.Mode = _settings.Language;
            _settings.Save();
            _main.RefreshUi();
            UpdateTrayText();
        }

        public void EnterMode(ModeKind kind)
        {
            if (_exiting || _active != null) return;
            TraceLog.Write("enter " + kind);
            _main.Hide();
            try
            {
                IModeSession session = kind == ModeKind.Click ? (IModeSession)new ClickModeSession(this) : new SwipeModeSession(this);
                _active = session;
                _bar.ShowLayer();
                _bar.SetState(RunUiState.Ready, _hotkeyRegistered);
                if (session.Kind == ModeKind.Swipe)
                {
                    // Swipe bootstraps as Idle+Ready in its constructor; state text is still Ready.
                }
                _bar.BringToTop();
                UpdateTrayText();
            }
            catch (Exception ex)
            {
                _active = null;
                try
                {
                    File.AppendAllText(Path.Combine(Path.GetTempPath(), "TapChain-error.log"),
                        DateTime.Now.ToString("O") + " EnterMode failed\r\n" + ex + "\r\n\r\n");
                }
                catch { }
                _bar.HideLayer();
                for (int i = Application.OpenForms.Count - 1; i >= 0; i--)
                {
                    Form f = Application.OpenForms[i];
                    if (f == _main || f == _bar) continue;
                    try { f.Hide(); f.Dispose(); } catch { }
                }
                WinMouseDriver.ReleaseLeftButton();
                _main.ShowHome(true);
                MessageBox.Show(Texts.T("无法打开模式窗口：", "Could not open mode window: ") + ex.Message, "TapChain", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        public void OnSessionClosed(IModeSession session)
        {
            if (!ReferenceEquals(_active, session)) return;
            TraceLog.Write("session closed");
            _active = null;
            _bar.HideLayer();
            if (!_exiting)
            {
                _main.ShowHome(true);
            }
            UpdateTrayText();
        }

        public void EmergencyStopFromHotkey()
        {
            TraceLog.Write("hotkey emergency");
            IModeSession s = _active;
            if (s != null) s.HandleBarEmergency();
        }

        public void OpenTestPad()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = Application.ExecutablePath,
                    Arguments = "--testpad",
                    UseShellExecute = false
                };
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                MessageBox.Show(Texts.T("无法打开测试窗口：", "Could not open test window: ") + ex.Message, "TapChain", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        public void ReturnHomeFromTray()
        {
            IModeSession s = _active;
            if (s != null)
            {
                s.HandleBarClose();
            }
            else if (!_exiting)
            {
                _main.ShowHome(true);
            }
        }

        public void ExitApplication()
        {
            if (_exiting) return;
            _exiting = true;
            IModeSession active = _active;
            _active = null;
            if (active != null)
            {
                try { active.Dispose(); } catch { }
            }
            try { _bar.Dispose(); } catch { }
            if (_hotkeyRegistered)
            {
                try { Native.UnregisterHotKey(_main.Handle, HotkeyId); } catch { }
                _hotkeyRegistered = false;
            }
            try { _tray.Visible = false; _tray.Dispose(); } catch { }
            WinMouseDriver.ReleaseLeftButton();
            try { _main.ForceClose(); } catch { ExitThread(); }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) ExitApplication();
            base.Dispose(disposing);
        }
    }
}
