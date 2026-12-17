using System;
using System.Linq;
using System.Runtime.InteropServices;
using Avalonia.Threading;
using static Avalonia.X11.XLib;
using ActivationTrackingMode = Avalonia.X11.X11Globals.WindowActivationTrackingMode;

namespace Avalonia.X11;

/// <summary>
/// Detects the EWMH window manager and tracks its start, exit and replacement.
/// Events only select what to check. <see cref="Reconcile"/> is the only place that reads
/// the properties, changes <see cref="State"/> and raises <see cref="Changed"/>, and it
/// raises the event after the state is complete.
/// </summary>
internal sealed class X11WindowManagerTracker
{
    [Flags]
    private enum Checks
    {
        None = 0,
        // Read the root _NET_SUPPORTING_WM_CHECK and compare it with the known window.
        Root = 1,
        // A new WM_Sn owner can replace the root property after this check.
        ExpectReplacement = 4,
        WindowDestroyed = 8,
        NetSupported = 16,
        Name = 32
    }

    public sealed record WmState(
        // The validated _NET_SUPPORTING_WM_CHECK window, zero while no window manager is known.
        IntPtr Window,
        string? Name,
        IntPtr[]? NetSupported,
        ActivationTrackingMode ActivationTrackingMode);

    // This delay is needed to handle 2 scenarios:
    // 1) a race when WM sets _NET_SUPPORTING_WM_CHECK on its own window after the root one (spec allows it)
    // 2) to handle some poorly written broken X servers like Exceed TurboX that send PropertyNotify
    //    for _NET_SUPPORTING_WM_CHECK when any client attempts to read that property, which can cause 
    //    a feedback loop
    private static readonly TimeSpan s_rootCheckDelay = TimeSpan.FromSeconds(5);

    private readonly AvaloniaX11Platform _platform;
    private readonly X11Info _x11;
    private readonly IntPtr _rootWindow;
    private readonly DispatcherDebouncer _rootCheck;
    private IDisposable? _windowWatch;
    // The last root property value that failed validation.
    private IntPtr _rejectedWindow;

    public X11WindowManagerTracker(AvaloniaX11Platform platform, IntPtr rootWindow)
    {
        _platform = platform;
        _x11 = platform.Info;
        _rootWindow = rootWindow;
        _rootCheck = new DispatcherDebouncer(() => Reconcile(Checks.Root),
            s_rootCheckDelay, s_rootCheckDelay * 2, DispatcherPriority.Input);

        State = new WmState(IntPtr.Zero, null, null, GetActivationTrackingMode(IntPtr.Zero, null));
        Reconcile(Checks.Root);
    }

    public WmState State { get; private set; }

    /// <summary>
    /// Raised after <see cref="State"/> changed. The arguments are the previous state and
    /// a flag that tells if the window manager itself changed.
    /// </summary>
    public event Action<WmState, bool>? Changed;

    public void OnRootPropertyChanged(IntPtr atom)
    {
        if (atom != _x11.Atoms._NET_SUPPORTING_WM_CHECK && atom != _x11.Atoms._NET_SUPPORTED)
            return;

        if (State.Window == IntPtr.Zero)
        {
            // A new window manager can get the window id of the previous one.
            _rejectedWindow = IntPtr.Zero;

            // The first event after a quiet period gets a check with no delay,
            // so a window manager that starts after the application is found at once.
            _rootCheck.Request();
            return;
        }

        // The root _NET_SUPPORTING_WM_CHECK is not read in response to its own PropertyNotify
        // while the window manager is alive. This is a workaround for broken Exceed TurboX
        if (atom == _x11.Atoms._NET_SUPPORTED)
            Reconcile(Checks.NetSupported);
    }

    public void OnWmSelectionOwnerChanged() => Reconcile(Checks.Root | Checks.ExpectReplacement);

    private void OnWindowEvent(ref XEvent ev)
    {
        if (ev.type == XEventName.DestroyNotify)
        {
            if (ev.DestroyWindowEvent.window == State.Window)
                Reconcile(Checks.WindowDestroyed);
        }
        else if (ev.type == XEventName.PropertyNotify && ev.PropertyEvent.atom == _x11.Atoms._NET_WM_NAME)
            Reconcile(Checks.Name);
    }

