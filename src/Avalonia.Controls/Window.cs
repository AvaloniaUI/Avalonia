using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Avalonia.Automation.Peers;
using Avalonia.Controls.Chrome;
using Avalonia.Controls.Platform;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Reactive;
using Avalonia.Styling;
using Avalonia.Utilities;

namespace Avalonia.Controls
{
    /// <summary>
    /// Determines how a <see cref="Window"/> will size itself to fit its content.
    /// </summary>
    [Flags]
    public enum SizeToContent
    {
        /// <summary>
        /// The window will not automatically size itself to fit its content.
        /// </summary>
        Manual = 0,

        /// <summary>
        /// The window will size itself horizontally to fit its content.
        /// </summary>
        Width = 1,

        /// <summary>
        /// The window will size itself vertically to fit its content.
        /// </summary>
        Height = 2,

        /// <summary>
        /// The window will size itself horizontally and vertically to fit its content.
        /// </summary>
        WidthAndHeight = 3,
    }

    /// <summary>
    /// Determines window decorations (title bar, border, etc) for a <see cref="Window"/>
    /// </summary>
    public enum WindowDecorations
    {
        /// <summary>
        /// No decorations
        /// </summary>
        None = 0,

        /// <summary>
        /// Window border without titlebar
        /// </summary>
        BorderOnly = 1,

        /// <summary>
        /// Fully decorated (default)
        /// </summary>
        Full = 2
    }

    /// <summary>
    /// Describes how the <see cref="Window.Closing"/> event behaves in the presence of child windows.
    /// </summary>
    public enum WindowClosingBehavior
    {
        /// <summary>
        /// When the owner window is closed, the child windows' <see cref="Window.Closing"/> event
        /// will be raised, followed by the owner window's <see cref="Window.Closing"/> events. A child
        /// canceling the close will result in the owner Window's close being cancelled.
        /// </summary>
        OwnerAndChildWindows,

        /// <summary>
        /// When the owner window is closed, only the owner window's <see cref="Window.Closing"/> event
        /// will be raised. This behavior is the same as WPF's.
        /// </summary>
        OwnerWindowOnly,
    }

    /// <summary>
    /// A top-level window.
    /// </summary>
    public class Window : WindowBase, IFocusScope
    {
        private static readonly Lazy<WindowIcon?> s_defaultIcon = new(LoadDefaultIcon);
        private readonly List<(Window child, bool isDialog)> _children = new List<(Window, bool)>();
        private bool _isExtendedIntoWindowDecorations;
        private Thickness _windowDecorationMargin;
        private Thickness _offScreenMargin;
        private bool _canHandleResized = false;
        private Size _arrangeBounds;
        private bool _isForcedDecorationMode;

        /// <summary>
        /// Defines the <see cref="SizeToContent"/> property.
        /// </summary>
        public static readonly StyledProperty<SizeToContent> SizeToContentProperty =
            AvaloniaProperty.Register<Window, SizeToContent>(nameof(SizeToContent));

        /// <summary>
        /// Defines the <see cref="ExtendClientAreaToDecorationsHint"/> property.
        /// </summary>
        public static readonly StyledProperty<bool> ExtendClientAreaToDecorationsHintProperty =
            AvaloniaProperty.Register<Window, bool>(nameof(ExtendClientAreaToDecorationsHint), false);

        public static readonly StyledProperty<double> ExtendClientAreaTitleBarHeightHintProperty =
            AvaloniaProperty.Register<Window, double>(nameof(ExtendClientAreaTitleBarHeightHint), -1);

        /// <summary>
        /// Defines the <see cref="IsExtendedIntoWindowDecorations"/> property.
        /// </summary>
        public static readonly DirectProperty<Window, bool> IsExtendedIntoWindowDecorationsProperty =
            AvaloniaProperty.RegisterDirect<Window, bool>(nameof(IsExtendedIntoWindowDecorations),
                o => o.IsExtendedIntoWindowDecorations,
                unsetValue: false);

        /// <summary>
        /// Defines the <see cref="WindowDecorationMargin"/> property.
        /// </summary>
        public static readonly DirectProperty<Window, Thickness> WindowDecorationMarginProperty =
            AvaloniaProperty.RegisterDirect<Window, Thickness>(nameof(WindowDecorationMargin),
                o => o.WindowDecorationMargin);

        public static readonly DirectProperty<Window, Thickness> OffScreenMarginProperty =
            AvaloniaProperty.RegisterDirect<Window, Thickness>(nameof(OffScreenMargin),
                o => o.OffScreenMargin);

        /// <summary>
        /// Defines the <see cref="WindowDecorations"/> property.
        /// </summary>
        public static readonly StyledProperty<WindowDecorations> WindowDecorationsProperty =
            AvaloniaProperty.Register<Window, WindowDecorations>(nameof(WindowDecorations), WindowDecorations.Full);

        /// <summary>
        /// Defines the <see cref="WindowDecorationsTheme"/> property.
        /// </summary>
        public static readonly StyledProperty<ControlTheme?> WindowDecorationsThemeProperty =
            AvaloniaProperty.Register<Window, ControlTheme?>(nameof(WindowDecorationsTheme));

        /// <summary>
        /// Defines the <see cref="ShowActivated"/> property.
        /// </summary>
        public static readonly StyledProperty<bool> ShowActivatedProperty =
            AvaloniaProperty.Register<Window, bool>(nameof(ShowActivated), true);

        /// <summary>
        /// Enables or disables the taskbar icon
        /// </summary>
        public static readonly StyledProperty<bool> ShowInTaskbarProperty =
            AvaloniaProperty.Register<Window, bool>(nameof(ShowInTaskbar), true);

        /// <summary>
        /// Defines the <see cref="ClosingBehavior"/> property.
        /// </summary>
        public static readonly StyledProperty<WindowClosingBehavior> ClosingBehaviorProperty =
            AvaloniaProperty.Register<Window, WindowClosingBehavior>(nameof(ClosingBehavior));

        /// <summary>
        /// Represents the currently effective window state (normal, minimized, maximized)
        /// </summary>
        public static readonly DirectProperty<Window, WindowState> WindowStateProperty =
            AvaloniaProperty.RegisterDirect<Window, WindowState>(
                nameof(WindowState), o => o.WindowState,
                (o, v) => o.WindowState = v);

        /// <summary>
        /// Defines the <see cref="Title"/> property.
        /// </summary>
        public static readonly StyledProperty<string?> TitleProperty =
            AvaloniaProperty.Register<Window, string?>(nameof(Title), "Window");

        /// <summary>
        /// Defines the <see cref="Icon"/> property.
        /// </summary>
        public static readonly StyledProperty<WindowIcon?> IconProperty =
            AvaloniaProperty.Register<Window, WindowIcon?>(nameof(Icon));

