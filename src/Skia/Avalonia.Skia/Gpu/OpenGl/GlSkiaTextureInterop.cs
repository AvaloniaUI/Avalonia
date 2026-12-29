using Avalonia.NSkia.Gpu.Ganesh;

namespace Avalonia.Skia;

internal sealed class GlSkiaTextureInterop : SkiaTextureInterop
{
    protected override SkiaTexture? Describe(GrBackendTexture texture, PixelSize size)
    {
        var info = new GrGLTextureInfo();

        return GrBackendTextures.GetGLTextureInfo(texture, ref info)
            ? new SkiaGlTexture(size, info.Target, info.ID, info.Format)
            : null;
    }

    // NSkia caches GL state, which the other renderer changes.
    protected override void OnDrawn(GrDirectContext context, GrBackendTexture backendTexture, SkiaTexture texture)
    {
        context.ResetContext();
        GrBackendTextures.GLTextureParametersModified(backendTexture);
    }
}
