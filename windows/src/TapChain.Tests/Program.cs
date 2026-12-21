using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TapChain.Core;

namespace TapChain.Tests
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            Run("validation", ValidationTests);
            Run("click sequence + repeat count", ClickSequenceAndCount);
            Run("click cancel pending point", ClickCancelPendingPoint);
            Run("click cancel infinite run", ClickCancelInfinite);
            Run("click no overlapping rounds", ClickNoOverlap);
            Run("background click sequence + count", BackgroundClickSequenceAndCount);
            Run("background click cancel pending point", BackgroundClickCancelPendingPoint);
            Run("background click failure reports exact point", BackgroundClickFailurePoint);
            Run("swipe mapping + repeat count", SwipeMappingAndCount);
            Run("swipe cancel between rounds", SwipeCancelBetweenRounds);
            Run("swipe move box remap", SwipeMoveBoxRemap);
            Run("swipe recorder", SwipeRecorderTests);
            Console.WriteLine();
            Console.WriteLine("TOTAL passed=" + _passed + " failed=" + _failed);
            return _failed == 0 ? 0 : 1;
        }

        private static void Run(string name, Action test)
        {
            Stopwatch sw = Stopwatch.StartNew();
            try
            {
                test();
                sw.Stop();
                Console.WriteLine("[PASS] " + name + " (" + sw.ElapsedMilliseconds + " ms)");
                _passed++;
            }
            catch (Exception ex)
            {
                sw.Stop();
                Console.WriteLine("[FAIL] " + name + ": " + ex.Message);
                _failed++;
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private static void Near(double actual, double expected, double tolerance, string message)
        {
            if (Math.Abs(actual - expected) > tolerance)
                throw new Exception(message + " actual=" + actual + " expected=" + expected + " tol=" + tolerance);
        }

        private static void ValidationTests()
        {
            double v;
            Assert(Validation.TryParseClickInterval("1", out v) && v == 1, "click interval min whole second");
            Assert(Validation.TryParseClickInterval("60", out v) && v == 60, "click interval max");
            Assert(!Validation.TryParseClickInterval("0", out v), "click interval 0 must fail");
            Assert(!Validation.TryParseClickInterval("0.1", out v), "click interval decimal must fail");
            Assert(!Validation.TryParseClickInterval("60.1", out v), "click interval >max must fail");
            Assert(!Validation.TryParseClickInterval("61", out v), "click interval 61 must fail");
            Assert(!Validation.TryParseClickInterval("abc", out v), "click interval text must fail");
            Assert(!Validation.TryParseClickInterval("1a2", out v), "click interval mixed paste must fail whole");
            Assert(!Validation.TryParseClickInterval(" 5", out v), "click interval leading space must fail");
            Assert(!Validation.TryParseClickInterval("5s", out v), "click interval unit text must fail");
            Assert(!Validation.TryParseClickInterval("+5", out v), "click interval plus sign must fail");
            Assert(!Validation.TryParseClickInterval("-1", out v), "click interval minus sign must fail");
            Assert(!Validation.TryParseClickInterval("", out v), "click interval empty must fail");
            Assert(Validation.TryParseDelay("1", out v) && v == 1, "delay min whole second");
            Assert(Validation.TryParseDelay("999", out v) && v == 999, "delay max");
            Assert(!Validation.TryParseDelay("0", out v), "delay 0 must fail");
            Assert(!Validation.TryParseDelay("0.1", out v), "delay decimal must fail");
            Assert(!Validation.TryParseDelay("999.1", out v), "delay >max");
            Assert(!Validation.TryParseDelay("1000", out v), "delay 1000 must fail");
            Assert(!Validation.TryParseDelay("1.5", out v), "delay fractional must fail");
            Assert(!Validation.TryParseDelay("1a2", out v), "delay mixed paste must fail whole");
            Assert(Validation.IsValidClickIntervalSeconds(1.0), "config interval 1");
            Assert(!Validation.IsValidClickIntervalSeconds(1.5), "config interval fractional");
            Assert(!Validation.IsValidClickIntervalSeconds(61.0), "config interval 61");
            Assert(Validation.IsValidDelaySeconds(999.0), "config delay 999");
            Assert(!Validation.IsValidDelaySeconds(0.0), "config delay 0");
            Assert(Validation.TryParseSwipeInterval("0.2", out v) && v == 0.2, "swipe min");
            Assert(!Validation.TryParseSwipeInterval("0.1", out v), "swipe below min");
            int n;
            Assert(Validation.TryParseCount("1", out n) && n == 1, "count 1");
            Assert(Validation.TryParseCount("9999", out n) && n == 9999, "count max");
            Assert(!Validation.TryParseCount("0", out n), "count 0");
            Assert(!Validation.TryParseCount("1.5", out n), "count fractional");
            Assert(Validation.FormatSeconds(1.0) == "1", "format integer");
            Assert(Validation.FormatSeconds(0.1) == "0.1", "format tenth");
        }

        private sealed class FakeDriver : IInputDriver
        {
            public readonly List<int> Clicks = new List<int>();
            public readonly List<double> ClickTimesMs = new List<double>();
            public readonly List<SwipeBox> SwipeBoxes = new List<SwipeBox>();
            public readonly List<FloatPoint> SwipeStarts = new List<FloatPoint>();
            public readonly List<FloatPoint> SwipeEnds = new List<FloatPoint>();
            public readonly List<double> SwipeTimesMs = new List<double>();
            public readonly Stopwatch Clock = Stopwatch.StartNew();

            public void Click(int x, int y, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Clicks.Add(x);
                ClickTimesMs.Add(Clock.Elapsed.TotalMilliseconds);
            }

            public void Drag(SwipeBox box, SwipeGesture gesture, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                SwipeBoxes.Add(box);
                SwipeStarts.Add(gesture.SampleAt(box, 0));
                SwipeEnds.Add(gesture.SampleAt(box, gesture.DurationMs));
                SwipeTimesMs.Add(Clock.Elapsed.TotalMilliseconds);
                if (gesture.DurationMs > 0) Thread.Sleep(Math.Min(30, gesture.DurationMs));
                cancellationToken.ThrowIfCancellationRequested();
            }
        }

        private static readonly int[] Sequence = new[] { 100, 300, 500 };

        private static void ClickSequenceAndCount()
        {
            ClickRunConfig config = MakeClickConfig(4.0, 2);
            FakeDriver driver = new FakeDriver();
            int roundCallbacks = 0;
            RunOutcome outcome = ClickScheduler.RunAsync(config, driver, null, _ => roundCallbacks++, CancellationToken.None).GetAwaiter().GetResult();
            Assert(outcome.Status == RunStatus.Completed, "should complete");
            Assert(outcome.RoundsCompleted == 2 && roundCallbacks == 2, "round count");
            Assert(driver.Clicks.SequenceEqual(new[] { 100, 300, 500, 100, 300, 500 }), "A B C A B C sequence");
            double tA1 = driver.ClickTimesMs[0];
            double tB1 = driver.ClickTimesMs[1];
            double tC1 = driver.ClickTimesMs[2];
            double tA2 = driver.ClickTimesMs[3];
            Near(driver.ClickTimesMs[1] - tA1, 1000, 110, "A->B ~1s");
            Near(driver.ClickTimesMs[2] - driver.ClickTimesMs[1], 2000, 120, "B->C ~2s");
            Near(driver.ClickTimesMs[3] - tC1, 1000, 140, "C->next A respects 4s round interval");
            Near(driver.ClickTimesMs[4] - tA2, 1000, 110, "second A->B ~1s");
            double total = driver.ClickTimesMs[5] - A0(driver);
            Near(total, 7000, 250, "2 rounds total duration");
        }

        private static double A0(FakeDriver d) { return d.ClickTimesMs[0]; }

        private static ClickRunConfig MakeClickConfig(double interval, int? rounds)
        {
            return new ClickRunConfig
            {
                MainIntervalSeconds = interval,
                TotalRounds = rounds,
                Points = new List<ClickPoint>
                {
                    new ClickPoint { X = 100, Y = 100, DelayBeforeSeconds = 0, IsMain = true },
                    new ClickPoint { X = 300, Y = 100, DelayBeforeSeconds = 1.0, IsMain = false },
                    new ClickPoint { X = 500, Y = 100, DelayBeforeSeconds = 2.0, IsMain = false }
                }
            };
        }

        private static void ClickCancelPendingPoint()
        {
            ClickRunConfig config = MakeClickConfig(1.0, null);
            FakeDriver driver = new FakeDriver();
            CancellationTokenSource cts = new CancellationTokenSource();
            cts.CancelAfter(1300);
            RunOutcome outcome = ClickScheduler.RunAsync(config, driver, null, null, cts.Token).GetAwaiter().GetResult();
            Assert(outcome.Status == RunStatus.Cancelled, "must be cancelled");
            Assert(driver.Clicks.SequenceEqual(new[] { 100, 300 }), "C must not fire after cancel during its delay");
            int before = driver.Clicks.Count;
            Thread.Sleep(1500);
            Assert(driver.Clicks.Count == before, "no tap after cancellation returns");
        }

        private static void ClickCancelInfinite()
        {
            ClickRunConfig config = MakeClickConfig(0.2, null);
            FakeDriver driver = new FakeDriver();
            CancellationTokenSource cts = new CancellationTokenSource();
            cts.CancelAfter(250);
            RunOutcome outcome = ClickScheduler.RunAsync(config, driver, null, null, cts.Token).GetAwaiter().GetResult();
            Assert(outcome.Status == RunStatus.Cancelled, "infinite run cancelled");
            int before = driver.Clicks.Count;
            Assert(before == 1, "only A before first delay elapsed");
            Thread.Sleep(900);
            Assert(driver.Clicks.Count == before, "nothing after stop");
        }

        private static void ClickNoOverlap()
        {
            ClickRunConfig config = MakeClickConfig(0.1, 2);
            FakeDriver driver = new FakeDriver();
            RunOutcome outcome = ClickScheduler.RunAsync(config, driver, null, null, CancellationToken.None).GetAwaiter().GetResult();
            Assert(outcome.Status == RunStatus.Completed && outcome.RoundsCompleted == 2, "completed 2");
            Assert(driver.Clicks.Count == 6, "6 clicks");
            double gapBetweenRounds = driver.ClickTimesMs[3] - driver.ClickTimesMs[2];
            Assert(gapBetweenRounds >= 0 && gapBetweenRounds < 250, "next round starts after previous last point without overlap");
            Assert(driver.ClickTimesMs[2] - driver.ClickTimesMs[0] >= 2900, "first round takes its own timeline");
            Assert(driver.ClickTimesMs[5] - driver.ClickTimesMs[3] >= 2900, "second round takes its own timeline");
        }

        private sealed class FakeActuator : IBackgroundClickActuator
        {
            public readonly List<int> Indices = new List<int>();
            public readonly List<double> TimesMs = new List<double>();
            public readonly Stopwatch Clock = Stopwatch.StartNew();
            public int FailAtIndex = -1;

            public void Invoke(int pointIndex, ClickPoint point, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Indices.Add(pointIndex);
                TimesMs.Add(Clock.Elapsed.TotalMilliseconds);
                if (FailAtIndex == pointIndex)
                    throw new ClickTargetException(pointIndex, "fake target became unavailable");
            }
        }

        private static void BackgroundClickSequenceAndCount()
        {
            ClickRunConfig config = MakeClickConfig(4.0, 2);
            FakeActuator actuator = new FakeActuator();
            RunOutcome outcome = ClickScheduler.RunBackgroundAsync(config, actuator, null, null, CancellationToken.None).GetAwaiter().GetResult();
            Assert(outcome.Status == RunStatus.Completed && outcome.RoundsCompleted == 2, "background 2 rounds completed");
            Assert(actuator.Indices.SequenceEqual(new[] { 0, 1, 2, 0, 1, 2 }), "background A B C A B C");
            Near(actuator.TimesMs[1] - actuator.TimesMs[0], 1000, 120, "background A->B ~1s");
            Near(actuator.TimesMs[2] - actuator.TimesMs[1], 2000, 140, "background B->C ~2s");
            Near(actuator.TimesMs[3] - actuator.TimesMs[2], 1000, 160, "background next round starts after interval");
        }

        private static void BackgroundClickCancelPendingPoint()
        {
            ClickRunConfig config = MakeClickConfig(1.0, null);
            FakeActuator actuator = new FakeActuator();
            CancellationTokenSource cts = new CancellationTokenSource();
            cts.CancelAfter(1300);
            RunOutcome outcome = ClickScheduler.RunBackgroundAsync(config, actuator, null, null, cts.Token).GetAwaiter().GetResult();
            Assert(outcome.Status == RunStatus.Cancelled, "background cancelled");
            Assert(actuator.Indices.SequenceEqual(new[] { 0, 1 }), "background pending third point cancelled");
            int before = actuator.Indices.Count;
            Thread.Sleep(1200);
            Assert(actuator.Indices.Count == before, "no background invocation after stop");
        }

        private static void BackgroundClickFailurePoint()
        {
            ClickRunConfig config = MakeClickConfig(1.0, null);
            FakeActuator actuator = new FakeActuator { FailAtIndex = 1 };
            try
            {
                ClickScheduler.RunBackgroundAsync(config, actuator, null, null, CancellationToken.None).GetAwaiter().GetResult();
                throw new Exception("expected ClickTargetException");
            }
            catch (ClickTargetException ex)
            {
                Assert(ex.PointIndex == 1, "exact failed point index");
                Assert(ex.Message.Contains("B"), "message identifies point B");
            }
            Assert(actuator.Indices.SequenceEqual(new[] { 0, 1 }), "no later point runs after failure");
            Thread.Sleep(350);
            Assert(actuator.Indices.Count == 2, "run stays stopped after target failure");
        }

        private static SwipeGesture MakeGesture()
        {
            SwipeGesture g = new SwipeGesture();
            g.Samples.Add(new SwipeSample { NX = 0, NY = 0, TimeMs = 0 });
            g.Samples.Add(new SwipeSample { NX = 0.5f, NY = 0.5f, TimeMs = 100 });
            g.Samples.Add(new SwipeSample { NX = 1, NY = 1, TimeMs = 200 });
            return g;
        }

        private static void SwipeMappingAndCount()
        {
            SwipeBox box = new SwipeBox(100, 100, 200, 100);
            SwipeRunConfig config = new SwipeRunConfig { Box = box, Gesture = MakeGesture(), IntervalSeconds = 0.2, TotalRounds = 2 };
            FakeDriver driver = new FakeDriver();
            RunOutcome outcome = SwipeScheduler.RunAsync(config, driver, null, null, CancellationToken.None).GetAwaiter().GetResult();
            Assert(outcome.Status == RunStatus.Completed && outcome.RoundsCompleted == 2, "swipe completed 2");
            Assert(driver.SwipeBoxes.Count == 2, "2 drags");
            for (int i = 0; i < 2; i++)
            {
                Near(driver.SwipeStarts[i].X, 100, 0.01, "start X maps box origin");
                Near(driver.SwipeStarts[i].Y, 100, 0.01, "start Y maps box origin");
                Near(driver.SwipeEnds[i].X, 300, 0.01, "end X maps box far edge");
                Near(driver.SwipeEnds[i].Y, 200, 0.01, "end Y maps box far edge");
            }
            Assert(driver.SwipeTimesMs[1] - driver.SwipeTimesMs[0] >= 190, "interval between sweeps");
        }

        private static void SwipeCancelBetweenRounds()
        {
            SwipeRunConfig config = new SwipeRunConfig { Box = new SwipeBox(0, 0, 100, 100), Gesture = MakeGesture(), IntervalSeconds = 1.2, TotalRounds = null };
            FakeDriver driver = new FakeDriver();
            CancellationTokenSource cts = new CancellationTokenSource();
            cts.CancelAfter(450);
            RunOutcome outcome = SwipeScheduler.RunAsync(config, driver, null, null, cts.Token).GetAwaiter().GetResult();
            Assert(outcome.Status == RunStatus.Cancelled && driver.SwipeBoxes.Count == 1, "cancel during interval prevents second sweep");
            Thread.Sleep(1100);
            Assert(driver.SwipeBoxes.Count == 1, "no further sweep after cancellation");
        }

        private static void SwipeMoveBoxRemap()
        {
            SwipeGesture g = MakeGesture();
            SwipeBox moved = new SwipeBox(500, 50, 100, 80);
            FloatPoint p0 = g.SampleAt(moved, 0);
            FloatPoint pMid = g.SampleAt(moved, 100);
            FloatPoint p1 = g.SampleAt(moved, 200);
            Near(p0.X, 500, 0.01, "moved start X");
            Near(p0.Y, 50, 0.01, "moved start Y");
            Near(pMid.X, 550, 0.01, "moved mid X");
            Near(pMid.Y, 90, 0.01, "moved mid Y");
            Near(p1.X, 600, 0.01, "moved end X");
            Near(p1.Y, 130, 0.01, "moved end Y");
            Assert(Math.Abs(pMid.X - 550f) < 0.01 && Math.Abs(pMid.Y - 90f) < 0.01, "midpoint follows moved box");
        }

        private static void SwipeRecorderTests()
        {
            SwipeBox box = new SwipeBox(50, 50, 200, 200);
            SwipeGestureRecorder rec = new SwipeGestureRecorder();
            rec.Begin(box);
            Assert(rec.AddNormalized(0.1f, 0.1f, 0), "sample 1");
            Assert(!rec.AddNormalized(0.1f, 0.1f, 10), "duplicate moved <1.5px filtered");
            Assert(rec.AddNormalized(0.6f, 0.6f, 150), "sample 2");
            Assert(rec.AddNormalized(0.9f, 0.2f, 300), "sample 3");
            SwipeGesture g = rec.Finish();
            Assert(g != null && g.Samples.Count == 3, "valid gesture");
            Assert(g.DurationMs == 300, "duration preserved");
            double len = SwipeGeometry.PathLength(g, box);
            Assert(len > 100, "path length plausible");
            Assert(g.SampleAt(box, 75).X > 50 && g.SampleAt(box, 75).X < 170, "interpolates between samples");

            SwipeGestureRecorder shortRec = new SwipeGestureRecorder();
            shortRec.Begin(box);
            shortRec.AddNormalized(0.1f, 0.1f, 0);
            shortRec.AddNormalized(0.11f, 0.1f, 50);
            Assert(shortRec.Finish() == null, "tiny movement rejected");

            SwipeGestureRecorder single = new SwipeGestureRecorder();
            single.Begin(box);
            single.AddNormalized(0.1f, 0.2f, 0);
            Assert(single.Finish() == null, "single sample rejected");

            SwipeGesture g2 = new SwipeGesture();
            g2.Samples.Add(new SwipeSample { NX = 0, NY = 0, TimeMs = 0 });
            g2.Samples.Add(new SwipeSample { NX = 1, NY = 1, TimeMs = 15000 });
            SwipeGesture fitted = SwipeGeometry.FitDuration(g2, 10000);
            Assert(fitted.DurationMs <= 10001, "max duration clamps");
        }
    }
}
