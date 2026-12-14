using System;
using System.Text;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Logging;
using Avalonia.Platform;
using Avalonia.Threading;

namespace Avalonia.X11
{
    internal unsafe class X11PlatformLifetimeEvents : IDisposable, IPlatformLifetimeEventsImpl
    {
        private readonly AvaloniaX11Platform _platform;
        private const nuint SmcSaveYourselfProcMask = 1;
        private const nuint SmcDieProcMask = 2;
        private const nuint SmcSaveCompleteProcMask = 4;
        private const nuint SmcShutdownCancelledProcMask = 8;

        private static readonly ConcurrentDictionary<IntPtr, X11PlatformLifetimeEvents> s_nativeToManagedMapper =
            new ConcurrentDictionary<IntPtr, X11PlatformLifetimeEvents>();

        private static readonly SMLib.SmcSaveYourselfProc s_saveYourselfProcDelegate = SmcSaveYourselfHandler;
        private static readonly SMLib.SmcDieProc s_dieDelegate = SmcDieHandler;

        private static readonly SMLib.SmcShutdownCancelledProc
            s_shutdownCancelledDelegate = SmcShutdownCancelledHandler;

        private static readonly SMLib.SmcSaveCompleteProc s_saveCompleteDelegate = SmcSaveCompleteHandler;
        private static readonly SMLib.SmcInteractProc s_smcInteractDelegate = StaticInteractHandler;
        private static readonly SMLib.SmcErrorHandler s_smcErrorHandlerDelegate = StaticErrorHandler;
        private static readonly ICELib.IceErrorHandler s_iceErrorHandlerDelegate = StaticErrorHandler;
        private static readonly ICELib.IceIOErrorHandler s_iceIoErrorHandlerDelegate = StaticIceIOErrorHandler;
        private static readonly SMLib.IceWatchProc s_iceWatchProcDelegate = IceWatchHandler;

        private static SMLib.SmcCallbacks s_callbacks = new SMLib.SmcCallbacks()
        {
            ShutdownCancelled = Marshal.GetFunctionPointerForDelegate(s_shutdownCancelledDelegate),
            Die = Marshal.GetFunctionPointerForDelegate(s_dieDelegate),
            SaveYourself = Marshal.GetFunctionPointerForDelegate(s_saveYourselfProcDelegate),
            SaveComplete = Marshal.GetFunctionPointerForDelegate(s_saveCompleteDelegate)
        };

        private readonly CancellationTokenSource _cancellationTokenSource = new CancellationTokenSource();
        private readonly IntPtr _currentIceConn;
        private IntPtr _currentSmcConn;

        private bool _saveYourselfPhase;

        internal X11PlatformLifetimeEvents(AvaloniaX11Platform platform)
        {
            _platform = platform;
            
            if (ICELib.IceAddConnectionWatch(
                    Marshal.GetFunctionPointerForDelegate(s_iceWatchProcDelegate),
                    IntPtr.Zero) == 0)
            {
                Logger.TryGet(LogEventLevel.Warning, LogArea.X11Platform)?.Log(this,
                    "SMLib was unable to add an ICE connection watcher.");
                return;
            }

            byte[] errorBuf = new byte[255];
            IntPtr clientIdRet = IntPtr.Zero;
            var smcConn = SMLib.SmcOpenConnection(null,
                IntPtr.Zero, 1, 0,
                SmcSaveYourselfProcMask |
                SmcSaveCompleteProcMask |
                SmcShutdownCancelledProcMask |
                SmcDieProcMask,
                ref s_callbacks,
                null,
                ref clientIdRet,
                errorBuf.Length,
                errorBuf);

            if (smcConn == IntPtr.Zero)
            {
                Logger.TryGet(LogEventLevel.Warning, LogArea.X11Platform)?.Log(this,
                    $"SMLib/ICELib reported a new error: {Encoding.ASCII.GetString(errorBuf)}");
                return;
            }

            if (!s_nativeToManagedMapper.TryAdd(smcConn, this))
            {
                Logger.TryGet(LogEventLevel.Warning, LogArea.X11Platform)?.Log(this,
                    "SMLib was unable to add this instance to the native to managed map.");
                return;
            }

            _ = SMLib.SmcSetErrorHandler(Marshal.GetFunctionPointerForDelegate(s_smcErrorHandlerDelegate));
            _ = ICELib.IceSetErrorHandler(Marshal.GetFunctionPointerForDelegate(s_iceErrorHandlerDelegate));
            _ = ICELib.IceSetIOErrorHandler(Marshal.GetFunctionPointerForDelegate(s_iceIoErrorHandlerDelegate));

            _currentSmcConn = smcConn;
            _currentIceConn = SMLib.SmcGetIceConnection(smcConn);

            SetSessionManagerProperties(smcConn);

            Task.Run(() =>
            {
                var token = _cancellationTokenSource.Token;
                while (!token.IsCancellationRequested) HandleRequests();
            }, _cancellationTokenSource.Token);
        }

