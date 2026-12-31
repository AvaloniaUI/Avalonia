using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Avalonia.OpenGL;
using Avalonia.FreeDesktop.UbuntuTouch;

// XxxPlatformOptions are deliberately in global Avalonia namespace
// ReSharper disable once CheckNamespace
namespace Avalonia;

/// <summary>
/// Platform-specific options for the Wayland windowing backend, supplied via
/// <see cref="AvaloniaWaylandPlatformExtensions.UseWayland"/>.
/// </summary>
public class WaylandPlatformOptions
{
    private string? _appId;
    private bool _appIdSet;

    /// <summary>
    /// Enables Ubuntu Touch defaults for Maliit, Content Hub, grid-unit scaling and overlay popups.
    /// Null uses automatic detection, including the AVALONIA_UBUNTU_TOUCH override.
    /// </summary>
    public bool? UseUbuntuTouch { get; set; }

    internal bool IsUbuntuTouch => UseUbuntuTouch ?? UbuntuTouchPlatform.IsEnabled;
    internal string? EffectiveAppId => !_appIdSet && IsUbuntuTouch
        ? Environment.GetEnvironmentVariable("APP_ID") ?? _appId : _appId;

    /// <summary>
    /// The default AppId for Wayland windows (xdg_toplevel.set_app_id).
    /// Defaults to the entry assembly name, or APP_ID on Ubuntu Touch when not explicitly set.
    /// Explicitly setting null suppresses this default.
    /// </summary>
    public string? AppId
    {
        get => _appId;
        set { _appId = value; _appIdSet = true; }
    }

    /// <summary>
    /// The name of the Wayland display to connect to (e.g. <c>wayland-0</c>). When <c>null</c>,
    /// the <c>WAYLAND_DISPLAY</c> environment variable is used. Ignored when <see cref="DisplayFd"/> is set.
    /// </summary>
    public string? WlDisplayName { get; set; }

    /// <summary>
    /// An already-opened file descriptor for the Wayland display socket.
    /// When set, <see cref="WlDisplayName"/> is ignored and
    /// <c>wl_display_connect_to_fd</c> is used instead of <c>wl_display_connect</c>.
    /// Reconnects are automatically disabled in this mode because the fd
    /// is consumed by <c>libwayland</c> and cannot be reused.
    /// </summary>
    public int? DisplayFd { get; set; }

    /// <summary>
    /// Whether to automatically attempt to reconnect to the compositor if the connection is lost.
    /// Defaults to enabled. Reconnects are always disabled when <see cref="DisplayFd"/> is set, because
    /// the file descriptor is consumed by <c>libwayland</c> and cannot be reused.
    /// </summary>
    public bool? EnableReconnects { get; set; }

    /// <summary>
    /// Suppresses server-side decoration negotiation
    /// (<c>zxdg_decoration_manager_v1</c>): toplevels behave as if the
    /// compositor never advertised SSD support. Used primarily for
    /// testing the CSD path on compositors that would otherwise enforce
    /// server-side decorations (KWin, etc.). Equivalent in intent to
    /// <c>X11PlatformOptions.ForceDrawnDecorations</c>.
    /// </summary>
    [Experimental("AVALONIA_WAYLAND_FORCE_CSD"
#if NET10_0_OR_GREATER
        , Message = "Experimental, used mostly for testing"
#endif
    )]
    public bool ForceDrawnDecorations { get; set; }

#pragma warning disable AVALONIA_WAYLAND_FORCE_CSD
    internal bool ForceDrawnDecorationsInternal => ForceDrawnDecorations;
#pragma warning restore AVALONIA_WAYLAND_FORCE_CSD

    /// <summary>
    /// The OpenGL/OpenGL ES versions to try, in priority order, when creating the GL context.
    /// The first profile the driver supports is used.
    /// </summary>
    public IList<GlVersion> GlProfiles { get; set; } = new List<GlVersion>
    {
        new GlVersion(GlProfileType.OpenGL, 4, 0),
        new GlVersion(GlProfileType.OpenGL, 3, 2),
        new GlVersion(GlProfileType.OpenGL, 3, 0),
        new GlVersion(GlProfileType.OpenGLES, 3, 2),
        new GlVersion(GlProfileType.OpenGLES, 3, 0),
        new GlVersion(GlProfileType.OpenGLES, 2, 0)
    };

    /// <summary>
    /// Whether to use a dmabuf-based swapchain for GPU rendering. When <c>null</c> (the default)
    /// or <c>false</c>, EGL window surfaces (<c>wl_egl_window</c>) are used. Set to <c>true</c> to
    /// opt in to the dmabuf swapchain; it is used only when the compositor offers
    /// <c>zwp_linux_dmabuf_v1</c> version 4 or later, otherwise EGL window surfaces are used.
    /// </summary>
    public bool? UseDmabufSwapchain { get; set; }

    /// <summary>
    /// Enables partial presentation when supported by the rendering backend.
    /// Currently supported with the EGL window surface backend.
    /// When <c>null</c>, uses the platform default, which is currently disabled.
    /// </summary>
    public bool? UsePartialPresentation { get; set; }

    /// <summary>
    /// If this option is set to true, a GMainLoop and GSource based dispatcher implementation will be used for the
    /// UI thread instead of the default managed one.
    /// Use this if you need to use GLib-based libraries on the main thread.
    /// </summary>
    public bool UseGLibMainLoop { get; set; }

    /// <summary>
    /// If Avalonia is in control of a run loop, we propagate exceptions by stopping the run loop frame
    /// and rethrowing an exception. However, if there is no Avalonia-controlled run loop frame,
    /// there is no way to report such exceptions, since allowing those to escape native->managed call boundary
    /// will likely brick GLib machinery since it's not aware of managed Exceptions.
    /// This property allows to inspect such exceptions before they will be ignored.
    /// Only used when <see cref="UseGLibMainLoop"/> is enabled.
    /// </summary>
    public Action<Exception>? ExternalGLibMainLoopExceptionLogger { get; set; }

    public WaylandPlatformOptions()
    {
        try
        {
            _appId = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name;
        }
        catch
        {
            //
        }
    }
}
