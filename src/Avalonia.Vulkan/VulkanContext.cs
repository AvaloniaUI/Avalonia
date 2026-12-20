using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Avalonia.Platform.Surfaces;
using Avalonia.Vulkan.UnmanagedInterop;

namespace Avalonia.Vulkan;

internal class VulkanContext : IVulkanPlatformGraphicsContext
{
    private readonly IVulkanKhrSurfacePlatformSurfaceFactory? _surfaceFactory;
    private readonly VulkanExternalObjectsFeature? _externalObjectsFeature;
    private readonly bool _ownsDevice;
    private int _isDisposed;
    public IVulkanDevice Device { get; }
    public IVulkanInstance Instance => Device.Instance;

    /// <param name="device">The device the context renders with.</param>
    /// <param name="platformFeatures">The platform's optional features.</param>
    /// <param name="ownsDevice">
    /// Whether the device was created for this context alone, so that disposing the context destroys it.
    /// A shared device outlives the contexts that use it.
    /// </param>
    public VulkanContext(IVulkanDevice device, Dictionary<Type, object> platformFeatures, bool ownsDevice)
    {
        Device = device;
        _ownsDevice = ownsDevice;
        using (device.Lock())
        {
            InstanceApi = new VulkanInstanceApi(device.Instance);
            DeviceApi = new VulkanDeviceApi(device);
            if (platformFeatures.TryGetValue(typeof(IVulkanKhrSurfacePlatformSurfaceFactory), out var factory))
                _surfaceFactory = (IVulkanKhrSurfacePlatformSurfaceFactory)factory;
        }

        if (
            VulkanExternalObjectsFeature.RequiredInstanceExtensions.All(ext => Instance.EnabledExtensions.Contains(ext))
            && VulkanExternalObjectsFeature.RequiredDeviceExtensions.All(ext => Device.EnabledExtensions.Contains(ext)))
        {
            _externalObjectsFeature = new VulkanExternalObjectsFeature(this);
        }
    }
    
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _isDisposed, 1) != 0)
            return;

        using (Device.Lock())
        {
            _externalObjectsFeature?.Dispose();
            if (_ownsDevice)
                Device.Dispose();
        }
    }

    public object? TryGetFeature(Type featureType)
    {
        if (featureType == typeof(IVulkanContextExternalObjectsFeature))
            return _externalObjectsFeature;
                
        if (featureType == typeof(IVulkanKhrSurfacePlatformSurfaceFactory))
            return _surfaceFactory;

        return null;
    }

    public bool IsLost => Device.IsLost;
    public IDisposable EnsureCurrent() => Device.Lock();

    public VkDevice DeviceHandle => new (Device.Handle);
    public VkPhysicalDevice PhysicalDeviceHandle => new (Device.PhysicalDeviceHandle);
    public VkInstance InstanceHandle => new(Instance.Handle);
    public VkQueue MainQueueHandle => new(Device.MainQueueHandle);
    public uint GraphicsQueueFamilyIndex => Device.GraphicsQueueFamilyIndex;

    public VulkanInstanceApi InstanceApi { get; }
    public VulkanDeviceApi DeviceApi { get; }
    public IVulkanRenderTarget CreateRenderTarget(IEnumerable<IPlatformRenderSurface> surfaces)
    {
        foreach (var surf in surfaces)
        {
            if (surf is IVulkanRenderTargetPlatformSurface renderTargetSurface)
                return renderTargetSurface.CreateRenderTarget(this);

            IVulkanKhrSurfacePlatformSurface khrSurface;
            if (surf is IVulkanKhrSurfacePlatformSurface khr)
                khrSurface = khr;
            else if (_surfaceFactory?.CanRenderToSurface(this, surf) == true)
                khrSurface = _surfaceFactory.CreateSurface(this, surf);
            else 
                continue;
            return new VulkanKhrRenderTarget(khrSurface, this);
        }

        throw new VulkanException("Unable to find a suitable platform surface");
    }
}