    private void Reconcile(Checks checks)
    {
        var oldState = State;
        var window = oldState.Window;
        var isNewWindowManager = false;

        if (checks.HasFlag(Checks.WindowDestroyed))
        {
            DropWindow(ref window);
            isNewWindowManager = true;
            checks |= Checks.Root;
        }

        if (checks.HasFlag(Checks.Root))
        {
            var rootValue = GetSupportingWmCheck(_rootWindow);
            if (rootValue != window)
            {
                DropWindow(ref window);
                isNewWindowManager = true;
            }

            if (window != IntPtr.Zero)
            {
                if (checks.HasFlag(Checks.ExpectReplacement))
                    _rootCheck.RequestDelayed();
            }
            else if (TryWatchWindow(rootValue))
            {
                window = rootValue;
                isNewWindowManager = true;
                _rejectedWindow = IntPtr.Zero;
                _rootCheck.Cancel();
            }
            // Each new root value gets one more check, because the window manager
            // can complete its own window later.
            else if (rootValue != _rejectedWindow)
            {
                _rejectedWindow = rootValue;
                if (rootValue != IntPtr.Zero)
                    _rootCheck.RequestDelayed();
            }
        }

        if (window == IntPtr.Zero && oldState.Window == IntPtr.Zero)
            return;

        var hasWindow = window != IntPtr.Zero;
        var netSupported = hasWindow && (isNewWindowManager || checks.HasFlag(Checks.NetSupported))
            ? XGetWindowPropertyAsIntPtrArray(_x11.Display, _rootWindow, _x11.Atoms._NET_SUPPORTED, _x11.Atoms.ATOM)
            : hasWindow ? oldState.NetSupported : null;
        var name = hasWindow && (isNewWindowManager || checks.HasFlag(Checks.Name))
            ? GetName(window)
            : hasWindow ? oldState.Name : null;

        State = new WmState(window, name, netSupported, GetActivationTrackingMode(window, netSupported));

        if (isNewWindowManager
            || State.Name != oldState.Name
            || !(State.NetSupported ?? []).AsSpan().SequenceEqual(oldState.NetSupported ?? []))
            Changed?.Invoke(oldState, isNewWindowManager);
    }

    private void DropWindow(ref IntPtr window)
    {
        _windowWatch?.Dispose();
        _windowWatch = null;
        window = IntPtr.Zero;
    }

    private bool TryWatchWindow(IntPtr window)
    {
        if (window == IntPtr.Zero || window != GetSupportingWmCheck(window))
            return false;

        var watch = _platform.WatchWindowEvents(window,
            EventMask.StructureNotifyMask | EventMask.PropertyChangeMask, OnWindowEvent);

        // The server can destroy the window and reuse its id before XSelectInput takes effect.
        if (window != GetSupportingWmCheck(window))
        {
            watch.Dispose();
            return false;
        }

        _windowWatch = watch;
        return true;
    }

    private IntPtr GetSupportingWmCheck(IntPtr window) =>
        XGetWindowPropertyAsIntPtr(_x11.Display, window, _x11.Atoms._NET_SUPPORTING_WM_CHECK,
            _x11.Atoms.WINDOW) ?? IntPtr.Zero;

    private string? GetName(IntPtr window)
    {
        XGetWindowProperty(_x11.Display, window, _x11.Atoms._NET_WM_NAME,
            IntPtr.Zero, new IntPtr(0x7fffffff),
            false, _x11.Atoms.UTF8_STRING, out _, out var actualFormat,
            out var nitems, out _, out var prop);
        try
        {
            if (nitems == IntPtr.Zero || actualFormat != 8)
                return null;
            return Marshal.PtrToStringAnsi(prop, nitems.ToInt32());
        }
        finally
        {
            if (prop != IntPtr.Zero)
                XFree(prop);
        }
    }

    private ActivationTrackingMode GetActivationTrackingMode(IntPtr window, IntPtr[]? supportedFeatures)
    {
        if (Environment.GetEnvironmentVariable("AVALONIA_DEBUG_FORCE_X11_ACTIVATION_TRACKING_MODE") is
                { } forcedModeString
            && Enum.TryParse<ActivationTrackingMode>(forcedModeString, true, out var forcedMode))
            return forcedMode;

        if (window == IntPtr.Zero || supportedFeatures == null)
            return ActivationTrackingMode.FocusEvents;

        if (supportedFeatures.Contains(_x11.Atoms._NET_WM_STATE_FOCUSED))
            return ActivationTrackingMode._NET_WM_STATE_FOCUSED;

        if (supportedFeatures.Contains(_x11.Atoms._NET_ACTIVE_WINDOW))
            return ActivationTrackingMode._NET_ACTIVE_WINDOW;

        return ActivationTrackingMode.FocusEvents;
    }
}
