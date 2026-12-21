using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using TapChain.Core;

namespace TapChain.App
{
    internal enum ModeKind
    {
        Click,
        Swipe
    }

    internal interface IModeSession : IDisposable
    {
        ModeKind Kind { get; }
        bool IsRunning { get; }
        void HandleBarPause();
        void HandleBarClose();
        void HandleBarEmergency();
    }

    internal sealed class ClickModeSession : IModeSession
    {
        private readonly AppHost _host;
        private readonly SynchronizationContext _ui;
        private readonly Rectangle _bounds;
        private readonly Rectangle _work;
        private readonly ClickCanvasForm _canvas;
        private readonly List<ClickItem> _items = new List<ClickItem>();
        private readonly ClickPanelForm _panel;
        private readonly DeleteXForm _deleteX;
        private readonly Dictionary<ClickItem, int> _flashSeq = new Dictionary<ClickItem, int>();
        private readonly Dictionary<ClickItem, System.Windows.Forms.Timer> _flashTimers = new Dictionary<ClickItem, System.Windows.Forms.Timer>();
        private ClickItem _deleteItem;
        private Point _panelAnchor;
        private double _intervalSec = 1.0;
        private bool _countInfinite = true;
        private int _countCustom = 10;
        private int _lastCustom = 10;
        private bool _running;
        private bool _stoppedHard;
        private bool _disposed;
        private int _runGeneration;
        private CancellationTokenSource _cts;

        public ModeKind Kind { get { return ModeKind.Click; } }
        public bool IsRunning { get { return _running; } }

        public ClickModeSession(AppHost host)
        {
            _host = host;
            _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            _bounds = Screen.PrimaryScreen.Bounds;
            _work = Screen.PrimaryScreen.WorkingArea;

            _canvas = new ClickCanvasForm();
            _canvas.Prepare(_bounds);

            float s = PrimaryScale();
            int cx = _work.Left + _work.Width / 2;
            int cy = _work.Top + (int)Math.Round(_work.Height * 0.42);
            ClickPoint first = new ClickPoint { X = cx, Y = cy, DelayBeforeSeconds = 0, IsMain = true };
            CreateItem(first);
            UpdateCanvas();

            _panel = new ClickPanelForm();
            _panel.StartRequested = () => StartRun();
            _panel.PauseRequested = () => { if (_running) PauseOrStop(false); };
            _panel.CloseRequested = () => CloseToHome();
            _panel.ExtendRequested = AddDot;
            _panel.DismissRequested = ClosePanel;
            _panel.EditIntervalRequested = EditInterval;
            _panel.EditCountRequested = EditCount;
            _panel.SetInfiniteRequested = () => { _countInfinite = true; SyncPanel(); };

            _deleteX = new DeleteXForm();
            _deleteX.DeleteRequested = DeleteMarked;

            _host.Bar.SetState(RunUiState.Ready, _host.HotkeyRegistered);
            _host.RefreshTray();
        }

