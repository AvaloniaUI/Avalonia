using System;
using System.Collections.Generic;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Input.Raw;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Surfaces;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;

namespace Avalonia.Headless
{
    internal class HeadlessWindowImpl : IWindowImpl, IPopupImpl, IFramebufferPlatformSurface, IHeadlessWindow
    {
        private static int _nextGlobalZOrder = 1;

        private readonly IKeyboardDevice _keyboard;
        private readonly IScreenImpl _screen;
        private readonly Stopwatch _st = Stopwatch.StartNew();
        private readonly TouchDevice _touchDevice = new();
        private WriteableBitmap? _lastRenderedFrame;
        private WriteableBitmap? _spareFrame;
        private bool _disposed;
        private readonly object _sync = new object();
        private readonly AvaloniaHeadlessPlatformOptions _options;
        private readonly HeadlessWindowImpl? _popupParent;
        private readonly IPopupPositioner? _popupPositioner;
        public bool IsPopup { get; }

        public HeadlessWindowImpl(AvaloniaHeadlessPlatformOptions options)
        {
            Surfaces = [this];
            _keyboard = AvaloniaLocator.Current.GetRequiredService<IKeyboardDevice>();
            _screen = new HeadlessScreensStub();
            MouseDevice = options.UseSharedMouseDevice == true
                ? Avalonia.Input.MouseDevice.Primary
                : new MouseDevice(new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true));
            ClientSize = new Size(1024, 768);
            _options = options;
        }

        private HeadlessWindowImpl(HeadlessWindowImpl popupParent)
            : this(popupParent._options)
        {
            IsPopup = true;
            _popupParent = popupParent;
            RenderScaling = popupParent.RenderScaling;
            _popupPositioner = new ManagedPopupPositioner(
                new ManagedPopupPositionerPopupImplHelper(popupParent, PopupMoveResize));
        }

        private void PopupMoveResize(PixelPoint position, Size size, double scaling)
        {
            _position = position;
            PositionChanged?.Invoke(position);
            if (RenderScaling != scaling)
                ((IHeadlessWindow)this).SetRenderScaling(scaling);
            DoResize(size, WindowResizeReason.Unspecified);
        }

        public void Dispose()
        {
            Closed?.Invoke();
            _touchDevice.Dispose();
            lock (_sync)
            {
                _disposed = true;
                _lastRenderedFrame?.Dispose();
                _lastRenderedFrame = null;
                _spareFrame?.Dispose();
                _spareFrame = null;
            }
        }

        public Size ClientSize { get; set; }
        public Size? FrameSize => null;
        public double RenderScaling { get; private set; } = 1;
        public double DesktopScaling => _options.UseLogicalDesktopCoordinates ? 1 : RenderScaling;
        public IPlatformRenderSurface[] Surfaces { get; }
        public Action<RawInputEventArgs>? Input { get; set; }
        public Action<ITopLevelImpl.PaintOptions?>? Paint { get; set; }
        public Action<Size, WindowResizeReason>? Resized { get; set; }
        public Action<double>? ScalingChanged { get; set; }

        public Compositor Compositor => AvaloniaHeadlessPlatform.Compositor!;

        public int ZOrder { get; private set; }

        public void SetInputRoot(IInputRoot inputRoot)
        {
            InputRoot = inputRoot;
        }

        public IInputRoot? InputRoot { get; set; }

        public Point PointToClient(PixelPoint point) => (point - Position).ToPoint(DesktopScaling);

        public PixelPoint PointToScreen(Point point) => PixelPoint.FromPoint(point, DesktopScaling) + Position;

        public void SetCursor(ICursorImpl? cursor)
        {

        }

        public Action? Closed { get; set; }
        public IMouseDevice MouseDevice { get; }

        public void Show(bool activate, bool isDialog)
        {
            if (activate)
            {
                ZOrder = _nextGlobalZOrder++;
                Dispatcher.UIThread.Post(() => Activated?.Invoke(), DispatcherPriority.Input);
            }
        }

        public void Hide()
        {
            Dispatcher.UIThread.Post(() => Deactivated?.Invoke(), DispatcherPriority.Input);
        }

