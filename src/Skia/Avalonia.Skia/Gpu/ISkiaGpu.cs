using System;
using System.Collections.Generic;
using Avalonia.Platform;
using Avalonia.Platform.Surfaces;
using Avalonia.NSkia;
using Avalonia.NSkia.Gpu.Ganesh;
using SkiaSharp;

namespace Avalonia.Skia
{
    /// <summary>
    /// Custom Skia gpu instance.
    /// </summary>
    internal interface ISkiaGpu : IPlatformGraphicsContext
    {
        /// <summary>
        /// Gets the platform graphics context.
        /// </summary>
        IPlatformGraphicsContext? PlatformGraphicsContext { get; }

        /// <summary>
        /// Attempts to create custom render target from given surfaces.
        /// </summary>
        /// <param name="surfaces">Surfaces.</param>
        /// <returns>Created render target or <see langword="null"/> if it fails.</returns>
        INSkiaGpuRenderTarget? TryCreateRenderTarget(IEnumerable<IPlatformRenderSurface> surfaces);

        /// <summary>
        /// Checks if a render target can be created for the given surfaces and the preferred surface is ready.
        /// </summary>
        bool IsReadyToCreateRenderTarget(IEnumerable<IPlatformRenderSurface> surfaces);

        /// <summary>
        /// Creates an offscreen render target surface
        /// </summary>
        /// <param name="size">size in pixels.</param>
        /// <param name="session">An optional custom render session.</param>
        INSkiaSurface? TryCreateSurface(PixelSize size, INSkiaGpuRenderSession? session);

        /// <summary>
        /// Tries to get a <see cref="GrDirectContext"/>.
        /// </summary>
        /// <returns>A <see cref="GrDirectContext"/>.</returns>
        IScopedResource<GrDirectContext>? TryGetGrContext();

        /// <summary>
        /// Gets the SkiaSharp interop for the GPU context, or null when the backend has none.
        /// </summary>
        SkiaSharpGpuInterop? SkiaSharpInterop => null;

        /// <summary>
        /// Gets the texture interop for the GPU context, or null when the backend has none.
        /// </summary>
        SkiaTextureInterop? TextureInterop => null;
    }
    
    [Obsolete("Avalonia no longer uses this interface.")]
    public interface ISkiaSurface : IDisposable
    {
        SKSurface Surface { get; }
        bool CanBlit { get; }
        void Blit(SKCanvas canvas);
    }
}
