using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using TapChain.Core;

namespace TapChain.App
{
    internal sealed class SwipeModeSession : IModeSession
    {
        private readonly AppHost _host;
        private readonly WinMouseDriver _driver = new WinMouseDriver();
        private readonly SynchronizationContext _ui;
        private readonly Rectangle _bounds;
        private readonly Rectangle _work;
        private readonly float _scale;
        private readonly int _pad;
        private readonly int _minW;
        private readonly int _minH;

        private readonly SwipeVisualForm _visual;
        private readonly SwipeInteriorForm _interior;
        private readonly List<SwipeHandleForm> _handles = new List<SwipeHandleForm>();
        private readonly CircleButtonForm _mainButton;
        private readonly CircleButtonForm _rerecordButton;
        private readonly SwipeParamChipForm _intervalChip;
        private readonly SwipeParamChipForm _countChip;
        private readonly SwipeMenuForm _menu;
        private readonly SwipeGestureRecorder _recorder = new SwipeGestureRecorder();
        private readonly System.Windows.Forms.Timer _recordTimer;
        private readonly System.Windows.Forms.Timer _animTimer;
        private readonly Stopwatch _playClock = new Stopwatch();

        private Rectangle _box;
        private SwipePhase _phase = SwipePhase.Idle;
        private SwipeGesture _gesture;
        private SwipeGesture _liveGesture;
        private bool _hintVisible = true;
        private bool _moveArmed;
        private bool _menuOpen;
        private bool _stoppedHard;
        private bool _disposed;
        private double _intervalSec = 1.0;
        private bool _countInfinite = true;
        private int _countCustom = 10;
        private double _playProgressMs;
        private bool _showProgress;
        private long _lastRecordPaintTicks;

        private Point _resizeStart;
        private Rectangle _resizeBox;
        private bool _resizing;
        private Point _moveStart;
        private Rectangle _moveStartBox;
        private bool _moving;

        private int _runGeneration;
        private CancellationTokenSource _cts;

        public ModeKind Kind { get { return ModeKind.Swipe; } }
        public bool IsRunning { get { return _phase == SwipePhase.Playing || _phase == SwipePhase.Recording; } }

