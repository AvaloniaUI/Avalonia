using System;
using System.Linq;
using System.Runtime.InteropServices;
using Avalonia.NSkia.Gpu.Ganesh;
using Avalonia.NSkia.Gpu.Vulkan;
using Avalonia.Vulkan;

namespace Avalonia.Skia;

internal sealed class VulkanNSkiaDevice : NSkiaDevice
{
    // VK_API_VERSION_1_1, the version Avalonia creates its instance with.
    private const uint ApiVersion = (1u << 22) | (1u << 12);

    private readonly VulkanBackendContext _backend;

    public VulkanNSkiaDevice(IVulkanPlatformGraphicsContext vulkan)
    {
        var device = vulkan.Device;
        var instance = vulkan.Instance;

        _backend = new VulkanBackendContext
        {
            Instance = device.Instance.Handle,
            PhysicalDevice = device.PhysicalDeviceHandle,
            Device = device.Handle,
            Queue = device.MainQueueHandle,
            GraphicsQueueIndex = device.GraphicsQueueFamilyIndex,
            MaxAPIVersion = ApiVersion
        };
        _backend.SetGetProc(instance, GetProc);

        // NSkia uses only the extensions the instance and device were created with.
        var extensions = new VulkanExtensions();
        extensions.Init(instance, GetProc, device.Instance.Handle, device.PhysicalDeviceHandle,
            instance.EnabledExtensions.ToArray(), device.EnabledExtensions.ToArray());
        _backend.VkExtensions = extensions;

        using var allocator = VulkanBackendContext.CreateDefaultMemoryAllocator(_backend);

        if (allocator == null)
            return;

        _backend.MemoryAllocator = allocator;
        GrContext = GrDirectContexts.MakeVulkan(_backend);
    }

    private static IntPtr GetProc(IVulkanInstance instance, IntPtr namePtr, IntPtr vkInstance, IntPtr vkDevice)
    {
        var name = Marshal.PtrToStringUTF8(namePtr)!;

        if (vkDevice != IntPtr.Zero && instance.GetDeviceProcAddress(vkDevice, name) is var d && d != IntPtr.Zero)
            return d;

        if (vkInstance != IntPtr.Zero && instance.GetInstanceProcAddress(vkInstance, name) is var i &&
            i != IntPtr.Zero)
            return i;

        return instance.GetInstanceProcAddress(IntPtr.Zero, name);
    }

    public override GrBackendTexture? Wrap(SkiaTexture texture)
    {
        if (texture is not SkiaVulkanTexture vulkan)
            return null;

        using var alloc = new VulkanAlloc
        {
            Memory = (nint)vulkan.Memory,
            Offset = vulkan.MemoryOffset,
            Size = vulkan.MemorySize
        };
        using var info = new GrVkImageInfo
        {
            Image = (nint)vulkan.Image,
            Alloc = alloc,
            ImageTiling = vulkan.Tiling,
            ImageLayout = vulkan.Layout,
            Format = vulkan.Format,
            ImageUsageFlags = vulkan.UsageFlags,
            SampleCount = vulkan.SampleCount,
            LevelCount = vulkan.LevelCount,
            CurrentQueueFamily = vulkan.QueueFamily,
            SharingMode = vulkan.SharingMode
        };

        return GrBackendTextures.MakeVk(vulkan.Size.Width, vulkan.Size.Height, info);
    }

    public override void OnDrawn(SkiaTexture texture, GrBackendTexture backendTexture)
    {
        using var info = new GrVkImageInfo();

        if (GrBackendTextures.GetVkImageInfo(backendTexture, info))
            ((SkiaVulkanTexture)texture).Layout = info.ImageLayout;
    }

    protected override void Release()
    {
        base.Release();
        _backend.Dispose();
    }
}
