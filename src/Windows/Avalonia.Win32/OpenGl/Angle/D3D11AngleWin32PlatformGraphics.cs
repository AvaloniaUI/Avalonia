using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Avalonia.Logging;
using Avalonia.OpenGL;
using Avalonia.OpenGL.Angle;
using Avalonia.OpenGL.Egl;
using Avalonia.Platform;
using Avalonia.Win32.DirectX;
using MicroCom.Runtime;

namespace Avalonia.Win32.OpenGl.Angle;

internal sealed class D3D11AngleWin32PlatformGraphics : IPlatformGraphics, IPlatformGraphicsOpenGlContextFactory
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
        IdleFeature? idle = null;
        try
        {
            var features = new Dictionary<Type, Func<EglContext, object>>
            {
                [typeof(IGlPlatformSurfaceRenderTargetFactory)] = _ => new AngleD3DTextureFeature(),
                [typeof(IGlContextExternalObjectsFeature)] = context => new AngleExternalObjectsFeature(context)
            };
            idle = IdleFeature.TryCreate(display);
            if (idle != null)
                features[typeof(IPlatformGraphicsContextIdleFeature)] = _ => idle;

            return display.CreateContext(new EglContextOptions
            {
                DisposeCallback = display.Dispose,
                ExtraFeatures = features
            });
        }
        catch
        {
            // Only a successfully created context takes ownership of its features.
            idle?.Dispose();
            display.Dispose();
            throw;
        }
    }

    private sealed class IdleFeature(AngleWin32EglDisplay display, IDXGIDevice3 device)
        : IPlatformGraphicsContextIdleFeature, IDisposable
    {
        private IDXGIDevice3? _device = device;

        public static IdleFeature? TryCreate(AngleWin32EglDisplay display)
        {
            var egl = display.EglInterface;
            if (!egl.IsQueryDisplayAttribExtAvailable || !egl.IsQueryDeviceAttribExtAvailable)
                return null;

            try
            {
                using var d3d = MicroComRuntime.CreateProxyOrNullFor<ID3D11Device>(
                    display.GetDirect3DDevice(), ownsHandle: false);
                return d3d == null ? null : new IdleFeature(display, d3d.QueryInterface<IDXGIDevice3>());
            }
            catch (Exception e) when (e is OpenGlException or COMException)
            {
                Logger.TryGet(LogEventLevel.Debug, "OpenGL")
                    ?.Log(null, "ANGLE idle trimming is unavailable: {Error}", e);
                return null;
            }
        }

        public TimeSpan IdleTimeout => TimeSpan.FromSeconds(5);

        public void OnAllTargetsIdle()
        {
            using var guard = display.Lock();
            if (_device != null && !display.IsLost)
                _device.Trim();
        }

        public void Dispose()
        {
            using var guard = display.Lock();
            var current = _device;
            _device = null;
            current?.Dispose();
        }
    }

    public IGlContext CreateContext(IEnumerable<GlVersion>? versions)
    {
        if (versions is not null && versions.All(v => v.Type != GlProfileType.OpenGLES || v.Major != 3))
            throw new OpenGlException("Unable to create context with requested version");

        return (IGlContext)CreateContext();
    }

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