        public SwipeModeSession(AppHost host)
        {
            _host = host;
            _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            _bounds = Screen.PrimaryScreen.Bounds;
            _work = Screen.PrimaryScreen.WorkingArea;
            _scale = PrimaryScale();
            _pad = (int)Math.Round(30 * _scale);
            _minW = (int)Math.Round(220 * _scale);
            _minH = (int)Math.Round(160 * _scale);

            int w = Math.Max(_minW, (int)Math.Round(_work.Width * 0.40));
            int h = Math.Max(_minH, (int)Math.Round(_work.Height * 0.30));
            w = Math.Min(w, _work.Width - (int)Math.Round(16 * _scale));
            h = Math.Min(h, _work.Height - (int)Math.Round(16 * _scale));
            _box = new Rectangle(_work.Left + (_work.Width - w) / 2, _work.Top + (_work.Height - h) / 2, w, h);

            _visual = new SwipeVisualForm();
            _visual.ShowLayer();

            _interior = new SwipeInteriorForm();
            _interior.ShowLayer();
            _interior.MovePressed = OnMovePressed;
            _interior.MoveDragged = OnMoveDragged;
            _interior.MoveReleased = OnMoveReleased;
            _interior.RecordPressed = OnRecordPressed;
            _interior.RecordDragged = OnRecordDragged;
            _interior.RecordReleased = OnRecordReleased;

            SwipeHandleKind[] kinds = { SwipeHandleKind.NW, SwipeHandleKind.N, SwipeHandleKind.NE, SwipeHandleKind.E, SwipeHandleKind.SE, SwipeHandleKind.S, SwipeHandleKind.SW, SwipeHandleKind.W };
            for (int i = 0; i < kinds.Length; i++)
            {
                SwipeHandleForm handle = new SwipeHandleForm(kinds[i]);
                handle.ShowLayer();
                handle.Pressed = OnHandlePressed;
                handle.Dragged = OnHandleDragged;
                handle.Released = OnHandleReleased;
                handle.LongPressed = OnHandleLongPressed;
                _handles.Add(handle);
            }

            _mainButton = new CircleButtonForm(IconKind.Play, 52f);
            _mainButton.ShowLayer();
            _mainButton.Clicked = OnMainButtonClick;

            _rerecordButton = new CircleButtonForm(IconKind.Rerecord, 42f);
            _rerecordButton.ShowLayer();
            _rerecordButton.HideLayer();
            _rerecordButton.Clicked = OnRerecordClick;

            _intervalChip = new SwipeParamChipForm(IconKind.Interval, 88f, 32f);
            _intervalChip.ShowLayer();
            _intervalChip.HideLayer();
            _intervalChip.ClickedAt = EditInterval;

            _countChip = new SwipeParamChipForm(IconKind.Count, 82f, 32f);
            _countChip.ShowLayer();
            _countChip.HideLayer();
            _countChip.ClickedAt = EditCount;

            _menu = new SwipeMenuForm();
            _menu.ShowLayer();
            _menu.HideLayer();
            _menu.CancelRequested = delegate { CloseMenu(); ClearGestureAndExit(); };
            _menu.PauseRequested = delegate { CloseMenu(); if (_phase == SwipePhase.Playing) StopPlayback(false); };
            _menu.MoveRequested = delegate { CloseMenu(); _moveArmed = true; RefreshState(); };
            _menu.DismissRequested = CloseMenu;

            _recordTimer = new System.Windows.Forms.Timer { Interval = 35 };
            _recordTimer.Tick += delegate
            {
                if (_phase == SwipePhase.Recording && _recorder.IsDrawing && _recorder.ElapsedMs >= SwipeGestureRecorder.MaxRecordMs) FinishRecording();
            };
            _animTimer = new System.Windows.Forms.Timer { Interval = 33 };
            _animTimer.Tick += delegate
            {
                if (_phase != SwipePhase.Playing || _gesture == null) return;
                double cycle = Math.Max(1.0, _gesture.DurationMs + _intervalSec * 1000.0);
                _playProgressMs = _playClock.Elapsed.TotalMilliseconds % cycle;
                _showProgress = _playProgressMs <= _gesture.DurationMs + 60;
                UpdateVisualOnly();
            };

            RefreshState();
            _host.Bar.SetState(RunUiState.Ready, _host.HotkeyRegistered);
            _host.Bar.BringToTop();
            _host.RefreshTray();
        }

