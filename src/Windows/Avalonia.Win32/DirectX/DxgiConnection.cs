using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Platform;
using Avalonia.Platform.Surfaces;
using Avalonia.Logging;
using Avalonia.OpenGL.Egl;
using Avalonia.Rendering;

using MicroCom.Runtime;

using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

using static Avalonia.Win32.DirectX.DirectXUnmanagedMethods;
using static Avalonia.Win32.Interop.UnmanagedMethods;

namespace Avalonia.Win32.DirectX
{
    internal unsafe class DxgiConnection : IRenderTimer, IWindowsSurfaceFactory
    {
        public const uint ENUM_CURRENT_SETTINGS = unchecked((uint)(-1));

        public bool RunsInBackground => true;

        private volatile Action<TimeSpan>? _tick;
        private readonly object _syncLock;
        private readonly AutoResetEvent _wakeEvent = new(false);
        private volatile bool _stopped = true;

        private IDXGIOutput? _output;

        // The monitor each render target last drew on, and how many targets are on each monitor.
        private readonly Dictionary<DxgiRenderTarget, IntPtr> _targetMonitors = new();
        private readonly Dictionary<IntPtr, int> _activeMonitors = new();
        private volatile bool _reselectOutput;

        private Stopwatch? _stopwatch;
        private const string LogArea = "DXGI";

        public DxgiConnection(object syncLock)
        {
            _syncLock = syncLock;
        }

        public Action<TimeSpan>? Tick
        {
            get => _tick;
            set
            {
                if (value != null)
                {
                    _tick = value;
                    _stopped = false;
                    _wakeEvent.Set();
                }
                else
                {
                    _stopped = true;
                    _tick = null;
                }
            }
        }
        
        public static bool TryCreateAndRegister()
        {
            try
            {
                TryCreateAndRegisterCore();
                return true;
            }
            catch (Exception ex)
            {
                Logger.TryGet(LogEventLevel.Error, LogArea)
                    ?.Log(null, "Unable to establish Dxgi: {0}", ex);
                return false;
            }
        }

        private void RunLoop()
        {
            _stopwatch = Stopwatch.StartNew();
            try
            {
                GetBestOutputToVWaitOn();
            }
            catch (Exception ex)
            {
                Logger.TryGet(LogEventLevel.Error, LogArea)
                                    ?.Log(this, $"Failed to wait for vblank, Exception: {ex.Message}, HRESULT = {ex.HResult}");
            }

            while (true)
            {
                try
                {
                    if (_stopped)
                        _wakeEvent.WaitOne();

                    lock (_syncLock)
                    {
                        if (_reselectOutput)
                        {
                            _reselectOutput = false;
                            GetBestOutputToVWaitOn();
                        }

                        if (_output is not null)
                        {
                            try
                            {
                                _output.WaitForVBlank();
                            }
                            catch (Exception ex)
                            {
                                Logger.TryGet(LogEventLevel.Error, LogArea)
                                    ?.Log(this, $"Failed to wait for vblank, Exception: {ex.Message}, HRESULT = {ex.HResult}");
                                _output.Dispose();
                                _output = null;
                                GetBestOutputToVWaitOn();
                            }
                        }
                        else
                        {
                            // well since that obviously didn't work, then let's use the lowest-common-denominator instead 
                            // for reference, this has never happened on my machine,
                            // but theoretically someone could have a weirder setup out there 
                            DwmFlush();
                        }
                        _tick?.Invoke(_stopwatch.Elapsed);
                    }
                }
                catch (Exception ex)
                {
                    Logger.TryGet(LogEventLevel.Error, LogArea)
                                    ?.Log(this, $"Failed to wait for vblank, Exception: {ex.Message}, HRESULT = {ex.HResult}");
                }
            }
        }

        internal void SetTargetMonitor(DxgiRenderTarget target, IntPtr monitor)
        {
            lock (_targetMonitors)
            {
                if (_targetMonitors.TryGetValue(target, out var previous))
                {
                    if (previous == monitor)
                        return;
                    RemoveActiveMonitor(previous);
                }

                _targetMonitors[target] = monitor;
                _activeMonitors.TryGetValue(monitor, out var count);
                _activeMonitors[monitor] = count + 1;
                if (count == 0)
                    _reselectOutput = true;
            }
        }

        internal void RemoveTarget(DxgiRenderTarget target)
        {
            lock (_targetMonitors)
            {
                if (_targetMonitors.Remove(target, out var monitor))
                    RemoveActiveMonitor(monitor);
            }
        }

        private void RemoveActiveMonitor(IntPtr monitor)
        {
            var count = _activeMonitors[monitor] - 1;
            if (count > 0)
            {
                _activeMonitors[monitor] = count;
                return;
            }

            _activeMonitors.Remove(monitor);
            _reselectOutput = true;
        }

        internal static void DisplaysChanged()
        {
            if (AvaloniaLocator.Current.GetService<IWindowsSurfaceFactory>() is DxgiConnection connection)
                connection._reselectOutput = true;
        }

