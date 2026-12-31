using System;
using Avalonia.OpenGL;
using Avalonia.Platform;
using Avalonia.NSkia;
using Avalonia.NSkia.Gpu.Ganesh;
using static Avalonia.OpenGL.GlConsts;

namespace Avalonia.Skia
{
    internal class FboSkiaSurface : INSkiaSurface
    {
        private readonly GlSkiaGpu _gpu;
        private readonly GrDirectContext _grContext;
        private readonly IGlContext _glContext;
        private readonly PixelSize _pixelSize;
        private int _fbo;
        private int _depthStencil;
        private int _texture;
        private SkSurface? _surface;

        private static readonly bool[] TrueFalse = new[] { true, false };
        public FboSkiaSurface(GlSkiaGpu gpu, GrDirectContext grContext, IGlContext glContext, PixelSize pixelSize, GrSurfaceOrigin surfaceOrigin)
        {
            _gpu = gpu;
            _grContext = grContext;
            _glContext = glContext;
            _pixelSize = pixelSize;
            var InternalFormat = glContext.Version.Type == GlProfileType.OpenGLES ? GL_RGBA : GL_RGBA8;
            var gl = glContext.GlInterface;
            
            // Save old bindings
            gl.GetIntegerv(GL_FRAMEBUFFER_BINDING, out var oldFbo);
            gl.GetIntegerv(GL_RENDERBUFFER_BINDING, out var oldRenderbuffer);
            gl.GetIntegerv(GL_TEXTURE_BINDING_2D, out var oldTexture);

            
            // Generate FBO
            _fbo = gl.GenFramebuffer();
            gl.BindFramebuffer(GL_FRAMEBUFFER, _fbo);

            // Create a texture to render into
            _texture = gl.GenTexture();
            gl.BindTexture(GL_TEXTURE_2D, _texture);
            gl.TexImage2D(GL_TEXTURE_2D, 0,
                InternalFormat, pixelSize.Width, pixelSize.Height,
                0, GL_RGBA, GL_UNSIGNED_BYTE, IntPtr.Zero);
            gl.TexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_NEAREST);
            gl.TexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_NEAREST);
            gl.FramebufferTexture2D(GL_FRAMEBUFFER, GL_COLOR_ATTACHMENT0, GL_TEXTURE_2D, _texture, 0);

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
            gl.BindTexture(GL_TEXTURE_2D, oldTexture);
            gl.BindFramebuffer(GL_FRAMEBUFFER, oldFbo);

            if (!success)
            {
                gl.DeleteFramebuffer(_fbo);
                gl.DeleteTexture(_texture);
                throw new OpenGlException("Unable to create FBO with stencil");
            }

            using var target = GrBackendRenderTargets.MakeGL(pixelSize.Width, pixelSize.Height, 0, 8,
                new GrGLFramebufferInfo { FBOID = (uint)_fbo, Format = GL_RGBA8 });
            _surface = SkSurfaces.WrapBackendRenderTarget(_grContext, target, surfaceOrigin, SkColorType.RGBA_8888, null,
                new SkSurfaceProps(0, SkPixelGeometry.RGB_H));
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
                        gl.DeleteTexture(_texture);
                        gl.DeleteRenderbuffer(_depthStencil);
                    }
                }
            }
            catch (PlatformGraphicsContextLostException)
            {
                if (_surface != null)
                    // We need to dispose SkSurface _after_ GrDirectContext.Abandon was called,
                    // otherwise it will try to do OpenGL calls without a proper context 
                    _gpu.AddPostDispose(_surface.Dispose);
                _surface = null;
            }
            finally
            {
                _fbo = _texture = _depthStencil = 0;
            }
        }

        public SkSurface Surface => _surface ?? throw new ObjectDisposedException(nameof(FboSkiaSurface));

        public bool CanBlit { get; }

        public void Blit(SkCanvas canvas)
        {
            // This should set the render target as the current FBO
            // which is definitely not the best method, but it works
            canvas.Clear(SkColors.Transparent);
            _grContext.FlushAndSubmit();
            
            var gl = _glContext.GlInterface;
            gl.GetIntegerv(GL_READ_FRAMEBUFFER_BINDING, out var oldRead);
            gl.BindFramebuffer(GL_READ_FRAMEBUFFER, _fbo);
            gl.BlitFramebuffer(0, 0, _pixelSize.Width, _pixelSize.Height, 0, 0, _pixelSize.Width, _pixelSize.Height,
                GL_COLOR_BUFFER_BIT, GL_LINEAR);
            gl.BindFramebuffer(GL_READ_FRAMEBUFFER, oldRead);
        }
    }
}
