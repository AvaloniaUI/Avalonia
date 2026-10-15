using System;
using System.Threading;
using Avalonia.Browser.Interop;
using Avalonia.Rendering;

namespace Avalonia.Browser.Rendering;

internal class BrowserRenderTimer : IRenderTimer
{
    private readonly object _lock = new();
    private volatile Action<TimeSpan>? _tick;
    private SynchronizationContext? _timerContext;
    private int _timerThreadId = -1;

    public BrowserRenderTimer(bool isBackground)
    {
        RunsInBackground = isBackground;
    }

    public bool RunsInBackground { get; }

    public Action<TimeSpan>? Tick
    {
        set
        {
            if (!BrowserWindowingPlatform.IsThreadingEnabled)
                StartOnThisThread();

            lock (_lock)
            {
                _tick = value;

                // Setting null needs no action: the animation frame loop stops on its next frame.
                if (value is not null)
                    RequestAnimationFrames();
            }
        }
        get => _tick;
    }

    /// <summary>
    /// Binds the timer to the current thread, which requests and receives animation frames.
    /// </summary>
    public void StartOnThisThread()
    {
        lock (_lock)
        {
            if (_timerThreadId != -1)
                return;

            _timerThreadId = Environment.CurrentManagedThreadId;
            _timerContext = SynchronizationContext.Current;
            TimerHelper.AnimationFrame = RenderFrameCallback;

            if (_tick is not null)
                RequestAnimationFrames();
        }
    }

    private void RequestAnimationFrames()
    {
        if (_timerThreadId == -1)
        {
            // Not bound yet, StartOnThisThread will start the loop.
            return;
        }

        if (Environment.CurrentManagedThreadId == _timerThreadId)
            TimerHelper.RequestAnimationFrames();
        else
            _timerContext?.Post(static _ => TimerHelper.RequestAnimationFrames(), null);
    }

    private bool RenderFrameCallback(double timestamp)
    {
        _tick?.Invoke(TimeSpan.FromMilliseconds(timestamp));
        return _tick is not null;
    }
}
