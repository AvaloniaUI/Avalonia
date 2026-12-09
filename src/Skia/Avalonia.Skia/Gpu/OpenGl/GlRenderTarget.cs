using System;
using Avalonia.OpenGL;
using Avalonia.OpenGL.Surfaces;
using Avalonia.Platform;
using Avalonia.NSkia;
using Avalonia.NSkia.Gpu.Ganesh;
using static Avalonia.OpenGL.GlConsts;

namespace Avalonia.Skia
{
    internal class GlRenderTarget : INSkiaGpuRenderTarget
    {
        private readonly GrDirectContext _grContext;
        private IGlPlatformSurfaceRenderTarget _surface;
        private static readonly SkSurfaceProps s_surfaceProperties = new(0, SkPixelGeometry.RGB_H);
        public GlRenderTarget(GrDirectContext grContext, IGlContext glContext, IGlPlatformSurface glSurface)
        {
            _grContext = grContext;
            using (glContext.EnsureCurrent())
                _surface = glSurface.CreateGlRenderTarget(glContext);
        }

        public void Dispose() => _surface.Dispose();

        public PlatformRenderTargetState State => _surface.State;
        public RenderTargetProperties Properties => _surface.Properties;

        class GlGpuSession : INSkiaGpuRenderSessionWithPartialPresentation, IPartialPresentationFeature
        {
            private readonly GrBackendRenderTarget _backendRenderTarget;
            private readonly SkSurface _surface;
            private readonly IGlPlatformSurfaceRenderingSession _glSession;
            private readonly IPartialPresentationFeature? _partialPresentation;
            private bool _succeeded;

            public GlGpuSession(GrDirectContext grContext,
                GrBackendRenderTarget backendRenderTarget,
                SkSurface surface,
                IGlPlatformSurfaceRenderingSession glSession)
            {
                GrContext = grContext;
                _backendRenderTarget = backendRenderTarget;
                _surface = surface;
                _glSession = glSession;
                _partialPresentation =
                    (glSession as IGlPlatformSurfaceRenderingSessionWithPartialPresentation)?.PartialPresentation;
                
                SurfaceOrigin = glSession.IsYFlipped ? GrSurfaceOrigin.TopLeft : GrSurfaceOrigin.BottomLeft;
            }
            public void Dispose()
            {
                try
                {
                    using (_backendRenderTarget)
                    using (_surface)
                        GrContext.Flush(_surface);
                    GrContext.FlushAndSubmit();
                    // Flush can fail during disposal, after the caller finished drawing.
                    if (_succeeded)
                        _partialPresentation?.Succeeded();
                }
                finally
                {
                    _glSession.Dispose();
                }
            }

            public IPartialPresentationFeature? PartialPresentation => _partialPresentation != null ? this : null;

            public IPartialPresentationBuffer? Buffer => _partialPresentation?.Buffer;

            public void SetDirtyRects(ReadOnlySpan<PixelRect> frameDirtyRects, ReadOnlySpan<PixelRect> bufferDirtyRects) =>
                _partialPresentation!.SetDirtyRects(frameDirtyRects, bufferDirtyRects);

            public void Succeeded() => _succeeded = true;
            
            public GrSurfaceOrigin SurfaceOrigin { get; }

            public GrDirectContext GrContext { get; }
            public SkSurface SkSurface => _surface;
            public double ScaleFactor => _glSession.Scaling;
        }
        
        public INSkiaGpuRenderSession BeginRenderingSession(IRenderTarget.RenderTargetSceneInfo sceneInfo)
        {
            var glSession = _surface.BeginDraw(sceneInfo);
            
            bool success = false;
            try
            {
                var disp = glSession.Context;
                var gl = disp.GlInterface;
                gl.GetIntegerv(GL_FRAMEBUFFER_BINDING, out var fb);

                var size = glSession.Size;
                var colorType = SkColorType.RGBA_8888;
                var scaling = glSession.Scaling;
                if (size.Width <= 0 || size.Height <= 0 || scaling < 0)
                {
                    throw new InvalidOperationException(
                        $"Can't create drawing context for surface with {size} size and {scaling} scaling");
                }

                lock (_grContext)
                {
                    _grContext.ResetContext();

                    var samples = disp.SampleCount;
                    var maxSamples = _grContext.MaxSurfaceSampleCountForColorType(colorType);
                    if (samples > maxSamples)
                        samples = maxSamples;

                    var glInfo = new GrGLFramebufferInfo { FBOID = (uint)fb, Format = GL_RGBA8 };
                    var renderTarget = GrBackendRenderTargets.MakeGL(size.Width, size.Height, samples, disp.StencilSize,
                        glInfo);
                    var surface = SkSurfaces.WrapBackendRenderTarget(_grContext, renderTarget,
                        glSession.IsYFlipped ? GrSurfaceOrigin.TopLeft : GrSurfaceOrigin.BottomLeft,
                        colorType, null, s_surfaceProperties);
                    if (surface == null)
                    {
                        renderTarget.Dispose();
                        throw new InvalidOperationException("Unable to wrap the OpenGL framebuffer.");
                    }

                    success = true;

                    return new GlGpuSession(_grContext, renderTarget, surface, glSession);
                }
            }
            finally
            {
                if (!success)
                    glSession.Dispose();
            }
        }
    }
}
