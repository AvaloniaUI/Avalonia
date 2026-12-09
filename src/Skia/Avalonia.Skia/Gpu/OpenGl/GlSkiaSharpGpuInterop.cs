using Avalonia.OpenGL;
using Avalonia.NSkia.Gpu.Ganesh;
using SkiaSharp;

namespace Avalonia.Skia
{
    internal sealed class GlSkiaSharpGpuInterop : SkiaSharpGpuInterop
    {
        private readonly IGlContext _glContext;

        public GlSkiaSharpGpuInterop(IGlContext glContext)
        {
            _glContext = glContext;
        }

        protected override GRContext? CreateContext()
        {
            var iface = _glContext.TryGetFeature<IGlSkiaSpecificOptionsFeature>() is { UseNativeSkiaGrGlInterface: true }
                ? GRGlInterface.Create()
                : _glContext.Version.Type == GlProfileType.OpenGL
                    ? GRGlInterface.CreateOpenGl(proc => _glContext.GlInterface.GetProcAddress(proc))
                    : GRGlInterface.CreateGles(proc => _glContext.GlInterface.GetProcAddress(proc));

            if (iface == null)
                return null;

            using (iface)
                return GRContext.CreateGl(iface);
        }

        protected override GRBackendTexture? WrapTexture(GrBackendTexture texture, PixelSize size)
        {
            var info = new GrGLTextureInfo();

            if (!GrBackendTextures.GetGLTextureInfo(texture, ref info))
                return null;

            return new GRBackendTexture(size.Width, size.Height, false,
                new GRGlTextureInfo(info.Target, info.ID, info.Format));
        }

        // Both contexts cache GL state, which the other one changes.
        protected override void OnSkiaSharpDrawing(GRContext context) => context.ResetContext();

        protected override void OnSkiaSharpDrawn(GrDirectContext context, GrBackendTexture texture)
        {
            context.ResetContext();
            GrBackendTextures.GLTextureParametersModified(texture);
        }
    }
}
