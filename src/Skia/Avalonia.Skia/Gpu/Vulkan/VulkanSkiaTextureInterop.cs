using Avalonia.NSkia.Gpu.Ganesh;

namespace Avalonia.Skia.Vulkan;

internal sealed class VulkanSkiaTextureInterop : SkiaTextureInterop
{
    protected override SkiaTexture? Describe(GrBackendTexture texture, PixelSize size)
    {
        using var info = new GrVkImageInfo();

        if (!GrBackendTextures.GetVkImageInfo(texture, info))
            return null;

        var alloc = info.Alloc;

        return new SkiaVulkanTexture(size)
        {
            Image = (ulong)info.Image,
            Memory = (ulong)alloc.Memory,
            MemoryOffset = alloc.Offset,
            MemorySize = alloc.Size,
            Format = info.Format,
            Tiling = info.ImageTiling,
            UsageFlags = info.ImageUsageFlags,
            SharingMode = (uint)info.SharingMode,
            QueueFamily = info.CurrentQueueFamily,
            SampleCount = info.SampleCount,
            LevelCount = info.LevelCount,
            Layout = info.ImageLayout
        };
    }

    protected override void OnDrawn(GrDirectContext context, GrBackendTexture backendTexture, SkiaTexture texture) =>
        GrBackendTextures.SetVkImageLayout(backendTexture, ((SkiaVulkanTexture)texture).Layout);
}
