using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.FreeDesktop;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Input.Raw;
using Avalonia.Input.TextInput;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Platform.Storage.FileIO;
using Avalonia.Platform.Surfaces;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;
using Avalonia.Wayland.Server;
using Avalonia.Wayland.Server.Persistent;

namespace Avalonia.Wayland;

/// <summary>
/// Shared base for Wayland top-level and popup window implementations.
/// Holds the common DI/threading state, render-scale, cursor, event
/// callbacks and no-op platform methods that Wayland doesn't support
/// (Move, SetTopmost, Activate, PointToClient/Screen, etc.).
/// </summary>
internal abstract partial class WindowBaseImpl : IWindowBaseImpl
{
    protected WaylandWorkerClient Client { get; }
    protected IInputRoot? InputRoot { get; private set; }
    protected MouseDevice Mouse { get; }
    protected TouchDevice Touch { get; }
    protected KeyboardDevice Keyboard { get; }
    public double RenderScaling { get; set; } = 1;
    protected WaylandCursorImpl? CurrentCursor { get; private set; }
    protected bool IsEnabled { get; set; } = true;
    protected bool IsDisposed { get; private set; }

    internal IReadOnlyList<object> CurrentOutputIds { get; set; } = Array.Empty<object>();

    protected WindowBaseImpl(WaylandWorkerClient client)
    {
        Client = client;
        RenderScaling = client.InitialRenderScaling;
        DesktopScaling = client.InitialDesktopScaling;
        Compositor = client.Compositor;
        Mouse = MouseDevice.Primary;
        Touch = new TouchDevice();
        Keyboard = (KeyboardDevice)AvaloniaLocator.Current.GetRequiredService<IKeyboardDevice>();
    }

    public Compositor Compositor { get; }
    public double DesktopScaling { get; private set; } = 1;
    public IPlatformHandle? Handle => null;

    public Size ClientSize
    {
        get;
        protected set
        {
            field = value;
            Client.AnyThreadWakeupRenderLoop();
        }
    }

    public abstract IPlatformRenderSurface[] Surfaces { get; }

    // Wayland doesn't expose toplevel positions, so the "screen" space is the
    // toplevel's compositor-local space. DesktopScaling converts that space
    // to Avalonia logical units when the application supplies its own UI scale.
    public virtual PixelPoint Position => default;
    public Point PointToClient(PixelPoint point) => new((point.X - Position.X) / DesktopScaling, (point.Y - Position.Y) / DesktopScaling);
    public PixelPoint PointToScreen(Point point) => new((int)(point.X * DesktopScaling) + Position.X, (int)(point.Y * DesktopScaling) + Position.Y);

    /// <summary>
    /// Top-left of the window geometry within the buffer, in logical pixels, as the UI
    /// currently intends it. The worker may not have committed it yet; popup positions
    /// derived from it converge once it is.
    /// </summary>
    internal virtual PixelPoint WindowGeometryOrigin => default;

    /// <summary>
    /// Raised when <see cref="Position"/> or <see cref="WindowGeometryOrigin"/> changed.
    /// Child popups re-derive their own position from it, since the compositor doesn't
    /// send them a configure when only the parent moved.
    /// </summary>
    internal event Action? ChildPositionsInvalidated;

    protected void InvalidateChildPositions() => ChildPositionsInvalidated?.Invoke();
    public void Activate() { }
    public void SetTopmost(bool value) { }

    public abstract Size MaxAutoSizeHint { get; }
    public virtual Size? FrameSize => null;

    public WindowTransparencyLevel TransparencyLevel { get; } = WindowTransparencyLevel.Transparent;
    public AcrylicPlatformCompensationLevels AcrylicCompensationLevels { get; } = default;
    public void SetTransparencyLevelHint(IReadOnlyList<WindowTransparencyLevel> transparencyLevels) { }

    public void SetFrameThemeVariant(PlatformThemeVariant? themeVariant)
    {
    }

    public Action? Closed { get; set; }
    public Action? LostFocus { get; set; }
    public Action<PixelPoint>? PositionChanged { get; set; }
    public Action? Activated { get; set; }
    public Action? Deactivated { get; set; }
    public Action<RawInputEventArgs>? Input { get; set; }
    public Action<ITopLevelImpl.PaintOptions?>? Paint { get; set; }
    public Action<Size, WindowResizeReason>? Resized { get; set; }
    public Action<double>? ScalingChanged { get; set; }
    public Action<WindowTransparencyLevel>? TransparencyLevelChanged { get; set; }

    public void SetInputRoot(IInputRoot inputRoot) => InputRoot = inputRoot;

    protected Sink? CurrentSink { get; set; }

    public abstract void Show(bool activate, bool isDialog);

    public virtual void Hide()
    {
        var current = CurrentSink;
        CurrentSink = null;
        current?.Dispose();
    }

    public abstract IPopupImpl? CreatePopup();


    public virtual void Dispose()
    {
        if (IsDisposed)
            return;
        IsDisposed = true;
        var current = CurrentSink;
        CurrentSink = null;
        current?.Dispose();
        Closed?.Invoke();
    }

    public void SetCursor(ICursorImpl? cursor)
    {
        CurrentCursor = cursor as WaylandCursorImpl;
        ApplyCurrentCursor(SurfaceProxy);
    }

    /// <summary>
    /// Pushes <see cref="CurrentCursor"/> to the given surface proxy (<c>null</c> falls back to the
    /// default arrow). Also used by the sinks to re-apply the cursor on a freshly created surface.
    /// </summary>
    internal void ApplyCurrentCursor(WXdgShellSurfaceProxy? proxy) => proxy?.SetCursor(CurrentCursor?.Cursor);

