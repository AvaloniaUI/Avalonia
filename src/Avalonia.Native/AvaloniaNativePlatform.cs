using System;
using System.Runtime.InteropServices;
using System.Threading;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Platform;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Native.Interop;
using Avalonia.Platform;
using Avalonia.Rendering;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;
using MicroCom.Runtime;

namespace Avalonia.Native
{
    internal sealed class AvaloniaNativePlatform : IWindowingPlatform, IDisposable
    {
        private readonly IAvaloniaNativeFactory _factory;
        private AvaloniaNativePlatformOptions? _options;
        private IPlatformGraphics? _platformGraphics;
        private IAvnApplicationCommands2? _applicationCommands2;
        private int _isDisposed;

        [DllImport("libAvaloniaNative")]
        static extern IntPtr CreateAvaloniaNative();

        internal static readonly KeyboardDevice KeyboardDevice = new KeyboardDevice();
        internal static Compositor Compositor { get; private set; } = null!;

        public static AvaloniaNativePlatform Initialize(IntPtr factory, AvaloniaNativePlatformOptions options)
        {
            var factoryProxy = MicroComRuntime.CreateProxyFor<IAvaloniaNativeFactory>(factory, true);

            AvaloniaLocator.CurrentMutable.Bind<IAvaloniaNativeFactory>().ToConstant(factoryProxy);
            
            var result = new AvaloniaNativePlatform(factoryProxy);
            
            result.DoInitialize(options);

            return result;
        }

        delegate IntPtr CreateAvaloniaNativeDelegate();

        public static AvaloniaNativePlatform Initialize(AvaloniaNativePlatformOptions options)
        {
            if (options.AvaloniaNativeLibraryPath != null)
            {
                var lib = NativeLibrary.Load(options.AvaloniaNativeLibraryPath);
                if (!NativeLibrary.TryGetExport(lib, "CreateAvaloniaNative", out var proc))
                {
                    throw new InvalidOperationException(
                        "Unable to get \"CreateAvaloniaNative\" export from AvaloniaNativeLibrary library");
                }
                var d = Marshal.GetDelegateForFunctionPointer<CreateAvaloniaNativeDelegate>(proc);

                return Initialize(d(), options);
            }
            else
                return Initialize(CreateAvaloniaNative(), options);
        }

        public void SetupApplicationMenuExporter()
        {
            var exporter = new AvaloniaNativeMenuExporter(_factory);
        }

        public void SetupApplicationDockMenuExporter()
        {
            _ = new AvaloniaNativeMenuExporter(_factory, AvaloniaNativeMenuExporter.MenuTarget.Dock);
        }

        public void SetupApplicationName()
        {
            var app = Application.Current!;

            ApplyApplicationName(app.Name);

            app.PropertyChanged += (_, e) =>
            {
                if (e.Property == Application.NameProperty)
                {
                    ApplyApplicationName(e.GetNewValue<string?>());
                }
            };
        }

        private void ApplyApplicationName(string? name)
        {
            if (!string.IsNullOrWhiteSpace(name))
            {
                _factory.MacOptions.SetApplicationTitle(name);
            }
        }

        private AvaloniaNativePlatform(IAvaloniaNativeFactory factory)
        {
            _factory = factory;
        }

        class GCHandleDeallocator : NativeCallbackBase, IAvnGCHandleDeallocatorCallback
        {
            public void FreeGCHandle(IntPtr handle)
            {
                GCHandle.FromIntPtr(handle).Free();
            }
        }

