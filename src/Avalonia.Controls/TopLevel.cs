using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using Avalonia.Reactive;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Platform;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Input.TextInput;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Logging;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Rendering;
using Avalonia.Styling;
using Avalonia.Utilities;
using Avalonia.Input.Platform;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Diagnostics;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;

namespace Avalonia.Controls
{
    /// <summary>
    /// Base class for top-level widgets.
    /// </summary>
    /// <remarks>
    /// This class acts as a base for top level widget.
    /// It handles scheduling layout, styling and rendering as well as
    /// tracking the widget's <see cref="ClientSize"/>.
    /// </remarks>
    [TemplatePart("PART_TransparencyFallback", typeof(Border))]
    [TemplatePart("PART_VisualLayerManager", typeof(VisualLayerManager))]
    public abstract class TopLevel : ContentControl,
        ICloseable,
        IStyleHost,
        ILogicalRoot,
        IThemeVariantRoot
    {
        /// <summary>
        /// Defines the <see cref="UseOverlayPopups"/> property.
        /// </summary>
        public static readonly StyledProperty<bool> UseOverlayPopupsProperty =
            AvaloniaProperty.Register<TopLevel, bool>(nameof(UseOverlayPopups));

        /// <summary>
        /// Defines the <see cref="ClientSize"/> property.
        /// </summary>
        public static readonly DirectProperty<TopLevel, Size> ClientSizeProperty =
            AvaloniaProperty.RegisterDirect<TopLevel, Size>(nameof(ClientSize), o => o.ClientSize);

        /// <summary>
        /// Defines the <see cref="FrameSize"/> property.
        /// </summary>
        public static readonly DirectProperty<TopLevel, Size?> FrameSizeProperty =
            AvaloniaProperty.RegisterDirect<TopLevel, Size?>(nameof(FrameSize), o => o.FrameSize);

        /// <summary>
        /// Defines the <see cref="TransparencyLevelHint"/> property.
        /// </summary>
        public static readonly StyledProperty<IReadOnlyList<WindowTransparencyLevel>> TransparencyLevelHintProperty =
            AvaloniaProperty.Register<TopLevel, IReadOnlyList<WindowTransparencyLevel>>(nameof(TransparencyLevelHint), Array.Empty<WindowTransparencyLevel>());

        /// <summary>
        /// Defines the <see cref="ActualTransparencyLevel"/> property.
        /// </summary>
        public static readonly DirectProperty<TopLevel, WindowTransparencyLevel> ActualTransparencyLevelProperty =
            AvaloniaProperty.RegisterDirect<TopLevel, WindowTransparencyLevel>(nameof(ActualTransparencyLevel),
                o => o.ActualTransparencyLevel,
                unsetValue: WindowTransparencyLevel.None);

        /// <summary>
        /// Defines the <see cref="TransparencyBackgroundFallback"/> property.
        /// </summary>
        public static readonly StyledProperty<IBrush> TransparencyBackgroundFallbackProperty =
            AvaloniaProperty.Register<TopLevel, IBrush>(nameof(TransparencyBackgroundFallback), Brushes.White);

        /// <inheritdoc cref="ThemeVariantScope.ActualThemeVariantProperty" />
        public static readonly StyledProperty<ThemeVariant> ActualThemeVariantProperty =
            ThemeVariantScope.ActualThemeVariantProperty.AddOwner<TopLevel>();

        /// <inheritdoc cref="ThemeVariantScope.RequestedThemeVariantProperty" />
        public static readonly StyledProperty<ThemeVariant?> RequestedThemeVariantProperty =
            ThemeVariantScope.RequestedThemeVariantProperty.AddOwner<TopLevel>();

        /// <summary>
        /// Defines the SystemBarColor attached property.
        /// </summary>
        public static readonly AttachedProperty<SolidColorBrush?> SystemBarColorProperty =
            AvaloniaProperty.RegisterAttached<TopLevel, Control, SolidColorBrush?>(
                "SystemBarColor",
                inherits: true);

        /// <summary>
        /// Defines the AutoSafeAreaPadding attached property.
        /// </summary>
        public static readonly AttachedProperty<bool> AutoSafeAreaPaddingProperty =
            AvaloniaProperty.RegisterAttached<TopLevel, Control, bool>(
                "AutoSafeAreaPadding",
                defaultValue: true);

        /// <summary>
        /// Defines the <see cref="BackRequested"/> event.
        /// </summary>
        public static readonly RoutedEvent<RoutedEventArgs> BackRequestedEvent =
            RoutedEvent.Register<TopLevel, RoutedEventArgs>(nameof(BackRequested), RoutingStrategies.Bubble);

        private static readonly WeakEvent<IResourceHost, ResourcesChangedEventArgs>
            ResourcesChangedWeakEvent = WeakEvent.Register<IResourceHost, ResourcesChangedEventArgs>(
                (s, h) => s.ResourcesChanged += h,
                (s, h) => s.ResourcesChanged -= h
            );

        private readonly IInputManager? _inputManager;
        private readonly IToolTipService? _tooltipService;
        private readonly IAccessKeyHandler? _accessKeyHandler;
        private readonly IKeyboardNavigationHandler? _keyboardNavigationHandler;
        internal IKeyboardNavigationHandler Tests_KeyboardNavigationHandler => _keyboardNavigationHandler!;
        private readonly IGlobalStyles? _globalStyles;
        private readonly IThemeVariantHost? _applicationThemeHost;
        private readonly IDisposable? _backGestureSubscription;
        private readonly Dictionary<AvaloniaProperty, Action> _platformImplBindings = new();
        private double _scaling;
        private bool _isClosed;
        private Size _clientSize;
        private Size? _frameSize;
        private WindowTransparencyLevel _actualTransparencyLevel;
        private Border? _transparencyFallbackBorder;
        private VisualLayerManager? _visualLayerManager;
        private TargetWeakEventSubscriber<TopLevel, ResourcesChangedEventArgs>? _resourcesChangesSubscriber;
        private readonly TargetWeakEventSubscriber<TopLevel, AvaloniaPropertyChangedEventArgs> _backgroundBrushSubscriber;
        private IStorageProvider? _storageProvider;
        private Screens? _screens;
        private List<Popup>? _openedPopups;
        private readonly PresentationSource _source;
        private readonly TopLevelHost _topLevelHost;
        internal TopLevelHost TopLevelHost => _topLevelHost;
        internal new PresentationSource PresentationSource => _source;
        internal IInputRoot InputRoot => _source;
        
        private protected VisualLayerManager? VisualLayerManager => _visualLayerManager;

        private protected void EnableVisualLayerManagerLayers()
        {
            if (_visualLayerManager is { } vlm)
            {
                vlm.EnableOverlayLayer = true;
                vlm.EnablePopupOverlayLayer = true;
                vlm.EnableTextSelectorLayer = true;
            }
        }

        /// <summary>
        /// Initializes static members of the <see cref="TopLevel"/> class.
        /// </summary>
        static TopLevel()
        {
            KeyboardNavigation.TabNavigationProperty.OverrideDefaultValue<TopLevel>(KeyboardNavigationMode.Cycle);
            Avalonia.Styling.Container.SizingProperty.OverrideDefaultValue<TopLevel>(ContainerSizing.WidthAndHeight);

            AffectsMeasure<TopLevel>(ClientSizeProperty);

            SystemBarColorProperty.Changed.AddClassHandler<Control>((view, e) =>
            {
                if (e.NewValue is SolidColorBrush colorBrush)
                {
                    if (view.Parent is TopLevel tl && tl.InsetsManager is { } insetsManager)
                    {
                        insetsManager.SystemBarColor = colorBrush.Color;
                    }

                    if (view is TopLevel topLevel && topLevel.InsetsManager is { } insets)
                    {
                        insets.SystemBarColor = colorBrush.Color;
                    }
                }
            });

            AutoSafeAreaPaddingProperty.Changed.AddClassHandler<Control>((view, e) =>
            {
                var topLevel = view as TopLevel ?? view.Parent as TopLevel;
                topLevel?.InvalidateChildInsetsPadding();
            });


            ToolTip.ServiceEnabledProperty.Changed.Subscribe(OnToolTipServiceEnabledChanged);
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="TopLevel"/> class.
        /// </summary>
        /// <param name="impl">The platform-specific window implementation.</param>
        public TopLevel(ITopLevelImpl impl)
            : this(impl, AvaloniaLocator.Current)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="TopLevel"/> class.
        /// </summary>
        /// <param name="impl">The platform-specific window implementation.</param>
        /// <param name="dependencyResolver">
        /// The dependency resolver to use. If null the default dependency resolver will be used.
        /// </param>
        internal TopLevel(ITopLevelImpl impl, IAvaloniaDependencyResolver? dependencyResolver)
        {
            PlatformImpl = impl ?? throw new InvalidOperationException(
                "Could not create window implementation: maybe no windowing subsystem was initialized?");
            dependencyResolver ??= AvaloniaLocator.Current;

            var hostVisual = new TopLevelHost(this);
            _topLevelHost = hostVisual;
            ((ISetLogicalParent)hostVisual).SetParent(this);
            LogicalChildren.Add(hostVisual);

            _source = new PresentationSource(hostVisual, this,
                impl, dependencyResolver);
            _source.Renderer.SceneInvalidated += SceneInvalidated;

            _scaling = LayoutHelper.ValidateScaling(impl.RenderScaling);
            _actualTransparencyLevel = PlatformImpl.TransparencyLevel;

            _source.Renderer.CompositionTarget.TransparencyLevel =
                ToCompositionTransparencyLevel(_actualTransparencyLevel);
            _source.Renderer.CompositionTarget.PlatformSpecificSceneInfo = impl.PlatformSpecificSceneInfo;


            _accessKeyHandler = TryGetService<IAccessKeyHandler>(dependencyResolver);
            _inputManager = TryGetService<IInputManager>(dependencyResolver);
            _tooltipService = TryGetService<IToolTipService>(dependencyResolver);
            _keyboardNavigationHandler = TryGetService<IKeyboardNavigationHandler>(dependencyResolver);
            _globalStyles = TryGetService<IGlobalStyles>(dependencyResolver);
            _applicationThemeHost = TryGetService<IThemeVariantHost>(dependencyResolver);




            impl.Closed = EnsureClosed;
            impl.Paint = HandlePaint;
            impl.Resized = HandleResized;
            impl.ScalingChanged += HandleScalingChanged;
            impl.TransparencyLevelChanged = HandleTransparencyLevelChanged;
            impl.PlatformSpecificSceneInfoChanged = HandlePlatformSpecificSceneInfoChanged;

            CreatePlatformImplBinding(TransparencyLevelHintProperty, hint => PlatformImpl.SetTransparencyLevelHint(hint ?? Array.Empty<WindowTransparencyLevel>()));

            _keyboardNavigationHandler?.SetOwner(this);
            _accessKeyHandler?.SetOwner(this);

            if (_globalStyles is object)
            {
                _globalStyles.GlobalStylesAdded += ((IStyleHost)this).StylesAdded;
                _globalStyles.GlobalStylesRemoved += ((IStyleHost)this).StylesRemoved;
            }

            if (_applicationThemeHost is { })
            {
                SetValue(ActualThemeVariantProperty, _applicationThemeHost.ActualThemeVariant, BindingPriority.Template);
                _applicationThemeHost.ActualThemeVariantChanged += GlobalActualThemeVariantChanged;
            }
            else
            {
                ThemeVariant.UpdateActualThemeVariant(this);
            }

            CreatePlatformImplBinding(ActualThemeVariantProperty, variant =>
            {
                PlatformImpl?.SetFrameThemeVariant((PlatformThemeVariant?)variant);
            });

            _backgroundBrushSubscriber = new TargetWeakEventSubscriber<TopLevel, AvaloniaPropertyChangedEventArgs>(
                this, static (target, _, _, _) => target.UpdateRenderBackground());
            SubscribeToBackgroundBrush(Background);
            SubscribeToBackgroundBrush(TransparencyBackgroundFallback);
            UpdateRenderBackground();

            ClientSize = impl.ClientSize;

            var stylingParent = ((IStyleHost)this).StylingParent;

            if (stylingParent is IResourceHost applicationResources2)
            {
                _resourcesChangesSubscriber = new TargetWeakEventSubscriber<TopLevel, ResourcesChangedEventArgs>(
                    this, static (target, _, _, token) =>
                    {
                        target.NotifyResourcesChanged(token);
                    });

                ResourcesChangedWeakEvent.Subscribe(applicationResources2, _resourcesChangesSubscriber);
            }

            impl.LostFocus += PlatformImpl_LostFocus;

            if (impl.TryGetFeature<ISystemNavigationManagerImpl>() is { } systemNavigationManager)
            {
                systemNavigationManager.BackRequested += (_, e) =>
                {
                    e.RoutedEvent = BackRequestedEvent;
                    Dispatcher.UIThread.Send(_ => RaiseEvent(e));
                };
            }

            _backGestureSubscription = _inputManager?.PreProcess.Subscribe(e =>
            {
                if (e.Root != InputRoot)
                    return;

                bool backRequested = false;

                if (e is RawKeyEventArgs rawKeyEventArgs && rawKeyEventArgs.Type == RawKeyEventType.KeyDown)
                {
                    var keymap = PlatformSettings?.HotkeyConfiguration.Back;

                    if (keymap != null)
                    {
                        var keyEvent = new KeyEventArgs()
                        {
                            KeyModifiers = (KeyModifiers)rawKeyEventArgs.Modifiers,
                            Key = rawKeyEventArgs.Key,
                            PhysicalKey = rawKeyEventArgs.PhysicalKey,
                            KeyDeviceType = rawKeyEventArgs.KeyDeviceType,
                            KeySymbol = rawKeyEventArgs.KeySymbol,
                            KeyText = rawKeyEventArgs.KeyText,
                            AlternateKeyText = rawKeyEventArgs.AlternateKeyText,
                            ConsumedModifiers = (KeyModifiers?)rawKeyEventArgs.ConsumedModifiers,
                            PlatformKeyInfo = rawKeyEventArgs.PlatformKeyInfo
                        };

                        backRequested = keymap.Any(key => key.Matches(keyEvent));
                    }
                }
                else if (e is RawPointerEventArgs pointerEventArgs)
                {
                    backRequested = pointerEventArgs.Type == RawPointerEventType.XButton1Down;
                }

                if (backRequested)
                {
                    var backRequestedEventArgs = new RoutedEventArgs(BackRequestedEvent);
                    Dispatcher.UIThread.Send(_ => RaiseEvent(backRequestedEventArgs));

                    e.Handled = backRequestedEventArgs.Handled;
                }
            });
        }
        /// <summary>
        /// Fired when the window is opened.
        /// </summary>
        public event EventHandler? Opened;

        /// <summary>
        /// Fired when the window is closed.
        /// </summary>
        public event EventHandler? Closed;

        /// <summary>
        /// Gets or sets whether popups targeting this top-level are shown in its overlay layer.
        /// </summary>
        /// <remarks>
        /// Set this before opening popups. Overlay popups are confined to the client area;
        /// if the target has no overlay layer, the platform popup implementation is used instead.
        /// A popup can still explicitly request overlay hosting with <see cref="Popup.ShouldUseOverlayLayer"/>.
        /// </remarks>
        public bool UseOverlayPopups
        {
            get => GetValue(UseOverlayPopupsProperty);
            set => SetValue(UseOverlayPopupsProperty, value);
        }

        /// <summary>
        /// Gets or sets a method called when the TopLevel's scaling changes.
        /// </summary>
        public event EventHandler? ScalingChanged;

        /// <summary>
        /// Gets or sets the client size of the window.
        /// </summary>
        public Size ClientSize
        {
            get => _clientSize;
            protected set => SetAndRaise(ClientSizeProperty, ref _clientSize, value);
        }

        /// <summary>
        /// Gets or sets the total size of the window.
        /// </summary>
        public Size? FrameSize
        {
            get => _frameSize;
            protected set => SetAndRaise(FrameSizeProperty, ref _frameSize, value);
        }

        /// <summary>
        /// Gets or sets the <see cref="WindowTransparencyLevel"/> that the TopLevel should use when possible.
        /// Accepts multiple values which are applied in a fallback order.
        /// For instance, with "Mica, Blur" Mica will be applied only on platforms where it is possible,
        /// and Blur will be used on the rest of them. Default value is an empty array or "None".    
        /// </summary>
        public IReadOnlyList<WindowTransparencyLevel> TransparencyLevelHint
        {
            get => GetValue(TransparencyLevelHintProperty);
            set => SetValue(TransparencyLevelHintProperty, value);
        }

        /// <summary>
        /// Gets the achieved <see cref="WindowTransparencyLevel"/> that the platform was able to provide.
        /// </summary>
        public WindowTransparencyLevel ActualTransparencyLevel
        {
            get => _actualTransparencyLevel;
            private set => SetAndRaise(ActualTransparencyLevelProperty, ref _actualTransparencyLevel, value);
        }

        /// <summary>
        /// Gets or sets the <see cref="IBrush"/> that transparency will blend with when transparency is not supported.
        /// By default this is a solid white brush.
        /// </summary>
        public IBrush TransparencyBackgroundFallback
        {
            get => GetValue(TransparencyBackgroundFallbackProperty);
            set => SetValue(TransparencyBackgroundFallbackProperty, value);
        }

        /// <inheritdoc cref="ThemeVariantScope.RequestedThemeVariant"/>
        public ThemeVariant? RequestedThemeVariant
        {
            get => GetValue(RequestedThemeVariantProperty);
            set => SetValue(RequestedThemeVariantProperty, value);
        }

        bool IThemeVariantRoot.IsThemeVariantRoot => _applicationThemeHost is null;

        /// <summary>
        /// Occurs when physical Back Button is pressed or a back navigation has been requested.
        /// </summary>
        public event EventHandler<RoutedEventArgs> BackRequested
        {
            add => AddHandler(BackRequestedEvent, value);
            remove => RemoveHandler(BackRequestedEvent, value);
        }

        internal ILayoutManager LayoutManager => _source.LayoutManager;

        /// <summary>
        /// Gets the platform-specific window implementation.
        /// </summary>
        public ITopLevelImpl? PlatformImpl { get; private set; }

        /// <summary>
        /// Trys to get the platform handle for the TopLevel-derived control.
        /// </summary>
        /// <returns>
        /// An <see cref="IPlatformHandle"/> describing the window handle, or null if the handle
        /// could not be retrieved.
        /// </returns>
        public IPlatformHandle? TryGetPlatformHandle() => PlatformImpl?.Handle;

        private void SubscribeToBackgroundBrush(IBrush? brush)
        {
            if (brush is AvaloniaObject brushObject)
                WeakEvents.AvaloniaPropertyChanged.Subscribe(brushObject, _backgroundBrushSubscriber);
        }

        private void UnsubscribeFromBackgroundBrush(IBrush? brush)
        {
            if (brush is AvaloniaObject brushObject)
                WeakEvents.AvaloniaPropertyChanged.Unsubscribe(brushObject, _backgroundBrushSubscriber);
        }

        private void UpdateRenderBackground()
        {
            var color = BrushColor(Background);
            if (_transparencyFallbackBorder != null && ActualTransparencyLevel == WindowTransparencyLevel.None)
                color = BlendOver(color, BrushColor(TransparencyBackgroundFallback));
            Renderer.CompositionTarget.BackgroundColor = color;
        }

        private static Color BrushColor(IBrush? brush)
        {
            if (brush is not ISolidColorBrush solid)
                return default;
            var color = solid.Color;
            return Color.FromArgb((byte)Math.Round(color.A * Math.Clamp(solid.Opacity, 0, 1)), color.R, color.G, color.B);
        }

        private static Color BlendOver(Color top, Color bottom)
        {
            if (top.A == 255 || bottom.A == 0)
                return top;
            var topAlpha = top.A / 255.0;
            var bottomAlpha = bottom.A / 255.0 * (1 - topAlpha);
            var alpha = topAlpha + bottomAlpha;
            if (alpha <= 0)
                return default;
            byte Channel(byte t, byte b) => (byte)Math.Round((t * topAlpha + b * bottomAlpha) / alpha);
            return Color.FromArgb((byte)Math.Round(alpha * 255), Channel(top.R, bottom.R), Channel(top.G, bottom.G), Channel(top.B, bottom.B));
        }

        private protected void CreatePlatformImplBinding<TValue>(StyledProperty<TValue> property, Action<TValue> onValue)
        {
            _platformImplBindings.TryGetValue(property, out var actions);
            _platformImplBindings[property] = actions + UpdatePlatformImpl;

            UpdatePlatformImpl(); // execute the action now to handle the default value, which may have been overridden

            void UpdatePlatformImpl()
            {
                if (PlatformImpl is not null)
                {
                    onValue(GetValue(property));
                }
            }
        }

        /// <summary>
        /// Gets the renderer for the window.
        /// </summary>
        internal CompositingRenderer Renderer => _source.Renderer;

        // This property setter is here purely for lazy unit tests
        // that don't want to set up a proper hit-testable visual tree
        // and should be removed after fixing those tests
        internal IHitTester? HitTesterOverride
        {
            get => _source.HitTesterOverride;
            set => _source.HitTesterOverride = value;
        }

        /// <summary>
        /// Gets a value indicating whether the renderer should draw specific diagnostics.
        /// </summary>
        public RendererDiagnostics RendererDiagnostics => Renderer.Diagnostics;

        internal PixelPoint? LastPointerPosition => _source.GetLastPointerPosition(this);

        /// <summary>
        /// Gets the access key handler for the window.
        /// </summary>
        internal IAccessKeyHandler? AccessKeyHandler => _accessKeyHandler;

        /// <summary>
        /// Gets or sets the keyboard navigation handler for the window.
        /// </summary>

        /// <summary>
        /// Helper for setting the color of the platform's system bars.
        /// </summary>
        /// <param name="control">The main view attached to the toplevel, or the toplevel.</param>
        /// <param name="color">The color to set.</param>
        public static void SetSystemBarColor(Control control, SolidColorBrush? color)
        {
            control.SetValue(SystemBarColorProperty, color);
        }

        /// <summary>
        /// Helper for getting the color of the platform's system bars.
        /// </summary>
        /// <param name="control">The main view attached to the toplevel, or the toplevel.</param>
        /// <returns>The current color of the platform's system bars.</returns>
        public static SolidColorBrush? GetSystemBarColor(Control control)
        {
            return control.GetValue(SystemBarColorProperty);
        }

        /// <summary>
        /// Enabled or disables whenever TopLevel should automatically adjust paddings depending on the safe area.
        /// </summary>
        /// <param name="control">The main view attached to the toplevel, or the toplevel.</param>
        /// <param name="value">Value to be set.</param>
        public static void SetAutoSafeAreaPadding(Control control, bool value)
        {
            control.SetValue(AutoSafeAreaPaddingProperty, value);
        }

        /// <summary>
        /// Gets if auto safe area padding is enabled.
        /// </summary>
        /// <param name="control">The main view attached to the toplevel, or the toplevel.</param>
        public static bool GetAutoSafeAreaPadding(Control control)
        {
            return control.GetValue(AutoSafeAreaPaddingProperty);
        }

        /// <inheritdoc/>
        public double RenderScaling => _scaling;

        IStyleHost IStyleHost.StylingParent => _globalStyles!;

        /// <summary>
        /// File System storage service used for file pickers and bookmarks.
        /// </summary>
        public IStorageProvider StorageProvider => _storageProvider
            ??= AvaloniaLocator.Current.GetService<IStorageProviderFactory>()?.CreateProvider(this)
            ?? PlatformImpl?.TryGetFeature<IStorageProvider>()
            ?? new NoopStorageProvider();

        public IInsetsManager? InsetsManager => PlatformImpl?.TryGetFeature<IInsetsManager>();
        public IInputPane? InputPane => PlatformImpl?.TryGetFeature<IInputPane>();
        public ILauncher Launcher => PlatformImpl?.TryGetFeature<ILauncher>() ?? new NoopLauncher();

        /// <summary>
        /// Gets platform screens implementation.
        /// </summary>
        public Screens? Screens => _screens ??=
            PlatformImpl?.TryGetFeature<IScreenImpl>() is { } screenImpl ? new Screens(screenImpl) : null;

        /// <summary>
        /// Gets the platform's clipboard implementation
        /// </summary>
        public IClipboard? Clipboard => TryGetClipboard(ClipboardType.Default);

        /// <summary>
        /// Gets the platform's clipboard of the specified type, or null if the platform doesn't provide it.
        /// </summary>
        public IClipboard? TryGetClipboard(ClipboardType type)
        {
            if (PlatformImpl?.TryGetFeature<IPlatformClipboardManagerImpl>() is { } clipboardManager)
                return clipboardManager.TryGetClipboard(type);

            return type == ClipboardType.Default ? PlatformImpl?.TryGetFeature<IClipboard>() : null;
        }

        /// <summary>
        /// Gets focus manager of the root.
        /// </summary>
        /// <remarks>
        /// Focus manager can be null only if window wasn't initialized yet.
        /// </remarks>
        public IFocusManager FocusManager => _source.FocusManager;

        /// <summary>
        /// Represents a contract for accessing top-level platform-specific settings.
        /// </summary>
        /// <remarks>
        /// PlatformSettings can be null only if window wasn't initialized yet.
        /// </remarks>
        // TODO: Un-private
        private IPlatformSettings? PlatformSettings => AvaloniaLocator.Current.GetService<IPlatformSettings>();

        /// <summary>
        /// Gets the popups that are currently open directly in this top level, in the order they were opened.
        /// </summary>
        /// <remarks>
        /// Use <see cref="Popup.OpenedPopups"/> for nested popups.
        /// </remarks>
        public virtual IReadOnlyList<Popup> OpenedPopups => _openedPopups ?? (IReadOnlyList<Popup>)[];

        /// <summary>
        /// Gets the <see cref="TopLevel" /> for which the given <see cref="Visual"/> is hosted in.
        /// </summary>
        /// <param name="visual">The visual to query its TopLevel</param>
        /// <returns>The TopLevel</returns>
        public static TopLevel? GetTopLevel(Visual? visual)
        {
            while (visual != null)
            {
                if (visual is TopLevel tl)
                    return tl;
                visual = visual.VisualParent;
            }

            return null;
        }

        /// <summary>
        /// Requests a <see cref="PlatformInhibitionType"/> to be inhibited.
        /// The behavior remains inhibited until the return value is disposed.
        /// The available set of <see cref="PlatformInhibitionType"/>s depends on the platform.
        /// If a behavior is inhibited on a platform where this type is not supported the request will have no effect.
        /// </summary>
        public async Task<IDisposable> RequestPlatformInhibition(PlatformInhibitionType type, string reason)
        {
            var platformBehaviorInhibition = PlatformImpl?.TryGetFeature<IPlatformBehaviorInhibition>();
            if (platformBehaviorInhibition == null)
            {
                return Disposable.Create(() => { });
            }

            switch (type)
            {
                case PlatformInhibitionType.AppSleep:
                    await platformBehaviorInhibition.SetInhibitAppSleep(true, reason);
                    return Disposable.Create(() => platformBehaviorInhibition.SetInhibitAppSleep(false, reason).Wait());
                default:
                    return Disposable.Create(() => { });
            }
        }

        /// <summary>
        /// Enqueues a callback to be called on the next animation tick
        /// </summary>
        public void RequestAnimationFrame(Action<TimeSpan> action)
        {
            Dispatcher.UIThread.VerifyAccess();
            MediaContext.Instance.RequestAnimationFrame(action);
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);

            if (change.Property == ContentProperty)
            {
                InvalidateChildInsetsPadding();
            }
            else if (change.Property == BackgroundProperty || change.Property == TransparencyBackgroundFallbackProperty)
            {
                UnsubscribeFromBackgroundBrush(change.GetOldValue<IBrush?>());
                if (!_isClosed)
                {
                    SubscribeToBackgroundBrush(change.GetNewValue<IBrush?>());
                    UpdateRenderBackground();
                }
            }
            else if (_platformImplBindings.TryGetValue(change.Property, out var bindingAction))
            {
                bindingAction();
            }
        }

        private IDisposable? _insetsPaddings;

        private void InvalidateChildInsetsPadding()
        {
            if (Content is Control child
                && InsetsManager is { } insetsManager)
            {
                insetsManager.SafeAreaChanged -= InsetsManagerOnSafeAreaChanged;
                _insetsPaddings?.Dispose();

                if (child.GetValue(AutoSafeAreaPaddingProperty))
                {
                    insetsManager.SafeAreaChanged += InsetsManagerOnSafeAreaChanged;
                    _insetsPaddings = child.SetValue(
                        PaddingProperty,
                        insetsManager.SafeAreaPadding,
                        BindingPriority.Style); // lower priority, so it can be redefined by user
                }

                void InsetsManagerOnSafeAreaChanged(object? sender, SafeAreaChangedArgs e)
                {
                    InvalidateChildInsetsPadding();
                }
            }
        }

        /// <summary>
        /// Handles a paint notification from <see cref="ITopLevelImpl.Paint"/>.
        /// </summary>
        /// <param name="options">The paint options, <c>null</c> for defaults.</param>
        private void HandlePaint(ITopLevelImpl.PaintOptions? options)
        {
            Renderer.Paint(true, options?.FlushRenderPass ?? false);
        }

        private protected void StartRendering() => MediaContext.Instance.AddTopLevel(this, LayoutManager, Renderer);

        private protected void StopRendering() => MediaContext.Instance.RemoveTopLevel(this);

        /// <summary>
        /// Runs the top level teardown exactly once, no matter whether it was initiated by the
        /// platform via <see cref="ITopLevelImpl.Closed"/> or by a managed <c>Dispose()</c>.
        /// </summary>
        private protected void EnsureClosed()
        {
            if (_isClosed)
                return;
            _isClosed = true;
            HandleClosed();
        }

        /// <summary>
        /// Handles a closed notification from <see cref="ITopLevelImpl.Closed"/>.
        /// </summary>
        private protected virtual void HandleClosed()
        {
            _source.Dispose();
            StopRendering();

            Debug.Assert(PlatformImpl != null);
            // The PlatformImpl is completely invalid at this point
            PlatformImpl = null;
            _scaling = 1.0;

            if (_globalStyles is object)
            {
                _globalStyles.GlobalStylesAdded -= ((IStyleHost)this).StylesAdded;
                _globalStyles.GlobalStylesRemoved -= ((IStyleHost)this).StylesRemoved;
            }
            if (_applicationThemeHost is { })
            {
                _applicationThemeHost.ActualThemeVariantChanged -= GlobalActualThemeVariantChanged;
            }

            _backGestureSubscription?.Dispose();

            var logicalArgs = new LogicalTreeAttachmentEventArgs(this, this, null);
            ((ILogical)this).NotifyDetachedFromLogicalTree(logicalArgs);

            _source.RootVisual = null;

            OnClosed(EventArgs.Empty);

            LayoutManager.Dispose();
            _platformImplBindings.Clear();
            UnsubscribeFromBackgroundBrush(Background);
            UnsubscribeFromBackgroundBrush(TransparencyBackgroundFallback);
            _openedPopups = null;
        }

        /// <summary>
        /// Handles a resize notification from <see cref="ITopLevelImpl.Resized"/>.
        /// </summary>
        /// <param name="clientSize">The new client size.</param>
        /// <param name="reason">The reason for the resize.</param>
        internal virtual void HandleResized(Size clientSize, WindowResizeReason reason)
        {
            ClientSize = clientSize;
            Width = clientSize.Width;
            Height = clientSize.Height;
            LayoutManager.ExecuteLayoutPass();
            Renderer.Resized(clientSize);
        }

        internal void AddOpenedPopup(Popup popup) => (_openedPopups ??= new List<Popup>(capacity: 2)).Add(popup);

        internal void RemoveOpenedPopup(Popup popup) => _openedPopups?.Remove(popup);

        /// <summary>
        /// Handles a window scaling change notification from 
        /// <see cref="ITopLevelImpl.ScalingChanged"/>.
        /// </summary>
        /// <param name="scaling">The window scaling.</param>
        private void HandleScalingChanged(double scaling)
        {
            _scaling = LayoutHelper.ValidateScaling(scaling);
            LayoutHelper.InvalidateSelfAndChildrenMeasure(this);
            Dispatcher.UIThread.Send(_ => ScalingChanged?.Invoke(this, EventArgs.Empty));

            InvalidateChildInsetsPadding();
        }

        private void HandleTransparencyLevelChanged(WindowTransparencyLevel transparencyLevel)
        {
            if (_transparencyFallbackBorder != null)
            {
                if (transparencyLevel == WindowTransparencyLevel.None)
                {
                    _transparencyFallbackBorder.Background = TransparencyBackgroundFallback;
                }
                else
                {
                    _transparencyFallbackBorder.Background = null;
                }
            }

            ActualTransparencyLevel = transparencyLevel;
            Renderer.CompositionTarget.TransparencyLevel =
                ToCompositionTransparencyLevel(transparencyLevel);
            UpdateRenderBackground();
        }

        private void HandlePlatformSpecificSceneInfoChanged(object? sceneInfo)
        {
            Renderer.CompositionTarget.PlatformSpecificSceneInfo = sceneInfo;
        }

        protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
        {
            base.OnApplyTemplate(e);

            _visualLayerManager = e.NameScope.Find<VisualLayerManager>("PART_VisualLayerManager");

            if (PlatformImpl is null)
                return;

            _transparencyFallbackBorder = e.NameScope.Find<Border>("PART_TransparencyFallback");
            HandleTransparencyLevelChanged(PlatformImpl.TransparencyLevel);
        }

        /// <summary>
        /// Raises the <see cref="Opened"/> event.
        /// </summary>
        /// <param name="e">The event args.</param>
        protected virtual void OnOpened(EventArgs e)
        {
            Dispatcher.UIThread.Send(_ => Opened?.Invoke(this, e));
        }

        /// <summary>
        /// Raises the <see cref="Closed"/> event.
        /// </summary>
        /// <param name="e">The event args.</param>
        protected virtual void OnClosed(EventArgs e)
        {
            Dispatcher.UIThread.Send(_ => Closed?.Invoke(this, e));
        }

        /// <summary>
        /// Tries to get a service from an <see cref="IAvaloniaDependencyResolver"/>, logging a
        /// warning if not found.
        /// </summary>
        /// <typeparam name="T">The service type.</typeparam>
        /// <param name="resolver">The resolver.</param>
        /// <returns>The service.</returns>
        private T? TryGetService<T>(IAvaloniaDependencyResolver resolver) where T : class
        {
            var result = resolver.GetService<T>();

            if (result == null)
            {
                Logger.TryGet(LogEventLevel.Warning, LogArea.Control)?.Log(
                    this,
                    "Could not create {Service} : maybe Application.RegisterServices() wasn't called?",
                    typeof(T));
            }

            return result;
        }

        private void GlobalActualThemeVariantChanged(object? sender, EventArgs e)
        {
            SetValue(ActualThemeVariantProperty, ((IThemeVariantHost)sender!).ActualThemeVariant, BindingPriority.Template);
        }

        private void SceneInvalidated(object? sender, SceneInvalidatedEventArgs e)
        {
            UpdateToolTip(e.DirtyRect);
        }

        private static void OnToolTipServiceEnabledChanged(AvaloniaPropertyChangedEventArgs<bool> args)
        {
            if (args.GetNewValue<bool>()
                && args.Priority != BindingPriority.Inherited
                && args.Sender is Visual visual
                && GetTopLevel(visual) is { } topLevel)
            {
                topLevel.UpdateToolTip(visual.Bounds.Translate((Vector)visual.TranslatePoint(default, topLevel)!));
            }
        }

        private void UpdateToolTip(Rect dirtyRect)
        {
            if (_tooltipService != null && IsPointerOver && _source.GetLastPointerPosition(this) is { } lastPos)
            {
                var clientPoint = this.PointToClient(lastPos);
                if (dirtyRect.Contains(clientPoint))
                {
                    _tooltipService.Update(_source, this.InputHitTest(clientPoint, enabledElementsOnly: false) as Visual);
                }
            }
        }

        void PlatformImpl_LostFocus()
        {
            var focused = TopLevel.GetTopLevel((Visual?)FocusManager?.GetFocusedElement());

            if (focused == this)
                KeyboardDevice.Instance?.SetFocusedElement(null, NavigationMethod.Unspecified, KeyModifiers.None, false);
        }

        protected override bool BypassFlowDirectionPolicies => true;

        protected internal override void InvalidateMirrorTransform()
        {
            // Do nothing becuase TopLevel should't apply MirrorTransform on himself.
        }

        private static CompositionTransparencyLevel ToCompositionTransparencyLevel(WindowTransparencyLevel level)
        {
            if (level == WindowTransparencyLevel.Transparent)
                return CompositionTransparencyLevel.Transparent;
            if (level == WindowTransparencyLevel.Blur)
                return CompositionTransparencyLevel.Blur;
            if (level == WindowTransparencyLevel.AcrylicBlur)
                return CompositionTransparencyLevel.AcrylicBlur;
            if (level == WindowTransparencyLevel.Mica)
                return CompositionTransparencyLevel.Mica;
            return CompositionTransparencyLevel.None;
        }
    }
}