        private void SetSessionManagerProperties(IntPtr smcConn)
        {
            var program = GetProgramName();
            var processId = Environment.ProcessId.ToString(CultureInfo.InvariantCulture);
            var commandLine = GetCommandLine();
            var allocations = new List<IntPtr>(64);

            try
            {
                fixed (byte* pProgram = "Program\0"u8,
                       pUserId = "UserID\0"u8,
                       pProcessId = "ProcessID\0"u8,
                       pRestartCommand = "RestartCommand\0"u8,
                       pCloneCommand = "CloneCommand\0"u8,
                       pRestartStyleHint = "RestartStyleHint\0"u8,
                       pCard8 = "CARD8\0"u8,
                       pArray8 = "ARRAY8\0"u8,
                       pListOfArray8 = "LISTofARRAY8\0"u8)
                {
                    var props = new (IntPtr Name, IntPtr Type, byte[][] Values)[]
                    {
                        ((IntPtr)pProgram, (IntPtr)pArray8, [Encoding.UTF8.GetBytes(program)]),
                        ((IntPtr)pUserId, (IntPtr)pArray8, [Encoding.UTF8.GetBytes(Environment.UserName)]),
                        ((IntPtr)pProcessId, (IntPtr)pArray8, [Encoding.ASCII.GetBytes(processId)]),
                        ((IntPtr)pRestartCommand, (IntPtr)pListOfArray8, commandLine),
                        ((IntPtr)pCloneCommand, (IntPtr)pListOfArray8, commandLine),
                        ((IntPtr)pRestartStyleHint, (IntPtr)pCard8, [[SMLib.SmRestartNever]])
                    };

                    var nativeProps = new SMLib.SmProp[props.Length];
                    var nativePropPointers = new SMLib.SmProp*[props.Length];

                    fixed (SMLib.SmProp* pNativeProps = nativeProps)
                    {
                        for (var i = 0; i < props.Length; i++)
                        {
                            var (name, type, values) = props[i];

                            var nativeValues = Alloc<SMLib.SmPropValue>(values.Length, out var nativeValuesAddress);
                            for (var j = 0; j < values.Length; j++)
                            {
                                var value = values[j];
                                value.CopyTo(Alloc<byte>(value.Length, out var nativeValueAddress));
                                nativeValues[j] = new SMLib.SmPropValue
                                {
                                    Length = value.Length,
                                    Value = nativeValueAddress
                                };
                            }

                            nativeProps[i] = new SMLib.SmProp
                            {
                                Name = (byte*)name,
                                Type = (byte*)type,
                                NumVals = values.Length,
                                Vals = (SMLib.SmPropValue*)nativeValuesAddress
                            };
                            nativePropPointers[i] = pNativeProps + i;
                        }

                        SMLib.SmcSetProperties(smcConn, props.Length, nativePropPointers);
                    }
                }
            }
            catch (Exception e)
            {
                Logger.TryGet(LogEventLevel.Warning, LogArea.X11Platform)?.Log(this,
                    "Unable to set the session management properties: {Exception}", e);
            }
            finally
            {
                foreach (var allocation in allocations)
                    Marshal.FreeHGlobal(allocation);
            }

            Span<T> Alloc<T>(int count, out IntPtr address) where T : unmanaged
            {
                address = Marshal.AllocHGlobal(Math.Max(count * sizeof(T), 1));
                allocations.Add(address);
                return new Span<T>((void*)address, count);
            }
        }

