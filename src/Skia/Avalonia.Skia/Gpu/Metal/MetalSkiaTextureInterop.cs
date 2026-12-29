using Avalonia.NSkia;
using Avalonia.NSkia.Gpu.Ganesh;

namespace Avalonia.Skia.Metal;

internal sealed class MetalSkiaTextureInterop : SkiaTextureInterop
{
    protected override SkiaTexture? Describe(GrBackendTexture texture, PixelSize size)
    {
        using var info = new GrMtlTextureInfo();

        return GrBackendTextures.GetMtlTextureInfo(texture, info) ? new SkiaMetalTexture(size, info.Texture) : null;
    }
}
