using Avalonia.NSkia.Gpu.Ganesh;

namespace Avalonia.Skia;

/// <summary>
/// The NSkia context of the application on a GPU device of Avalonia.
/// </summary>
internal abstract class NSkiaDevice : ISkiaDeviceState
{
    /// <summary>
    /// Gets the context, or null when NSkia cannot use the device.
    /// </summary>
    public GrDirectContext? GrContext { get; protected init; }

    /// <summary>
    /// Wraps the texture of a lease.
    /// </summary>
    public abstract GrBackendTexture? Wrap(SkiaTexture texture);

    /// <summary>
    /// Called before NSkia draws.
    /// </summary>
    public virtual void OnDrawing()
    {
    }

    /// <summary>
    /// Called after the work of NSkia was submitted.
    /// </summary>
    public virtual void OnDrawn(SkiaTexture texture, GrBackendTexture backendTexture)
    {
    }

    public void Abandon()
    {
        GrContext?.AbandonContext();
        Release();
    }

    public void Dispose()
    {
        GrContext?.ReleaseResourcesAndAbandonContext();
        Release();
    }

    protected virtual void Release() => GrContext?.Dispose();
}