        private string GetProgramName()
        {
            var program = _platform.Options.SessionManagementProgramName;
            if (string.IsNullOrEmpty(program))
                program = Assembly.GetEntryAssembly()?.GetName().Name;
            if (string.IsNullOrEmpty(program))
                program = Path.GetFileName(Environment.ProcessPath);
            if (string.IsNullOrEmpty(program))
                program = "Avalonia";
            return program;
        }

        private static byte[][] GetCommandLine()
        {
            // Prefer the real argv: Environment.GetCommandLineArgs() replaces its first element with the managed assembly path.
            // See https://github.com/dotnet/runtime/pull/131671 (fixed in .NET 11)
            const string procCmdLinePath = "/proc/self/cmdline";

            if (File.Exists(procCmdLinePath))
            {
                try
                {
                    var cmdLine = File.ReadAllBytes(procCmdLinePath);
                    var procArgs = new List<byte[]>();
                    var start = 0;

                    for (var i = 0; i < cmdLine.Length; i++)
                    {
                        if (cmdLine[i] != 0)
                            continue;
                        procArgs.Add(cmdLine.AsSpan(start, i - start).ToArray());
                        start = i + 1;
                    }

                    if (start < cmdLine.Length)
                        procArgs.Add(cmdLine.AsSpan(start).ToArray());

                    if (procArgs.Count > 0)
                        return procArgs.ToArray();
                }
                catch (Exception e)
                {
                    Logger.TryGet(LogEventLevel.Warning, LogArea.X11Platform)
                        ?.Log(null, "Unable to read {Path}: {Exception}", procCmdLinePath, e);
                }
            }

            var args = Environment.GetCommandLineArgs();
            var result = new byte[args.Length][];
            for (var i = 0; i < args.Length; i++)
                result[i] = Encoding.UTF8.GetBytes(args[i]);
            return result;
        }

        public void Dispose()
        {
            // Reachable from the Die callback, from HandleRequests() and from platform teardown,
            // but SmcCloseConnection frees both the SmcConn and its IceConn.
            var smcConn = Interlocked.Exchange(ref _currentSmcConn, IntPtr.Zero);
            if (smcConn == IntPtr.Zero) return;

            // The pump would otherwise keep using the IceConn we are about to free.
            _cancellationTokenSource.Cancel();

            s_nativeToManagedMapper.TryRemove(smcConn, out _);

            _ = SMLib.SmcCloseConnection(smcConn, 1,
                new[] { $"{nameof(X11PlatformLifetimeEvents)} was disposed in managed code." });
        }

        private static void SmcSaveCompleteHandler(IntPtr smcConn, IntPtr clientData)
        {
            GetInstance(smcConn)?.SaveCompleteHandler();
        }

        private static X11PlatformLifetimeEvents? GetInstance(IntPtr smcConn)
        {
            return s_nativeToManagedMapper.TryGetValue(smcConn, out var instance) ? instance : null;
        }

        private static void SmcShutdownCancelledHandler(IntPtr smcConn, IntPtr clientData)
        {
            GetInstance(smcConn)?.ShutdownCancelledHandler();
        }

        private static void SmcDieHandler(IntPtr smcConn, IntPtr clientData)
        {
            GetInstance(smcConn)?.DieHandler();
        }

        private static void SmcSaveYourselfHandler(IntPtr smcConn, IntPtr clientData, int saveType,
            bool shutdown, int interactStyle, bool fast)
        {
            GetInstance(smcConn)?.SaveYourselfHandler(smcConn, clientData, shutdown, fast);
        }

