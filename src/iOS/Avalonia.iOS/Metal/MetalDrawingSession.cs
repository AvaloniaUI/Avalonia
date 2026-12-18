using System;
using Avalonia.Metal;
using CoreAnimation;
using Metal;

namespace Avalonia.iOS.Metal;

internal class MetalDrawingSession : IMetalPlatformSurfaceRenderingSession
{
    private readonly MetalDevice _device;
    private readonly ICAMetalDrawable _drawable;
    private readonly IMTLTexture _texture;

    public MetalDrawingSession(MetalDevice device, ICAMetalDrawable drawable, PixelSize size, double scaling)
    {
        _device = device;
        _drawable = drawable;
        Size = size;
        Scaling = scaling;
        _texture = _drawable.Texture;
        Texture = _texture.Handle;
    }

    public void Dispose()
    {
        try
        {
            using var buffer = _device.Queue.CommandBuffer()!;
            buffer.PresentDrawable(_drawable);
            buffer.Commit();
        }
        finally
        {
            // Release now: on the finalizer thread the drawable autoreleases its layer into a pool that never drains.
            _texture.Dispose();
            _drawable.Dispose();
        }
    }

    public IntPtr Texture { get; }
    public PixelSize Size { get; }

    public double Scaling { get; }

    public bool IsYFlipped => false;
}
