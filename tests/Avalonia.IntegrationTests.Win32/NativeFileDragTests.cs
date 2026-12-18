using System;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Input;
using Avalonia.MicroCom;
using Avalonia.Threading;
using Avalonia.Win32;
using Avalonia.Win32.Win32Com;
using MicroCom.Runtime;
using Xunit;
using Native = Avalonia.Win32.Interop.UnmanagedMethods;
using OleDataObject = Avalonia.Win32.Win32Com.IDataObject;

namespace Avalonia.IntegrationTests.Win32;

[CollectionDefinition(nameof(NativeFileDragTests), DisableParallelization = true)]
public class NativeFileDragCollection
{
}

[Collection(nameof(NativeFileDragTests))]
public class NativeFileDragTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private const uint MouseMove = 0x0001, LeftDown = 0x0002, LeftUp = 0x0004;

    public static bool AllowInput => Environment.GetEnvironmentVariable("AVALONIA_TEST_WIN32_INPUT") == "1";

    [Theory(Skip = "Sends real mouse input; set AVALONIA_TEST_WIN32_INPUT=1 on a disposable interactive desktop.",
        SkipUnless = nameof(AllowInput))]
    [InlineData(DragDropEffects.Copy, true)]
    [InlineData(DragDropEffects.Copy | DragDropEffects.Move, false)]
    public void ActualOleDragReturnsToTheDispatcherBeforeAsyncExtraction(DragDropEffects effects, bool asynchronous)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try { RunDrag(effects, asynchronous); }
            catch (Exception ex) { failure = ExceptionDispatchInfo.Capture(ex); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)), "The OLE STA did not finish.");
        failure?.Throw();
    }

    private static void RunDrag(DragDropEffects effects, bool asynchronous)
    {
        Marshal.ThrowExceptionForHR((int)Native.OleInitialize(IntPtr.Zero));
        try
        {
            using var file = new AsyncFileDragDataObjectTests.DragFile();
            using var entered = new ManualResetEventSlim();
            using var extract = new ManualResetEventSlim();
            using var target = new FileDropTarget(entered, extract);
            using (var host = new SimpleWindow(null))
            {
                var window = host.Handle;
                Assert.True(Native.SetWindowPos(window, Native.WindowPosZOrder.HWND_TOPMOST,
                    100, 100, 300, 240, Native.SetWindowPosFlags.SWP_SHOWWINDOW));
                Marshal.ThrowExceptionForHR((int)Native.RegisterDragDrop(window, target.GetNativeIntPtr<IDropTarget>()));
                try
                {
                    Assert.True(Native.GetCursorPos(out var original));
                    var point = new Native.POINT { X = 100, Y = 90 };
                    Assert.True(Native.ClientToScreen(window, ref point));
                    Native.SetForegroundWindow(window);
                    Assert.True(SetCursorPos(point.X, point.Y));
                    Task? driver = null;
                    try
                    {
                        SendMouse(LeftDown);
                        WaitForPress(window);
                        driver = Task.Run(() =>
                        {
                            try
                            {
                                var watch = Stopwatch.StartNew();
                                while (watch.Elapsed < Timeout && !entered.Wait(25))
                                    SendMouse(MouseMove, 1);
                            }
                            finally { SendMouse(LeftUp); }
                        });

                        var result = DragSource.StartDragDrop(file.Data, effects);
                        Assert.True(driver.Wait(Timeout + TimeSpan.FromSeconds(1)), "The input driver did not finish.");
                        driver.GetAwaiter().GetResult();
                        Assert.True(entered.IsSet, "OLE did not find the registered drop target.");
                        Assert.Equal(asynchronous, target.Worker is not null);
                        if (target.Worker is { } worker)
                        {
                            Assert.False(result.IsCompleted);
                            var dispatcher = Dispatcher.CurrentDispatcher;
                            dispatcher.Post(extract.Set);
                            dispatcher.RunJobs();
                            PumpUntil(worker);
                            Assert.Equal(file.Path, worker.GetAwaiter().GetResult());
                        }
                        else
                        {
                            Assert.True(result.IsCompleted);
                            Assert.Equal(file.Path, target.SynchronousPath);
                        }

                        PumpUntil(result);
                        Assert.Equal(DragDropEffects.Copy, result.GetAwaiter().GetResult());
                    }
                    finally
                    {
                        if (driver is null)
                            SendMouse(LeftUp);
                        else if (!driver.IsCompleted)
                        {
                            entered.Set();
                            driver.Wait(Timeout);
                        }

                        extract.Set();
                        if (target.Worker is { IsCompleted: false } worker)
                            PumpUntil(worker);
                        SetCursorPos(original.X, original.Y);
                    }
                }
                finally { Native.RevokeDragDrop(window); }
            }
        }
        finally { OleUninitialize(); }
    }

    private static void WaitForPress(IntPtr window)
    {
        const uint mouseDown = (uint)Native.WindowsMessage.WM_LBUTTONDOWN;
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < Timeout)
        {
            if (Native.PeekMessage(out var message, window, mouseDown, mouseDown, 1))
            {
                Native.DispatchMessage(ref message);
                return;
            }
            Thread.Sleep(1);
        }
        Assert.Fail("The registered target did not receive the initial mouse press.");
    }

    private static void PumpUntil(Task task)
    {
        var watch = Stopwatch.StartNew();
        while (!task.IsCompleted && watch.Elapsed < Timeout)
        {
            while (Native.PeekMessage(out var message, IntPtr.Zero, 0, 0, 1))
                Native.DispatchMessage(ref message);
            Thread.Sleep(1);
        }
        Assert.True(task.IsCompleted, "The native drop operation did not complete.");
    }

    private sealed class FileDropTarget(ManualResetEventSlim entered, ManualResetEventSlim extract)
        : CallbackBase, IDropTarget
    {
        public Task<string?>? Worker { get; private set; }
        public string? SynchronousPath { get; private set; }

        public unsafe void DragEnter(OleDataObject data, int keys, Native.POINT point, DropEffect* effect)
        {
            *effect = DropEffect.Copy;
            entered.Set();
        }

        public unsafe void DragOver(int keys, Native.POINT point, DropEffect* effect) => *effect = DropEffect.Copy;

        public void DragLeave() { }

        public unsafe void Drop(OleDataObject data, int keys, Native.POINT point, DropEffect* effect)
        {
            *effect = DropEffect.Copy;
            IDataObjectAsyncCapability capability;
            try { capability = MicroComRuntime.QueryInterface<IDataObjectAsyncCapability>(data); }
            catch (COMException e) when (e.HResult == unchecked((int)0x80004002)) // E_NOINTERFACE
            {
                SynchronousPath = ReadPath(data);
                return;
            }

            var iid = MicroComRuntime.GetGuidFor(typeof(OleDataObject));
            using (capability)
            {
                Assert.NotEqual(0, capability.AsyncMode);
                Marshal.ThrowExceptionForHR(Native.CoMarshalInterThreadInterfaceInStream(
                    ref iid, data.GetNativeIntPtr<OleDataObject>(), out var stream));
                capability.StartOperation(null);
                Worker = Task.Run(() => Extract(stream, iid));
            }
        }

        private unsafe string? Extract(IntPtr stream, Guid iid)
        {
            Marshal.ThrowExceptionForHR(CoInitializeEx(IntPtr.Zero, 0));
            try
            {
                Marshal.ThrowExceptionForHR(Native.CoGetInterfaceAndReleaseStream(stream, ref iid, out var pointer));
                using var data = MicroComRuntime.CreateProxyFor<OleDataObject>(pointer, ownsHandle: true);
                using var capability = MicroComRuntime.QueryInterface<IDataObjectAsyncCapability>(data);
                try
                {
                    Assert.True(extract.Wait(Timeout), "The source dispatcher did not run while the worker was waiting.");
                    return ReadPath(data);
                }
                finally { capability.EndOperation(0, null, (int)DropEffect.Copy); }
            }
            finally { CoUninitialize(); }
        }

        private static string? ReadPath(OleDataObject data)
            => AsyncFileDragDataObjectTests.Read(data, (ushort)Native.ClipboardFormat.CF_HDROP, fileDrop: true);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public MouseInput Mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int X, Y;
        public uint MouseData, Flags, Time;
        public UIntPtr ExtraInfo;
    }

    private static void SendMouse(uint flags, int x = 0)
    {
        var input = new Input { Type = 0, Mouse = new MouseInput { Flags = flags, X = x } };
        Assert.Equal(1u, SendInput(1, ref input, Marshal.SizeOf<Input>()));
    }

    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern uint SendInput(uint count, ref Input input, int size);
    [DllImport("ole32.dll")] private static extern void OleUninitialize();
    [DllImport("ole32.dll")] private static extern int CoInitializeEx(IntPtr reserved, uint flags);
    [DllImport("ole32.dll")] private static extern void CoUninitialize();
}