        private PixelPoint _position;
        public PixelPoint Position => IsPopup || _options.SupportsWindowPositioning ? _position : default;
        public Action<PixelPoint>? PositionChanged { get; set; }
        public void Activate()
        {
            ZOrder = _nextGlobalZOrder++;
            Dispatcher.UIThread.Post(() => Activated?.Invoke(), DispatcherPriority.Input);
        }

        public Action? Deactivated { get; set; }
        public Action? Activated { get; set; }
        public IPlatformHandle Handle { get; } = new PlatformHandle(IntPtr.Zero, "STUB");
        public void Resize(Size clientSize, WindowResizeReason reason)
        {
            if (ClientSize == clientSize)
                return;

            // Emulate X11 behavior here
            if (IsPopup)
                DoResize(clientSize, reason);
            else
                Dispatcher.UIThread.Post(() =>
                {
                    DoResize(clientSize, reason);
                }, DispatcherPriority.Send);
        }

        private void DoResize(Size clientSize, WindowResizeReason reason)
        {
            // Uncomment this check and experience a weird bug in layout engine
            if (ClientSize != clientSize)
            {
                ClientSize = clientSize;
                Resized?.Invoke(clientSize, reason);
            }
        }

        public void SetMinMaxSize(Size minSize, Size maxSize)
        {

        }

        public void SetTopmost(bool value)
        {

        }

        public WindowState WindowState { get; set; }
        public bool WindowStateGetterIsUsable => false;
        public Action<WindowState>? WindowStateChanged { get; set; }
        public void SetTitle(string? title)
        {

        }

        public void SetSystemDecorations(bool enabled)
        {

        }

        public void SetIcon(IWindowIconImpl? icon)
        {

        }

        public void ShowTaskbarIcon(bool value)
        {

        }

        public void CanResize(bool value)
        {

        }

        public void SetCanMinimize(bool value)
        {
        }

        public void SetCanMaximize(bool value)
        {
        }

        public Func<WindowCloseReason, bool>? Closing { get; set; }

        private class FramebufferProxy : ILockedFramebuffer
        {
            private readonly ILockedFramebuffer _fb;
            private readonly Action _onDispose;
            private bool _disposed;

            public FramebufferProxy(ILockedFramebuffer fb, Action onDispose)
            {
                _fb = fb;
                _onDispose = onDispose;
            }
            public void Dispose()
            {
                if (_disposed)
                    return;
                _disposed = true;
                _fb.Dispose();
                _onDispose();
            }

            public IntPtr Address => _fb.Address;
            public PixelSize Size => _fb.Size;
            public int RowBytes => _fb.RowBytes;
            public Vector Dpi => _fb.Dpi;
            public PixelFormat Format => _fb.Format;
            public AlphaFormat AlphaFormat => _fb.AlphaFormat;
        }

        public unsafe ILockedFramebuffer Lock()
        {
            var scaling = RenderScaling;
            var size = PixelSize.FromSize(ClientSize, scaling);
            var dpi = new Vector(96, 96) * scaling;
            var format = _options.FrameBufferFormat;
            WriteableBitmap? bmp;
            lock (_sync)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                bmp = _spareFrame;
                _spareFrame = null;
            }

            if (bmp != null && (bmp.PixelSize != size || bmp.Dpi != dpi || bmp.Format != format))
            {
                bmp.Dispose();
                bmp = null;
            }

