using System;
using Avalonia.Metadata;
using Avalonia.Platform;

namespace Avalonia.Skia;

/// <summary>
/// Lets another renderer draw into a drawing context through a texture on the same GPU device.
/// </summary>
[Unstable, NotClientImplementable]
public interface ISkiaTextureLeaseFeature
{
    /// <summary>
    /// Leases a GPU texture, or CPU memory when the drawing context has no texture to share.
    /// </summary>
    ISkiaTextureLease Lease();

    /// <summary>
    /// Leases CPU memory.
    /// </summary>
    ISkiaTextureLease LeaseMemory();
}

/// <summary>
/// A texture over the clip bounds of a drawing context. The drawing context cannot be used until the lease is disposed.
/// </summary>
/// <remarks>
/// The texture holds premultiplied RGBA pixels, 8 bits per channel, top row first. Its initial content is undefined.
/// </remarks>
[Unstable, NotClientImplementable]
public interface ISkiaTextureLease : IDisposable
{
    /// <summary>
    /// Gets the texture: a <see cref="SkiaGlTexture"/>, <see cref="SkiaMetalTexture"/>,
    /// <see cref="SkiaVulkanTexture"/> or <see cref="SkiaMemoryTexture"/>.
    /// </summary>
    SkiaTexture Texture { get; }

    /// <summary>
    /// Gets the transform from the coordinates of the drawing context to the pixels of the texture.
    /// </summary>
    Matrix Transform { get; }

    /// <summary>
    /// Gets the opacity the drawing context currently applies. The lease does not apply it.
    /// </summary>
    double CurrentOpacity { get; }

    /// <summary>
    /// Gets the platform graphics context, which is current during the lease, or null without a GPU.
    /// </summary>
    IPlatformGraphicsContext? PlatformGraphicsContext { get; }

    /// <summary>
    /// Gets an object that lives as long as the GPU device of the drawing context, one for each type.
    /// </summary>
    /// <exception cref="InvalidOperationException">The drawing context has no GPU device.</exception>
    T GetOrCreateDeviceState<T>(Func<IPlatformGraphicsContext, T> create) where T : class, ISkiaDeviceState;

    /// <summary>
    /// Draws the texture when the lease is disposed. Call it after all GPU work on the texture was submitted.
    /// </summary>
    void Present();
}

/// <summary>
/// An object that belongs to a GPU device. It is disposed before the device, with the device current.
/// </summary>
[Unstable]
public interface ISkiaDeviceState : IDisposable
{
    /// <summary>
    /// Called instead of <see cref="IDisposable.Dispose"/> after the device was lost. Must not use the device.
    /// </summary>
    void Abandon();
}
