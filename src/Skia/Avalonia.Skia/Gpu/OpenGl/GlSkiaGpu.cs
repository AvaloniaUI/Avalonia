using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Avalonia.Logging;
using Avalonia.OpenGL;
using Avalonia.OpenGL.Surfaces;
using Avalonia.Platform;
using Avalonia.Platform.Surfaces;
using Avalonia.NSkia;
using Avalonia.NSkia.Gpu.Ganesh;
using static Avalonia.OpenGL.GlConsts;

namespace Avalonia.Skia
{
    internal class GlSkiaGpu : ISkiaGpu, IOpenGlTextureSharingRenderInterfaceContextFeature
    {
        private readonly GrDirectContext _grContext;
        private readonly IGlContext _glContext;
        public GrDirectContext GrContext => _grContext;
        public IGlContext GlContext => _glContext;
        private readonly List<Action> _postDisposeCallbacks = new();
        private bool? _canCreateSurfaces;
        private GlSkiaSharpGpuInterop? _skiaSharpInterop;
        private GlSkiaTextureInterop? _textureInterop;
        private readonly IExternalObjectsRenderInterfaceContextFeature? _externalObjectsFeature;

        public GlSkiaGpu(IGlContext context, long? maxResourceBytes, bool? useStencilBuffers)
        {
            _glContext = context;
            using (_glContext.EnsureCurrent())
            {
                // Only WebGL has a native interface.
                var native = context.TryGetFeature<IGlSkiaSpecificOptionsFeature>() is
                    { UseNativeSkiaGrGlInterface: true } && OperatingSystem.IsBrowser();
                using var iface = (native
                                      ? GrGLInterfaces.MakeWebGL()
                                      : GrGLInterface.Create(proc => context.GlInterface.GetProcAddress(proc)))
                                  ?? throw new InvalidOperationException("Unable to create a Skia GL interface");
                using var options = new GrContextOptions
                {
                    AvoidStencilBuffers = SkiaOptions.ShouldAvoidStencilBuffers(useStencilBuffers)
                };
                _grContext = GrDirectContexts.MakeGL(iface, options)
                             ?? throw new InvalidOperationException("Unable to create a Skia GL context");
                if (maxResourceBytes.HasValue)
                    _grContext.ResourceCacheLimit = (nuint)maxResourceBytes.Value;

                context.TryGetFeature<IGlContextExternalObjectsFeature>(out var externalObjects);
                _externalObjectsFeature = new GlSkiaExternalObjectsFeature(this, externalObjects);
            }
        }

        private class SurfaceWrapper : IGlPlatformSurface
        {
            private readonly IPlatformRenderSurface _surface;

            public SurfaceWrapper(IPlatformRenderSurface surface)
            {
                _surface = surface;
            }

            public bool IsReady => _surface.IsReady;

            public IGlPlatformSurfaceRenderTarget CreateGlRenderTarget(IGlContext context)
            {
                var feature = context.TryGetFeature<IGlPlatformSurfaceRenderTargetFactory>()!;
                return feature.CreateRenderTarget(context, _surface);
            }
        }

        public INSkiaGpuRenderTarget? TryCreateRenderTarget(IEnumerable<IPlatformRenderSurface> surfaces)
        {
            var customRenderTargetFactory = _glContext.TryGetFeature<IGlPlatformSurfaceRenderTargetFactory>();
            foreach (var surface in surfaces)
            {
                if (customRenderTargetFactory?.CanRenderToSurface(_glContext, surface) == true)
                {
                    return new GlRenderTarget(_grContext, _glContext, new SurfaceWrapper(surface));
                }
                if (surface is IGlPlatformSurface glSurface)
                {
                    return new GlRenderTarget(_grContext, _glContext, glSurface);
                }
            }

            return null;
        }

        public bool IsReadyToCreateRenderTarget(IEnumerable<IPlatformRenderSurface> surfaces)
        {
            var customRenderTargetFactory = _glContext.TryGetFeature<IGlPlatformSurfaceRenderTargetFactory>();
            foreach (var surface in surfaces)
            {
                if (customRenderTargetFactory?.CanRenderToSurface(_glContext, surface) == true
                    || surface is IGlPlatformSurface)
                {
                    return surface.IsReady;
                }
            }

            return false;
        }

