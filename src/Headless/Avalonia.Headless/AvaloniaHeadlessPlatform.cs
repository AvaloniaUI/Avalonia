using System;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Platform;
using Avalonia.Rendering;
using Avalonia.Rendering.Composition;
using System.Collections.Generic;
using Avalonia.Threading;

namespace Avalonia.Headless
{
    public static class AvaloniaHeadlessPlatform
    {
        internal static Compositor? Compositor { get; private set; }
        private static IRenderTimer? s_renderTimer;

        private class HeadlessWindowingPlatform(AvaloniaHeadlessPlatformOptions options) : IWindowingPlatform
        {
            public IWindowImpl CreateWindow() => new HeadlessWindowImpl(options);
            public ITopLevelImpl CreateEmbeddableTopLevel() => CreateEmbeddableWindow();

            public IWindowImpl CreateEmbeddableWindow() => throw new PlatformNotSupportedException();

            public ITrayIconImpl? CreateTrayIcon() => null;

            public void GetWindowsZOrder(ReadOnlySpan<IWindowImpl> windows, Span<long> zOrder)
            {
                for (var i = 0; i < windows.Length; ++i)
                {
                    zOrder[i] = (windows[i] as HeadlessWindowImpl)?.ZOrder ?? 0;
                }
            }
        }

        internal static void Initialize(AvaloniaHeadlessPlatformOptions opts)
        {
            if (opts.UseSharedMouseDevice == true)
                MouseDevice.ResetPrimaryForUnitTests();

            var clipboardImpl = new HeadlessClipboardImplStub();
            var clipboard = new Clipboard(clipboardImpl);

            if (opts.ShouldRenderOnUIThread)
                s_renderTimer = new HeadlessRenderTimer(opts.Fps);
            else
            {
                var timer = new SleepLoopRenderTimer(opts.Fps);
                s_renderTimer = timer;

                var uiThread = Dispatcher.UIThread;
                uiThread.ShutdownFinished += UIThreadShutdownFinished;

                void UIThreadShutdownFinished(object? sender, EventArgs e)
                {
                    uiThread.ShutdownFinished -= UIThreadShutdownFinished;
                    timer.Dispose();
                }
            }

            AvaloniaLocator.CurrentMutable
                .Bind<IClipboardImpl>().ToConstant(clipboardImpl)
                .Bind<IClipboard>().ToConstant(clipboard)
                .Bind<ICursorFactory>().ToSingleton<HeadlessCursorFactoryStub>()
                .Bind<IPlatformSettings>().ToSingleton<DefaultPlatformSettings>()
                .Bind<IPlatformIconLoader>().ToSingleton<HeadlessIconLoaderStub>()
                .Bind<IKeyboardDevice>().ToConstant(new KeyboardDevice())
                .Bind<IRenderLoop>().ToConstant(Rendering.RenderLoop.FromTimer(s_renderTimer))
                .Bind<IWindowingPlatform>().ToConstant(new HeadlessWindowingPlatform(opts))
                .Bind<PlatformHotkeyConfiguration>().ToSingleton<PlatformHotkeyConfiguration>()
                .Bind<KeyGestureFormatInfo>().ToConstant(new KeyGestureFormatInfo(new Dictionary<Key, string>() { }));
            Compositor = new Compositor( null);
        }

        /// <summary>
        /// Forces renderer to process a rendering timer tick.
        /// Use this method before calling <see cref="HeadlessWindowExtensions.GetLastRenderedFrame"/>. 
        /// </summary>
        /// <param name="count">Count of frames to be ticked on the timer.</param>
        public static void ForceRenderTimerTick(int count = 1)
        {
            if (s_renderTimer is HeadlessRenderTimer timer)
            {
                for (var c = 0; c < count; c++)
                {
                    timer.ForceTick();
                }
            }
            else
            {
                if (Compositor is not { } compositor)
                {
                    throw new InvalidOperationException("Compositor is not initialized.");
                }

                var frame = new DispatcherFrame();
                var task = compositor.RequestCommitAsync();
                task.ContinueWith(static (_, s) => ((DispatcherFrame)s!).Continue = false, frame);
                Dispatcher.CurrentDispatcher.PushFrame(frame);
                task.GetAwaiter().GetResult();
            }
        }
    }

    /// <summary>
    /// Options for configuring the Avalonia headless platform.
    /// </summary>
    public class AvaloniaHeadlessPlatformOptions
    {
        /// <summary>
        /// Gets or sets the number of frames per second at which the renderer should run.
        /// Default 60.
        /// </summary>
        public int Fps { get; set; } = 60;

        /// <summary>
        /// Render directly on the UI thread instead of using a dedicated render thread.
        /// This can be usable if your device doesn't have multiple cores to begin with.
        /// This setting is true by default.
        /// </summary>
        public bool ShouldRenderOnUIThread { get; set; } = true;

        /// <summary>
        /// Gets or sets a value indicating whether to use headless drawing mode, which allows rendering without creating an actual window.
        /// </summary>
        /// <remarks>
        /// Disable this option if you are using Avalonia.Skia or another drawing backend.
        /// </remarks>
        public bool UseHeadlessDrawing { get; set; } = true;

        /// <summary>
        /// Gets or sets the pixel format to be used for the headless Window framebuffers.
        /// </summary>
        public PixelFormat FrameBufferFormat { get; set; } = PixelFormat.Rgba8888;

        /// <summary>
        /// Embeds popups to the window when set to true. The default value is true.
        /// </summary>
        // TODO13: Change the default to false to match the other desktop platforms.
        public bool OverlayPopups { get; set; } = true;

        /// <summary>
        /// Shares a single mouse device between all top-levels when set to true, so that pointer capture
        /// and click counting are global rather than per-window, as they are on the other platforms.
        /// When null or false, every top-level gets its own mouse device.
        /// </summary>
        // TODO13: Change the default to true to match the other platforms.
        public bool? UseSharedMouseDevice { get; set; }

        /// <summary>
        /// When false, top-level windows always report a <see cref="PixelPoint"/> origin position and ignore
        /// moves, as on Wayland where the compositor owns window placement. Popups still report their
        /// position relative to their parent. The default value is true.
        /// </summary>
        public bool SupportsWindowPositioning { get; set; } = true;

        /// <summary>
        /// When true, desktop scaling is always 1 and screen coordinates (window position, PointToScreen,
        /// PointToClient) are logical units regardless of render scaling, as on macOS and Wayland.
        /// The default value is false: screen coordinates are physical pixels, as on Windows and X11.
        /// </summary>
        public bool UseLogicalDesktopCoordinates { get; set; }

        /// <summary>
        /// When true, the input methods in <see cref="HeadlessWindowExtensions"/> run pending dispatcher jobs
        /// and render before and after the input, which suits unit tests. When false, they only raise the input.
        /// Set it to false in an app that runs its own dispatcher loop. The default value is true.
        /// </summary>
        public bool RunJobsOnInput { get; set; } = true;
    }

    public static class AvaloniaHeadlessPlatformExtensions
    {
        public static AppBuilder UseHeadless(this AppBuilder builder, AvaloniaHeadlessPlatformOptions opts)
        {
            if(opts.UseHeadlessDrawing)
                builder = builder.UseRenderingSubsystem(HeadlessPlatformRenderInterface.Initialize, "Headless");
            return builder
                .UseStandardRuntimePlatformSubsystem()
                .UseWindowingSubsystem(() => AvaloniaHeadlessPlatform.Initialize(opts), "Headless")
                .UseHarfBuzz();
        }
    }
}
