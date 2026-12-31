using Avalonia.Metal;
using Avalonia.NSkia;
using Avalonia.NSkia.Gpu.Ganesh;
using SkiaSharp;

namespace Avalonia.Skia.Metal
{
    internal sealed class MetalSkiaSharpGpuInterop : SkiaSharpGpuInterop
    {
        private readonly IMetalDevice _device;

        public MetalSkiaSharpGpuInterop(IMetalDevice device)
        {
            _device = device;
        }

        protected override GRContext? CreateContext() =>
            GRContext.CreateMetal(new GRMtlBackendContext
            {
                DeviceHandle = _device.Device, QueueHandle = _device.CommandQueue
            });

        protected override GRBackendTexture? WrapTexture(GrBackendTexture texture, PixelSize size)
        {
            using var info = new GrMtlTextureInfo();

            if (!GrBackendTextures.GetMtlTextureInfo(texture, info))
                return null;

            return new GRBackendTexture(size.Width, size.Height, false, new GRMtlTextureInfo(info.Texture));
        }
    }
}
