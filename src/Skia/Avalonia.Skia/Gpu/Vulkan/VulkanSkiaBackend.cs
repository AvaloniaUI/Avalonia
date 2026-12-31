using System;
using System.Linq;
using System.Runtime.InteropServices;
using Avalonia.Vulkan;
using Avalonia.NSkia.Gpu.Vulkan;

namespace Avalonia.Skia.Vulkan;

internal static class VulkanSkiaBackend
{
    // VK_API_VERSION_1_1, the version Avalonia creates its instance with.
    private const uint ApiVersion = (1u << 22) | (1u << 12);

    /// <summary>A Ganesh backend context for an Avalonia Vulkan device, with Skia's memory allocator.</summary>
    public static VulkanBackendContext Create(IVulkanPlatformGraphicsContext vulkan)
    {
        var device = vulkan.Device;
        var context = new VulkanBackendContext
        {
            Instance = device.Instance.Handle,
            PhysicalDevice = device.PhysicalDeviceHandle,
            Device = device.Handle,
            Queue = device.MainQueueHandle,
            GraphicsQueueIndex = device.GraphicsQueueFamilyIndex,
            MaxAPIVersion = ApiVersion,
        };
        context.SetGetProc(vulkan.Instance, GetProc);
        // Skia uses only the extensions the instance and device were created with.
        var extensions = new VulkanExtensions();
        extensions.Init(vulkan.Instance, GetProc, device.Instance.Handle, device.PhysicalDeviceHandle,
            vulkan.Instance.EnabledExtensions.ToArray(), device.EnabledExtensions.ToArray());
        context.VkExtensions = extensions;
        using var allocator = VulkanBackendContext.CreateDefaultMemoryAllocator(context)
                              ?? throw new VulkanException("Unable to create Skia's Vulkan memory allocator");
        context.MemoryAllocator = allocator;
        return context;
    }

    private static IntPtr GetProc(IVulkanInstance instance, IntPtr namePtr, IntPtr vkInstance, IntPtr vkDevice)
    {
        var name = Marshal.PtrToStringUTF8(namePtr)!;
        if (vkDevice != IntPtr.Zero && instance.GetDeviceProcAddress(vkDevice, name) is var d && d != IntPtr.Zero)
            return d;
        if (vkInstance != IntPtr.Zero && instance.GetInstanceProcAddress(vkInstance, name) is var i && i != IntPtr.Zero)
            return i;
        return instance.GetInstanceProcAddress(IntPtr.Zero, name);
    }
}