        private static void StaticInteractHandler(IntPtr smcConn, IntPtr clientData)
        {
            GetInstance(smcConn)?.InteractHandler(smcConn);
        }

        private static void StaticIceIOErrorHandler(IntPtr iceConn)
        {
            Logger.TryGet(LogEventLevel.Warning, LogArea.X11Platform)?.Log(null,
                "ICELib reported an unknown IO Error.");
        }

        private static void StaticErrorHandler(IntPtr smcConn, bool swap, int offendingMinorOpcode,
            nuint offendingSequence, int errorClass, int severity, IntPtr values)
        {
            GetInstance(smcConn)
                ?.ErrorHandler(swap, offendingMinorOpcode, offendingSequence, errorClass, severity, values);
        }

        // ReSharper disable UnusedParameter.Local
        private void ErrorHandler(bool swap, int offendingMinorOpcode, nuint offendingSequence, int errorClass,
            int severity, IntPtr values)
        {
            Logger.TryGet(LogEventLevel.Warning, LogArea.X11Platform)?.Log(this,
                "SMLib reported an error:" +
                $" severity {severity:X}" +
                $" mOpcode {offendingMinorOpcode:X}" +
                $" mSeq {offendingSequence:X}" +
                $" errClass {errorClass:X}.");
        }

        private void HandleRequests()
        {
            if (_cancellationTokenSource.IsCancellationRequested) return;

            if (ICELib.IceProcessMessages(_currentIceConn, out _, out _) ==
                ICELib.IceProcessMessagesStatus.IceProcessMessagesIoError)
            {
                Logger.TryGet(LogEventLevel.Warning, LogArea.X11Platform)?.Log(this,
                    "SMLib lost its underlying ICE connection.");
                Dispose();
            }
        }

        private void SaveCompleteHandler()
        {
            _saveYourselfPhase = false;
        }

        private void ShutdownCancelledHandler()
        {
            var smcConn = _currentSmcConn;
            if (_saveYourselfPhase && smcConn != IntPtr.Zero)
                SMLib.SmcSaveYourselfDone(smcConn, true);
            _saveYourselfPhase = false;
        }

        private void DieHandler()
        {
            Dispose();
        }

        private void SaveYourselfHandler(IntPtr smcConn, IntPtr clientData, bool shutdown, bool fast)
        {
            if (_saveYourselfPhase)
            {
                SMLib.SmcSaveYourselfDone(smcConn, true);
            }

            _saveYourselfPhase = true;

            if (shutdown && !fast)
            {
                var _ = SMLib.SmcInteractRequest(smcConn, SMLib.SmDialogValue.SmDialogError,
                    Marshal.GetFunctionPointerForDelegate(s_smcInteractDelegate),
                    clientData);
            }
            else
            {
                SMLib.SmcSaveYourselfDone(smcConn, true);
                _saveYourselfPhase = false;
            }
        }

        private void InteractHandler(IntPtr smcConn)
        {
            Dispatcher.UIThread.Post(ActualInteractHandler, smcConn);
        }

        private void ActualInteractHandler(object? state)
        {
            if (state is IntPtr smcConn)
            {
                var e = new ShutdownRequestedEventArgs()
                {
                    IsOSShutdown = true,
                };

                if (_platform.Options.EnableSessionManagement)
                {
                    ShutdownRequested?.Invoke(this, e);
                }

                SMLib.SmcInteractDone(smcConn, e.Cancel);

                if (e.Cancel)
                {
                    return;
                }

                _saveYourselfPhase = false;

                SMLib.SmcSaveYourselfDone(smcConn, true);
            }
        }

        private static void IceWatchHandler(IntPtr iceConn, IntPtr clientData, bool opening, IntPtr* watchData)
        {
            if (!opening) return;

            ICELib.IceRemoveConnectionWatch(Marshal.GetFunctionPointerForDelegate(s_iceWatchProcDelegate),
                IntPtr.Zero);
        }

        public event EventHandler<ShutdownRequestedEventArgs>? ShutdownRequested;
    }
}
