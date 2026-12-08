using System;
using System.Diagnostics;
using System.Threading;
using Avalonia.Metadata;

namespace Avalonia.Rendering
{
    [PrivateApi]
    public class SleepLoopRenderTimer : IRenderTimer, IDisposable
    {
        private const int Stopped = 0;
        private const int Running = 1;
        private const int Disposed = 2;

        private volatile Action<TimeSpan>? _tick;
        private volatile int _state = Stopped;
        private bool _threadStarted;
        private readonly AutoResetEvent _wakeEvent = new(false);
        private readonly Stopwatch _st = Stopwatch.StartNew();
        private volatile int _desiredFps;

        public SleepLoopRenderTimer(int fps)
        {
            DesiredFps = fps;
        }

        public int DesiredFps
        {
            get => _desiredFps;
            set
            {
                ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
                _desiredFps = value;
            }
        }

        public Action<TimeSpan>? Tick
        {
            get => _tick;
            set
            {
                if (value != null)
                {
                    if (Interlocked.CompareExchange(ref _state, Running, Stopped) == Disposed)
                        return;

                    _tick = value;
                    if (!_threadStarted)
                    {
                        _threadStarted = true;
                        new Thread(LoopProc) { IsBackground = true }.Start();
                    }
                    else
                    {
                        _wakeEvent.Set();
                    }
                }
                else
                {
                    Interlocked.CompareExchange(ref _state, Stopped, Running);
                    _tick = null;
                }
            }
        }

        public bool RunsInBackground => true;

        public void Dispose()
        {
            _state = Disposed;
            _tick = null;
            _wakeEvent.Set();
        }

        void LoopProc()
        {
            var lastTick = _st.Elapsed;
            while (true)
            {
                var state = _state;
                if (state == Disposed)
                    return;

                if (state == Stopped)
                    _wakeEvent.WaitOne();

                var now = _st.Elapsed;
                var tickInterval = TimeSpan.FromSeconds(1d / _desiredFps);
                var timeTillNextTick = lastTick + tickInterval - now;
                if (timeTillNextTick.TotalMilliseconds > 1)
                    _wakeEvent.WaitOne(timeTillNextTick);
                lastTick = now = _st.Elapsed;

                _tick?.Invoke(now);
            }
        }
    }
}