        private static float PrimaryScale()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) return Math.Max(0.75f, g.DpiX / 96f);
        }

        private SwipeBox CoreBox(Rectangle r)
        {
            return new SwipeBox(r.X, r.Y, r.Width, r.Height);
        }

        private SwipeInteriorMode InteriorMode()
        {
            if (_menuOpen || _phase == SwipePhase.Playing) return SwipeInteriorMode.None;
            if (_phase == SwipePhase.Recording) return SwipeInteriorMode.Recording;
            if (_phase == SwipePhase.Ready || _moveArmed) return SwipeInteriorMode.Move;
            return SwipeInteriorMode.None;
        }

        private void RefreshState()
        {
            if (_disposed) return;
            bool menu = _menuOpen;
            bool playing = _phase == SwipePhase.Playing;
            bool recording = _phase == SwipePhase.Recording;
            bool ready = _phase == SwipePhase.Ready;
            bool idle = _phase == SwipePhase.Idle;

            bool handlesEnabled = !menu && !playing && !recording;
            for (int i = 0; i < _handles.Count; i++)
            {
                _handles[i].ClickThrough = !handlesEnabled;
                _handles[i].Cursor = _handles[i].Kind == SwipeHandleKind.NW || _handles[i].Kind == SwipeHandleKind.SE ? Cursors.SizeNWSE
                    : _handles[i].Kind == SwipeHandleKind.NE || _handles[i].Kind == SwipeHandleKind.SW ? Cursors.SizeNESW
                    : _handles[i].Kind == SwipeHandleKind.N || _handles[i].Kind == SwipeHandleKind.S ? Cursors.SizeNS : Cursors.SizeWE;
            }

            bool mainVisible = (idle || ready) && !playing && !recording;
            _mainButton.ClickThrough = !(mainVisible && !menu);
            _mainButton.Icon = playing ? IconKind.Pause : IconKind.Play;
            if (mainVisible) _mainButton.ShowLayer(); else _mainButton.HideLayer();

            bool rerecordVisible = ready && !menu;
            _rerecordButton.ClickThrough = !rerecordVisible;
            if (rerecordVisible) _rerecordButton.ShowLayer(); else _rerecordButton.HideLayer();

            bool chipsVisible = ready && !menu;
            _intervalChip.ClickThrough = !chipsVisible;
            _countChip.ClickThrough = !chipsVisible;
            if (chipsVisible)
            {
                _intervalChip.ShowLayer();
                _countChip.ShowLayer();
            }
            else
            {
                _intervalChip.HideLayer();
                _countChip.HideLayer();
            }

            _intervalChip.SetText(Validation.FormatSeconds(_intervalSec));
            _countChip.SetText(_countInfinite ? "∞" : _countCustom.ToString());

            LayoutControls();
            if (_host.Bar.Visible) _host.Bar.BringToTop();
        }

        private void LayoutControls()
        {
            float s = _scale;
            SwipeBox coreBox = CoreBox(_box);
            _visual.Configure(_box, _pad, _phase, _gesture, _liveGesture, _playProgressMs, _showProgress, _hintVisible, _moveArmed, _stoppedHard);

            _interior.Place(_box, InteriorMode());

            int corner = (int)Math.Round(28 * s);
            int thick = (int)Math.Round(22 * s);
            Rectangle x = _box;
            _handles[0].Place(new Rectangle(x.Left, x.Top, corner, corner));
            _handles[1].Place(new Rectangle(x.Left + corner, x.Top, Math.Max(1, x.Width - corner * 2), thick));
            _handles[2].Place(new Rectangle(x.Right - corner, x.Top, corner, corner));
            _handles[3].Place(new Rectangle(x.Right - thick, x.Top + corner, thick, Math.Max(1, x.Height - corner * 2)));
            _handles[4].Place(new Rectangle(x.Right - corner, x.Bottom - corner, corner, corner));
            _handles[5].Place(new Rectangle(x.Left + corner, x.Bottom - thick, Math.Max(1, x.Width - corner * 2), thick));
            _handles[6].Place(new Rectangle(x.Left, x.Bottom - corner, corner, corner));
            _handles[7].Place(new Rectangle(x.Left, x.Top + corner, thick, Math.Max(1, x.Height - corner * 2)));

            int inset = (int)Math.Round(14 * s);
            int mbx = x.Right - inset - _mainButton.Diameter / 2;
            int mby = x.Bottom - inset - _mainButton.Diameter / 2;
            _mainButton.PlaceCenter(mbx, mby);
            int rbx = mbx - _mainButton.Diameter / 2 - (int)Math.Round(8 * s) - _rerecordButton.Diameter / 2;
            _rerecordButton.PlaceCenter(rbx, mby);
            _intervalChip.Place(x.Left + inset, x.Top + inset);
            _countChip.Place(_intervalChip.Left + _intervalChip.Width + (int)Math.Round(8 * s), x.Top + inset);
        }

        private void UpdateVisualOnly()
        {
            _visual.Configure(_box, _pad, _phase, _gesture, _liveGesture, _playProgressMs, _showProgress, _hintVisible, _moveArmed, _stoppedHard);
        }

        private void OnMainButtonClick()
        {
            if (_phase == SwipePhase.Idle) ArmRecording();
            else if (_phase == SwipePhase.Ready) StartPlayback();
        }

        private void ArmRecording()
        {
            CancelCurrentRun();
            CloseMenu();
            _hintVisible = false;
            _gesture = null;
            _liveGesture = null;
            _recorder.Cancel();
            _phase = SwipePhase.Recording;
            _stoppedHard = false;
            _moveArmed = false;
            RefreshState();
            _host.Bar.SetState(RunUiState.Recording, _host.HotkeyRegistered);
            _host.RefreshTray();
        }

        private void OnRecordPressed(Point screenPoint)
        {
            if (_phase != SwipePhase.Recording || _recorder.IsDrawing) return;
            _recorder.Begin(CoreBox(_box));
            _recorder.AddAbsolutePoint(screenPoint.X, screenPoint.Y);
            _liveGesture = _recorder.CurrentSnapshot();
            _lastRecordPaintTicks = Stopwatch.GetTimestamp();
            _recordTimer.Start();
            UpdateVisualOnly();
        }

        private void OnRecordDragged(Point screenPoint)
        {
            if (_phase != SwipePhase.Recording || !_recorder.IsDrawing) return;
            bool added = _recorder.AddAbsolutePoint(screenPoint.X, screenPoint.Y);
            if (!added) return;
            long now = Stopwatch.GetTimestamp();
            if ((now - _lastRecordPaintTicks) * 1000.0 / Stopwatch.Frequency >= 18.0)
            {
                _lastRecordPaintTicks = now;
                _liveGesture = _recorder.CurrentSnapshot();
                UpdateVisualOnly();
            }
        }

        private void OnRecordReleased(Point screenPoint)
        {
            if (_phase != SwipePhase.Recording || !_recorder.IsDrawing) return;
            _recorder.AddAbsolutePoint(screenPoint.X, screenPoint.Y);
            FinishRecording();
        }

        private void FinishRecording()
        {
            _recordTimer.Stop();
            _interior.ReleaseCaptureSafe();
            _liveGesture = null;
            SwipeGesture g = _recorder.Finish();
            if (g == null)
            {
                _gesture = null;
                _phase = SwipePhase.Idle;
            }
            else
            {
                _gesture = g;
                _phase = SwipePhase.Ready;
            }
            RefreshState();
            _host.Bar.SetState(RunUiState.Ready, _host.HotkeyRegistered);
            _host.RefreshTray();
        }

        private void OnRerecordClick()
        {
            if (_phase != SwipePhase.Ready) return;
            CancelCurrentRun();
            _gesture = null;
            _hintVisible = false;
            _phase = SwipePhase.Idle;
            RefreshState();
            _host.Bar.SetState(RunUiState.Ready, _host.HotkeyRegistered);
            _host.RefreshTray();
        }

        private void StartPlayback()
        {
            if (_phase != SwipePhase.Ready || _gesture == null) return;
            SwipeRunConfig config = new SwipeRunConfig
            {
                Gesture = _gesture.Clone(),
                Box = CoreBox(_box),
                IntervalSeconds = _intervalSec,
                TotalRounds = _countInfinite ? (int?)null : _countCustom
            };
            try { Validation.ValidateSwipeConfig(config); }
            catch { return; }

            CloseMenu();
            _moveArmed = false;
            _phase = SwipePhase.Playing;
            _stoppedHard = false;
            _playProgressMs = 0;
            _showProgress = true;
            _playClock.Restart();
            _animTimer.Start();

            int gen = ++_runGeneration;
            CancellationTokenSource localCts = new CancellationTokenSource();
            _cts = localCts;
            RefreshState();
            _host.Bar.SetState(RunUiState.Running, _host.HotkeyRegistered);
            _host.RefreshTray();

            Task.Run(async delegate
            {
                RunOutcome outcome = null;
                Exception error = null;
                try
                {
                    outcome = await SwipeScheduler.RunAsync(config, _driver, null, null, localCts.Token).ConfigureAwait(false);
                }
                catch (Exception ex) { error = ex; }
                finally { try { localCts.Dispose(); } catch { } }
                _ui.Post(delegate
                {
                    if (ReferenceEquals(_cts, localCts)) _cts = null;
                    if (_disposed || gen != _runGeneration) return;
                    if (error != null)
                    {
                        OnPlayError(error);
                        return;
                    }
                    _animTimer.Stop();
                    _showProgress = false;
                    if (_phase == SwipePhase.Playing) _phase = SwipePhase.Ready;
                    RefreshState();
                    _host.Bar.SetState(outcome != null && outcome.Status == RunStatus.Completed ? RunUiState.Completed : RunUiState.Paused, _host.HotkeyRegistered);
                    _host.RefreshTray();
                }, null);
            });
        }

        private void CancelCurrentRun()
        {
            _runGeneration++;
            CancellationTokenSource cts = _cts;
            _cts = null;
            if (cts != null)
            {
                try { cts.Cancel(); } catch { }
            }
            _animTimer.Stop();
            _showProgress = false;
        }

        private void StopPlayback(bool hard)
        {
            if (_phase == SwipePhase.Playing)
            {
                CancelCurrentRun();
                _phase = SwipePhase.Ready;
                _playProgressMs = 0;
            }
            else if (_phase == SwipePhase.Recording)
            {
                _recordTimer.Stop();
                _recorder.Cancel();
                _interior.ReleaseCaptureSafe();
                _liveGesture = null;
                _gesture = null;
                _phase = SwipePhase.Idle;
            }
            _stoppedHard = hard;
            RefreshState();
            _host.Bar.SetState(hard ? RunUiState.Emergency : RunUiState.Paused, _host.HotkeyRegistered);
            _host.RefreshTray();
        }

        private void OnPlayError(Exception error)
        {
            _animTimer.Stop();
            _showProgress = false;
            if (_phase == SwipePhase.Playing) _phase = SwipePhase.Ready;
            RefreshState();
            _host.Bar.SetState(RunUiState.Paused, _host.HotkeyRegistered);
            _host.RefreshTray();
            MessageBox.Show(
                Texts.T("模拟滑动被系统拒绝，已停止并松开鼠标左键。请确认目标是普通权限窗口。\r\n", "Simulated drag was rejected. Stopped and released the left mouse button. Check that the target is a standard-permission window.\r\n") + error.Message,
                "TapChain", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private void OnMovePressed(Point screenPoint)
        {
            if (_phase == SwipePhase.Playing || _phase == SwipePhase.Recording || _menuOpen) return;
            if (_phase != SwipePhase.Ready && !_moveArmed) return;
            _moveStart = screenPoint;
            _moveStartBox = _box;
            _moving = true;
        }

        private void OnMoveDragged(Point screenPoint)
        {
            if (!_moving) return;
            int dx = screenPoint.X - _moveStart.X;
            int dy = screenPoint.Y - _moveStart.Y;
            int margin = (int)Math.Round(8 * _scale);
            int nx = Math.Max(_work.Left + margin, Math.Min(_work.Right - _moveStartBox.Width - margin, _moveStartBox.X + dx));
            int ny = Math.Max(_work.Top + margin, Math.Min(_work.Bottom - _moveStartBox.Height - margin, _moveStartBox.Y + dy));
            if (nx == _box.X && ny == _box.Y) return;
            _box = new Rectangle(nx, ny, _moveStartBox.Width, _moveStartBox.Height);
            LayoutControls();
        }

        private void OnMoveReleased(Point screenPoint)
        {
            if (!_moving) return;
            _moving = false;
            if (_moveArmed)
            {
                _moveArmed = false;
                RefreshState();
            }
        }

        private void OnHandlePressed(SwipeHandleForm handle, Point screenPoint)
        {
            if (_phase == SwipePhase.Playing || _phase == SwipePhase.Recording || _menuOpen) return;
            _resizeStart = screenPoint;
            _resizeBox = _box;
            _resizing = false;
        }

        private void OnHandleDragged(SwipeHandleForm handle, Point screenPoint)
        {
            if (_phase == SwipePhase.Playing || _phase == SwipePhase.Recording || _menuOpen) return;
            if (!_resizing)
            {
                if (_resizeBox.Width <= 0) _resizeBox = _box;
                _resizing = true;
            }
            ApplyResize(handle.Kind, _resizeBox, screenPoint.X - _resizeStart.X, screenPoint.Y - _resizeStart.Y);
        }

        private void OnHandleReleased(SwipeHandleForm handle, Point screenPoint)
        {
            _resizing = false;
        }

        private void OnHandleLongPressed(SwipeHandleForm handle, Point screenPoint)
        {
            if (_phase == SwipePhase.Playing || _phase == SwipePhase.Recording || _menuOpen) return;
            OpenMenu(screenPoint);
        }

        private void ApplyResize(SwipeHandleKind kind, Rectangle b, int dx, int dy)
        {
            int margin = (int)Math.Round(8 * _scale);
            int maxW = Math.Max(_minW, _work.Width - margin * 2);
            int maxH = Math.Max(_minH, _work.Height - margin * 2);
            int L = b.Left, T = b.Top, W = b.Width, H = b.Height;
            bool west = kind == SwipeHandleKind.W || kind == SwipeHandleKind.NW || kind == SwipeHandleKind.SW;
            bool east = kind == SwipeHandleKind.E || kind == SwipeHandleKind.NE || kind == SwipeHandleKind.SE;
            bool north = kind == SwipeHandleKind.N || kind == SwipeHandleKind.NW || kind == SwipeHandleKind.NE;
            bool south = kind == SwipeHandleKind.S || kind == SwipeHandleKind.SW || kind == SwipeHandleKind.SE;
            if (east) W = Math.Max(_minW, Math.Min(maxW, b.Width + dx));
            if (west)
            {
                W = Math.Max(_minW, Math.Min(maxW, b.Width - dx));
                L = b.X + b.Width - W;
            }
            if (south) H = Math.Max(_minH, Math.Min(maxH, b.Height + dy));
            if (north)
            {
                H = Math.Max(_minH, Math.Min(maxH, b.Height - dy));
                T = b.Y + b.Height - H;
            }
            L = Math.Max(_work.Left + margin, Math.Min(_work.Right - margin - W, L));
            T = Math.Max(_work.Top + margin, Math.Min(_work.Bottom - margin - H, T));
            Rectangle next = new Rectangle(L, T, W, H);
            if (next == _box) return;
            _box = next;
            LayoutControls();
        }

        private void OpenMenu(Point screenPoint)
        {
            _menuOpen = true;
            _menu.ShowAt(screenPoint, _work);
            RefreshState();
            _host.Bar.BringToTop();
        }

        private void CloseMenu()
        {
            if (!_menuOpen) return;
            _menuOpen = false;
            _menu.CloseFromSession();
            RefreshState();
        }

        private void EditInterval(Point screenPoint)
        {
            if (_phase != SwipePhase.Ready) return;
            double parsed;
            string normalized = ValueEditorForm.Edit(screenPoint, Validation.FormatSeconds(_intervalSec), delegate(string text)
            {
                double v;
                return Validation.TryParseSwipeInterval(text, out v) ? Validation.FormatSeconds(v) : null;
            });
            if (normalized != null && Validation.TryParseSwipeInterval(normalized, out parsed))
            {
                _intervalSec = parsed;
                _intervalChip.SetText(Validation.FormatSeconds(parsed));
            }
        }

        private void EditCount(Point screenPoint)
        {
            if (_phase != SwipePhase.Ready) return;
            string initial = _countInfinite ? "10" : _countCustom.ToString();
            string result = ValueEditorForm.Edit(screenPoint, initial, delegate(string text)
            {
                string t = (text ?? string.Empty).Trim();
                if (t.Length == 0 || t == "∞") return string.Empty;
                int n;
                return Validation.TryParseCount(t, out n) ? n.ToString() : null;
            });
            if (result != null)
            {
                if (result.Length == 0) _countInfinite = true;
                else
                {
                    int n;
                    if (Validation.TryParseCount(result, out n))
                    {
                        _countInfinite = false;
                        _countCustom = n;
                    }
                }
                _countChip.SetText(_countInfinite ? "∞" : _countCustom.ToString());
            }
        }

        private void ClearGestureAndExit()
        {
            CancelCurrentRun();
            CloseMenu();
            _gesture = null;
            CloseToHome();
        }

        private void CloseToHome()
        {
            if (_disposed) return;
            CancelCurrentRun();
            Dispose();
            _host.OnSessionClosed(this);
        }

        public void HandleBarPause()
        {
            if (_phase == SwipePhase.Playing || _phase == SwipePhase.Recording) StopPlayback(false);
        }

        public void HandleBarEmergency()
        {
            if (_disposed) return;
            CloseMenu();
            if (_phase == SwipePhase.Playing || _phase == SwipePhase.Recording) StopPlayback(true);
            else
            {
                _stoppedHard = true;
                RefreshState();
                _host.Bar.SetState(RunUiState.Emergency, _host.HotkeyRegistered);
            }
            _host.RefreshTray();
        }

        public void HandleBarClose()
        {
            CloseToHome();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            CancelCurrentRun();
            _recordTimer.Stop();
            _recordTimer.Dispose();
            _animTimer.Dispose();
            _recorder.Cancel();
            _visual.Dispose();
            _interior.Dispose();
            for (int i = 0; i < _handles.Count; i++) _handles[i].Dispose();
            _handles.Clear();
            _mainButton.Dispose();
            _rerecordButton.Dispose();
            _intervalChip.Dispose();
            _countChip.Dispose();
            _menu.Dispose();
            WinMouseDriver.ReleaseLeftButton();
        }
    }
}
