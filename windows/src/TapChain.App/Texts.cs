using System;
using System.Globalization;

namespace TapChain.App
{
    public enum LangMode
    {
        System,
        Zh,
        En
    }

    public static class Texts
    {
        public static LangMode Mode = LangMode.System;
        public const string Version = "0.1.0-preview";

        public static bool IsZh
        {
            get
            {
                if (Mode == LangMode.Zh) return true;
                if (Mode == LangMode.En) return false;
                string name = CultureInfo.CurrentUICulture.Name ?? string.Empty;
                return name.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
            }
        }

        public static string T(string zh, string en)
        {
            return IsZh ? zh : en;
        }

        public static string[] ClickGuide
        {
            get
            {
                if (IsZh)
                {
                    return new[]
                    {
                        "把圆点拖到窗口中的目标按钮 / 控件上，点圆点打开面板再按开始：会绑定该位置的 Windows 控件并在后台调用，不移动鼠标、不抢焦点。",
                        "主间隔 1–60 的整数秒；连线数字 1–999 的整数秒：前一点完成后等待多久再触发下一点。",
                        "次数是整轮重复次数；一轮顺序 A → 延时 → B → 延时 → C，达到次数自动停止。",
                        "支持标准 Windows 按钮（UIA Invoke / Toggle）与直接 UIA 提供程序；为不抢焦点，标准按钮通过非激活按钮消息触发。静态文字、禁用控件或非标准 HWND 控件会在开始时明确报出第几个点失败，不会改用鼠标模拟。",
                        "运行中圆点穿透；底部提示条可暂停 / 关闭，红色按钮或 Ctrl+Alt+T 紧急停止，停止后尚未触发的点全部取消。",
                        "拖动圆点改位置；长按圆点约 0.5 秒出现 × 删除该点及其后的点；最多 8 个点。停止后再点圆点可改设置。"
                    };
                }
                return new[]
                {
                    "Drag a dot onto the target button/control, click the dot and press Start: TapChain binds that Windows control and invokes it in the background without moving the mouse or stealing focus.",
                    "Main interval 1–60 whole seconds; line delay 1–999 whole seconds: how long to wait after the previous point before triggering the next one.",
                    "Count repeats the whole chain; one round is A → delay → B → delay → C, and the run stops automatically at the chosen count.",
                    "Standard Windows buttons (UIA Invoke / Toggle) and direct UIA providers work; standard buttons use a non-activating button message so focus is not stolen. Static text, disabled controls or non-button HWND controls fail with the exact point named; there is no mouse fallback.",
                    "Dots pass input through while running. Use the bottom bar to pause/close, or the red button / Ctrl+Alt+T to emergency-stop; pending points are cancelled.",
                    "Drag a dot to move it. Hold for about 0.5s to show × and delete that dot and every dot after it (up to 8). Stop first to edit settings."
                };
            }
        }

        public static string[] SwipeGuide
        {
            get
            {
                if (IsZh)
                {
                    return new[]
                    {
                        "点方框右下角开始键，在框内按住鼠标拖动一次，抬起即完成录制；录完不会自动回放。",
                        "录制完成后按开始键启动回放；两遍之间等待框内设定的回放间隔（0.2–60 秒），次数默认无限。",
                        "拖动边缘或四角可以调整方框大小。未录制时框内空白可穿透；有轨迹或暂停时，按住框内可反复拖动方框。",
                        "回放按方框当前位置与大小映射轨迹；移框或缩放后，下一遍回放会落在新的区域。",
                        "长按边框约 2 秒可打开取消 / 暂停 / 移动菜单；取消会清除轨迹并回到首页。",
                        "回放中整个方框穿透，不会挡住目标拖动；暂停、关闭和紧急停止使用底部提示条或 Ctrl+Alt+T。"
                    };
                }
                return new[]
                {
                    "Press the lower-right Start button, then press and drag once inside the box and release to finish recording. Recording does not auto-play.",
                    "Press Start again to replay. Each sweep waits the box interval (0.2–60s); count is unlimited by default.",
                    "Drag an edge or corner to resize. Before recording the empty interior passes clicks through; when ready or paused, drag inside to move the box freely.",
                    "Replay maps the recorded path to the current box position and size, so moving or resizing the box moves the next sweep with it.",
                    "Hold an edge for about 2s for Cancel / Pause / Move. Cancel clears the gesture and returns home.",
                    "During replay the whole box passes mouse input through. Use the bottom bar for Pause/Close/Emergency Stop, or press Ctrl+Alt+T."
                };
            }
        }

        public static string[] StorePrivacySummary
        {
            get
            {
                if (IsZh)
                {
                    return new[]
                    {
                        "无联网、无遥测、无自动更新、无账号。",
                        "圆点、延时、手势轨迹只在本次运行内存中处理，不写入磁盘、不上传。",
                        "仅在 %LOCALAPPDATA%\\TapChain\\settings.ini 保存语言和操作说明显示偏好。"
                    };
                }
                return new[]
                {
                    "No network access, telemetry, auto-update or accounts.",
                    "Dots, delays and recorded gestures stay in memory for the current run; they are never written to disk or uploaded.",
                    "Only language and guide visibility are saved in %LOCALAPPDATA%\\TapChain\\settings.ini."
                };
            }
        }
    }
}
