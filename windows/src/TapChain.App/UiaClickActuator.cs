using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
using TapChain.Core;

namespace TapChain.App
{
    internal enum UiActionKind
    {
        Invoke,
        Toggle,
        SelectionItem,
        NativeButtonClick
    }

    internal sealed class BoundUiTarget
    {
        public int Index;
        public AutomationElement Element;
        public UiActionKind Kind;
        public UiActionKind DetectedPattern;
        public IntPtr NativeHandle;
        public string NativeClass;
        public string Name;
        public string ControlTypeName;

        public string Description
        {
            get
            {
                string n = string.IsNullOrEmpty(Name) ? "未命名控件" : "“" + Name + "”";
                return n + "（" + (string.IsNullOrEmpty(ControlTypeName) ? "Windows 控件" : ControlTypeName) + "）";
            }
        }
    }

    internal static class UiaTargetBinder
    {
        /// <summary>
        /// Resolves each dot point to a real Windows control and verifies its UIA action pattern.
        /// The caller hides TapChain's own overlay windows before calling this method.
        /// </summary>
        public static List<BoundUiTarget> Bind(IList<ClickPoint> points)
        {
            if (points == null) throw new ArgumentNullException("points");
            List<BoundUiTarget> result = new List<BoundUiTarget>();
            int ownPid = Process.GetCurrentProcess().Id;
            for (int i = 0; i < points.Count; i++)
            {
                ClickPoint p = points[i];
                AutomationElement raw = null;
                try
                {
                    raw = AutomationElement.FromPoint(new System.Windows.Point(p.X, p.Y));
                }
                catch (Exception ex)
                {
                    throw new ClickTargetException(i, "无法通过 Windows UI Automation 读取该位置的控件：" + ex.Message, ex);
                }
                if (raw == null)
                    throw new ClickTargetException(i, "该位置没有可识别的 Windows 控件。");

                int pid = 0;
                try { pid = raw.Current.ProcessId; } catch { }
                if (pid == ownPid)
                    throw new ClickTargetException(i, "该位置命中了 TapChain 自己的窗口，而不是目标应用控件。");

                FoundAction found = FindActionable(raw, i);
                if (found == null)
                {
                    string info = Describe(raw);
                    throw new ClickTargetException(i,
                        "该位置是 " + info + "，不支持后台 Invoke / Toggle。请把圆点放到标准 Windows 按钮或其他支持后台操作的控件上。");
                }

                BoundUiTarget target = new BoundUiTarget
                {
                    Index = i,
                    Element = found.Element,
                    Kind = found.Kind,
                    DetectedPattern = found.Kind,
                    Name = found.Name,
                    ControlTypeName = found.ControlTypeName
                };
                try
                {
                    target.NativeHandle = new IntPtr(found.Element.Current.NativeWindowHandle);
                }
                catch { target.NativeHandle = IntPtr.Zero; }
                target.NativeClass = GetNativeClass(target.NativeHandle);

                if (target.NativeHandle != IntPtr.Zero)
                {
                    if ((found.Kind == UiActionKind.Invoke || found.Kind == UiActionKind.Toggle) && IsStandardButtonClass(target.NativeClass))
                    {
                        // Measured on Windows 11: UIA InvokePattern on Win32/WinForms
                        // buttons activates the target window. BM_CLICK performs the
                        // same button action without moving the cursor or changing focus.
                        target.Kind = UiActionKind.NativeButtonClick;
                    }
                    else
                    {
                        throw new ClickTargetException(i,
                            "目标 " + target.Description + "（窗口类 " + (string.IsNullOrEmpty(target.NativeClass) ? "未知" : target.NativeClass) +
                            "）不是标准 Windows 按钮。为避免调用时抢占前台，本版本不绑定此类 HWND 控件。");
                    }
                }
                else if (found.Kind == UiActionKind.SelectionItem)
                {
                    // SelectionItemPattern.Select implementations vary in whether they focus.
                    throw new ClickTargetException(i,
                        "目标 " + target.Description + " 只有 SelectionItem 模式；本版本为避免抢占焦点仅支持 Invoke / Toggle（标准按钮）或直接 Invoke 提供程序。");
                }
                try
                {
                    if (!target.Element.Current.IsEnabled)
                        throw new ClickTargetException(i, "目标 " + target.Description + " 已禁用，无法后台操作。");
                }
                catch (ClickTargetException) { throw; }
                catch (Exception ex)
                {
                    throw new ClickTargetException(i, "无法读取目标控件的可用状态：" + ex.Message, ex);
                }
                result.Add(target);
            }
            return result;
        }

        private sealed class FoundAction
        {
            public AutomationElement Element;
            public UiActionKind Kind;
            public string Name;
            public string ControlTypeName;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int max);

        private static string GetNativeClass(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return string.Empty;
            try
            {
                StringBuilder sb = new StringBuilder(256);
                int n = GetClassName(hwnd, sb, sb.Capacity);
                return n > 0 ? sb.ToString() : string.Empty;
            }
            catch { return string.Empty; }
        }

        private static bool IsStandardButtonClass(string cls)
        {
            if (string.IsNullOrEmpty(cls)) return false;
            string u = cls.ToUpperInvariant();
            return u == "BUTTON" || u.StartsWith("WINDOWSFORMS10.BUTTON") || u.Contains(".BUTTON.") || u.EndsWith(".BUTTON");
        }

