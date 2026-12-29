using System;
using Avalonia.Metadata;

namespace Avalonia.Skia;

/// <summary>
/// The texture of an <see cref="ISkiaTextureLease"/>. It is valid during the lease.
/// </summary>
[Unstable]
public abstract class SkiaTexture
{
    private protected SkiaTexture(PixelSize size) => Size = size;

    /// <summary>
    /// Gets the size in pixels.
    /// </summary>
    public PixelSize Size { get; }
}

/// <summary>
/// An OpenGL texture. The state of the OpenGL context is undefined when the lease starts, and may be changed.
/// </summary>
[Unstable]
public sealed class SkiaGlTexture : SkiaTexture
{
    internal SkiaGlTexture(PixelSize size, uint target, uint id, uint format) : base(size)
    {
        Target = target;
        Id = id;
        Format = format;
    }

    /// <summary>
    /// Gets the texture target, such as GL_TEXTURE_2D.
    /// </summary>
    public uint Target { get; }

    /// <summary>
    /// Gets the texture name.
    /// </summary>
    public uint Id { get; }

    /// <summary>
    /// Gets the sized internal format.
    /// </summary>
    public uint Format { get; }
}

/// <summary>
/// A Metal texture. Work on it must be committed to the command queue of the device.
/// </summary>
[Unstable]
public sealed class SkiaMetalTexture : SkiaTexture
{
    internal SkiaMetalTexture(PixelSize size, IntPtr handle) : base(size) => Handle = handle;

    /// <summary>
    /// Gets the MTLTexture.
    /// </summary>
    public IntPtr Handle { get; }
}

/// <summary>
/// A Vulkan image. Work on it must be submitted to the main queue of the device.
/// </summary>
[Unstable]
public sealed class SkiaVulkanTexture : SkiaTexture
{
    internal SkiaVulkanTexture(PixelSize size) : base(size)
    {
    }

    /// <summary>
    /// Gets the VkImage.
    /// </summary>
    public ulong Image { get; internal init; }

    /// <summary>
    /// Gets the VkDeviceMemory of the image.
    /// </summary>
    public ulong Memory { get; internal init; }

    /// <summary>
    /// Gets the offset of the image in its memory.
    /// </summary>
    public ulong MemoryOffset { get; internal init; }

    /// <summary>
    /// Gets the size of the image in its memory.
    /// </summary>
    public ulong MemorySize { get; internal init; }

    /// <summary>
    /// Gets the VkFormat.
    /// </summary>
    public uint Format { get; internal init; }

    /// <summary>
    /// Gets the VkImageTiling.
    /// </summary>
    public uint Tiling { get; internal init; }

    /// <summary>
    /// Gets the VkImageUsageFlags.
    /// </summary>
    public uint UsageFlags { get; internal init; }

    /// <summary>
    /// Gets the VkSharingMode.
    /// </summary>
    public uint SharingMode { get; internal init; }

    /// <summary>
    /// Gets the queue family that owns the image.
    /// </summary>
    public uint QueueFamily { get; internal init; }

    /// <summary>
    /// Gets the number of samples.
    /// </summary>
    public uint SampleCount { get; internal init; }

    /// <summary>
    /// Gets the number of mip levels.
    /// </summary>
    public uint LevelCount { get; internal init; }

    /// <summary>
    /// Gets or sets the VkImageLayout. Set it to the layout that the submitted work leaves the image in.
    /// </summary>
    public uint Layout { get; set; }
}

/// <summary>
/// Pixels in CPU memory.
/// </summary>
[Unstable]
public sealed class SkiaMemoryTexture : SkiaTexture
{
    internal SkiaMemoryTexture(PixelSize size, IntPtr address, int rowBytes) : base(size)
    {
        Address = address;
        RowBytes = rowBytes;
    }

    /// <summary>
    /// Gets the address of the first pixel.
    /// </summary>
    public IntPtr Address { get; }

    /// <summary>
    /// Gets the number of bytes from one row to the next.
    /// </summary>
    public int RowBytes { get; }
}
