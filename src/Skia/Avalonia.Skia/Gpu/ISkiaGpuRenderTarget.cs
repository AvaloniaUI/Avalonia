using System;
using Avalonia.Metadata;
using Avalonia.Platform;

namespace Avalonia.Skia
{
    /// <summary>
    /// Custom Skia render target.
    /// </summary>
    [Obsolete("Avalonia no longer uses this interface.")]
    public interface ISkiaGpuRenderTarget : IDisposable
    {
        [PrivateApi]
        RenderTargetProperties Properties => default;

        /// <summary>
        /// Start rendering to this render target.
        /// </summary>
        /// <param name="sceneInfo">Information about the scene that will be rendered.</param>
        /// <returns>A render session instance.</returns>
#pragma warning disable CS0618
        ISkiaGpuRenderSession BeginRenderingSession(IRenderTarget.RenderTargetSceneInfo sceneInfo);
#pragma warning restore CS0618
        
        PlatformRenderTargetState State => PlatformRenderTargetState.Ready;
    }
}