        private static FoundAction FindActionable(AutomationElement raw, int index)
        {
            AutomationElement current = raw;
            for (int depth = 0; depth < 5 && current != null; depth++)
            {
                UiActionKind kind;
                if (HasActionablePattern(current, out kind))
                {
                    string name = "", ctrl = "";
                    try { name = current.Current.Name; } catch { }
                    try { ControlType t = current.Current.ControlType; if (t != null) ctrl = t.ProgrammaticName.Replace("ControlType.", ""); } catch { }
                    return new FoundAction
                    {
                        Element = current,
                        Kind = kind,
                        Name = name,
                        ControlTypeName = ctrl
                    };
                }
                try { current = TreeWalker.ControlViewWalker.GetParent(current); }
                catch { break; }
            }
            return null;
        }

        private static bool HasActionablePattern(AutomationElement element, out UiActionKind kind)
        {
            kind = UiActionKind.Invoke;
            object pattern;
            if (TryGetPattern(element, InvokePattern.Pattern, out pattern) && pattern is InvokePattern) { kind = UiActionKind.Invoke; return true; }
            if (TryGetPattern(element, TogglePattern.Pattern, out pattern) && pattern is TogglePattern) { kind = UiActionKind.Toggle; return true; }
            if (TryGetPattern(element, SelectionItemPattern.Pattern, out pattern) && pattern is SelectionItemPattern) { kind = UiActionKind.SelectionItem; return true; }
            return false;
        }

        private static bool TryGetPattern(AutomationElement element, AutomationPattern pattern, out object value)
        {
            value = null;
            try
            {
                value = element.GetCurrentPattern(pattern);
                return value != null;
            }
            catch (ElementNotAvailableException) { return false; }
            catch (ElementNotEnabledException) { return false; }
            catch (InvalidOperationException) { return false; }
            catch (COMException) { return false; }
            catch (ArgumentException) { return false; }
        }

        private static string Describe(AutomationElement element)
        {
            try
            {
                string name = element.Current.Name;
                string ctrl = element.Current.ControlType == null ? "控件" : element.Current.ControlType.ProgrammaticName.Replace("ControlType.", "");
                return (string.IsNullOrEmpty(name) ? "未命名控件" : "“" + name + "”") + "（" + ctrl + "）";
            }
            catch
            {
                return "不受支持的控件";
            }
        }
    }

    internal sealed class UiaClickActuator : IBackgroundClickActuator
    {
        private readonly List<BoundUiTarget> _targets;

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SendMessageTimeout(
            IntPtr hWnd, uint msg, UIntPtr wParam, IntPtr lParam,
            uint flags, uint timeout, out UIntPtr result);

        public UiaClickActuator(List<BoundUiTarget> targets)
        {
            _targets = targets ?? new List<BoundUiTarget>();
        }

        public void Invoke(int pointIndex, ClickPoint point, System.Threading.CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (pointIndex < 0 || pointIndex >= _targets.Count)
                throw new ClickTargetException(pointIndex, "目标没有完成绑定。");
            BoundUiTarget target = _targets[pointIndex];
            try
            {
                switch (target.Kind)
                {
                    case UiActionKind.NativeButtonClick:
                        InvokeNativeButton(target, pointIndex);
                        break;
                    case UiActionKind.Invoke:
                        ((InvokePattern)target.Element.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
                        break;
                    case UiActionKind.Toggle:
                        ((TogglePattern)target.Element.GetCurrentPattern(TogglePattern.Pattern)).Toggle();
                        break;
                    case UiActionKind.SelectionItem:
                        ((SelectionItemPattern)target.Element.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
                        break;
                    default:
                        throw new InvalidOperationException("未知的后台操作类型。");
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (ClickTargetException) { throw; }
            catch (Exception ex)
            {
                string detail;
                if (ex is ElementNotAvailableException)
                    detail = "目标控件已失效或窗口已关闭";
                else if (ex is ElementNotEnabledException)
                    detail = "目标控件已变为禁用";
                else if (ex is UnauthorizedAccessException)
                    detail = "没有权限操作该控件（可能是管理员权限窗口）";
                else if (ex is InvalidOperationException)
                    detail = "目标控件不再支持原来的后台操作模式";
                else if (ex is COMException)
                    detail = "Windows 拒绝了后台控件操作（0x" + ex.HResult.ToString("X8") + "）";
                else
                    detail = "后台控件操作失败：" + ex.Message;
                throw new ClickTargetException(pointIndex, detail + "（" + target.Description + "）。已停止，未改用鼠标模拟。", ex);
            }
        }

        private static void InvokeNativeButton(BoundUiTarget target, int pointIndex)
        {
            if (target.NativeHandle == IntPtr.Zero || !IsWindow(target.NativeHandle))
                throw new ClickTargetException(pointIndex, "目标控件窗口已关闭或失效（" + target.Description + "）。已停止，未改用鼠标模拟。");
            bool enabled;
            try { enabled = target.Element.Current.IsEnabled; }
            catch (Exception ex)
            {
                throw new ClickTargetException(pointIndex, "目标控件已失效或窗口已关闭（" + target.Description + "）。已停止，未改用鼠标模拟。", ex);
            }
            if (!enabled)
                throw new ClickTargetException(pointIndex, "目标控件已变为禁用（" + target.Description + "）。已停止，未改用鼠标模拟。");
            UIntPtr result;
            IntPtr ok = SendMessageTimeout(target.NativeHandle, 0x00F5, UIntPtr.Zero, IntPtr.Zero, 0x0002, 1500, out result);
            if (ok == IntPtr.Zero)
            {
                int err = Marshal.GetLastWin32Error();
                throw new ClickTargetException(pointIndex, "Windows 未接受后台按钮操作（错误 " + err + "，" + target.Description + "）。已停止，未改用鼠标模拟。");
            }
        }
    }
}
