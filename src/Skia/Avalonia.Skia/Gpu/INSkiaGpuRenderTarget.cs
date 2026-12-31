using System;
using Avalonia.Platform;
using Avalonia.NSkia;
using Avalonia.NSkia.Gpu.Ganesh;

namespace Avalonia.Skia
{
    /// <summary>
    /// A Skia render target of a GPU surface.
    /// </summary>
    internal interface INSkiaGpuRenderTarget : IDisposable
    {
        RenderTargetProperties Properties => default;

        /// <summary>
        /// Start rendering to this render target.
        /// </summary>
        /// <param name="sceneInfo">Information about the scene that will be rendered.</param>
        /// <returns>A render session instance.</returns>
        INSkiaGpuRenderSession BeginRenderingSession(IRenderTarget.RenderTargetSceneInfo sceneInfo);

        PlatformRenderTargetState State => PlatformRenderTargetState.Ready;
    }

    /// <summary>
    /// A render session of an <see cref="INSkiaGpuRenderTarget"/>.
    /// </summary>
    internal interface INSkiaGpuRenderSession : IDisposable
    {
        /// <summary>
        /// GrContext used by this session.
        /// </summary>
        GrDirectContext GrContext { get; }

        /// <summary>
        /// Surface that will be rendered to.
        /// </summary>
        SkSurface SkSurface { get; }

        /// <summary>
        /// Scaling factor.
        /// </summary>
        double ScaleFactor { get; }

        GrSurfaceOrigin SurfaceOrigin { get; }
    }

    internal interface INSkiaGpuRenderSessionWithPartialPresentation : INSkiaGpuRenderSession
    {
        IPartialPresentationFeature? PartialPresentation { get; }
    }

    /// <summary>
    /// An offscreen surface created by a Skia GPU.
    /// </summary>
    internal interface INSkiaSurface : IDisposable
    {
        SkSurface Surface { get; }
        bool CanBlit { get; }
        void Blit(SkCanvas canvas);
    }
}
