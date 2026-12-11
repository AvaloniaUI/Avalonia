using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Avalonia.Logging;
using Avalonia.OpenGL;
using Avalonia.OpenGL.Angle;
using Avalonia.OpenGL.Egl;
using Avalonia.Platform;

namespace Avalonia.Win32.OpenGl.Angle;

internal sealed class D3D11AngleWin32PlatformGraphics : IPlatformGraphics, IPlatformGraphicsOpenGlContextFactory2
{
    private readonly Win32AngleEglInterface _egl;
    private AngleWin32EglDisplay? _initialDisplay;

    public D3D11AngleWin32PlatformGraphics(Win32AngleEglInterface egl, AngleWin32EglDisplay? initialDisplay)
    {
        _egl = egl;
        _initialDisplay = initialDisplay;
    }

    public bool UsesSharedContext
        => false;

    public IPlatformGraphicsContext CreateContext()
    {
        var display = Interlocked.Exchange(ref _initialDisplay, null);
        if (display is { IsLost: true })
            display = null;

        display ??= AngleWin32EglDisplay.CreateD3D11Display(_egl);
        return CreateContextForDisplay(display);
    }

    private static EglContext CreateContextForDisplay(AngleWin32EglDisplay display)
    {
        var success = false;
        try
        {
            var context = display.CreateContext(new EglContextOptions
            {
                DisposeCallback = display.Dispose,
                ExtraFeatures = new Dictionary<Type, Func<EglContext, object>>
                {
                    [typeof(IGlPlatformSurfaceRenderTargetFactory)] = _ => new AngleD3DTextureFeature(),
                    [typeof(IGlContextExternalObjectsFeature)] = context => new AngleExternalObjectsFeature(context)
                }
            });
            success = true;
            return context;
        }
        finally
        {
            if (!success)
                display.Dispose();
        }
    }

    public IGlContext? TryCreateContext(IEnumerable<GlVersion>? versions, byte[]? deviceLuid)
    {
        if (versions is null)
            return TryCreateAngleContext(null, deviceLuid);

        foreach (var version in versions)
        {
            IGlContext? context = null;
            if (version.Type == GlProfileType.OpenGLES)
                context = TryCreateAngleContext(version, deviceLuid);
            else if (version.Type == GlProfileType.OpenGL)
                context = TryCreateWglContext(version, deviceLuid);
            if (context != null)
                return context;
        }

        return null;
    }

    private IGlContext? TryCreateAngleContext(GlVersion? version, byte[]? deviceLuid)
    {
        IGlContext? context = null;
        try
        {
            context = (IGlContext)CreateContext();
            if (version is { } v && (context.Version.Major, context.Version.Minor).CompareTo((v.Major, v.Minor)) < 0)
                Logger.TryGet(LogEventLevel.Warning, "OpenGL")?.Log(this,
                    "The ANGLE context version {Actual} is lower than the requested {Requested}",
                    Format(context.Version), Format(v));
            else if (!IsOnDevice(context.TryGetFeature<IGlContextExternalObjectsFeature>(), deviceLuid))
                Logger.TryGet(LogEventLevel.Warning, "OpenGL")?.Log(this,
                    "The ANGLE context was created on a different GPU than requested");
            else
                return context;
        }
        catch (Exception e)
        {
            Logger.TryGet(LogEventLevel.Warning, "OpenGL")?.Log(this,
                "Unable to create an ANGLE context: {Exception}", e);
        }

        context?.Dispose();
        return null;
    }

    private IGlContext? TryCreateWglContext(GlVersion version, byte[]? deviceLuid)
    {
        IGlContext? context = null;
        try
        {
            // ANGLE doesn't provide desktop OpenGL. A WGL context can still exchange textures with ANGLE
            // through DXGI shared handles, but only if the driver supports it and both run on the same GPU
            context = WglDisplay.CreateContext([version], null);
            if (context == null)
                return null;
            if (!context.TryGetFeature<IGlContextExternalObjectsFeature>(out var externalObjects)
                || !externalObjects.SupportedExportableExternalImageTypes.Contains(
                    KnownPlatformGraphicsExternalImageHandleTypes.D3D11TextureGlobalSharedHandle))
                Logger.TryGet(LogEventLevel.Warning, "OpenGL")?.Log(this,
                    "The WGL context for {Version} can't share textures with ANGLE", Format(version));
            else if (!IsOnDevice(externalObjects, deviceLuid))
                Logger.TryGet(LogEventLevel.Warning, "OpenGL")?.Log(this,
                    "The WGL context for {Version} uses a different GPU than requested", Format(version));
            else
                return context;
        }
        catch (Exception e)
        {
            Logger.TryGet(LogEventLevel.Warning, "OpenGL")?.Log(this,
                "Unable to create a WGL context for {Version}: {Exception}", Format(version), e);
        }

        context?.Dispose();
        return null;
    }

    private static string Format(GlVersion version) => $"{version.Type} {version.Major}.{version.Minor}";

    private static bool IsOnDevice(IGlContextExternalObjectsFeature? externalObjects, byte[]? deviceLuid) =>
        deviceLuid == null || externalObjects?.DeviceLuid is { } luid && luid.AsSpan().SequenceEqual(deviceLuid);

    IPlatformGraphicsContext IPlatformGraphics.GetSharedContext()
        => throw new InvalidOperationException();

    public static D3D11AngleWin32PlatformGraphics? TryCreate(Win32AngleEglInterface egl)
    {
        AngleWin32EglDisplay? display = null;
        try
        {
            display = AngleWin32EglDisplay.CreateD3D11Display(egl);
            using var ctx = display.CreateContext(new EglContextOptions());
            ctx.MakeCurrent().Dispose();
        }
        catch (Exception e)
        {
            display?.Dispose();
            Logger.TryGet(LogEventLevel.Error, "OpenGL")
                ?.Log(null, "Unable to initialize ANGLE-based rendering with DirectX11 : {0}", e);
            return null;
        }

        return new D3D11AngleWin32PlatformGraphics(egl, display);
    }
}