        // Selects the output with the highest refresh rate among the monitors that windows render on.
        // All outputs are candidates while no window renders, or when none of those monitors has an output.
        private void GetBestOutputToVWaitOn()
        {
            HashSet<IntPtr> activeMonitors;
            lock (_targetMonitors)
                activeMonitors = new HashSet<IntPtr>(_activeMonitors.Keys);

            _output?.Dispose();
            _output = null;

            IDXGIOutput? bestActiveOutput = null;
            IDXGIOutput? bestOutput = null;
            uint bestActiveRefreshRate = 0;
            uint bestRefreshRate = 0;

            try
            {
                // IDXGIFactory Guid: [Guid("7B7166EC-21C7-44AE-B21A-C9AE321AE369")]
                Guid factoryGuid = MicroComRuntime.GetGuidFor(typeof(IDXGIFactory));
                CreateDXGIFactory(ref factoryGuid, out var factPointer);

                using var fact = MicroComRuntime.CreateProxyFor<IDXGIFactory>(factPointer, true);

                void* adapterPointer = null;

                ushort adapterIndex = 0;

                Dictionary<HMONITOR /*MonitorHandler*/, uint /*Frequency*/> monitorFrequencies = GetAllMonitorFrequencies();

                // this looks odd, but that's just how one enumerates adapters in DXGI
                while (fact.EnumAdapters(adapterIndex, &adapterPointer) == 0)
                {
                    using var adapter = MicroComRuntime.CreateProxyFor<IDXGIAdapter>(adapterPointer, true);
                    void* outputPointer = null;
                    ushort outputIndex = 0;
                    while (adapter.EnumOutputs(outputIndex, &outputPointer) == 0)
                    {
                        using var output = MicroComRuntime.CreateProxyFor<IDXGIOutput>(outputPointer, true);
                        DXGI_OUTPUT_DESC outputDesc = output.Desc;

                        var hMonitor = new HMONITOR(outputDesc.Monitor.Value);

                        var frequency = monitorFrequencies.TryGetValue(hMonitor, out uint frequencyValue) ? frequencyValue : 0;

                        if (bestRefreshRate < frequency)
                        {
                            bestOutput?.Dispose();
                            bestOutput = MicroComRuntime.CloneReference(output);
                            bestRefreshRate = frequency;
                        }

                        if (bestActiveRefreshRate < frequency && activeMonitors.Contains((IntPtr)outputDesc.Monitor.Value))
                        {
                            bestActiveOutput?.Dispose();
                            bestActiveOutput = MicroComRuntime.CloneReference(output);
                            bestActiveRefreshRate = frequency;
                        }

                        // and then increment index to move onto the next monitor
                        outputIndex++;
                    }
                    // and then increment index to move onto the next display adapater
                    adapterIndex++;
                }
            }
            catch
            {
                bestActiveOutput?.Dispose();
                bestOutput?.Dispose();
                throw;
            }

            if (bestActiveOutput is not null)
            {
                bestOutput?.Dispose();
                _output = bestActiveOutput;
            }
            else
            {
                _output = bestOutput;
            }
        }

        private unsafe Dictionary<HMONITOR /*MonitorHandler*/, uint /*Frequency*/> GetAllMonitorFrequencies()
        {
            var monitorHandlers = ScreenImpl.GetAllDisplayMonitorHandlers();
            var dictionary = new Dictionary<HMONITOR /*MonitorHandler*/, uint /*Frequency*/>(monitorHandlers.Count);

            foreach (var monitorHandler in monitorHandlers)
            {
                var info = MONITORINFOEX.Create();
                var hMonitor = new HMONITOR(monitorHandler);
                PInvoke.GetMonitorInfo(hMonitor, (MONITORINFO*)&info);

                var deviceMode = new DEVMODEW
                {
                    dmFields = DEVMODE_FIELD_FLAGS.DM_DISPLAYORIENTATION | DEVMODE_FIELD_FLAGS.DM_DISPLAYFREQUENCY,
                    dmSize = (ushort)Marshal.SizeOf<DEVMODEW>()
                };
                PInvoke.EnumDisplaySettings(info.szDevice.ToString(), ENUM_DISPLAY_SETTINGS_MODE.ENUM_CURRENT_SETTINGS,
                    ref deviceMode);

                var frequency = deviceMode.dmDisplayFrequency;

                dictionary[hMonitor] = frequency;
            }

            return dictionary;
        }

        // Used the windows composition as a blueprint for this startup/creation 
        private static bool TryCreateAndRegisterCore()
        {
            var tcs = new TaskCompletionSource<bool>();
            var pumpLock = new object();
            var thread = new System.Threading.Thread(() =>
            {
                try
                {
                    var connection = new DxgiConnection(pumpLock);

                    AvaloniaLocator.CurrentMutable.Bind<IWindowsSurfaceFactory>().ToConstant(connection);
                    AvaloniaLocator.CurrentMutable.Bind<IRenderLoop>().ToConstant(RenderLoop.FromTimer(connection));
                    tcs.SetResult(true);
                    connection.RunLoop();
                }
                catch (Exception ex)
                {
                    tcs.SetException(ex);
                }
            });
            thread.IsBackground = true;
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Name = "DxgiRenderTimerLoop";
            thread.Start();
            // block until 
            return tcs.Task.Result;
        }

        public bool RequiresNoRedirectionBitmap => false;
        public IPlatformRenderSurface CreateSurface(EglGlPlatformSurface.IEglWindowGlPlatformSurfaceInfo info) => new DxgiSwapchainWindow(this, info);
    }
}