        /// <summary>
        /// Defines the <see cref="WindowStartupLocation"/> property.
        /// </summary>
        public static readonly StyledProperty<WindowStartupLocation> WindowStartupLocationProperty =
            AvaloniaProperty.Register<Window, WindowStartupLocation>(nameof(WindowStartupLocation));

        /// <summary>
        /// Defines the <see cref="CanResize"/> property.
        /// </summary>
        public static readonly StyledProperty<bool> CanResizeProperty =
            AvaloniaProperty.Register<Window, bool>(nameof(CanResize), true);

        /// <summary>
        /// Defines the <see cref="CanMinimize"/> property.
        /// </summary>
        public static readonly StyledProperty<bool> CanMinimizeProperty =
            AvaloniaProperty.Register<Window, bool>(nameof(CanMinimize), true);

        /// <summary>
        /// Defines the <see cref="CanMaximize"/> property.
        /// </summary>
        public static readonly StyledProperty<bool> CanMaximizeProperty =
            AvaloniaProperty.Register<Window, bool>(nameof(CanMaximize), true, coerce: CoerceCanMaximize);

        /// <summary>
        /// Routed event that can be used for global tracking of window destruction
        /// </summary>
        public static readonly RoutedEvent<RoutedEventArgs> WindowClosedEvent =
            RoutedEvent.Register<Window, RoutedEventArgs>("WindowClosed", RoutingStrategies.Direct);

        /// <summary>
        /// Routed event that can be used for global tracking of opening windows
        /// </summary>
        public static readonly RoutedEvent<RoutedEventArgs> WindowOpenedEvent =
            RoutedEvent.Register<Window, RoutedEventArgs>("WindowOpened", RoutingStrategies.Direct);
        private object? _dialogResult;
        private readonly Size _maxPlatformClientSize;
        private bool _shown;
        private bool _showingAsDialog;
        private bool _positionWasSet;
        private bool _wasShownBefore;
        private IDisposable? _modalSubscription;
        private PlatformAllowedWindowActions _allowedWindowActions = PlatformAllowedWindowActions.All;