        public INSkiaSurface? TryCreateSurface(PixelSize size, INSkiaGpuRenderSession? session)
        {
            // Only windows platform needs our FBO trickery
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                return null;

            // Blit feature requires glBlitFramebuffer
            if (!_glContext.GlInterface.IsBlitFramebufferAvailable)
                return null;
            
            size = new PixelSize(Math.Max(size.Width, 1), Math.Max(size.Height, 1));
            if (_canCreateSurfaces == false)
                return null;
            try
            {
                var surface = new FboSkiaSurface(this, _grContext, _glContext, size, 
                    session?.SurfaceOrigin ?? GrSurfaceOrigin.TopLeft);
                _canCreateSurfaces = true;
                return surface;
            }
            catch (Exception)
            {
                Logger.TryGet(LogEventLevel.Error, "OpenGL")
                    ?.Log(this, "Unable to create a Skia-compatible FBO manually");
                _canCreateSurfaces ??= false;
                return null;
            }
        }

        public bool CanCreateSharedContext => _glContext.CanCreateSharedContext;

        public IGlContext? CreateSharedContext(IEnumerable<GlVersion>? preferredVersions = null) =>
            _glContext.CreateSharedContext(preferredVersions);

        public ICompositionImportableOpenGlSharedTexture CreateSharedTextureForComposition(IGlContext context, PixelSize size)
        {
            if (!context.IsSharedWith(_glContext))
                throw new InvalidOperationException("Contexts do not belong to the same share group");
            
            using (context.EnsureCurrent())
            {
                var gl = context.GlInterface;
                gl.GetIntegerv(GL_TEXTURE_BINDING_2D, out int oldTexture);
                var tex = gl.GenTexture();

                var format = context.Version.Type == GlProfileType.OpenGLES && context.Version.Major == 2
                    ? GL_RGBA
                    : GL_RGBA8;
                
                gl.BindTexture(GL_TEXTURE_2D, tex);
                gl.TexImage2D(GL_TEXTURE_2D, 0,
                    format, size.Width, size.Height,
                    0, GL_RGBA, GL_UNSIGNED_BYTE, IntPtr.Zero);

                gl.TexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_NEAREST);
                gl.TexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_NEAREST);
                gl.BindTexture(GL_TEXTURE_2D, oldTexture);
                
                return new GlSkiaSharedTextureForComposition(context, tex, format, size);
            }
        }

        public void Dispose()
        {
            if (_glContext.IsLost)
            {
                _skiaSharpInterop?.Abandon();
                _textureInterop?.Abandon();
                _grContext.AbandonContext();
            }
            else
            {
                _skiaSharpInterop?.Dispose();
                _textureInterop?.Dispose();
                _grContext.ReleaseResourcesAndAbandonContext();
            }
            _grContext.Dispose();
            
            lock(_postDisposeCallbacks)
                foreach (var cb in _postDisposeCallbacks)
                    cb();
        }

        public bool IsLost => _glContext.IsLost;
        public IDisposable EnsureCurrent() => _glContext.EnsureCurrent();
        public IPlatformGraphicsContext? PlatformGraphicsContext => _glContext;
        public SkiaSharpGpuInterop? SkiaSharpInterop => _skiaSharpInterop ??= new GlSkiaSharpGpuInterop(_glContext);
        public SkiaTextureInterop? TextureInterop => _textureInterop ??= new GlSkiaTextureInterop();
        public IScopedResource<GrDirectContext> TryGetGrContext() =>
            ScopedResource<GrDirectContext>.Create(GrContext, EnsureCurrent().Dispose);

        public object? TryGetFeature(Type featureType)
        {
            if (featureType == typeof(IOpenGlTextureSharingRenderInterfaceContextFeature))
                return this;
            if (featureType == typeof(IExternalObjectsRenderInterfaceContextFeature))
                return _externalObjectsFeature;
            if (featureType == typeof(IExternalObjectsHandleWrapRenderInterfaceContextFeature))
                return _glContext.TryGetFeature(featureType);
            return null;
        }
        
        public void AddPostDispose(Action dispose)
        {
            lock (_postDisposeCallbacks)
                _postDisposeCallbacks.Add(dispose);
        }
    }
}
