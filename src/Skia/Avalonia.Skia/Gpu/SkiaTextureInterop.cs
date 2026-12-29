using System;
using System.Collections.Generic;
using Avalonia.Platform;
using Avalonia.NSkia;
using Avalonia.NSkia.Gpu.Ganesh;

namespace Avalonia.Skia;

/// <summary>
/// The texture and the per-device objects of the <see cref="ISkiaTextureLease"/>s on a GPU device.
/// </summary>
internal abstract class SkiaTextureInterop : IDisposable
{
    private readonly SharedGpuTexture _texture = new();
    private readonly Dictionary<Type, ISkiaDeviceState> _states = new();

    /// <summary>
    /// Describes an NSkia texture for other renderers.
    /// </summary>
    protected abstract SkiaTexture? Describe(GrBackendTexture texture, PixelSize size);

    /// <summary>
    /// Called after another renderer submitted its work, before NSkia uses the device.
    /// </summary>
    protected virtual void OnDrawn(GrDirectContext context, GrBackendTexture backendTexture, SkiaTexture texture)
    {
    }

    /// <summary>
    /// Submits the NSkia work and gets the shared texture, or null when it cannot be shared.
    /// </summary>
    public Drawing? BeginDrawing(GrDirectContext context, PixelSize size)
    {
        context.FlushAndSubmit();

        if (_texture.GetOrCreate(context, size) is not { } backendTexture ||
            Describe(backendTexture, size) is not { } texture)
            return null;

        return new Drawing(this, context, backendTexture, texture);
    }

    public T GetOrCreateState<T>(IPlatformGraphicsContext context, Func<IPlatformGraphicsContext, T> create)
        where T : class, ISkiaDeviceState
    {
        if (_states.TryGetValue(typeof(T), out var existing))
            return (T)existing;

        var state = create(context);
        _states.Add(typeof(T), state);
        return state;
    }

    /// <summary>
    /// Releases everything without touching the device, after the device was lost.
    /// </summary>
    public void Abandon()
    {
        foreach (var state in _states.Values)
            state.Abandon();

        _states.Clear();
        _texture.Release();
    }

    public void Dispose()
    {
        foreach (var state in _states.Values)
            state.Dispose();

        _states.Clear();
        _texture.Delete();
    }

    /// <summary>
    /// A drawing of another renderer into the shared texture.
    /// </summary>
    internal sealed class Drawing(
        SkiaTextureInterop owner,
        GrDirectContext context,
        GrBackendTexture backendTexture,
        SkiaTexture texture)
    {
        public SkiaTexture Texture => texture;

        /// <summary>
        /// Takes the device back for NSkia.
        /// </summary>
        public void End() => owner.OnDrawn(context, backendTexture, texture);

        public SkImage? ToImage() => SharedGpuTexture.ToImage(context, backendTexture);
    }
}