        /// <summary>
        /// Initializes static members of the <see cref="Window"/> class.
        /// </summary>
        static Window()
        {
            BackgroundProperty.OverrideDefaultValue(typeof(Window), Brushes.White);
            ExtendClientAreaTitleBarHeightHintProperty.Changed.AddClassHandler<Window>((w, _) => w.OnTitleBarHeightHintChanged());
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="Window"/> class.
        /// </summary>
        public Window()
            : this(PlatformManager.CreateWindow())
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="Window"/> class.
        /// </summary>
        /// <param name="impl">The window implementation.</param>
        public Window(IWindowImpl impl)
            : base(impl)
        {
            impl.Closing = HandleClosing;
            impl.GotInputWhenDisabled = OnGotInputWhenDisabled;
            impl.WindowStateChanged = HandleWindowStateChanged;
            impl.DrawnDecorationsRequestChanged = UpdateDrawnDecorations;
            _maxPlatformClientSize = PlatformImpl?.MaxAutoSizeHint ?? default(Size);
            impl.ExtendClientAreaToDecorationsChanged = ExtendClientAreaToDecorationsChanged;
            impl.AllowedWindowActionsChanged = OnAllowedWindowActionsChanged;
            _allowedWindowActions = impl.AllowedWindowActions;

            this.GetObservable(ClientSizeProperty).Skip(1).Subscribe(x =>
            {
                ResizePlatformImpl(x, WindowResizeReason.Application);
            });
            ScalingChanged += OnScalingChangedUpdateDecorations;

            CreatePlatformImplBinding(TitleProperty, title => PlatformImpl!.SetTitle(title?.Replace("\0", string.Empty)));
            CreatePlatformImplBinding(IconProperty, SetEffectiveIcon);
            CreatePlatformImplBinding(CanResizeProperty, canResize => PlatformImpl!.CanResize(canResize));
            CreatePlatformImplBinding(CanMinimizeProperty, canMinimize => PlatformImpl!.SetCanMinimize(canMinimize));
            CreatePlatformImplBinding(CanMaximizeProperty, canMaximize => PlatformImpl!.SetCanMaximize(canMaximize));
            CreatePlatformImplBinding(ShowInTaskbarProperty, show => PlatformImpl!.ShowTaskbarIcon(show));
            
            CreatePlatformImplBinding(ExtendClientAreaToDecorationsHintProperty, hint => PlatformImpl!.SetExtendClientAreaToDecorationsHint(hint));
            CreatePlatformImplBinding(ExtendClientAreaTitleBarHeightHintProperty, height => PlatformImpl!.SetExtendClientAreaTitleBarHeightHint(height));

            CreatePlatformImplBinding(MinWidthProperty, UpdateMinMaxSize);
            CreatePlatformImplBinding(MaxWidthProperty, UpdateMinMaxSize);
            CreatePlatformImplBinding(MinHeightProperty, UpdateMinMaxSize);
            CreatePlatformImplBinding(MaxHeightProperty, UpdateMinMaxSize);

            void UpdateMinMaxSize(double _) => PlatformImpl!.SetMinMaxSize(new Size(MinWidth, MinHeight), new Size(MaxWidth, MaxHeight));
        }

        /// <summary>
        /// Gets the platform-specific window implementation.
        /// </summary>
        public new IWindowImpl? PlatformImpl => (IWindowImpl?)base.PlatformImpl;

        /// <summary>
        /// Gets a collection of child windows owned by this window.
        /// </summary>
        public IReadOnlyList<Window> OwnedWindows => _children.Select(x => x.child).ToArray();

        /// <summary>
        /// Gets or sets a value indicating how the window will size itself to fit its content.
        /// </summary>
        /// <remarks>
        /// If <see cref="SizeToContent"/> has a value other than <see cref="SizeToContent.Manual"/>,
        /// <see cref="SizeToContent"/> is automatically set to <see cref="SizeToContent.Manual"/>
        /// if a user resizes the window by using the resize grip or dragging the border.
        /// 
        /// NOTE: Because of a limitation of X11, <see cref="SizeToContent"/> will be reset on X11 to
        /// <see cref="SizeToContent.Manual"/> on any resize - including the resize that happens when
        /// the window is first shown. This is because X11 resize notifications are asynchronous and
        /// there is no way to know whether a resize came from the user or the layout system. To avoid
        /// this, consider setting <see cref="CanResize"/> to false, which will disable user resizing
        /// of the window.
        /// </remarks>
        public SizeToContent SizeToContent
        {
            get => GetValue(SizeToContentProperty);
            set => SetValue(SizeToContentProperty, value);
        }

        /// <summary>
        /// Gets or sets the title of the window.
        /// </summary>
        public string? Title
        {
            get => GetValue(TitleProperty);
            set => SetValue(TitleProperty, value);
        }

        /// <summary>
        /// Gets or sets if the ClientArea is Extended into the Window Decorations (chrome or border).
        /// </summary>
        public bool ExtendClientAreaToDecorationsHint
        {
            get => GetValue(ExtendClientAreaToDecorationsHintProperty);
            set => SetValue(ExtendClientAreaToDecorationsHintProperty, value);
        }

        /// <summary>
        /// Gets or Sets the TitlebarHeightHint for when the client area is extended.
        /// A value of -1 will cause the titlebar to be auto sized to the OS default.
        /// Any other positive value will cause the titlebar to assume that height.
        /// </summary>
        public double ExtendClientAreaTitleBarHeightHint
        {
            get => GetValue(ExtendClientAreaTitleBarHeightHintProperty);
            set => SetValue(ExtendClientAreaTitleBarHeightHintProperty, value);
        }

        /// <summary>
        /// Gets if the ClientArea is Extended into the Window Decorations.
        /// </summary>
        public bool IsExtendedIntoWindowDecorations
        {
            get => _isExtendedIntoWindowDecorations;
            private set => SetAndRaise(IsExtendedIntoWindowDecorationsProperty, ref _isExtendedIntoWindowDecorations, value);
        }

        /// <summary>
        /// Gets the WindowDecorationMargin.
        /// This tells you the thickness around the window that is used by borders and the titlebar.
        /// </summary>
        public Thickness WindowDecorationMargin
        {
            get => _windowDecorationMargin;
            private set => SetAndRaise(WindowDecorationMarginProperty, ref _windowDecorationMargin, value);
        }

        /// <summary>
        /// Gets the window margin that is hidden off the screen area.
        /// This is generally only the case on Windows when in Maximized where the window border
        /// is hidden off the screen. This Margin may be used to ensure user content doesnt overlap this space.
        /// </summary>
        public Thickness OffScreenMargin
        {
            get => _offScreenMargin;
            private set => SetAndRaise(OffScreenMarginProperty, ref _offScreenMargin, value);
        }

        /// <summary>
        /// Gets or sets the window decorations (title bar, border, etc).
        /// </summary>
        public WindowDecorations WindowDecorations
        {
            get => GetValue(WindowDecorationsProperty);
            set => SetValue(WindowDecorationsProperty, value);
        }

        /// <summary>
        /// Gets or sets the theme used to render the window decorations when they are not drawn by the system.
        /// </summary>
        public ControlTheme? WindowDecorationsTheme
        {
            get => GetValue(WindowDecorationsThemeProperty);
            set => SetValue(WindowDecorationsThemeProperty, value);
        }

        [Obsolete("Use WindowDecorations instead.")]
        public WindowDecorations SystemDecorations
        {
            get => WindowDecorations;
            set => WindowDecorations = value;
        }

        /// <summary>
        /// Gets or sets a value that indicates whether a window is activated when first shown. 
        /// </summary>
        public bool ShowActivated
        {
            get => GetValue(ShowActivatedProperty);
            set => SetValue(ShowActivatedProperty, value);
        }

        /// <summary>
        /// Enables or disables the taskbar icon
        /// </summary>
        /// 
        public bool ShowInTaskbar
        {
            get => GetValue(ShowInTaskbarProperty);
            set => SetValue(ShowInTaskbarProperty, value);
        }

        /// <summary>
        /// Gets or sets a value indicating how the <see cref="Closing"/> event behaves in the presence
        /// of child windows.
        /// </summary>
        public WindowClosingBehavior ClosingBehavior
        {
            get => GetValue(ClosingBehaviorProperty);
            set => SetValue(ClosingBehaviorProperty, value);
        }

        private WindowState _lastWindowState;
        /// <summary>
        /// Represents the currently effective window state (normal, minimized, maximized)
        /// </summary>
        public WindowState WindowState
        {
            get => PlatformImpl?.WindowStateGetterIsUsable == true ?
                PlatformImpl.WindowState :
                _lastWindowState;
            set
            {
                if (PlatformImpl != null)
                {
                    if (PlatformImpl.WindowStateGetterIsUsable)
                    {
                        // Attempt to set the window state to desired value, if it succeeds the platform will
                        // trigger WindowStateChanged callback which will trigger SetAndRaise for the WindowState property
                        PlatformImpl.WindowState = value;
                        
                        // If the request was refused - trigger a synthetic property change notification
                        // for data bindings and user state to fix itself.
                        if (PlatformImpl.WindowState != value)
                        {
                            // Since it's a force notify, we aren't checking for the old value and sometimes
                            // trigger notification with oldValue = newValue.
                            var oldValue = _lastWindowState;
                            _lastWindowState = PlatformImpl.WindowState;
                            RaisePropertyChanged(WindowStateProperty, oldValue, _lastWindowState);
                        }
                    }
                    else 
                    {
                        // Legacy behavior - update the property and hope for the best that the platform
                        // will update it back to match the actual window state
                        SetAndRaise(WindowStateProperty, ref _lastWindowState, value);
                        PlatformImpl.WindowState = _lastWindowState;
                    }
                }
            }
        }

        /// <summary>
        /// Puts the window into the fullscreen state on the given screen.
        /// </summary>
        /// <param name="screen">
        /// The screen to go fullscreen on, or null to let the platform choose one.
        /// </param>
        /// <returns>
        /// A task that completes with true once the window is fullscreen, or false if the platform
        /// cannot choose a screen, does not know <paramref name="screen"/>, or refused the request.
        /// </returns>
        /// <remarks>
        /// Setting <see cref="WindowState"/> to <see cref="Avalonia.Controls.WindowState.FullScreen"/> always
        /// leaves the choice of screen to the platform; this is the only way to pick one.
        /// <see cref="WindowState"/> is updated when the platform confirms the change, like any other
        /// state transition.
        /// </remarks>
        public Task<bool> TryEnterFullscreenAsync(Screen? screen)
        {
            if (PlatformImpl is not { } impl)
                return Task.FromResult(false);

            return impl.TryEnterFullscreenAsync(screen);
        }

        /// <summary>
        /// Enables or disables resizing of the window.
        /// </summary>
        public bool CanResize
        {
            get => GetValue(CanResizeProperty);
            set => SetValue(CanResizeProperty, value);
        }

        /// <summary>
        /// Enables or disables minimizing the window.
        /// </summary>
        /// <remarks>
        /// This property might be ignored by some window managers on Linux.
        /// </remarks>
        public bool CanMinimize
        {
            get => GetValue(CanMinimizeProperty);
            set => SetValue(CanMinimizeProperty, value);
        }

        /// <summary>
        /// Enables or disables maximizing the window.
        /// </summary>
        /// <remarks>
        /// <para>When <see cref="CanResize"/> is false, this property is always false.</para>
        /// <para>On macOS, setting this property to false also disables the full screen mode.</para>
        /// <para>This property might be ignored by some window managers on Linux.</para>
        /// </remarks>
        public bool CanMaximize
        {
            get => GetValue(CanMaximizeProperty);
            set => SetValue(CanMaximizeProperty, value);
        }

        /// <summary>
        /// Gets the window actions currently allowed by the underlying platform.
        /// </summary>
        internal PlatformAllowedWindowActions AllowedWindowActions => _allowedWindowActions;

        /// <summary>
        /// Gets or sets the icon of the window.
        /// </summary>
        public WindowIcon? Icon
        {
            get => GetValue(IconProperty);
            set => SetValue(IconProperty, value);
        }

        /// <summary>
        /// Gets or sets the startup location of the window.
        /// </summary>
        public WindowStartupLocation WindowStartupLocation
        {
            get => GetValue(WindowStartupLocationProperty);
            set => SetValue(WindowStartupLocationProperty, value);
        }

        /// <summary>
        /// Gets or sets the window position in screen coordinates.
        /// </summary>
        public PixelPoint Position
        {
            get => PlatformImpl?.Position ?? PixelPoint.Origin;
            set
            {
                PlatformImpl?.Move(value);
                _positionWasSet = true;
            }
        }

        /// <summary>
        /// Gets whether this window was opened as a dialog
        /// </summary>
        public bool IsDialog => _showingAsDialog;

        /// <summary>
        /// Starts moving a window with left button being held. Should be called from left mouse button press event handler
        /// </summary>
        public void BeginMoveDrag(PointerPressedEventArgs e) => PlatformImpl?.BeginMoveDrag(e);

        /// <summary>
        /// Starts resizing a window. This function is used if an application has window resizing controls. 
        /// Should be called from left mouse button press event handler
        /// </summary>
        public void BeginResizeDrag(WindowEdge edge, PointerPressedEventArgs e) => PlatformImpl?.BeginResizeDrag(edge, e);

        /// <inheritdoc/>
        protected override Type StyleKeyOverride => typeof(Window);

        /// <summary>
        /// Fired before a window is closed.
        /// </summary>
        public event EventHandler<WindowClosingEventArgs>? Closing;

        /// <summary>
        /// Closes the window.
        /// </summary>
        public void Close()
        {
            CloseCore(WindowCloseReason.WindowClosing, true, false);
        }

        /// <summary>
        /// Closes a dialog window with the specified result.
        /// </summary>
        /// <param name="dialogResult">The dialog result.</param>
        /// <remarks>
        /// When the window is shown with the <see cref="ShowDialog{TResult}(Window)"/>
        /// or <see cref="ShowDialog{TResult}(Window)"/> method, the
        /// resulting task will produce the <see cref="_dialogResult"/> value when the window
        /// is closed.
        /// </remarks>
        public void Close(object? dialogResult)
        {
            _dialogResult = dialogResult;
            CloseCore(WindowCloseReason.WindowClosing, true, false);
        }

        internal void CloseCore(WindowCloseReason reason, bool isProgrammatic, bool ignoreCancel)
        {
            bool close = true;

            try
            {
                if (ShouldCancelClose(new WindowClosingEventArgs(reason, isProgrammatic)))
                {
                    close = false;
                }
            }
            finally
            {
                if (close || ignoreCancel)
                {
                    CloseInternal();
                }
            }
        }

        /// <summary>
        /// Handles a closing notification from <see cref="IWindowImpl.Closing"/>.
        /// <returns>true if closing is cancelled. Otherwise false.</returns>
        /// </summary>
        /// <param name="reason">The reason the window is closing.</param>
        private protected virtual bool HandleClosing(WindowCloseReason reason)
        {
            if (!ShouldCancelClose(new WindowClosingEventArgs(reason, false)))
            {
                CloseInternal();
                return false;
            }

            return true;
        }

        private void CloseInternal()
        {
            foreach (var (child, _) in _children.ToArray())
            {
                child.CloseInternal();
            }

            PlatformImpl?.Dispose();

            _showingAsDialog = false;

            Owner = null;
        }

        private bool ShouldCancelClose(WindowClosingEventArgs args)
        {
            switch (ClosingBehavior)
            {
                case WindowClosingBehavior.OwnerAndChildWindows:
                    bool canClose = true;

                    if (_children.Count > 0)
                    {
                        var childArgs = args.CloseReason == WindowCloseReason.WindowClosing ?
                            new WindowClosingEventArgs(WindowCloseReason.OwnerWindowClosing, args.IsProgrammatic) :
                            args;

                        foreach (var (child, _) in _children.ToArray())
                        {
                            if (child.ShouldCancelClose(childArgs))
                            {
                                canClose = false;
                            }
                        }
                    }

                    if (canClose)
                    {
                        OnClosing(args);

                        return args.Cancel;
                    }

                    return true;
                case WindowClosingBehavior.OwnerWindowOnly:
                    OnClosing(args);

                    return args.Cancel;
            }

            return false;
        }

        private void HandleWindowStateChanged(WindowState state)
        {
            // Check if platform impl doesn't lie about get_WindowState being usable
            Debug.Assert(PlatformImpl is not { WindowStateGetterIsUsable: true } || PlatformImpl.WindowState == state);
            
            SetAndRaise(WindowStateProperty, ref _lastWindowState, state);

            if (state == WindowState.Minimized)
            {
                StopRendering();
            }
            else
            {
                StartRendering();
            }

            // Update decoration parts and fullscreen popover state for the new window state
            UpdateDrawnDecorationParts();
        }

        internal event Action<PlatformAllowedWindowActions>? AllowedWindowActionsChanged;

        private void OnAllowedWindowActionsChanged(PlatformAllowedWindowActions actions)
        {
            _allowedWindowActions = actions;
            AllowedWindowActionsChanged?.Invoke(actions);
        }

        private void ExtendClientAreaToDecorationsChanged(bool isExtended)
        {
            IsExtendedIntoWindowDecorations = isExtended;
            OffScreenMargin = PlatformImpl?.OffScreenMargin ?? default;

            UpdateDrawnDecorations();
        }
        
        private void UpdateDrawnDecorations()
        {
            var (parts, hasFullscreenPopover) = ComputeDecorationParts();
            
            // Detect forced mode: platform needs managed decorations but app hasn't opted in
            _isForcedDecorationMode = parts != null && !IsExtendedIntoWindowDecorations;

            TopLevelHost.UpdateDrawnDecorations(parts, WindowState, hasFullscreenPopover, WindowDecorationsTheme);

            if (parts != null)
            {
                // Forward ExtendClientAreaTitleBarHeightHint to decoration TitleBarHeight
                var decorations = TopLevelHost.Decorations;
                if (decorations != null)
                {
                    decorations.RenderScaling = RenderScaling;

                    var hint = ExtendClientAreaTitleBarHeightHint;
                    if (hint >= 0)
                        decorations.TitleBarHeightOverride = hint;
                }
            }
            
            UpdateDrawnDecorationMargins();
        }

        private void OnScalingChangedUpdateDecorations(object? sender, EventArgs e)
        {
            var decorations = TopLevelHost.Decorations;
            if (decorations != null)
                decorations.RenderScaling = RenderScaling;
        }

        /// <summary>
        /// Updates decoration parts based on current window state without
        /// re-creating the decorations instance.
        /// </summary>
        private void UpdateDrawnDecorationParts()
        {
            if (TopLevelHost.Decorations == null)
                return;

            var (parts, hasFullscreenPopover) = ComputeDecorationParts();
            TopLevelHost.UpdateDrawnDecorations(parts, WindowState, hasFullscreenPopover, WindowDecorationsTheme);
        }

        private (DrawnWindowDecorationParts? Parts, bool HasFullscreenPopover) ComputeDecorationParts()
        {
            if (!(PlatformImpl?.NeedsManagedDecorations ?? false))
            {
                return (null, false);
            }

            var platformNeeds = PlatformImpl?.RequestedDrawnDecorations ?? PlatformRequestedDrawnDecoration.None;
            var parts = Chrome.DrawnWindowDecorationParts.None;
            var hasFullscreenPopover = false;

            if (WindowDecorations != WindowDecorations.None)
            {
                if (platformNeeds.HasFlag(PlatformRequestedDrawnDecoration.TitleBar) &&
                    WindowDecorations == WindowDecorations.Full)
                    parts |= Chrome.DrawnWindowDecorationParts.TitleBar;
                if (platformNeeds.HasFlag(PlatformRequestedDrawnDecoration.Shadow))
                    parts |= Chrome.DrawnWindowDecorationParts.Shadow;
                if (platformNeeds.HasFlag(PlatformRequestedDrawnDecoration.Border))
                    parts |= Chrome.DrawnWindowDecorationParts.Border;
                if (platformNeeds.HasFlag(PlatformRequestedDrawnDecoration.ResizeGrips) && CanResize)
                    parts |= Chrome.DrawnWindowDecorationParts.ResizeGrips;


                // In fullscreen: no shadow, border, resize grips, or titlebar.
                // The popover takes over from the titlebar: a window without a titlebar doesn't get one.
                if (WindowState == WindowState.FullScreen)
                {
                    hasFullscreenPopover = (parts & Chrome.DrawnWindowDecorationParts.TitleBar) != 0;

                    parts &= ~(Chrome.DrawnWindowDecorationParts.Shadow
                               | Chrome.DrawnWindowDecorationParts.Border
                               | Chrome.DrawnWindowDecorationParts.ResizeGrips
                               | Chrome.DrawnWindowDecorationParts.TitleBar);
                }
                // In maximized: no shadow, border, or resize grips (titlebar stays)
                else if (WindowState == WindowState.Maximized)
                {
                    parts &= ~(Chrome.DrawnWindowDecorationParts.Shadow
                               | Chrome.DrawnWindowDecorationParts.Border
                               | Chrome.DrawnWindowDecorationParts.ResizeGrips);
                }
            }

            return (parts, hasFullscreenPopover);
        }

        private void UpdateDrawnDecorationMargins()
        {
            var decorations = TopLevelHost.Decorations;
            if (decorations == null)
            {
                // Only use platform margins if drawn decorations are not active
                WindowDecorationMargin = PlatformImpl?.ExtendedMargins ?? default;
                TopLevelHost.DecorationInset = default;
                PlatformImpl?.SetShadowExtents(default);
                return;
            }

            var parts = decorations.EnabledParts;
            var titleBarHeight = parts.HasFlag(Chrome.DrawnWindowDecorationParts.TitleBar)
                ? decorations.TitleBarHeight : 0;
            var frame = parts.HasFlag(Chrome.DrawnWindowDecorationParts.Border)
                ? decorations.FrameThickness : default;
            var shadow = parts.HasFlag(Chrome.DrawnWindowDecorationParts.Shadow)
                ? decorations.ShadowThickness : default;
            
            PlatformImpl?.SetShadowExtents(shadow);
            
            var margin = new Thickness(
                frame.Left + shadow.Left,
                titleBarHeight + frame.Top + shadow.Top,
                frame.Right + shadow.Right,
                frame.Bottom + shadow.Bottom);

            if (_isForcedDecorationMode)
            {
                // In forced mode, app is unaware of decorations.
                // TopLevelHost insets the Window child; WindowDecorationMargin stays zero.
                WindowDecorationMargin = default;
                TopLevelHost.DecorationInset = margin;
            }
            else
            {
                // In extended mode, app handles the margin itself.
                WindowDecorationMargin = margin;
                TopLevelHost.DecorationInset = default;
            }
        }

        private void OnTitleBarHeightHintChanged()
        {
            var decorations = TopLevelHost.Decorations;
            if (decorations == null)
                return;

            decorations.TitleBarHeightOverride = ExtendClientAreaTitleBarHeightHint;

            UpdateDrawnDecorationMargins();
        }

        /// <summary>
        /// Called by TopLevelHost when decoration effective geometry changes
        /// (e.g. theme changes Default* values, or EnabledParts changes).
        /// </summary>
        internal void OnDrawnDecorationsGeometryChanged()
        {
            UpdateDrawnDecorationMargins();
        }

        /// <summary>
        /// Hides the window but does not close it.
        /// </summary>
        public override void Hide()
        {
            using (FreezeVisibilityChangeHandling())
            {
                if (!_shown)
                {
                    return;
                }

                StopRendering();

                if (_children.Count > 0)
                {
                    foreach (var child in _children.ToArray())
                    {
                        child.child.Hide();
                    }
                }

                Owner = null;
                PlatformImpl?.Hide();
                IsVisible = false;

                _modalSubscription?.Dispose();
                _shown = false;
            }
        }

        /// <summary>
        /// Shows the window.
        /// </summary>
        /// <exception cref="InvalidOperationException">
        /// The window has already been closed.
        /// </exception>
        public override void Show()
        {
            ShowCore<object>(null, false);
        }

        protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
        {
            base.OnApplyTemplate(e);
            EnableVisualLayerManagerLayers();
        }

        protected override void IsVisibleChanged(AvaloniaPropertyChangedEventArgs e)
        {
            if (!IgnoreVisibilityChanges)
            {
                var isVisible = e.GetNewValue<bool>();

                if (_shown != isVisible)
                {
                    if (!_shown)
                    {
                        Show();
                    }
                    else
                    {
                        Hide();
                    }
                }
            }
        }

        /// <summary>
        /// Shows the window as a child of <paramref name="owner"/>.
        /// </summary>
        /// <param name="owner">Window that will be the owner of the shown window.</param>
        /// <exception cref="InvalidOperationException">
        /// The window has already been closed.
        /// </exception>
        public void Show(Window owner)
        {
            if (owner is null)
            {
                throw new ArgumentNullException(nameof(owner), "Showing a child window requires valid parent.");
            }

            ShowCore<object>(owner, false);
        }

        private void EnsureStateBeforeShow()
        {
            if (PlatformImpl == null)
            {
                throw new InvalidOperationException("Cannot re-show a closed window.");
            }
        }

        private void EnsureParentStateBeforeShow(Window owner)
        {
            if (owner.PlatformImpl == null)
            {
                throw new InvalidOperationException("Cannot show a window with a closed owner.");
            }

            if (owner == this)
            {
                throw new InvalidOperationException("A Window cannot be its own owner.");
            }

            if (!owner.IsVisible)
            {
                throw new InvalidOperationException("Cannot show window with non-visible owner.");
            }
        }

        private Task<TResult>? ShowCore<TResult>(Window? owner, bool modal)
        {
            using (FreezeVisibilityChangeHandling())
            {
                EnsureStateBeforeShow();

                if (modal && owner == null)
                {
                    throw new ArgumentNullException(nameof(owner));
                }
                if (owner != null)
                {
                    EnsureParentStateBeforeShow(owner);
                }

                if (_shown)
                {
                    if (modal)
                        throw new InvalidOperationException("The window is already being shown.");
                    return null;
                }

                _showingAsDialog = modal;
                RaiseEvent(new RoutedEventArgs(WindowOpenedEvent));

                EnsureInitialized();
                ApplyStyling();
                
                // Enable drawn decorations before layout so margins are computed
                UpdateDrawnDecorations();
                
                // In forced mode, adjust ClientSize to reflect usable content area
                if (_isForcedDecorationMode)
                {
                    var inset = TopLevelHost.DecorationInset;
                    ClientSize = new Size(
                        Math.Max(0, ClientSize.Width - inset.Left - inset.Right),
                        Math.Max(0, ClientSize.Height - inset.Top - inset.Bottom));
                }
                
                _shown = true;
                IsVisible = true;

                SetEffectiveIcon(Icon);

                // If window position was not set before then platform may provide incorrect scaling at this time,
                // but we need it for proper calculation of position and in some cases size (size to content)
                SetExpectedScaling(owner);

                var initialSize = new Size(
                    double.IsNaN(Width) ? ClientSize.Width : Width,
                    double.IsNaN(Height) ? ClientSize.Height : Height);

                var minMax = new MinMax(this);

                initialSize = new Size(
                    MathUtilities.Clamp(initialSize.Width, minMax.MinWidth, minMax.MaxWidth),
                    MathUtilities.Clamp(initialSize.Height, minMax.MinHeight, minMax.MaxHeight));

                var clientSizeChanged = initialSize != ClientSize;
                ClientSize = initialSize; // ClientSize is required for Measure and Arrange

                // this will call ArrangeSetBounds
                LayoutManager.ExecuteInitialLayoutPass();

                if (SizeToContent.HasFlag(SizeToContent.Width))
                {
                    initialSize = initialSize.WithWidth(MathUtilities.Clamp(_arrangeBounds.Width, minMax.MinWidth, minMax.MaxWidth));
                    clientSizeChanged |= initialSize != ClientSize;
                    ClientSize = initialSize;
                }

                if (SizeToContent.HasFlag(SizeToContent.Height))
                {
                    initialSize = initialSize.WithHeight(MathUtilities.Clamp(_arrangeBounds.Height, minMax.MinHeight, minMax.MaxHeight));
                    clientSizeChanged |= initialSize != ClientSize;
                    ClientSize = initialSize;
                }

                Owner = owner;

                SetWindowStartupLocation(owner);

                DesktopScalingOverride = null;

                // In forced mode, compare against adjusted platform size
                var platformClientSize = PlatformImpl?.ClientSize ?? default;
                var comparableClientSize = _isForcedDecorationMode
                    ? new Size(
                        Math.Max(0, platformClientSize.Width - TopLevelHost.DecorationInset.Left - TopLevelHost.DecorationInset.Right),
                        Math.Max(0, platformClientSize.Height - TopLevelHost.DecorationInset.Top - TopLevelHost.DecorationInset.Bottom))
                    : platformClientSize;

                if (clientSizeChanged || ClientSize != comparableClientSize)
                {
                    // Previously it was called before ExecuteInitialLayoutPass
                    ResizePlatformImpl(ClientSize, WindowResizeReason.Layout);

                    // we do not want PlatformImpl?.Resize to trigger HandleResized yet because it will set Width and Height.
                    // So perform some important actions from HandleResized

                    Renderer.Resized(ClientSize);
                    OnResized(new WindowResizedEventArgs(ClientSize, WindowResizeReason.Layout));

                    if (!double.IsNaN(Width))
                        Width = ClientSize.Width;
                    if (!double.IsNaN(Height))
                        Height = ClientSize.Height;
                }

                FrameSize = PlatformImpl?.FrameSize;

                _canHandleResized = true;

                StartRendering();
                PlatformImpl?.Show(ShowActivated, modal);

                Task<TResult>? result = null;
                if (modal)
                {
                    var tcs = new TaskCompletionSource<TResult>();

                    var disposables = new CompositeDisposable(
                    [
                        Observable.FromEventPattern(
                            x => Closed += x,
                            x => Closed -= x)
                        .Take(1)
                        .Subscribe(_ =>
                        {
                            _modalSubscription?.Dispose();
                        }),
                        Disposable.Create(() =>
                        {
                            _modalSubscription = null;
                            owner!.Activate();
                            tcs.SetResult((TResult)(_dialogResult ?? default(TResult)!));
                        })
                    ]);

                    _modalSubscription = disposables;
                    result = tcs.Task;
                }

                OnOpened(EventArgs.Empty);
                if (!modal)
                    _wasShownBefore = true;

                return result;
            }
        }

        private void ResizePlatformImpl(Size size, WindowResizeReason reason)
        {
            // In forced mode, add decoration inset so platform gets full frame size
            if (_isForcedDecorationMode)
            {
                var inset = TopLevelHost.DecorationInset;
                size = new Size(
                    size.Width + inset.Left + inset.Right,
                    size.Height + inset.Top + inset.Bottom);
                if (PlatformImpl?.ClientSize != size)
                    PlatformImpl?.Resize(size, reason);
            }
            else
                PlatformImpl?.Resize(size, reason);
        }

        /// <summary>
        /// Shows the window as a dialog.
        /// </summary>
        /// <param name="owner">The dialog's owner window.</param>
        /// <exception cref="InvalidOperationException">
        /// The window has already been closed.
        /// </exception>
        /// <returns>
        /// A task that can be used to track the lifetime of the dialog.
        /// </returns>
        public Task ShowDialog(Window owner)
        {
            return ShowDialog<object>(owner);
        }

        /// <summary>
        /// Shows the window as a dialog.
        /// </summary>
        /// <typeparam name="TResult">
        /// The type of the result produced by the dialog.
        /// </typeparam>
        /// <param name="owner">The dialog's owner window.</param>
        /// <returns>.
        /// A task that can be used to retrieve the result of the dialog when it closes.
        /// </returns>
        public Task<TResult> ShowDialog<TResult>(Window owner) => ShowCore<TResult>(owner, true)!;

        /// <summary>
        /// Sorts the windows ascending by their Z order - the topmost window will be the last in the list.
        /// </summary>
        /// <param name="windows">The windows to sort.</param>
        public static void SortWindowsByZOrder(Span<Window> windows)
        {
            if (windows.Length <= 1)
                return;

            var platform = AvaloniaLocator.Current.GetRequiredService<IWindowingPlatform>();

            var windowImpls = new IWindowImpl[windows.Length];
            for (var i = 0; i < windows.Length; ++i)
            {
                windowImpls[i] = windows[i].PlatformImpl ??
                                 throw new ArgumentException($"Invalid window at index {i}", nameof(windows));
            }

            const int stackAllocThreshold = 128;
            var zOrder = windows.Length > stackAllocThreshold ? new long[windows.Length] : stackalloc long[windows.Length];
            platform.GetWindowsZOrder(windowImpls, zOrder);
            zOrder.Sort(windows);
        }

        private void UpdateEnabled()
        {
            bool isEnabled = true;

            foreach (var (_, isDialog) in _children)
            {
                if (isDialog)
                {
                    isEnabled = false;
                    break;
                }
            }

            PlatformImpl?.SetEnabled(isEnabled);
        }

        private void AddChild(Window window, bool isDialog)
        {
            _children.Add((window, isDialog));
            UpdateEnabled();
        }

        private void RemoveChild(Window window)
        {
            for (int i = _children.Count - 1; i >= 0; i--)
            {
                var (child, _) = _children[i];

                if (ReferenceEquals(child, window))
                {
                    _children.RemoveAt(i);
                }
            }

            UpdateEnabled();
        }

        private void OnGotInputWhenDisabled()
        {
            Window? firstDialogChild = null;

            foreach (var (child, isDialog) in _children)
            {
                if (isDialog)
                {
                    firstDialogChild = child;
                    break;
                }
            }

            if (firstDialogChild != null)
            {
                firstDialogChild.OnGotInputWhenDisabled();
            }
            else
            {
                Activate();
            }
        }

        private void SetExpectedScaling(WindowBase? owner)
        {
            if (_wasShownBefore)
            {
                return;
            }

            var location = GetEffectiveWindowStartupLocation(owner);

            switch (location)
            {
                case WindowStartupLocation.CenterOwner:
                    DesktopScalingOverride = owner?.DesktopScaling;
                    break;
                case WindowStartupLocation.CenterScreen:
                    DesktopScalingOverride = owner?.DesktopScaling ?? Screens.ScreenFromPoint(Position)?.Scaling ?? Screens.Primary?.Scaling;
                    break;
                case WindowStartupLocation.Manual:
                    DesktopScalingOverride = Screens.ScreenFromPoint(Position)?.Scaling;
                    break;
            }
        }

        private WindowStartupLocation GetEffectiveWindowStartupLocation(WindowBase? owner)
        {
            var startupLocation = WindowStartupLocation;

            if (startupLocation == WindowStartupLocation.CenterOwner &&
                (owner is null ||
                 (owner is Window ownerWindow && ownerWindow.WindowState == WindowState.Minimized))
               )
            {
                // If startup location is CenterOwner, but owner is null or minimized then fall back
                // to CenterScreen. This behavior is consistent with WPF.
                startupLocation = WindowStartupLocation.CenterScreen;
            }

            return startupLocation;
        }

        private void SetWindowStartupLocation(Window? owner = null)
        {
            if (_wasShownBefore)
            {
                return;
            }

            var startupLocation = GetEffectiveWindowStartupLocation(owner);

            PixelRect rect;
            // Use frame size, falling back to client size if the platform can't give it to us.
            if (PlatformImpl?.FrameSize.HasValue == true)
            {
                // Platform may calculate FrameSize with incorrect scaling, so do not trust the value.
                var diff = PlatformImpl.FrameSize.Value - PlatformImpl.ClientSize;
                rect = new PixelRect(PixelSize.FromSize(ClientSize + diff, DesktopScaling));
            }
            else
            {
                rect = new PixelRect(PixelSize.FromSize(ClientSize, DesktopScaling));
            }

            if (startupLocation == WindowStartupLocation.CenterScreen)
            {
                Screen? screen = null;

                if (owner is not null)
                {
                    screen = Screens.ScreenFromWindow(owner)
                             ?? Screens.ScreenFromPoint(owner.Position);
                }

                screen ??= Screens.ScreenFromPoint(Position);
                screen ??= Screens.Primary;

                if (screen is not null)
                {
                    var childRect = screen.WorkingArea.CenterRect(rect);

                    if (Screens.ScreenFromPoint(childRect.Position) == null)
                        childRect = ApplyScreenConstraint(screen, childRect);

                    Position = childRect.Position;
                }
            }
            else if (startupLocation == WindowStartupLocation.CenterOwner)
            {
                var ownerSize = owner!.FrameSize ?? owner.ClientSize;
                var ownerRect = new PixelRect(
                    owner.Position,
                    PixelSize.FromSize(ownerSize, owner.DesktopScaling));
                var childRect = ownerRect.CenterRect(rect);

                var screen = Screens.ScreenFromWindow(owner);

                childRect = ApplyScreenConstraint(screen, childRect);

                Position = childRect.Position;
            }

            if (!_positionWasSet && DesktopScaling != PlatformImpl?.DesktopScaling) // Platform returns incorrect scaling, forcing setting position may fix it
                PlatformImpl?.Move(Position);

            PixelRect ApplyScreenConstraint(Screen? screen, PixelRect childRect)
            {
                if (screen?.WorkingArea is { } constraint)
                {
                    var maxX = constraint.Right - rect.Width;
                    var maxY = constraint.Bottom - rect.Height;

                    if (constraint.X <= maxX)
                        childRect = childRect.WithX(MathUtilities.Clamp(childRect.X, constraint.X, maxX));
                    if (constraint.Y <= maxY)
                        childRect = childRect.WithY(MathUtilities.Clamp(childRect.Y, constraint.Y, maxY));
                }

                return childRect;
            }
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            var sizeToContent = SizeToContent;
            var clientSize = ClientSize;
            if (_isForcedDecorationMode)
            {
                clientSize = PlatformImpl?.ClientSize ?? clientSize;
                var inset = TopLevelHost.DecorationInset;
                clientSize = new Size(
                    Math.Max(0, clientSize.Width - inset.Left - inset.Right),
                    Math.Max(0, clientSize.Height - inset.Top - inset.Bottom));
            }
            var maxAutoSize = PlatformImpl?.MaxAutoSizeHint ?? Size.Infinity;
            var useAutoWidth = sizeToContent.HasAllFlags(SizeToContent.Width);
            var useAutoHeight = sizeToContent.HasAllFlags(SizeToContent.Height);

            var constraint = new Size(
                useAutoWidth || double.IsInfinity(availableSize.Width) ? clientSize.Width : availableSize.Width,
                useAutoHeight || double.IsInfinity(availableSize.Height) ? clientSize.Height : availableSize.Height);

            if (MaxWidth > 0 && MaxWidth < maxAutoSize.Width)
            {
                maxAutoSize = maxAutoSize.WithWidth(MaxWidth);
            }
            if (MaxHeight > 0 && MaxHeight < maxAutoSize.Height)
            {
                maxAutoSize = maxAutoSize.WithHeight(MaxHeight);
            }

            if (useAutoWidth)
            {
                constraint = constraint.WithWidth(maxAutoSize.Width);
            }

            if (useAutoHeight)
            {
                constraint = constraint.WithHeight(maxAutoSize.Height);
            }

            var result = base.MeasureOverride(constraint);

            if (!useAutoWidth)
            {
                if (!double.IsInfinity(availableSize.Width))
                {
                    result = result.WithWidth(availableSize.Width);
                }
                else
                {
                    result = result.WithWidth(clientSize.Width);
                }
            }

            if (!useAutoHeight)
            {
                if (!double.IsInfinity(availableSize.Height))
                {
                    result = result.WithHeight(availableSize.Height);
                }
                else
                {
                    result = result.WithHeight(clientSize.Height);
                }
            }

            return result;
        }

        private protected sealed override Size ArrangeSetBounds(Size size)
        {
            _arrangeBounds = size;
            if (_canHandleResized)
            {
                ResizePlatformImpl(size, WindowResizeReason.Layout);
            }
            return ClientSize;
        }

        private protected sealed override void HandleClosed()
        {
            _shown = false;

            base.HandleClosed();

            RaiseEvent(new RoutedEventArgs(WindowClosedEvent));

            Owner = null;
        }

        /// <inheritdoc/>
        internal override void HandleResized(Size clientSize, WindowResizeReason reason)
        {
            // In forced decoration mode, the platform's clientSize includes decoration area.
            // Subtract the decoration inset so Window.ClientSize reflects the usable content area.
            if (_isForcedDecorationMode)
            {
                var inset = TopLevelHost.DecorationInset;
                clientSize = new Size(
                    Math.Max(0, clientSize.Width - inset.Left - inset.Right),
                    Math.Max(0, clientSize.Height - inset.Top - inset.Bottom));
            }

            if (_canHandleResized && (ClientSize != clientSize || double.IsNaN(Width) || double.IsNaN(Height)))
            {
                var sizeToContent = SizeToContent;

                // If auto-sizing is enabled, and the resize came from a user resize (or the reason was
                // unspecified) then turn off auto-resizing for any window dimension that is not equal
                // to the requested size.
                if (sizeToContent != SizeToContent.Manual &&
                    CanResize &&
                    reason == WindowResizeReason.Unspecified ||
                    reason == WindowResizeReason.User)
                {
                    if (clientSize.Width != ClientSize.Width)
                        sizeToContent &= ~SizeToContent.Width;
                    if (clientSize.Height != ClientSize.Height)
                        sizeToContent &= ~SizeToContent.Height;
                    SizeToContent = sizeToContent;
                }

                Width = clientSize.Width;
                Height = clientSize.Height;
            }
            else if (_shown && !_canHandleResized)
            {
                // Show() is in progress: the platform may have constrained the requested size.
                // Update an explicit Width/Height before any layout pass, otherwise the content would be
                // measured with the requested size but arranged with the actual one.
                if (!double.IsNaN(Width))
                    Width = clientSize.Width;
                if (!double.IsNaN(Height))
                    Height = clientSize.Height;
            }

            base.HandleResized(clientSize, reason);
        }

        /// <summary>
        /// Raises the <see cref="Closing"/> event.
        /// </summary>
        /// <param name="e">The event args.</param>
        /// <remarks>
        /// A type that derives from <see cref="Window"/>  may override <see cref="OnClosing"/>. The
        /// overridden method must call <see cref="OnClosing"/> on the base class if the
        /// <see cref="Closing"/> event needs to be raised.
        /// </remarks>
        protected virtual void OnClosing(WindowClosingEventArgs e) => Closing?.Invoke(this, e);

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);

