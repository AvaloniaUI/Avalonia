using System;
using Avalonia.Platform;
using Avalonia.Skia.Helpers;
using Avalonia.Vulkan;
using Avalonia.NSkia;
using Avalonia.NSkia.Gpu;
using Avalonia.NSkia.Gpu.Ganesh;
using Avalonia.NSkia.Gpu.Vulkan;

namespace Avalonia.Skia.Vulkan;

class VulkanSkiaRenderTarget : INSkiaGpuRenderTarget
{
    private readonly VulkanSkiaGpu _gpu;
    private readonly IVulkanRenderTarget _target;
    private readonly GrVkImageInfo _imageInfo = new();
    private readonly VulkanAlloc _alloc = new();

    public VulkanSkiaRenderTarget(VulkanSkiaGpu gpu, IVulkanRenderTarget target)
    {
        _gpu = gpu;
        _target = target;
    }

    public void Dispose()
    {
        _target.Dispose();
        _imageInfo.Dispose();
        _alloc.Dispose();
    }

    public INSkiaGpuRenderSession BeginRenderingSession(IRenderTarget.RenderTargetSceneInfo sceneInfo)
    {
        // TODO: use expectedPixelSize
        var session = _target.BeginDraw();
        bool success = false;
        try
        {
            var size = session.Size;
            var scaling = session.Scaling;
            if (size.Width <= 0 || size.Height <= 0 || scaling < 0)
            {
                session.Dispose();
                throw new InvalidOperationException(
                    $"Can't create drawing context for surface with {size} size and {scaling} scaling");
            }
            _gpu.GrContext.ResetContext();
            var sessionImageInfo = session.ImageInfo;
            _alloc.Memory = (nint)sessionImageInfo.MemoryHandle;
            _alloc.Size = sessionImageInfo.MemorySize;
            _imageInfo.CurrentQueueFamily = _gpu.Vulkan.Device.GraphicsQueueFamilyIndex;
            _imageInfo.Format = sessionImageInfo.Format;
            _imageInfo.Image = (nint)sessionImageInfo.Handle;
            _imageInfo.ImageLayout = sessionImageInfo.Layout;
            _imageInfo.ImageTiling = sessionImageInfo.Tiling;
            _imageInfo.ImageUsageFlags = sessionImageInfo.UsageFlags;
            _imageInfo.LevelCount = sessionImageInfo.LevelCount;
            _imageInfo.SampleCount = sessionImageInfo.SampleCount;
            _imageInfo.Protected = sessionImageInfo.IsProtected ? Protected.Yes : Protected.No;
            _imageInfo.Alloc = _alloc;
            using var renderTarget = GrBackendRenderTargets.MakeVk(size.Width, size.Height, _imageInfo);
            var surface = SkSurfaces.WrapBackendRenderTarget(_gpu.GrContext, renderTarget,
                session.IsYFlipped ? GrSurfaceOrigin.TopLeft : GrSurfaceOrigin.BottomLeft,
                session.IsRgba ? SkColorType.RGBA_8888 : SkColorType.BGRA_8888, SkColorSpace.SRGB);
            
            if (surface == null)
                throw new InvalidOperationException(
                    $"Surface can't be created with the provided render target");
            success = true;
            return new VulkanSkiaRenderSession(_gpu.GrContext, surface, session);
        }
        finally
        {
            if(!success)
                session.Dispose();
        }
    }
   
    public PlatformRenderTargetState State => _target.State;


    internal class VulkanSkiaRenderSession : INSkiaGpuRenderSession
    {
        private readonly IVulkanRenderSession _vulkanSession;

        public VulkanSkiaRenderSession(GrDirectContext grContext,
            SkSurface surface,
            IVulkanRenderSession vulkanSession)
        {
            GrContext = grContext;
            SkSurface = surface;
            _vulkanSession = vulkanSession;
            SurfaceOrigin = vulkanSession.IsYFlipped ? GrSurfaceOrigin.TopLeft : GrSurfaceOrigin.BottomLeft;
        }

        public void Dispose()
        {
            GrContext.Flush(SkSurface);
            SkSurface.Dispose();
            GrContext.FlushAndSubmit();
            _vulkanSession.Dispose();
        }

        public GrDirectContext GrContext { get; }
        public SkSurface SkSurface { get; }
        public double ScaleFactor => _vulkanSession.Scaling;
        public GrSurfaceOrigin SurfaceOrigin { get; }
    }
}
