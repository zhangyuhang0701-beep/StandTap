using System;
using System.Globalization;

namespace TapChain.Core
{
    public static class Validation
    {
        public const double MinClickInterval = 0.1;
        public const double MaxClickInterval = 60.0;
        public const double MinDelay = 0.1;
        public const double MaxDelay = 999.0;
        public const double MinSwipeInterval = 0.2;
        public const double MaxSwipeInterval = 60.0;
        public const int MinCount = 1;
        public const int MaxCount = 9999;

        // Timeline fields accept whole seconds only. The looser doubles above stay
        // for the scheduler and for swipe intervals, which are separate settings.
        public const int MinClickIntervalSeconds = 1;
        public const int MaxClickIntervalSeconds = 60;
        public const int MinDelaySeconds = 1;
        public const int MaxDelaySeconds = 999;

        public static bool TryParseClickInterval(string text, out double value)
        {
            int seconds;
            if (!TryParseWholeSeconds(text, MinClickIntervalSeconds, MaxClickIntervalSeconds, out seconds))
            {
                value = 0;
                return false;
            }
            value = seconds;
            return true;
        }

        public static bool TryParseDelay(string text, out double value)
        {
            int seconds;
            if (!TryParseWholeSeconds(text, MinDelaySeconds, MaxDelaySeconds, out seconds))
            {
                value = 0;
                return false;
            }
            value = seconds;
            return true;
        }

        public static bool IsWholeSecond(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value) &&
                Math.Abs(value - Math.Round(value, MidpointRounding.AwayFromZero)) < 0.000001;
        }

        public static bool IsValidClickIntervalSeconds(double value)
        {
            return IsWholeSecond(value) && value >= MinClickIntervalSeconds && value <= MaxClickIntervalSeconds;
        }

        public static bool IsValidDelaySeconds(double value)
        {
            return IsWholeSecond(value) && value >= MinDelaySeconds && value <= MaxDelaySeconds;
        }

        private static bool TryParseWholeSeconds(string text, int min, int max, out int value)
        {
            value = 0;
            if (text == null || text.Length == 0) return false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c < '0' || c > '9') return false;
            }
            int parsed;
            if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out parsed)) return false;
            if (parsed < min || parsed > max) return false;
            value = parsed;
            return true;
        }

        public static bool TryParseSwipeInterval(string text, out double value)
        {
            return TryParseRangedTenths(text, MinSwipeInterval, MaxSwipeInterval, out value);
        }

        private static bool TryParseRangedTenths(string text, double min, double max, out double value)
        {
            value = 0;
            if (text == null) return false;
            string s = text.Trim().Replace("，", ".").Replace(",", ".");
            if (s.Length == 0) return false;
            double raw;
            if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out raw)) return false;
            if (double.IsNaN(raw) || double.IsInfinity(raw)) return false;
            double rounded = Math.Round(raw * 10.0, MidpointRounding.AwayFromZero) / 10.0;
            if (rounded < min || rounded > max) return false;
            value = rounded;
            return true;
        }

        public static bool TryParseCount(string text, out int value)
        {
            value = 0;
            if (text == null) return false;
            string s = text.Trim();
            if (s.Length == 0) return false;
            double raw;
            if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out raw)) return false;
            if (double.IsNaN(raw) || double.IsInfinity(raw)) return false;
            double rounded = Math.Round(raw, MidpointRounding.AwayFromZero);
            if (rounded < MinCount || rounded > MaxCount || Math.Abs(raw - rounded) > 0.0001) return false;
            value = (int)rounded;
            return true;
        }

        public static string FormatSeconds(double seconds)
        {
            double rounded = Math.Round(seconds * 10.0, MidpointRounding.AwayFromZero) / 10.0;
            if (Math.Abs(rounded - Math.Round(rounded)) < 0.000001)
            {
                return ((long)Math.Round(rounded)).ToString(CultureInfo.InvariantCulture);
            }
            return rounded.ToString("0.0", CultureInfo.InvariantCulture);
        }

        public static string FormatCount(int? totalRounds)
        {
            return totalRounds.HasValue ? totalRounds.Value.ToString(CultureInfo.InvariantCulture) : "∞";
        }

        public static void ValidateClickConfig(ClickRunConfig config)
        {
            if (config == null) throw new ArgumentNullException("config");
            if (config.Points == null || config.Points.Count == 0) throw new ArgumentException("至少有 1 个点击点。");
            if (config.Points.Count > 8) throw new ArgumentException("点击点最多 8 个。");
            if (config.MainIntervalSeconds < MinClickInterval || config.MainIntervalSeconds > MaxClickInterval)
                throw new ArgumentOutOfRangeException("MainIntervalSeconds");
            for (int i = 0; i < config.Points.Count; i++)
            {
                ClickPoint p = config.Points[i];
                if (p == null) throw new ArgumentException("点击点为空。");
                if (i > 0)
                {
                    if (p.DelayBeforeSeconds < MinDelay || p.DelayBeforeSeconds > MaxDelay)
                        throw new ArgumentOutOfRangeException("DelayBeforeSeconds");
                }
            }
            if (config.TotalRounds.HasValue && (config.TotalRounds.Value < MinCount || config.TotalRounds.Value > MaxCount))
                throw new ArgumentOutOfRangeException("TotalRounds");
        }

        public static void ValidateSwipeConfig(SwipeRunConfig config)
        {
            if (config == null) throw new ArgumentNullException("config");
            if (config.Gesture == null || config.Gesture.Samples == null || config.Gesture.Samples.Count < 2)
                throw new ArgumentException("还没有有效滑动轨迹。");
            if (config.Box.W <= 0 || config.Box.H <= 0) throw new ArgumentException("录制框尺寸无效。");
            if (config.IntervalSeconds < MinSwipeInterval || config.IntervalSeconds > MaxSwipeInterval)
                throw new ArgumentOutOfRangeException("IntervalSeconds");
            if (config.TotalRounds.HasValue && (config.TotalRounds.Value < MinCount || config.TotalRounds.Value > MaxCount))
                throw new ArgumentOutOfRangeException("TotalRounds");
        }
    }
}
