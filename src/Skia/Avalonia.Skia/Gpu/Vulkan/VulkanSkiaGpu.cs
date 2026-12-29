using System;
using System.Collections.Generic;
using Avalonia.Vulkan;
using Avalonia.Platform;
using Avalonia.Platform.Surfaces;
using Avalonia.NSkia.Gpu.Ganesh;
using Avalonia.NSkia.Gpu.Vulkan;

namespace Avalonia.Skia.Vulkan;

internal class VulkanSkiaGpu : ISkiaGpu
{
    private readonly VulkanSkiaExternalObjectsFeature? _externalObjects;
    private readonly VulkanBackendContext _backend;
    private VulkanSkiaSharpGpuInterop? _skiaSharpInterop;
    private VulkanSkiaTextureInterop? _textureInterop;
    public IVulkanPlatformGraphicsContext Vulkan { get; private set; }
    public GrDirectContext GrContext { get; private set; }

    public VulkanSkiaGpu(IVulkanPlatformGraphicsContext vulkan, long? maxResourceBytes, bool? useStencilBuffers)
    {
        Vulkan = vulkan;
        using (Vulkan.EnsureCurrent())
        {
            _backend = VulkanSkiaBackend.Create(vulkan);
            using var options = new GrContextOptions
            {
                AvoidStencilBuffers = SkiaOptions.ShouldAvoidStencilBuffers(useStencilBuffers)
            };
            GrContext = GrDirectContexts.MakeVulkan(_backend, options) ??
                        throw new VulkanException("Unable to create GrContext from IVulkanDevice");

            if (maxResourceBytes.HasValue)
                GrContext.ResourceCacheLimit = (nuint)maxResourceBytes.Value;
        }

        if (vulkan.TryGetFeature<IVulkanContextExternalObjectsFeature>(out var externalObjects))
            _externalObjects = new VulkanSkiaExternalObjectsFeature(this, vulkan, externalObjects);
    }
    
    public void Dispose()
    {
        if (Vulkan.IsLost)
        {
            _skiaSharpInterop?.Abandon();
            _textureInterop?.Abandon();
            GrContext.AbandonContext();
            GrContext.Dispose();
        }
        else
            // Releasing resources does vkQueueWaitIdle and destroys API objects,
            // both of which require external synchronization, i. e. the device lock
            using (Vulkan.EnsureCurrent())
            {
                _skiaSharpInterop?.Dispose();
                _textureInterop?.Dispose();
                GrContext.ReleaseResourcesAndAbandonContext();
                GrContext.Dispose();
            }
        _backend.Dispose();
        Vulkan.Dispose();
    }

    public object? TryGetFeature(Type featureType)
    {
        if (featureType == typeof(IExternalObjectsRenderInterfaceContextFeature))
            return _externalObjects;
        return null;
    }

    public bool IsLost => Vulkan.IsLost;

    public IPlatformGraphicsContext? PlatformGraphicsContext => Vulkan;

    public SkiaSharpGpuInterop? SkiaSharpInterop => _skiaSharpInterop ??= new VulkanSkiaSharpGpuInterop(Vulkan);

    public SkiaTextureInterop? TextureInterop => _textureInterop ??= new VulkanSkiaTextureInterop();

    public IDisposable EnsureCurrent() => Vulkan.EnsureCurrent();
    
    
    public INSkiaGpuRenderTarget TryCreateRenderTarget(IEnumerable<IPlatformRenderSurface> surfaces)
    {
        var target = Vulkan.CreateRenderTarget(surfaces);
        return new VulkanSkiaRenderTarget(this, target);
    }

    public bool IsReadyToCreateRenderTarget(IEnumerable<IPlatformRenderSurface> surfaces)
    {
        var factory = Vulkan.TryGetFeature<IVulkanKhrSurfacePlatformSurfaceFactory>();
        foreach (var surface in surfaces)
        {
            if (surface is IVulkanKhrSurfacePlatformSurface
                || surface is IVulkanRenderTargetPlatformSurface
                || (factory?.CanRenderToSurface(Vulkan, surface) == true))
            {
                return surface.IsReady;
            }
        }

        return false;
    }

    
    public INSkiaSurface? TryCreateSurface(PixelSize size, INSkiaGpuRenderSession? session) => null;

    public IScopedResource<GrDirectContext> TryGetGrContext() =>
        ScopedResource<GrDirectContext>.Create(GrContext, EnsureCurrent().Dispose);
}
