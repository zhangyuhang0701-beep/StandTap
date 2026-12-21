using System;
using System.Collections.Generic;

namespace TapChain.Core
{
    public struct IntPoint
    {
        public int X;
        public int Y;

        public IntPoint(int x, int y)
        {
            X = x;
            Y = y;
        }
    }

    public struct FloatPoint
    {
        public float X;
        public float Y;

        public FloatPoint(float x, float y)
        {
            X = x;
            Y = y;
        }
    }

    public sealed class ClickPoint
    {
        public int X { get; set; }
        public int Y { get; set; }
        public double DelayBeforeSeconds { get; set; }
        public bool IsMain { get; set; }

        public ClickPoint Clone()
        {
            return new ClickPoint
            {
                X = X,
                Y = Y,
                DelayBeforeSeconds = DelayBeforeSeconds,
                IsMain = IsMain
            };
        }
    }

    public sealed class ClickRunConfig
    {
        public List<ClickPoint> Points { get; set; }
        public double MainIntervalSeconds { get; set; }
        public int? TotalRounds { get; set; }

        public ClickRunConfig()
        {
            Points = new List<ClickPoint>();
            MainIntervalSeconds = 1.0;
        }

        public List<ClickPoint> SnapshotPoints()
        {
            List<ClickPoint> copy = new List<ClickPoint>();
            if (Points != null)
            {
                for (int i = 0; i < Points.Count; i++) copy.Add(Points[i].Clone());
            }
            return copy;
        }
    }

    public struct SwipeBox
    {
        public float X;
        public float Y;
        public float W;
        public float H;

        public SwipeBox(float x, float y, float w, float h)
        {
            X = x;
            Y = y;
            W = w;
            H = h;
        }

        public FloatPoint Map(float nx, float ny)
        {
            return new FloatPoint(X + nx * W, Y + ny * H);
        }
    }

    public sealed class SwipeSample
    {
        public float NX { get; set; }
        public float NY { get; set; }
        public int TimeMs { get; set; }

        public SwipeSample Clone()
        {
            return new SwipeSample { NX = NX, NY = NY, TimeMs = TimeMs };
        }
    }

    public sealed class SwipeGesture
    {
        public List<SwipeSample> Samples { get; set; }

        public SwipeGesture()
        {
            Samples = new List<SwipeSample>();
        }

        public int DurationMs
        {
            get { return Samples.Count == 0 ? 0 : Samples[Samples.Count - 1].TimeMs; }
        }

        public SwipeGesture Clone()
        {
            SwipeGesture copy = new SwipeGesture();
            for (int i = 0; i < Samples.Count; i++) copy.Samples.Add(Samples[i].Clone());
            return copy;
        }

        public List<FloatPoint> MapTo(SwipeBox box)
        {
            List<FloatPoint> pts = new List<FloatPoint>();
            for (int i = 0; i < Samples.Count; i++) pts.Add(box.Map(Samples[i].NX, Samples[i].NY));
            return pts;
        }

        public FloatPoint SampleAt(SwipeBox box, double timeMs)
        {
            if (Samples.Count == 0) return new FloatPoint(box.X, box.Y);
            if (timeMs <= Samples[0].TimeMs) return box.Map(Samples[0].NX, Samples[0].NY);
            for (int i = 1; i < Samples.Count; i++)
            {
                SwipeSample a = Samples[i - 1];
                SwipeSample b = Samples[i];
                if (timeMs <= b.TimeMs)
                {
                    double span = Math.Max(1, b.TimeMs - a.TimeMs);
                    double u = (timeMs - a.TimeMs) / span;
                    float nx = (float)(a.NX + (b.NX - a.NX) * u);
                    float ny = (float)(a.NY + (b.NY - a.NY) * u);
                    return box.Map(nx, ny);
                }
            }
            SwipeSample last = Samples[Samples.Count - 1];
            return box.Map(last.NX, last.NY);
        }
    }

    public sealed class SwipeRunConfig
    {
        public SwipeGesture Gesture { get; set; }
        public SwipeBox Box { get; set; }
        public double IntervalSeconds { get; set; }
        public int? TotalRounds { get; set; }

        public SwipeRunConfig()
        {
            IntervalSeconds = 1.0;
        }
    }

    public enum RunStatus
    {
        Completed,
        Cancelled
    }

    public sealed class RunOutcome
    {
        public RunStatus Status { get; private set; }
        public int RoundsCompleted { get; private set; }

        public static RunOutcome Completed(int rounds)
        {
            return new RunOutcome { Status = RunStatus.Completed, RoundsCompleted = rounds };
        }

        public static RunOutcome Cancelled(int rounds)
        {
            return new RunOutcome { Status = RunStatus.Cancelled, RoundsCompleted = rounds };
        }
    }

    public interface IInputDriver
    {
        void Click(int x, int y, System.Threading.CancellationToken cancellationToken);
        void Drag(SwipeBox box, SwipeGesture gesture, System.Threading.CancellationToken cancellationToken);
    }

    /// <summary>Background click target. Implementations must never move the system cursor or change foreground.</summary>
    public interface IBackgroundClickActuator
    {
        void Invoke(int pointIndex, ClickPoint point, System.Threading.CancellationToken cancellationToken);
    }

    public sealed class ClickTargetException : Exception
    {
        public int PointIndex { get; private set; }
        public string Detail { get; private set; }

        public ClickTargetException(int pointIndex, string detail, Exception inner = null)
            : base(PointLabel(pointIndex) + "：" + (detail ?? "无法执行后台点击。"), inner)
        {
            PointIndex = pointIndex;
            Detail = detail ?? "无法执行后台点击。";
        }

        public static string PointLabel(int index)
        {
            char letter = (char)('A' + Math.Max(0, Math.Min(25, index)));
            return "第 " + (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + " 个点（" + letter + "）";
        }
    }
}
