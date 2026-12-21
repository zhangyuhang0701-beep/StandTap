using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace TapChain.Core
{
    public static class SwipeGeometry
    {
        public const double MinPathPixels = 12.0;
        public const int MinSamples = 2;

        public static double PathLength(SwipeGesture gesture, SwipeBox box)
        {
            if (gesture == null || gesture.Samples == null || gesture.Samples.Count < 2) return 0;
            double total = 0;
            for (int i = 1; i < gesture.Samples.Count; i++)
            {
                SwipeSample a = gesture.Samples[i - 1];
                SwipeSample b = gesture.Samples[i];
                double dx = (b.NX - a.NX) * box.W;
                double dy = (b.NY - a.NY) * box.H;
                total += Math.Sqrt(dx * dx + dy * dy);
            }
            return total;
        }

        public static SwipeGesture FitDuration(SwipeGesture gesture, int maxMs)
        {
            if (gesture == null || gesture.Samples == null || gesture.Samples.Count < 2) return gesture;
            SwipeGesture copy = gesture.Clone();
            for (int i = 0; i < copy.Samples.Count; i++)
            {
                if (copy.Samples[i].TimeMs > maxMs) copy.Samples[i].TimeMs = maxMs;
                if (i > 0 && copy.Samples[i].TimeMs <= copy.Samples[i - 1].TimeMs)
                {
                    copy.Samples[i].TimeMs = copy.Samples[i - 1].TimeMs + 1;
                }
            }
            return copy;
        }
    }

    public sealed class SwipeGestureRecorder
    {
        public const int MaxRecordMs = 10000;
        private bool _drawing;
        private long _startTicks;
        private SwipeBox _box;
        private readonly List<SwipeSample> _samples = new List<SwipeSample>();

        public bool IsDrawing { get { return _drawing; } }
        public int SampleCount { get { return _samples.Count; } }
        public int ElapsedMs
        {
            get
            {
                if (!_drawing || _samples.Count == 0) return 0;
                return (int)Math.Min(MaxRecordMs, ElapsedNowMs());
            }
        }

        private int ElapsedNowMs()
        {
            long elapsedTicks = Stopwatch.GetTimestamp() - _startTicks;
            return (int)Math.Round(elapsedTicks * 1000.0 / Stopwatch.Frequency);
        }

        public void Begin(SwipeBox box)
        {
            _box = box;
            _samples.Clear();
            _drawing = true;
            _startTicks = Stopwatch.GetTimestamp();
        }

        public bool AddAbsolutePoint(float screenX, float screenY)
        {
            if (!_drawing) return false;
            int elapsed = Math.Min(MaxRecordMs, ElapsedNowMs());
            float nx = Clamp01((screenX - _box.X) / Math.Max(1f, _box.W));
            float ny = Clamp01((screenY - _box.Y) / Math.Max(1f, _box.H));
            return AddNormalized(nx, ny, elapsed);
        }

        public bool AddNormalized(float nx, float ny, int timeMs)
        {
            if (!_drawing) return false;
            nx = Clamp01(nx);
            ny = Clamp01(ny);
            int t = Math.Max(0, Math.Min(MaxRecordMs, timeMs));
            if (_samples.Count > 0)
            {
                SwipeSample prev = _samples[_samples.Count - 1];
                double dx = (nx - prev.NX) * _box.W;
                double dy = (ny - prev.NY) * _box.H;
                if (Math.Sqrt(dx * dx + dy * dy) < 1.5)
                {
                    if (t > prev.TimeMs) prev.TimeMs = t;
                    return false;
                }
                if (t <= prev.TimeMs) t = prev.TimeMs + 1;
            }
            _samples.Add(new SwipeSample { NX = nx, NY = ny, TimeMs = t });
            return true;
        }

        public SwipeGesture Finish()
        {
            if (!_drawing) return null;
            _drawing = false;
            if (_samples.Count < SwipeGeometry.MinSamples) return null;
            SwipeGesture g = new SwipeGesture();
            for (int i = 0; i < _samples.Count; i++) g.Samples.Add(_samples[i].Clone());
            g = SwipeGeometry.FitDuration(g, MaxRecordMs);
            if (SwipeGeometry.PathLength(g, _box) < SwipeGeometry.MinPathPixels) return null;
            if (g.Samples.Count > 1 && g.Samples[g.Samples.Count - 1].TimeMs < 30)
            {
                g.Samples[g.Samples.Count - 1].TimeMs = 30;
            }
            return g;
        }

        public void Cancel()
        {
            _drawing = false;
            _samples.Clear();
        }

        public SwipeGesture CurrentSnapshot()
        {
            if (_samples.Count < SwipeGeometry.MinSamples) return null;
            SwipeGesture g = new SwipeGesture();
            for (int i = 0; i < _samples.Count; i++) g.Samples.Add(_samples[i].Clone());
            return g;
        }

        private static float Clamp01(float v)
        {
            if (v < 0f) return 0f;
            if (v > 1f) return 1f;
            return v;
        }
    }
}
