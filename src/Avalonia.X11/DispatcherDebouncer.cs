using System;
using System.Diagnostics;
using Avalonia.Threading;

namespace Avalonia.X11;

/// <summary>
/// Limits how frequently a callback runs on the UI thread dispatcher.
/// </summary>
internal sealed class DispatcherDebouncer(
    Action callback, TimeSpan delay, TimeSpan maxDelay, DispatcherPriority priority)
{
    private IDisposable? _timer;
    private long _firstDelayedRequest;
    private long? _lastRun;

    /// <summary>
    /// Runs the callback immediately if it did not run during the last delay period.
    /// If it did, this is the same as <see cref="RequestDelayed"/>.
    /// </summary>
    public void Request()
    {
        if (_lastRun is { } lastRun && Stopwatch.GetElapsedTime(lastRun) < delay)
            RequestDelayed();
        else
            Run();
    }

    /// <summary>
    /// Runs the callback after the delay. Each request starts the delay again, but the call
    /// is never later than the maximum delay after the first request.
    /// </summary>
    public void RequestDelayed()
    {
        if (_timer == null)
            _firstDelayedRequest = Stopwatch.GetTimestamp();

        var remaining = maxDelay - Stopwatch.GetElapsedTime(_firstDelayedRequest);
        // The pending call is due, so it must not start again.
        if (_timer != null && remaining <= TimeSpan.Zero)
            return;

        _timer?.Dispose();
        _timer = DispatcherTimer.RunOnce(Run, remaining < delay ? remaining : delay, priority);
    }

    public void Cancel()
    {
        _timer?.Dispose();
        _timer = null;
    }

    private void Run()
    {
        Cancel();
        _lastRun = Stopwatch.GetTimestamp();
        callback();
    }
}