            var reused = bmp != null;
            bmp ??= new WriteableBitmap(size, dpi, format, AlphaFormat.Premul);
            ILockedFramebuffer? fb = null;
            try
            {
                fb = bmp.Lock();
                // A fresh framebuffer starts transparent, including pixels outside the next draw.
                if (reused)
                    System.Runtime.InteropServices.NativeMemory.Clear((void*)fb.Address, (nuint)fb.RowBytes * (nuint)fb.Size.Height);
                return new FramebufferProxy(fb, () => PublishFrame(bmp));
            }
            catch
            {
                fb?.Dispose();
                bmp.Dispose();
                throw;
            }
        }

        private void PublishFrame(WriteableBitmap completed)
        {
            lock (_sync)
            {
                if (_disposed)
                {
                    completed.Dispose();
                    return;
                }

                // Capture copies the front buffer under this same lock. Only recycle it after the copy finishes.
                _spareFrame?.Dispose(); // Multiple outstanding writes can return before the next checkout.
                _spareFrame = _lastRenderedFrame;
                _lastRenderedFrame = completed;
            }
        }

        public IFramebufferRenderTarget CreateFramebufferRenderTarget() => new FuncFramebufferRenderTarget(Lock);

        public WriteableBitmap? GetLastRenderedFrame()
        {
            lock (_sync)
            {
                if (_lastRenderedFrame is null)
                {
                    return null;
                }

                using var lockedFramebuffer = _lastRenderedFrame.Lock();
                return new WriteableBitmap(lockedFramebuffer.Format, AlphaFormat.Opaque, lockedFramebuffer.Address,
                    lockedFramebuffer.Size, lockedFramebuffer.Dpi, lockedFramebuffer.RowBytes);
            }
        }

        private ulong Timestamp => (ulong)_st.ElapsedMilliseconds;

        IPopupPositioner IPopupImpl.PopupPositioner => _popupPositioner!;

        public Size MaxAutoSizeHint => new Size(1920, 1080);

        public Action<WindowTransparencyLevel>? TransparencyLevelChanged { get; set; }

        public WindowTransparencyLevel TransparencyLevel { get; set; } = WindowTransparencyLevel.Transparent;

        public Action? GotInputWhenDisabled { get; set; }

        public bool IsClientAreaExtendedToDecorations => false;

        public Action<bool>? ExtendClientAreaToDecorationsChanged { get; set; }

        public bool NeedsManagedDecorations => false;
        public PlatformRequestedDrawnDecoration RequestedDrawnDecorations { get; }

        public Thickness ExtendedMargins => new Thickness();

        public Thickness OffScreenMargin => new Thickness();

        public Action? LostFocus { get; set; }

        public AcrylicPlatformCompensationLevels AcrylicCompensationLevels => new AcrylicPlatformCompensationLevels(1, 1, 1);
        public object? TryGetFeature(Type featureType)
        {
        	if (featureType == typeof(IClipboard))
            {
                return AvaloniaLocator.Current.GetRequiredService<IClipboard>();
            }

            if (featureType == typeof(IScreenImpl))
            {
                return _screen;
            }

            return null;
        }

        bool IHeadlessWindow.RunJobsOnInput => _options.RunJobsOnInput;

        void IHeadlessWindow.KeyPress(Key key, RawInputModifiers modifiers, PhysicalKey physicalKey, string? keySymbol)
        {
            Input?.Invoke(new RawKeyEventArgs(
                _keyboard,
                Timestamp,
                InputRoot!,
                RawKeyEventType.KeyDown,
                key,
                modifiers,
                physicalKey,
                keySymbol));
        }

        void IHeadlessWindow.KeyRelease(Key key, RawInputModifiers modifiers, PhysicalKey physicalKey, string? keySymbol)
        {
            Input?.Invoke(new RawKeyEventArgs(
                _keyboard,
                Timestamp,
                InputRoot!,
                RawKeyEventType.KeyUp,
                key,
                modifiers,
                physicalKey,
                keySymbol));
        }

        void IHeadlessWindow.TextInput(string text)
        {
            if (InputRoot == null)
                return;

            Input?.Invoke(new RawTextInputEventArgs(_keyboard, 0, InputRoot, text));
        }

        void IHeadlessWindow.MouseDown(Point point, MouseButton button, RawInputModifiers modifiers)
        {
            Input?.Invoke(new RawPointerEventArgs(MouseDevice, Timestamp, InputRoot!,
                button switch
                {
                    MouseButton.Left => RawPointerEventType.LeftButtonDown,
                    MouseButton.Right => RawPointerEventType.RightButtonDown,
                    MouseButton.Middle => RawPointerEventType.MiddleButtonDown,
                    MouseButton.XButton1 => RawPointerEventType.XButton1Down,
                    MouseButton.XButton2 => RawPointerEventType.XButton2Down,
                    _ => RawPointerEventType.Move,
                }, point, modifiers));
        }

        void IHeadlessWindow.MouseMove(Point point, RawInputModifiers modifiers)
        {
            Input?.Invoke(new RawPointerEventArgs(MouseDevice, Timestamp, InputRoot!,
                RawPointerEventType.Move, point, modifiers));
        }

        void IHeadlessWindow.MouseUp(Point point, MouseButton button, RawInputModifiers modifiers)
        {
            Input?.Invoke(new RawPointerEventArgs(MouseDevice, Timestamp, InputRoot!,
                button switch
                {
                    MouseButton.Left => RawPointerEventType.LeftButtonUp,
                    MouseButton.Right => RawPointerEventType.RightButtonUp,
                    MouseButton.Middle => RawPointerEventType.MiddleButtonUp,
                    MouseButton.XButton1 => RawPointerEventType.XButton1Up,
                    MouseButton.XButton2 => RawPointerEventType.XButton2Up,
                    _ => RawPointerEventType.Move,
                }, point, modifiers));
        }
        
        void IHeadlessWindow.MouseWheel(Point point, Vector delta, RawInputModifiers modifiers)
        {
            Input?.Invoke(new RawMouseWheelEventArgs(MouseDevice, Timestamp, InputRoot!,
                point, delta, modifiers));
        }

        void IHeadlessWindow.Touch(Point point, long touchPointId, RawPointerEventType type, RawInputModifiers modifiers)
        {
            Input?.Invoke(new RawTouchEventArgs(_touchDevice, Timestamp, InputRoot!,
                type, point, modifiers, touchPointId));
        }

        void IHeadlessWindow.DragDrop(Point point, RawDragEventType type, IDataTransfer data, DragDropEffects effects, RawInputModifiers modifiers)
        {
            var device = AvaloniaLocator.Current.GetRequiredService<IDragDropDevice>();
            Input?.Invoke(new RawDragEvent(device, type, InputRoot!, point, data, effects, modifiers));
        }

        void IHeadlessWindow.SetRenderScaling(double scaling)
        {
            if (scaling <= 0)
                throw new ArgumentOutOfRangeException(nameof(scaling), "Scaling must be greater than zero.");

            if (RenderScaling == scaling)
                return;

            var oldScaledSize = ClientSize;
            RenderScaling = scaling;
            ScalingChanged?.Invoke(scaling);
            Resize(oldScaledSize, WindowResizeReason.DpiChange);
        }

        void IWindowImpl.Move(PixelPoint point)
        {
            if (!_options.SupportsWindowPositioning)
                return;
            _position = point;
            PositionChanged?.Invoke(point);
        }

        public IPopupImpl? CreatePopup() => _options.OverlayPopups ? null : new HeadlessWindowImpl(this);

        public void SetWindowManagerAddShadowHint(bool enabled)
        {
            
        }

        public void SetTransparencyLevelHint(IReadOnlyList<WindowTransparencyLevel> transparencyLevel)
        {
            foreach (var item in transparencyLevel)
            {
                if (item == WindowTransparencyLevel.Transparent) {
                    TransparencyLevel = item;
                    return;
                }
            }

            TransparencyLevel = WindowTransparencyLevel.None;
        }

        public void SetParent(IWindowImpl? parent)
        {
            
        }

        public void SetEnabled(bool enable)
        {
            
        }

        public void SetWindowDecorations(WindowDecorations enabled)
        {
            
        }

        public void BeginMoveDrag(PointerPressedEventArgs e)
        {
            
        }

        public void BeginResizeDrag(WindowEdge edge, PointerPressedEventArgs e)
        {
            
        }

        public void SetExtendClientAreaToDecorationsHint(bool extendIntoClientAreaHint)
        {
            
        }

        public void SetExtendClientAreaTitleBarHeightHint(double titleBarHeight)
        {
            
        }
        
        public void SetFrameThemeVariant(PlatformThemeVariant? themeVariant)
        {
            
        }

        public void TakeFocus()
        {
        }

        public void SetHitTestVisible(bool isHitTestVisible)
        {
        }
    }
}