            if (change.Property == WindowDecorationsProperty)
            {
                var (_, typedNewValue) = change.GetOldAndNewValue<WindowDecorations>();

                PlatformImpl?.SetWindowDecorations(typedNewValue);
                UpdateDrawnDecorations();
            }

            else if (change.Property == WindowDecorationsThemeProperty)
            {
                UpdateDrawnDecorations();
            }

            else if (change.Property == OwnerProperty)
            {
                var oldParent = change.OldValue as Window;
                var newParent = change.NewValue as Window;

                oldParent?.RemoveChild(this);
                newParent?.AddChild(this, _showingAsDialog);

                if (PlatformImpl is IWindowImpl impl)
                {
                    impl.SetParent(_showingAsDialog ? newParent?.PlatformImpl! : (newParent?.PlatformImpl ?? null));
                }
            }

            else if (change.Property == CanResizeProperty)
            {
                CoerceValue(CanMaximizeProperty);
            }
        }

        protected override AutomationPeer OnCreateAutomationPeer()
        {
            return new WindowAutomationPeer(this);
        }

        private static WindowIcon? LoadDefaultIcon()
        {
            // Use AvaloniaLocator instead of static AssetLoader, so it won't fail on Unit Tests without any asset loader.
            if (AvaloniaLocator.Current.GetService<IAssetLoader>() is { } assetLoader
                && Assembly.GetEntryAssembly()?.GetName()?.Name is { } assemblyName
                && Uri.TryCreate($"avares://{assemblyName}/!__AvaloniaDefaultWindowIcon", UriKind.Absolute, out var path)
                && assetLoader.Exists(path))
            {
                using var stream = assetLoader.Open(path);
                return new WindowIcon(stream);
            }
            return null;
        }

        private void SetEffectiveIcon(WindowIcon? icon)
        {
            icon ??= _shown ? s_defaultIcon.Value : null;
            PlatformImpl?.SetIcon(icon?.PlatformImpl);
        }

        private static bool CoerceCanMaximize(AvaloniaObject target, bool value)
            => value && target is not Window { CanResize: false };
    }
}
