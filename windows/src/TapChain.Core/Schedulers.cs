using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace TapChain.Core
{
    public static class ClickScheduler
    {
        public static Task<RunOutcome> RunAsync(
            ClickRunConfig config,
            IInputDriver driver,
            Action<int, int, ClickPoint> onTap,
            Action<int> onRound,
            CancellationToken cancellationToken)
        {
            return RunAsync(config, driver, onTap, onRound, cancellationToken, null);
        }

        private static async Task<RunOutcome> RunAsync(
            ClickRunConfig config,
            IInputDriver driver,
            Action<int, int, ClickPoint> onTap,
            Action<int> onRound,
            CancellationToken cancellationToken,
            IClickRoundSource liveSource)
        {
            if (driver == null) throw new ArgumentNullException("driver");
            Validation.ValidateClickConfig(config);
            int completedRounds = 0;
            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    List<ClickPoint> points = config.SnapshotPoints();
                    if (liveSource != null)
                    {
                        List<ClickPoint> live = liveSource.SnapshotPoints();
                        if (live != null && live.Count == points.Count) points = live;
                    }
                    double interval = config.MainIntervalSeconds;
                    if (liveSource != null) interval = liveSource.MainIntervalSeconds;
                    if (interval < Validation.MinClickInterval || interval > Validation.MaxClickInterval)
                        interval = config.MainIntervalSeconds;

                    Stopwatch roundWatch = Stopwatch.StartNew();
                    for (int i = 0; i < points.Count; i++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        ClickPoint p = points[i];
                        if (i > 0)
                        {
                            double delay = liveSource != null ? liveSource.GetDelay(i, p.DelayBeforeSeconds) : p.DelayBeforeSeconds;
                            if (delay < Validation.MinDelay || delay > Validation.MaxDelay) delay = p.DelayBeforeSeconds;
                            await DelaySeconds(delay, cancellationToken).ConfigureAwait(false);
                        }
                        cancellationToken.ThrowIfCancellationRequested();
                        driver.Click(p.X, p.Y, cancellationToken);
                        cancellationToken.ThrowIfCancellationRequested();
                        if (onTap != null) onTap(completedRounds, i, p);
                    }

                    completedRounds++;
                    if (onRound != null) onRound(completedRounds);
                    if (config.TotalRounds.HasValue && completedRounds >= config.TotalRounds.Value)
                    {
                        return RunOutcome.Completed(completedRounds);
                    }

                    double elapsed = roundWatch.Elapsed.TotalSeconds;
                    double remaining = Math.Max(0.0, interval - elapsed);
                    if (remaining > 0.0005) await DelaySeconds(remaining, cancellationToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                return RunOutcome.Cancelled(completedRounds);
            }
            return RunOutcome.Cancelled(completedRounds);
        }

        /// <summary>
        /// Runs the same multi-point schedule through background controls only.
        /// It never accepts an IInputDriver and therefore cannot fall back to mouse input.
        /// </summary>
        public static async Task<RunOutcome> RunBackgroundAsync(
            ClickRunConfig config,
            IBackgroundClickActuator actuator,
            Action<int, int, ClickPoint> onTap,
            Action<int> onRound,
            CancellationToken cancellationToken)
        {
            if (actuator == null) throw new ArgumentNullException("actuator");
            Validation.ValidateClickConfig(config);
            int completedRounds = 0;
            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    List<ClickPoint> points = config.SnapshotPoints();
                    Stopwatch roundWatch = Stopwatch.StartNew();
                    for (int i = 0; i < points.Count; i++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        ClickPoint p = points[i];
                        if (i > 0) await DelaySeconds(p.DelayBeforeSeconds, cancellationToken).ConfigureAwait(false);
                        cancellationToken.ThrowIfCancellationRequested();
                        actuator.Invoke(i, p, cancellationToken);
                        cancellationToken.ThrowIfCancellationRequested();
                        if (onTap != null) onTap(completedRounds, i, p);
                    }
                    completedRounds++;
                    if (onRound != null) onRound(completedRounds);
                    if (config.TotalRounds.HasValue && completedRounds >= config.TotalRounds.Value)
                    {
                        return RunOutcome.Completed(completedRounds);
                    }
                    double remaining = Math.Max(0.0, config.MainIntervalSeconds - roundWatch.Elapsed.TotalSeconds);
                    if (remaining > 0.0005) await DelaySeconds(remaining, cancellationToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                return RunOutcome.Cancelled(completedRounds);
            }
            return RunOutcome.Cancelled(completedRounds);
        }

        public static Task<RunOutcome> RunLiveAsync(
            ClickRunConfig config,
            IInputDriver driver,
            Action<int, int, ClickPoint> onTap,
            Action<int> onRound,
            CancellationToken cancellationToken,
            IClickRoundSource liveSource)
        {
            return RunAsync(config, driver, onTap, onRound, cancellationToken, liveSource);
        }

        private static Task DelaySeconds(double seconds, CancellationToken cancellationToken)
        {
            int ms = (int)Math.Max(0, Math.Round(seconds * 1000.0));
            if (ms == 0) return Task.CompletedTask;
            return Task.Delay(ms, cancellationToken);
        }
    }

    public interface IClickRoundSource
    {
        List<ClickPoint> SnapshotPoints();
        double MainIntervalSeconds { get; }
        double GetDelay(int index, double fallback);
    }

    public static class SwipeScheduler
    {
        public static async Task<RunOutcome> RunAsync(
            SwipeRunConfig config,
            IInputDriver driver,
            Action<int, int> onPlay,
            Action<int> onRound,
            CancellationToken cancellationToken)
        {
            if (driver == null) throw new ArgumentNullException("driver");
            Validation.ValidateSwipeConfig(config);
            int completedRounds = 0;
            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    driver.Drag(config.Box, config.Gesture, cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    completedRounds++;
                    if (onPlay != null) onPlay(completedRounds, 0);
                    if (onRound != null) onRound(completedRounds);
                    if (config.TotalRounds.HasValue && completedRounds >= config.TotalRounds.Value)
                    {
                        return RunOutcome.Completed(completedRounds);
                    }
                    int waitMs = (int)Math.Max(0, Math.Round(config.IntervalSeconds * 1000.0));
                    if (waitMs > 0) await Task.Delay(waitMs, cancellationToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                return RunOutcome.Cancelled(completedRounds);
            }
            return RunOutcome.Cancelled(completedRounds);
        }
    }
}
