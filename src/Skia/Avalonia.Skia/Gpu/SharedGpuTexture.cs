using System;
using Avalonia.NSkia;
using Avalonia.NSkia.Gpu;
using Avalonia.NSkia.Gpu.Ganesh;

namespace Avalonia.Skia;

/// <summary>
/// A texture that NSkia creates and another renderer on the same device draws to.
/// </summary>
internal sealed class SharedGpuTexture
{
    private GrDirectContext? _owner;
    private GrBackendTexture? _texture;
    private PixelSize _size;

    /// <summary>
    /// Gets the texture for a context and size, or null when it cannot be created.
    /// </summary>
    /// <param name="context">The context that owns the texture.</param>
    /// <param name="size">The size in pixels.</param>
    /// <param name="deleting">Called before a texture of another context or size is deleted.</param>
    public GrBackendTexture? GetOrCreate(GrDirectContext context, PixelSize size, Action? deleting = null)
    {
        if (_texture != null && _size == size && _owner == context)
            return _texture;

        if (_texture != null)
        {
            deleting?.Invoke();
            Delete();
        }

        var texture = context.CreateBackendTexture(size.Width, size.Height, SkColorType.RGBA_8888, Mipmapped.No,
            Renderable.Yes);

        if (!texture.IsValid)
        {
            texture.Dispose();
            return null;
        }

        _texture = texture;
        _owner = context;
        _size = size;
        return texture;
    }

    /// <summary>
    /// Deletes the texture after the GPU finished with it.
    /// </summary>
    public void Delete()
    {
        if (_texture == null)
            return;

        _owner!.FlushAndSubmit(GrSyncCpu.Yes);
        _owner.DeleteBackendTexture(_texture);
        Release();
    }

    /// <summary>
    /// Forgets the texture without touching the device, after the device was lost.
    /// </summary>
    public void Release()
    {
        _texture?.Dispose();
        _texture = null;
        _owner = null;
    }

    /// <summary>
    /// Wraps the texture in an image for drawing.
    /// </summary>
    public static SkImage? ToImage(GrDirectContext context, GrBackendTexture texture) =>
        SkImages.BorrowTextureFrom(context, texture, GrSurfaceOrigin.TopLeft, SkColorType.RGBA_8888,
            SkAlphaType.Premul, null);
}
