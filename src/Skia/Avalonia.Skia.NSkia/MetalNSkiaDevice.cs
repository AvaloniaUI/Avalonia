using Avalonia.Metal;
using Avalonia.NSkia.Gpu;
using Avalonia.NSkia.Gpu.Ganesh;

namespace Avalonia.Skia;

internal sealed class MetalNSkiaDevice : NSkiaDevice
{
    public MetalNSkiaDevice(IMetalDevice device) =>
        GrContext = GrDirectContexts.MakeMetal(device.Device, device.CommandQueue);

    public override GrBackendTexture? Wrap(SkiaTexture texture) =>
        texture is SkiaMetalTexture metal
            ? GrBackendTextures.MakeMtl(metal.Size.Width, metal.Size.Height, Mipmapped.No, metal.Handle)
            : null;
}
