using System;
using System.Collections.Generic;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Platform;
using Avalonia.Platform.Surfaces;
using Avalonia.Threading;
using Avalonia.UnitTests;
using Avalonia.Wayland.Server;
using Avalonia.Wayland.Server.Persistent;
using Xunit;

namespace Avalonia.Wayland.UnitTests;

public class KeyboardRepeatTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Disabled_Owner_Does_Not_Repeat_After_Key_Release_Or_Leave(bool leave)
    {
        SkipIfNotLinux();

        using var app = UnitTestApplication.Start(TestServices.RealFocus);
        using var window = new TestWindow();
        PressCtrlO(window);
        window.DispatchPendingInput();
        window.Enable(false);
        if (leave)
            window.Events.OnKeyboardLeave();
        else
            ReleaseCtrlO(window);
        window.DispatchPendingInput();
        window.Enable(true);
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);
        Assert.Single(window.Keys);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Disabling_And_Reenabling_Owner_Preserves_Repeat_Until_Release(bool tickWhileDisabled)
    {
        SkipIfNotLinux();

        using var app = UnitTestApplication.Start(TestServices.RealFocus);
        var timer = new ManualTimerDispatcher();
        _ = new Dispatcher(timer);
        using var window = new TestWindow();

        PressCtrlO(window);
        window.DispatchPendingInput();
        window.Enable(false);
        if (tickWhileDisabled)
        {
            Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);
            timer.Advance(100);
        }
        Assert.Single(window.Keys);

        window.Enable(true);
        timer.Advance(100);
        Assert.True(window.Keys.Count >= 2);

        ReleaseCtrlO(window);
        window.DispatchPendingInput();
        var count = window.Keys.Count;
        timer.Advance(100);
        Assert.Equal(count, window.Keys.Count);
    }

    [Fact]
    public void Disabled_Owner_Does_Not_Receive_Repeat_Ticks()
    {
        SkipIfNotLinux();

        using var app = UnitTestApplication.Start(TestServices.RealFocus);
        using var window = new TestWindow();

        PressCtrlO(window);
        window.DispatchPendingInput();
        window.Enable(false);
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);
        Assert.Single(window.Keys);
    }

    [Fact]
    public void Key_Down_While_Disabled_Does_Not_Start_Repeat()
    {
        SkipIfNotLinux();

        using var app = UnitTestApplication.Start(TestServices.RealFocus);
        using var window = new TestWindow();

        window.Enable(false);
        PressCtrlO(window);
        window.DispatchPendingInput();
        window.Enable(true);
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);
        Assert.Empty(window.Keys);
    }

    [Fact]
    public void Other_Key_Down_While_Disabled_Stops_Previous_Repeat()
    {
        SkipIfNotLinux();

        using var app = UnitTestApplication.Start(TestServices.RealFocus);
        var timer = new ManualTimerDispatcher();
        _ = new Dispatcher(timer);
        using var window = new TestWindow();

        // Hold Ctrl+O, then disable the without losing keyboard focus (e.g. a dialog shown with ShowActivated=false).
        PressCtrlO(window);
        window.DispatchPendingInput();
        window.Enable(false);

        // A newer key-down takes over repeat, as it does while enabled, even though it isn't delivered.
        var bKeyInfo = new WaylandKeyInfo(Key.B, PhysicalKey.B, "b", "b", "b", null, default);
        window.Events.OnKeyDown(2, RawInputModifiers.None, bKeyInfo);
        window.DispatchPendingInput();
        window.Events.OnKeyUp(3, RawInputModifiers.None, bKeyInfo);
        window.DispatchPendingInput();

        window.Enable(true);
        timer.Advance(100);
        Assert.Single(window.Keys);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Enabled_Owner_Repeats_Until_Release_Or_Leave(bool leave)
    {
        SkipIfNotLinux();

        using var app = UnitTestApplication.Start(TestServices.RealFocus);
        using var window = new TestWindow();

        PressCtrlO(window);
        window.DispatchPendingInput();
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);
        Assert.True(window.Keys.Count >= 2);
        if (leave)
            window.Events.OnKeyboardLeave();
        else
            ReleaseCtrlO(window);
        window.DispatchPendingInput();
        var count = window.Keys.Count;
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);
        Assert.Equal(count, window.Keys.Count);
    }

    [Fact]
    public void Disposing_Sink_Stops_Repeat()
    {
        SkipIfNotLinux();

        using var app = UnitTestApplication.Start(TestServices.RealFocus);
        using var window = new TestWindow();

        PressCtrlO(window);
        window.DispatchPendingInput();
        window.Dispose();
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);
        Assert.Single(window.Keys);
    }

    private static void PressCtrlO(TestWindow window)
        => window.Events.OnKeyDown(1, RawInputModifiers.Control, CreateOKeyInfo());

    private static void ReleaseCtrlO(TestWindow window)
        => window.Events.OnKeyUp(2, RawInputModifiers.None, CreateOKeyInfo());

    private static WaylandKeyInfo CreateOKeyInfo()
        => new(Key.O, PhysicalKey.O, "o", "o", "o", null, default);

    private static void SkipIfNotLinux()
    {
        if (!OperatingSystem.IsLinux())
            Assert.Skip("The Wayland worker uses Linux eventfd.");
    }

    private sealed class ManualTimerDispatcher : IDispatcherImpl
    {
        public bool CurrentThreadIsLoopThread => true;
        public long Now { get; private set; }
        public event Action? Signaled;
        public event Action? Timer;

        public void Signal() { }
        public void UpdateTimer(long? dueTimeInMs) { }

        public void Advance(long milliseconds)
        {
            Now += milliseconds;
            Timer?.Invoke();
            Signaled?.Invoke();
            Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);
        }
    }

    private sealed class TestWindow : WindowBaseImpl
    {
        private readonly ManualRawEventGrouperDispatchQueue _queue;
        public List<RawKeyEventArgs> Keys { get; } = new();
        public IWSurfaceEventSink Events { get; }

        public TestWindow()
            : this(new ManualRawEventGrouperDispatchQueue())
        {
        }

        private TestWindow(ManualRawEventGrouperDispatchQueue queue)
            : base(new WaylandWorker(queue).Client)
        {
            _queue = queue;
            SetInputRoot(new TestRoot());
            CurrentSink = new TestSink(this);
            Events = CurrentSink;
            Events.OnKeyRepeatInfo(30, 0);
            Input = args =>
            {
                if (args is RawKeyEventArgs key)
                    Keys.Add(key);
            };
        }

        public void Enable(bool enabled) => IsEnabled = enabled;

        public void DispatchPendingInput()
        {
            while (_queue.HasJobs)
                _queue.DispatchNext();
        }

        public override IPlatformRenderSurface[] Surfaces => [];
        public override Size MaxAutoSizeHint => new(800, 600);
        internal override WXdgShellSurfaceProxy? SurfaceProxy => null;
        public override void Show(bool activate, bool isDialog) { }
        public override IPopupImpl? CreatePopup() => null;

        private sealed class TestSink(TestWindow parent) : Sink(parent)
        {
            protected override void DisconnectFromSurface() { }
        }
    }
}
