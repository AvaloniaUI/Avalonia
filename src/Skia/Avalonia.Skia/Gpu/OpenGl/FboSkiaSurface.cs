using System;
using Avalonia.OpenGL;
using Avalonia.Platform;
using SkiaSharp;
using static Avalonia.OpenGL.GlConsts;

namespace Avalonia.Skia
{
    internal class FboSkiaSurface : ISkiaSurface
    {
        private readonly GlSkiaGpu _gpu;
        private readonly GRContext _grContext;
        private readonly IGlContext _glContext;
        private readonly PixelSize _pixelSize;
        private int _fbo;
        private int _depthStencil;
        private int _color;
        private SKSurface? _surface;

        private static readonly bool[] TrueFalse = new[] { true, false };
        public FboSkiaSurface(GlSkiaGpu gpu, GRContext grContext, IGlContext glContext, PixelSize pixelSize, GRSurfaceOrigin surfaceOrigin)
        {
            _gpu = gpu;
            _grContext = grContext;
            _glContext = glContext;
            _pixelSize = pixelSize;
            var gl = glContext.GlInterface;
            
            // Save old bindings
            gl.GetIntegerv(GL_FRAMEBUFFER_BINDING, out var oldFbo);
            gl.GetIntegerv(GL_RENDERBUFFER_BINDING, out var oldRenderbuffer);

            // Generate FBO
            _fbo = gl.GenFramebuffer();
            gl.BindFramebuffer(GL_FRAMEBUFFER, _fbo);

            // BlitFramebuffer reads the attachment directly; it doesn't need a sampleable texture.
            _color = gl.GenRenderbuffer();
            gl.BindRenderbuffer(GL_RENDERBUFFER, _color);
            gl.RenderbufferStorage(GL_RENDERBUFFER, GL_RGBA8, pixelSize.Width, pixelSize.Height);
            gl.FramebufferRenderbuffer(GL_FRAMEBUFFER, GL_COLOR_ATTACHMENT0, GL_RENDERBUFFER, _color);

            var success = false;
            foreach (var useStencil8 in TrueFalse)
            {
                _depthStencil = gl.GenRenderbuffer();
                gl.BindRenderbuffer(GL_RENDERBUFFER, _depthStencil);

                if (useStencil8)
                {
                    gl.RenderbufferStorage(GL_RENDERBUFFER, GL_STENCIL_INDEX8, pixelSize.Width, pixelSize.Height);
                    gl.FramebufferRenderbuffer(GL_FRAMEBUFFER, GL_STENCIL_ATTACHMENT, GL_RENDERBUFFER, _depthStencil);
                }
                else
                {
                    gl.RenderbufferStorage(GL_RENDERBUFFER, GL_DEPTH24_STENCIL8, pixelSize.Width, pixelSize.Height);
                    gl.FramebufferRenderbuffer(GL_FRAMEBUFFER, GL_DEPTH_ATTACHMENT, GL_RENDERBUFFER, _depthStencil);
                    gl.FramebufferRenderbuffer(GL_FRAMEBUFFER, GL_STENCIL_ATTACHMENT, GL_RENDERBUFFER, _depthStencil);
                }

                var status = gl.CheckFramebufferStatus(GL_FRAMEBUFFER);
                if (status == GL_FRAMEBUFFER_COMPLETE)
                {
                    success = true;
                    break;
                }
                else
                {
                    gl.BindRenderbuffer(GL_RENDERBUFFER, oldRenderbuffer);
                    gl.DeleteRenderbuffer(_depthStencil);
                }
            }
            
            gl.BindRenderbuffer(GL_RENDERBUFFER, oldRenderbuffer);
            gl.BindFramebuffer(GL_FRAMEBUFFER, oldFbo);

            if (!success)
            {
                gl.DeleteFramebuffer(_fbo);
                gl.DeleteRenderbuffer(_color);
                throw new OpenGlException("Unable to create FBO with stencil");
            }

            using var target = new GRBackendRenderTarget(pixelSize.Width, pixelSize.Height, 0, 8,
                new GRGlFramebufferInfo((uint)_fbo, SKColorType.Rgba8888.ToGlSizedFormat()));
            using var properties = new SKSurfaceProperties(SKPixelGeometry.RgbHorizontal);
            _surface = SKSurface.Create(_grContext, target, surfaceOrigin, SKColorType.Rgba8888, properties);
            CanBlit = gl.IsBlitFramebufferAvailable;
        }
        
        public void Dispose()
        {
            try
            {
                using (_glContext.EnsureCurrent())
                {
                    _surface?.Dispose();
                    _surface = null;
                    var gl = _glContext.GlInterface;
                    if (_fbo != 0)
                    {
                        gl.DeleteFramebuffer(_fbo);
                        gl.DeleteRenderbuffer(_color);
                        gl.DeleteRenderbuffer(_depthStencil);
                    }
                }
            }
            catch (PlatformGraphicsContextLostException)
            {
                if (_surface != null)
                    // We need to dispose SKSurface _after_ GRContext.Abandon was called,
                    // otherwise it will try to do OpenGL calls without a proper context 
                    _gpu.AddPostDispose(_surface.Dispose);
                _surface = null;
            }
            finally
            {
                _fbo = _color = _depthStencil = 0;
            }
        }

        public SKSurface Surface => _surface ?? throw new ObjectDisposedException(nameof(FboSkiaSurface));

        public bool CanBlit { get; }

        public void Blit(SKCanvas canvas)
        {
            // This should set the render target as the current FBO
            // which is definitely not the best method, but it works
            canvas.Clear();
            canvas.Flush();
            
            var gl = _glContext.GlInterface;
            gl.GetIntegerv(GL_READ_FRAMEBUFFER_BINDING, out var oldRead);
            gl.BindFramebuffer(GL_READ_FRAMEBUFFER, _fbo);
            gl.BlitFramebuffer(0, 0, _pixelSize.Width, _pixelSize.Height, 0, 0, _pixelSize.Width, _pixelSize.Height,
                GL_COLOR_BUFFER_BIT, GL_LINEAR);
            gl.BindFramebuffer(GL_READ_FRAMEBUFFER, oldRead);
        }
    }
}