    /// <summary>
    /// Returns the worker-side <c>xdg_surface</c>-derived proxy backing
    /// this top-level / popup, or <c>null</c> when no surface is
    /// currently created. Used by base-class operations that need to
    /// reach the surface uniformly across <see cref="WindowImpl"/> and
    /// <see cref="PopupImpl"/> (e.g. cursor application, child-popup
    /// parenting).
    /// </summary>
    internal abstract WXdgShellSurfaceProxy? SurfaceProxy { get; }

    protected void UpdateScaling(double scale, double desktopScale)
    {
        if (Math.Abs(scale - RenderScaling) < 1e-6 && Math.Abs(desktopScale - DesktopScaling) < 1e-6)
            return;
        var oldDesktopScale = DesktopScaling;
        var newClientSize = ClientSize * (oldDesktopScale / desktopScale);
        DesktopScaling = desktopScale;
        RenderScaling = scale;
        ScalingChanged?.Invoke(scale);
        if (Math.Abs(oldDesktopScale - desktopScale) > 1e-6)
        {
            ClientSize = newClientSize;
            Resized?.Invoke(ClientSize, WindowResizeReason.DpiChange);
        }
        Client.AnyThreadWakeupRenderLoop();
    }

    protected void PostToUiThread(Action action) =>
        Dispatcher.UIThread.Post(action, DispatcherPriority.Input);

    public virtual object? TryGetFeature(Type featureType)
    {
        if (featureType == typeof(IScreenImpl))
            return AvaloniaLocator.Current.GetService<IScreenImpl>();
        if (featureType == typeof(IClipboard))
            return AvaloniaLocator.Current.GetRequiredService<IClipboard>();
        if (featureType == typeof(ILauncher))
            return new BclLauncher();
        return null;
    }

    /// <summary>
    /// UI-thread sink for surface events. Receives worker→UI calls (already
    /// marshalled by <see cref="WSurfaceEventSinkProxy"/>) and converts them
    /// into Avalonia raw input events. Subclasses add surface-role-specific
    /// behaviour: top-levels handle xdg_toplevel configure/close (via
    /// <see cref="IWXdgTopLevelEventSink"/>) and chrome-driven move/resize;
    /// popups handle their own configure batch (via
    /// <see cref="IWXdgPopupEventSink"/>).
    /// </summary>
    internal abstract partial class Sink : IWSurfaceEventSink, IDisposable
    {
        protected WindowBaseImpl Parent { get; }
        protected bool IsDisposed { get; private set; }
        protected RawEventGrouper RawEventGrouper { get; }

        protected Sink(WindowBaseImpl parent)
        {
            Parent = parent;
            RawEventGrouper = new RawEventGrouper(DispatchInput, Parent.Client.InputDispatchQueue);
        }

        public virtual void Dispose()
        {
            if (IsDisposed)
                return;
            IsDisposed = true;
            StopKeyRepeat();
            DisconnectFromSurface();
        }

        /// <summary>
        /// Tear down the worker-side surface proxy. Subclasses null out their
        /// typed handle/proxy fields (and the corresponding fields on
        /// <see cref="Parent"/>) and post a disconnect to the worker.
        /// </summary>
        protected abstract void DisconnectFromSurface();

        protected IInputRoot? InputRoot => Parent.InputRoot;
        protected TouchDevice Touch => Parent.Touch;
        protected MouseDevice Mouse => Parent.Mouse;
        protected KeyboardDevice Keyboard => Parent.Keyboard;

        protected void ScheduleInput(RawInputEventArgs args) => RawEventGrouper.HandleEvent(args);

        protected virtual void DispatchInput(RawInputEventArgs args)
        {
            if (IsDisposed || InputRoot is null)
                return;
 
            // Releases and focus loss must clear repeat state even while the owner is disabled.
            if (HandleKeyboardDispatch(args))
                return;

            if (!Parent.IsEnabled)
            {
                OnInputWhileDisabled();
                return;
            }

            if (HandleDragDropDispatch(args))
                return;

            if (HandleSurfaceSpecificDispatch(args))
                return;

            Parent.Input?.Invoke(args);

            if (HandleDragDropPostDispatch(args))
                return;

            if (!args.Handled && args is RawKeyEventArgs { KeyText: { } text, Type: RawKeyEventType.KeyDown } && FilterControlChars(text) is { } filtered)
            {
                Parent.Input?.Invoke(new RawTextInputEventArgs(Keyboard, args.Timestamp, InputRoot, filtered));
            }
        }

        private static string? FilterControlChars(string? text)
        {
            if (text is { Length: 1 } && (text[0] < ' ' || text[0] == 0x7f)) // Control codes or DEL
                return null;
            return text;
        }

        /// <summary>
        /// Lets a derived sink intercept input before it reaches the framework.
        /// Used by <see cref="WindowImpl.Sink"/> for title-bar move and edge resize chrome.
        /// </summary>
        protected virtual bool HandleSurfaceSpecificDispatch(RawInputEventArgs args) => false;

        protected virtual void OnInputWhileDisabled() { }

        // Configure/close are surface-role-specific (xdg_toplevel vs xdg_popup
        // carry different payloads). Subclasses implement the matching
        // worker→UI interface (IWXdgTopLevelEventSink / IWXdgPopupEventSink).
        public virtual void OnScaleChanged(double scale, double desktopScale)
        {
            if (IsDisposed)
                return;
            Parent.UpdateScaling(scale, desktopScale);
        }

        public virtual void OnSurfaceOutputsChanged(IReadOnlyList<object> outputIds)
        {
            if (IsDisposed)
                return;
            Parent.CurrentOutputIds = outputIds;
        }
    }
}