        private static float PrimaryScale()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) return Math.Max(0.75f, g.DpiX / 96f);
        }

        private ClickItem CreateItem(ClickPoint point)
        {
            ClickItem item = new ClickItem { Id = "d" + Guid.NewGuid().ToString("N"), Point = point };
            DotWindow dot = new DotWindow(item);
            item.Window = dot;
            dot.TapRequested = OnDotTap;
            dot.LongPressRequested = OnDotLongPress;
            dot.DragStarted = OnDotDragStart;
            dot.DragMovedAbsolute = OnDotDragMove;
            dot.DragEnded = OnDotDragEnd;
            dot.SetCenter(point.X, point.Y);
            dot.Color = _running ? DotColor.White : DotColor.Red;
            dot.ShowLayer();
            dot.Repaint();
            _items.Add(item);
            int index = _items.Count - 1;
            if (index > 0)
            {
                DelayLabelWindow label = new DelayLabelWindow(index, point.DelayBeforeSeconds);
                label.Tag = item;
                label.EditRequested = OnLabelEdit;
                item.Label = label;
                Point mid = Midpoint(_items[index - 1].Point, point);
                label.PlaceAt(mid.X, mid.Y);
                label.ShowLayer();
                label.Repaint();
            }
            for (int i = 0; i < _items.Count; i++) _items[i].Window.BringToTop();
            SetInputsClickable(!_running);
            UpdateCanvas();
            RefreshLabels();
            return item;
        }

        private static Point Midpoint(ClickPoint a, ClickPoint b)
        {
            return new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2);
        }

        private void UpdateCanvas()
        {
            List<ClickPoint> pts = new List<ClickPoint>();
            for (int i = 0; i < _items.Count; i++) pts.Add(_items[i].Point);
            _canvas.SetPoints(pts);
        }

        private void RefreshLabels()
        {
            for (int i = 1; i < _items.Count; i++)
            {
                ClickItem item = _items[i];
                if (item.Label == null) continue;
                Point mid = Midpoint(_items[i - 1].Point, item.Point);
                item.Label.PlaceAt(mid.X, mid.Y);
                item.Label.SetValue(item.Point.DelayBeforeSeconds);
            }
        }

        private void SetInputsClickable(bool enabled)
        {
            for (int i = 0; i < _items.Count; i++)
            {
                DotWindow dot = _items[i].Window;
                dot.ClickThrough = !enabled;
                dot.Cursor = enabled ? Cursors.Hand : Cursors.Default;
                if (_items[i].Label != null)
                {
                    DelayLabelWindow label = _items[i].Label;
                    label.ClickThrough = !enabled;
                    label.Cursor = enabled ? Cursors.Hand : Cursors.Default;
                }
            }
        }

        private Point ClampPoint(int x, int y)
        {
            float s = PrimaryScale();
            int margin = (int)Math.Round(32 * s);
            int minX = _work.Left + margin, maxX = _work.Right - margin;
            int minY = _work.Top + margin, maxY = _work.Bottom - margin;
            return new Point(Math.Max(minX, Math.Min(maxX, x)), Math.Max(minY, Math.Min(maxY, y)));
        }

        private void OnDotTap(DotWindow dot)
        {
            if (_running || _disposed) return;
            HideDeleteX();
            if (_panel.Visible)
            {
                ClosePanel();
                return;
            }
            _panelAnchor = new Point(dot.Item.Point.X, dot.Item.Point.Y);
            OpenPanel(dot.Item);
        }

        private void OnDotLongPress(DotWindow dot)
        {
            if (_running || _disposed) return;
            ClosePanel();
            _deleteItem = dot.Item;
            _deleteX.PlaceOnDot(dot.Item.Point.X, dot.Item.Point.Y, dot.Diameter);
            _deleteX.ShowLayer();
            _deleteX.BringToTop();
            _deleteX.Repaint();
        }

        private void HideDeleteX()
        {
            _deleteItem = null;
            _deleteX.HideLayer();
        }

        private void DeleteMarked()
        {
            ClickItem item = _deleteItem;
            HideDeleteX();
            if (item == null) return;
            int idx = _items.IndexOf(item);
            if (idx < 0) return;
            if (idx == 0)
            {
                CloseToHome();
                return;
            }
            ClosePanel();
            for (int i = _items.Count - 1; i >= idx; i--)
            {
                if (_items[i].Label != null) { _items[i].Label.Dispose(); _items[i].Label = null; }
                _items[i].Window.Dispose();
                _items.RemoveAt(i);
            }
            UpdateCanvas();
            RefreshLabels();
            SyncPanel();
        }

        private void OnDotDragStart(DotWindow dot)
        {
            ClosePanel();
            HideDeleteX();
        }

        private void OnDotDragMove(DotWindow dot, int x, int y)
        {
            Point p = ClampPoint(x, y);
            dot.Item.Point.X = p.X;
            dot.Item.Point.Y = p.Y;
            dot.SetCenter(p.X, p.Y);
            RefreshLabels();
            UpdateCanvas();
        }

        private void OnDotDragEnd(DotWindow dot)
        {
            RefreshLabels();
            UpdateCanvas();
        }

        private void OnLabelEdit(DelayLabelWindow label)
        {
            if (_running || _disposed) return;
            ClickItem item = label.Tag as ClickItem;
            if (item == null) return;
            HideDeleteX();
            ClosePanel();
            Point mid = Midpoint(_items[Math.Max(0, _items.IndexOf(item) - 1)].Point, item.Point);
            double parsed;
            string normalized = ValueEditorForm.Edit(
                mid,
                Validation.FormatSeconds(item.Point.DelayBeforeSeconds),
                delegate(string text)
                {
                    double v;
                    return Validation.TryParseDelay(text, out v) ? Validation.FormatSeconds(v) : null;
                },
                Texts.T("秒", "s"),
                Texts.T("延时只能是 1–999 的整数秒。", "Enter a whole number from 1 to 999 seconds."));
            if (normalized != null && Validation.TryParseDelay(normalized, out parsed))
            {
                item.Point.DelayBeforeSeconds = parsed;
                item.Label.SetValue(parsed);
            }
        }

        private void OpenPanel(ClickItem anchorItem)
        {
            if (_running || _disposed) return;
            _panelAnchor = new Point(anchorItem.Point.X, anchorItem.Point.Y);
            SyncPanel();
            _panel.ShowAt(_panelAnchor, _work);
            if (_host.Bar.Visible) _host.Bar.BringToTop();
        }

        private void SyncPanel()
        {
            _panel.SetState(_intervalSec, _countInfinite, _countCustom, _items.Count < 8);
        }

        private void ClosePanel()
        {
            _panel.CloseFromSession();
        }

        private void EditInterval(Point screenPoint)
        {
            ClosePanel();
            double parsed;
            string normalized = ValueEditorForm.Edit(
                screenPoint,
                Validation.FormatSeconds(_intervalSec),
                delegate(string text)
                {
                    double v;
                    return Validation.TryParseClickInterval(text, out v) ? Validation.FormatSeconds(v) : null;
                },
                Texts.T("秒", "s"),
                Texts.T("主间隔只能是 1–60 的整数秒。", "Enter a whole number from 1 to 60 seconds."));
            if (normalized != null && Validation.TryParseClickInterval(normalized, out parsed)) _intervalSec = parsed;
            OpenPanelAtLastAnchor();
        }

        private void EditCount(Point screenPoint)
        {
            ClosePanel();
            string initial = _countInfinite ? "10" : _countCustom.ToString();
            string result = ValueEditorForm.Edit(
                screenPoint,
                initial,
                delegate(string text)
                {
                    string t = (text ?? string.Empty).Trim();
                    if (t.Length == 0 || t == "∞") return string.Empty;
                    int n;
                    return Validation.TryParseCount(t, out n) ? n.ToString() : null;
                },
                null,
                Texts.T("次数只能是 1–9999 的整数；留空表示无限。", "Enter a whole number from 1 to 9999, or leave empty for unlimited."),
                true);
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
                        _lastCustom = n;
                    }
                }
            }
            OpenPanelAtLastAnchor();
        }

        private void OpenPanelAtLastAnchor()
        {
            ClickItem nearest = _items.Count > 0 ? _items[0] : null;
            int best = int.MaxValue;
            for (int i = 0; i < _items.Count; i++)
            {
                int dx = _items[i].Point.X - _panelAnchor.X;
                int dy = _items[i].Point.Y - _panelAnchor.Y;
                int d = dx * dx + dy * dy;
                if (d < best) { best = d; nearest = _items[i]; }
            }
            if (nearest != null) OpenPanel(nearest);
        }

        private bool ValidateTimingForRun()
        {
            string error = null;
            if (!Validation.IsValidClickIntervalSeconds(_intervalSec))
                error = Texts.T("主间隔只能是 1–60 的整数秒。", "The main interval must be a whole number from 1 to 60 seconds.");
            else
            {
                for (int i = 1; i < _items.Count; i++)
                {
                    if (!Validation.IsValidDelaySeconds(_items[i].Point.DelayBeforeSeconds))
                    {
                        error = Texts.T(
                            "第 " + (i + 1) + " 个圆点的延时只能是 1–999 的整数秒。",
                            "Point " + (i + 1) + " needs a whole-number delay from 1 to 999 seconds.");
                        break;
                    }
                }
            }
            if (error == null) return true;
            MessageBox.Show(
                Texts.T("还没有开始：", "Not started: ") + error +
                Texts.T("\r\n空值和超范围值不会被当作 0。", "\r\nEmpty or out-of-range values are not treated as zero."),
                "TapChain",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return false;
        }

        private void AddDot()
        {
            if (_items.Count >= 8) return;
            float s = PrimaryScale();
            ClickPoint tail = _items[_items.Count - 1].Point;
            Point p = ClampPoint(tail.X + (int)Math.Round(84 * s), tail.Y + (int)Math.Round(58 * s));
            ClickPoint nd = new ClickPoint { X = p.X, Y = p.Y, DelayBeforeSeconds = 1.0, IsMain = false };
            CreateItem(nd);
            SyncPanel();
            ClosePanel();
        }

        private void StartRun()
        {
            if (_running || _disposed || _items.Count == 0) return;
            if (!ValidateTimingForRun()) return;
            ClosePanel();
            HideDeleteX();
            List<ClickPoint> snapshot = new List<ClickPoint>();
            for (int i = 0; i < _items.Count; i++) snapshot.Add(_items[i].Point.Clone());
            ClickRunConfig config = new ClickRunConfig
            {
                Points = snapshot,
                MainIntervalSeconds = _intervalSec,
                TotalRounds = _countInfinite ? (int?)null : _countCustom
            };
            try { Validation.ValidateClickConfig(config); }
            catch { return; }

            // Bind each dot to a real Windows control before any step is scheduled.
            // TapChain's own overlay windows must be hidden during UIA hit-testing.
            List<BoundUiTarget> boundTargets = null;
            ClickTargetException bindError = null;
            HideOverlayForBinding();
            try
            {
                boundTargets = UiaTargetBinder.Bind(snapshot);
            }
            catch (ClickTargetException ex) { bindError = ex; }
            catch (Exception ex) { bindError = new ClickTargetException(0, ex.Message, ex); }
            finally { RestoreOverlayAfterBinding(); }
            if (bindError != null)
            {
                TraceLog.Write("click bind failed: " + bindError.Message);
                _host.Bar.SetState(RunUiState.Ready, _host.HotkeyRegistered);
                _host.RefreshTray();
                MessageBox.Show(
                    Texts.T("无法开始后台点击：", "Cannot start background clicks: ") + bindError.Message +
                    (Texts.IsZh ? "\r\n未执行任何点击，也没有改用鼠标模拟。" : "\r\nNo click was executed and no mouse fallback was used."),
                    "TapChain", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            UiaClickActuator actuator = new UiaClickActuator(boundTargets);
            for (int i = 0; i < boundTargets.Count; i++)
            {
                BoundUiTarget t = boundTargets[i];
                TraceLog.Write("bound " + ClickTargetException.PointLabel(i) + " kind=" + t.Kind + " name=" + t.Name + " class=" + t.NativeClass);
            }
            int gen = ++_runGeneration;
            CancellationTokenSource localCts = new CancellationTokenSource();
            _cts = localCts;
            _running = true;
            _stoppedHard = false;
            ClearAllFlashes();
            SetInputsClickable(false);
            for (int i = 0; i < _items.Count; i++) _items[i].Window.SetColor(DotColor.White);
            _host.Bar.SetState(RunUiState.Running, _host.HotkeyRegistered);
            _host.RefreshTray();
            TraceLog.Write("click background start points=" + snapshot.Count + " rounds=" + (config.TotalRounds.HasValue ? config.TotalRounds.Value.ToString() : "inf"));

            Task.Run(async delegate
            {
                RunOutcome outcome = null;
                Exception error = null;
                try
                {
                    outcome = await ClickScheduler.RunBackgroundAsync(
                        config,
                        actuator,
                        delegate(int round, int index, ClickPoint p) { PostTap(gen, index); },
                        null,
                        localCts.Token).ConfigureAwait(false);
                }
                catch (Exception ex) { error = ex; }
                finally
                {
                    try { localCts.Dispose(); } catch { }
                }
                _ui.Post(delegate
                {
                    if (ReferenceEquals(_cts, localCts)) _cts = null;
                    if (_disposed || gen != _runGeneration) return;
                    if (error != null) OnRunError(error);
                    else OnRunFinished(gen, outcome);
                }, null);
            });
        }

        private void HideOverlayForBinding()
        {
            _canvas.HideLayer();
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i].Label != null) _items[i].Label.HideLayer();
                _items[i].Window.HideLayer();
            }
            _host.Bar.HideLayer();
            Application.DoEvents();
            Thread.Sleep(25);
        }

        private void RestoreOverlayAfterBinding()
        {
            _canvas.ShowLayer();
            _canvas.Repaint();
            for (int i = 0; i < _items.Count; i++)
            {
                _items[i].Window.ShowLayer();
                _items[i].Window.Repaint();
                if (_items[i].Label != null)
                {
                    _items[i].Label.ShowLayer();
                    _items[i].Label.Repaint();
                }
            }
            _host.Bar.ShowLayer();
            _host.Bar.Repaint();
            _host.Bar.BringToTop();
            Thread.Sleep(20);
        }

        private void PostTap(int gen, int index)
        {
            _ui.Post(delegate
            {
                if (_disposed || !_running || gen != _runGeneration) return;
                if (index < 0 || index >= _items.Count) return;
                FlashDot(_items[index]);
            }, null);
        }

        private double FlashHoldMs()
        {
            double chain = 0.05 * Math.Max(1, _items.Count);
            for (int i = 1; i < _items.Count; i++) chain += _items[i].Point.DelayBeforeSeconds;
            double cycle = Math.Max(_intervalSec, chain) * 1000.0;
            return Math.Round(Math.Min(200.0, cycle * 0.5));
        }

        private void FlashDot(ClickItem item)
        {
            item.Window.SetColor(DotColor.Green);
            int seq = NextFlashSeq(item);
            System.Windows.Forms.Timer old;
            if (_flashTimers.TryGetValue(item, out old))
            {
                old.Stop();
                old.Dispose();
            }
            System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = Math.Max(30, (int)FlashHoldMs()) };
            _flashTimers[item] = timer;
            timer.Tick += delegate
            {
                timer.Stop();
                timer.Dispose();
                System.Windows.Forms.Timer current;
                if (_flashTimers.TryGetValue(item, out current) && ReferenceEquals(current, timer)) _flashTimers.Remove(item);
                if (_disposed || !_running) return;
                int nowSeq;
                if (_flashSeq.TryGetValue(item, out nowSeq) && nowSeq == seq) item.Window.SetColor(DotColor.White);
            };
            timer.Start();
        }

        private int NextFlashSeq(ClickItem item)
        {
            int n = 0;
            _flashSeq.TryGetValue(item, out n);
            n++;
            _flashSeq[item] = n;
            return n;
        }

        private void ClearAllFlashes()
        {
            foreach (KeyValuePair<ClickItem, System.Windows.Forms.Timer> kv in _flashTimers)
            {
                kv.Value.Stop();
                kv.Value.Dispose();
            }
            _flashTimers.Clear();
            _flashSeq.Clear();
        }

        private void OnRunFinished(int gen, RunOutcome outcome)
        {
            if (_disposed || gen != _runGeneration) return;
            _running = false;
            _cts = null;
            ClearAllFlashes();
            for (int i = 0; i < _items.Count; i++) _items[i].Window.SetColor(DotColor.Red);
            SetInputsClickable(true);
            _host.Bar.SetState(outcome != null && outcome.Status == RunStatus.Completed ? RunUiState.Completed : RunUiState.Paused, _host.HotkeyRegistered);
            _host.RefreshTray();
        }

        private void OnRunError(Exception error)
        {
            _running = false;
            _cts = null;
            ClearAllFlashes();
            for (int i = 0; i < _items.Count; i++) _items[i].Window.SetColor(DotColor.Red);
            SetInputsClickable(true);
            _host.Bar.SetState(RunUiState.Paused, _host.HotkeyRegistered);
            _host.RefreshTray();
            TraceLog.Write("click background error: " + error.Message);
            ClickTargetException targetError = error as ClickTargetException;
            string body = targetError != null ? targetError.Message : (Texts.T("后台控件操作失败：", "Background control action failed: ") + error.Message);
            MessageBox.Show(
                Texts.T("后台点击已停止，未改用鼠标模拟。\r\n", "Background clicking stopped; no mouse fallback was used.\r\n") + body,
                "TapChain",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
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
        }

        private void PauseOrStop(bool hard)
        {
            if (!_running && !hard) return;
            CancelCurrentRun();
            _running = false;
            _stoppedHard = hard;
            ClearAllFlashes();
            for (int i = 0; i < _items.Count; i++) _items[i].Window.SetColor(DotColor.Red);
            SetInputsClickable(true);
            _host.Bar.SetState(hard ? RunUiState.Emergency : RunUiState.Paused, _host.HotkeyRegistered);
            _host.RefreshTray();
        }

        public void HandleBarPause()
        {
            if (_running) PauseOrStop(false);
        }

        public void HandleBarEmergency()
        {
            TraceLog.Write("click emergency");
            ClosePanel();
            HideDeleteX();
            PauseOrStop(true);
        }

        public void HandleBarClose()
        {
            CloseToHome();
        }

        public void CloseToHome()
        {
            if (_disposed) return;
            CancelCurrentRun();
            _running = false;
            ClearAllFlashes();
            Dispose();
            _host.OnSessionClosed(this);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            CancelCurrentRun();
            ClearAllFlashes();
            ClosePanel();
            _panel.Dispose();
            _deleteX.Dispose();
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i].Label != null) _items[i].Label.Dispose();
                _items[i].Window.Dispose();
            }
            _items.Clear();
            _canvas.Dispose();
            WinMouseDriver.ReleaseLeftButton();
        }
    }
}
