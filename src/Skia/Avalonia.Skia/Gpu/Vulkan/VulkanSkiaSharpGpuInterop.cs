using System;
using Avalonia.Vulkan;
using Avalonia.NSkia.Gpu.Ganesh;
using SkiaSharp;

namespace Avalonia.Skia.Vulkan
{
    internal sealed class VulkanSkiaSharpGpuInterop : SkiaSharpGpuInterop
    {
        // VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL
        private const uint ColorAttachmentOptimal = 2;

        private readonly IVulkanPlatformGraphicsContext _vulkan;
        private GRVkBackendContext? _backendContext;

        public VulkanSkiaSharpGpuInterop(IVulkanPlatformGraphicsContext vulkan)
        {
            _vulkan = vulkan;
        }

        protected override GRContext? CreateContext()
        {
            var device = _vulkan.Device;
            var instance = _vulkan.Instance;

            _backendContext = new GRVkBackendContext
            {
                VkInstance = device.Instance.Handle,
                VkPhysicalDevice = device.PhysicalDeviceHandle,
                VkDevice = device.Handle,
                VkQueue = device.MainQueueHandle,
                GraphicsQueueIndex = device.GraphicsQueueFamilyIndex,
                GetProcedureAddress = (name, vkInstance, vkDevice) =>
                {
                    if (vkDevice != IntPtr.Zero && instance.GetDeviceProcAddress(vkDevice, name) is var d &&
                        d != IntPtr.Zero)
                        return d;
                    if (vkInstance != IntPtr.Zero && instance.GetInstanceProcAddress(vkInstance, name) is var i &&
                        i != IntPtr.Zero)
                        return i;
                    return instance.GetInstanceProcAddress(IntPtr.Zero, name);
                }
            };

            return GRContext.CreateVulkan(_backendContext);
        }

        protected override GRBackendTexture? WrapTexture(GrBackendTexture texture, PixelSize size)
        {
            using var info = new GrVkImageInfo();

            if (!GrBackendTextures.GetVkImageInfo(texture, info))
                return null;

            var alloc = info.Alloc;

            // The layout is the one NSkia left the image in.
            return new GRBackendTexture(size.Width, size.Height, new GRVkImageInfo
            {
                Image = (ulong)info.Image,
                Alloc = new GRVkAlloc
                {
                    Memory = (ulong)alloc.Memory, Offset = alloc.Offset, Size = alloc.Size, Flags = alloc.Flags
                },
                ImageTiling = info.ImageTiling,
                ImageLayout = info.ImageLayout,
                Format = info.Format,
                ImageUsageFlags = info.ImageUsageFlags,
                SampleCount = info.SampleCount,
                LevelCount = info.LevelCount,
                CurrentQueueFamily = info.CurrentQueueFamily,
                SharingMode = info.SharingMode
            });
        }

        // The lease clears the surface, so SkiaSharp always ends in a render pass.
        protected override void OnSkiaSharpDrawn(GrDirectContext context, GrBackendTexture texture) =>
            GrBackendTextures.SetVkImageLayout(texture, ColorAttachmentOptimal);

        public override void Dispose()
        {
            base.Dispose();
            _backendContext?.Dispose();
            _backendContext = null;
        }
    }
}
