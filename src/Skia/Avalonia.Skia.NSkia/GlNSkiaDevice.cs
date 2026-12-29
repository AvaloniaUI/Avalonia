using System;
using Avalonia.NSkia.Gpu;
using Avalonia.NSkia.Gpu.Ganesh;
using Avalonia.OpenGL;

namespace Avalonia.Skia;

internal sealed class GlNSkiaDevice : NSkiaDevice
{
    public GlNSkiaDevice(IGlContext context)
    {
        // Only WebGL has a native interface.
        using var iface = OperatingSystem.IsBrowser()
            ? GrGLInterfaces.MakeWebGL()
            : GrGLInterface.Create(proc => context.GlInterface.GetProcAddress(proc));

        if (iface != null)
            GrContext = GrDirectContexts.MakeGL(iface);
    }

    public override GrBackendTexture? Wrap(SkiaTexture texture) =>
        texture is SkiaGlTexture gl
            ? GrBackendTextures.MakeGL(gl.Size.Width, gl.Size.Height, Mipmapped.No,
                new GrGLTextureInfo { Target = gl.Target, ID = gl.Id, Format = gl.Format })
            : null;

    // NSkia caches GL state, which Avalonia changes.
    public override void OnDrawing() => GrContext!.ResetContext();
}
