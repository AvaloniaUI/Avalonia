using System;
using System.Collections.Generic;
using Avalonia.Metal;
using Avalonia.Platform;
using Avalonia.Platform.Surfaces;
using Avalonia.NSkia;
using Avalonia.NSkia.Gpu.Ganesh;

namespace Avalonia.Skia.Metal;

internal class SkiaMetalGpu : ISkiaGpu
{
    private GrDirectContext? _context;
    private readonly IMetalDevice _device;
    private MetalSkiaSharpGpuInterop? _skiaSharpInterop;
    private MetalSkiaTextureInterop? _textureInterop;
    private readonly SkiaMetalExternalObjectsFeature? _externalObjects;

    internal GrDirectContext GrContext => _context ?? throw new ObjectDisposedException(nameof(SkiaMetalGpu));

    public SkiaMetalGpu(IMetalDevice device, long? maxResourceBytes, bool? useStencilBuffers = null)
    {
        using var options = new GrContextOptions
        {
            AvoidStencilBuffers = SkiaOptions.ShouldAvoidStencilBuffers(useStencilBuffers)
        };
        _context = GrDirectContexts.MakeMetal(device.Device, device.CommandQueue, options)
                   ?? throw new InvalidOperationException("Unable to create GrDirectContext from Metal device.");
        _device = device;
        if (device.TryGetFeature<IMetalExternalObjectsFeature>() is { } externalObjects)
            _externalObjects = new SkiaMetalExternalObjectsFeature(this, externalObjects);
        if (maxResourceBytes.HasValue)
            _context.ResourceCacheLimit = (nuint)maxResourceBytes.Value;
    }

    public void Dispose()
    {
        _skiaSharpInterop?.Dispose();
        _skiaSharpInterop = null;
        _textureInterop?.Dispose();
        _textureInterop = null;
        _context?.Dispose();
        _context = null;
    }

    public object? TryGetFeature(Type featureType)
    {
        if (featureType == typeof(IExternalObjectsHandleWrapRenderInterfaceContextFeature))
            return _device.TryGetFeature(featureType);
        if (featureType == typeof(IExternalObjectsRenderInterfaceContextFeature))
            return _externalObjects;
        return null;
    }

    public bool IsLost => false;
    public IDisposable EnsureCurrent() => _device.EnsureCurrent();
    public IPlatformGraphicsContext? PlatformGraphicsContext => _device;

    public SkiaSharpGpuInterop? SkiaSharpInterop => _skiaSharpInterop ??= new MetalSkiaSharpGpuInterop(_device);

    public SkiaTextureInterop? TextureInterop => _textureInterop ??= new MetalSkiaTextureInterop();

    public IScopedResource<GrDirectContext> TryGetGrContext() =>
        ScopedResource<GrDirectContext>.Create(GrContext, EnsureCurrent().Dispose);

    public INSkiaGpuRenderTarget? TryCreateRenderTarget(IEnumerable<IPlatformRenderSurface> surfaces)
    {
        foreach (var surface in surfaces)
        {
            if (surface is IMetalPlatformSurface metalSurface)
            {
                var target = metalSurface.CreateMetalRenderTarget(_device);
                return new SkiaMetalRenderTarget(this, target);
            }
        }

        return null;
    }

    public bool IsReadyToCreateRenderTarget(IEnumerable<IPlatformRenderSurface> surfaces)
    {
        foreach (var surface in surfaces)
        {
            if (surface is IMetalPlatformSurface)
            {
                return surface.IsReady;
            }
        }

        return false;
    }

    public class SkiaMetalRenderTarget : INSkiaGpuRenderTarget
    {
        private readonly SkiaMetalGpu _gpu;
        private IMetalPlatformSurfaceRenderTarget? _target;

        public SkiaMetalRenderTarget(SkiaMetalGpu gpu, IMetalPlatformSurfaceRenderTarget target)
        {
            _gpu = gpu;
            _target = target;
        }

        public void Dispose()
        {
            _target?.Dispose();
            _target = null;
        }

        public INSkiaGpuRenderSession BeginRenderingSession(IRenderTarget.RenderTargetSceneInfo sceneInfo)
        {
            IMetalPlatformSurfaceRenderingSession? session = null;
            GrBackendRenderTarget? backendTarget = null;
            SkSurface? surface = null;
            var success = false;
            try
            {
                session = (_target ?? throw new ObjectDisposedException(nameof(SkiaMetalRenderTarget))).BeginRendering(sceneInfo);
                backendTarget = GrBackendRenderTargets.MakeMtl(session.Size.Width, session.Size.Height,
                    session.Texture);

                surface = SkSurfaces.WrapBackendRenderTarget(_gpu._context!, backendTarget,
                    session.IsYFlipped ? GrSurfaceOrigin.BottomLeft : GrSurfaceOrigin.TopLeft,
                    SkColorType.BGRA_8888, null)
                          ?? throw new InvalidOperationException("Unable to wrap the Metal texture");

                var result = new SkiaMetalRenderSession(_gpu, surface, session, backendTarget);
                success = true;
                return result;
            }
            finally
            {
                if (!success)
                {
                    surface?.Dispose();
                    backendTarget?.Dispose();
                    session?.Dispose();
                }
            }
        }

        public PlatformRenderTargetState State => _target?.State ?? PlatformRenderTargetState.Disposed;
    }
    
    internal class SkiaMetalRenderSession : INSkiaGpuRenderSession
    {
        private readonly SkiaMetalGpu _gpu;
        private SkSurface? _surface;
        private IMetalPlatformSurfaceRenderingSession? _session;
        private GrBackendRenderTarget? _backendTarget;
        private readonly AutoReleasePool _autoReleasePool;

        public SkiaMetalRenderSession(SkiaMetalGpu gpu,
            SkSurface surface,
            IMetalPlatformSurfaceRenderingSession session,
            GrBackendRenderTarget backendTarget)
        {
            _autoReleasePool = new AutoReleasePool();
            _gpu = gpu;
            _surface = surface;
            _session = session;
            _backendTarget = backendTarget;
        }

        public void Dispose()
        {
            try
            {
                if (_surface != null)
                    _gpu._context?.Flush(_surface);
                _gpu._context?.FlushAndSubmit();

                _surface?.Dispose();
                _surface = null;
                _session?.Dispose();
            }
            finally
            {
                _session = null;
                _backendTarget?.Dispose();
                _backendTarget = null;

                _autoReleasePool.Dispose();
            }
        }

        public GrDirectContext GrContext => _gpu._context!;
        public SkSurface SkSurface => _surface!;
        public double ScaleFactor => _session!.Scaling;

        public GrSurfaceOrigin SurfaceOrigin =>
            _session!.IsYFlipped ? GrSurfaceOrigin.BottomLeft : GrSurfaceOrigin.TopLeft;
    }


    public INSkiaSurface? TryCreateSurface(PixelSize size, INSkiaGpuRenderSession? session) => null;
}