        void DoInitialize(AvaloniaNativePlatformOptions options)
        {
            _options = options;

            var applicationPlatform = new AvaloniaNativeApplicationPlatform(this);

            var macOpts = AvaloniaLocator.Current.GetService<MacOSPlatformOptions>() ?? new MacOSPlatformOptions();
            
            if (_factory.MacOptions != null)
                _factory.MacOptions.SetDisableAppDelegate(macOpts.DisableAvaloniaAppDelegate ? 1 : 0);

            _factory.Initialize(new GCHandleDeallocator(), applicationPlatform, new AvnDispatcher());

            using (var commands = _factory.CreateApplicationCommands())
            {
                try
                {
                    _applicationCommands2 = commands.QueryInterface<IAvnApplicationCommands2>();
                }
                catch (COMException ex) when (ex.HResult == unchecked((int)0x80004002))
                {
                }
            }

            if (_factory.MacOptions != null)
            {
                _factory.MacOptions.SetShowInDock(macOpts.ShowInDock ? 1 : 0);
                _factory.MacOptions.SetDisableSetProcessName(macOpts.DisableSetProcessName ? 1 : 0);
            }

            var clipboardImpl = new ClipboardImpl(_factory.CreateClipboard());
            var clipboard = new Clipboard(clipboardImpl);

            Dispatcher.InitializeUIThreadDispatcher(new DispatcherImpl(_factory.CreatePlatformThreadingInterface()));
            AvaloniaLocator.CurrentMutable
                .Bind<ICursorFactory>().ToConstant(new CursorFactory(_factory.CreateCursorFactory()))
                .Bind<IScreenImpl>().ToConstant(new ScreenImpl(_factory.CreateScreens))
                .Bind<IPlatformIconLoader>().ToSingleton<IconLoader>()
                .Bind<IKeyboardDevice>().ToConstant(KeyboardDevice)
                .Bind<IPlatformSettings>().ToConstant(new NativePlatformSettings(_factory.CreatePlatformSettings()))
                .Bind<IWindowingPlatform>().ToConstant(this)
                .Bind<IClipboardImpl>().ToConstant(clipboardImpl)
                .Bind<IClipboard>().ToConstant(clipboard)
                .Bind<IRenderLoop>().ToConstant(RenderLoop.FromTimer(new ThreadProxyRenderTimer(new AvaloniaNativeRenderTimer(_factory.CreatePlatformRenderTimer()))))
                .Bind<IMountedVolumeInfoProvider>().ToConstant(new MacOSMountedVolumeInfoProvider())
                .Bind<IPlatformDragSource>().ToConstant(new AvaloniaNativeDragSource(_factory))
                .Bind<IPlatformLifetimeEventsImpl>().ToConstant(applicationPlatform)
                .Bind<INativeApplicationCommands>().ToConstant(new MacOSNativeMenuCommands(_factory.CreateApplicationCommands()))
                .Bind<IActivatableLifetime>().ToSingleton<MacOSActivatableLifetime>()
                .Bind<IStorageProviderFactory>().ToConstant(new StorageProviderApi(_factory.CreateStorageProvider(), options.AppSandboxEnabled));

            AvaloniaLocator.CurrentMutable.Bind<PlatformHotkeyConfiguration>().ToConstant(PlatformHotkeyConfiguration.Apple);
            AvaloniaLocator.CurrentMutable.Bind<KeyGestureFormatInfo>().ToConstant(KeyGestureFormatInfo.Apple);

            foreach (var mode in _options.RenderingMode)
            {
                if (mode == AvaloniaNativeRenderingMode.OpenGl)
                {
                    try
                    {
                        _platformGraphics = new AvaloniaNativeGlPlatformGraphics(_factory.ObtainGlDisplay(), _factory);
                        break;
                    }
                    catch (Exception)
                    {
                        // ignored
                    }
                }
                else if (mode == AvaloniaNativeRenderingMode.Metal)
                {
                    try
                    {
                        var metal = new MetalPlatformGraphics(_factory);
                        metal.CreateContext().Dispose();
                        _platformGraphics = metal;
                        break;
                    }
                    catch
                    {
                        // Ignored
                    }
                }
                else if (mode == AvaloniaNativeRenderingMode.Software)
                    break;
            }

            if (_platformGraphics != null)
                AvaloniaLocator.CurrentMutable
                    .Bind<IPlatformGraphics>().ToConstant(_platformGraphics);
            

            Compositor = new Compositor(_platformGraphics, true);
            AvaloniaLocator.CurrentMutable.Bind<Compositor>().ToConstant(Compositor);

            AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
        }

        private void OnProcessExit(object? sender, EventArgs e)
        {
            // Self-dispose on exit, ensuring COM objects are properly released before the CLR shuts down.
            Dispose();
        }

        public void Dispose()
        {
            if (Interlocked.CompareExchange(ref _isDisposed, 1, 0) != 0)
                return;

            AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;
            _applicationCommands2?.Dispose();
            _applicationCommands2 = null;
            _factory.Dispose();
        }

        internal bool SupportsDeferredShutdown => _applicationCommands2 is not null;

        internal void ReplyToApplicationShouldTerminate(bool shouldTerminate)
        {
            if (_applicationCommands2 is not { } commands)
                throw new InvalidOperationException("Deferred shutdown is not supported by the native library.");

            commands.ReplyToApplicationShouldTerminate(shouldTerminate ? 1 : 0);
        }

        public ITrayIconImpl CreateTrayIcon()
        {
            return new TrayIconImpl(_factory);
        }

        public IWindowImpl CreateWindow()
        {
            return new WindowImpl(_factory, _options ?? new AvaloniaNativePlatformOptions());
        }

        public IWindowImpl CreateEmbeddableWindow()
        {
            throw new NotImplementedException();
        }
        
        public ITopLevelImpl CreateEmbeddableTopLevel()
        {
            return new EmbeddableTopLevelImpl(_factory);
        }

        public void GetWindowsZOrder(ReadOnlySpan<IWindowImpl> windows, Span<long> zOrder)
        {
            for (var i = 0; i < windows.Length; i++)
            {
                zOrder[i] = (windows[i] as WindowImpl)?.ZOrder?.ToInt64() ?? 0;
            }
        }
    }
}
