using System;
using System.Runtime.InteropServices;
using Avalonia.Media;
using Avalonia.Metal;
using Avalonia.Platform;
using Avalonia.Skia.Metal;
using Avalonia.NSkia;
using Avalonia.NSkia.Gpu.Ganesh;
using SkiaSharp;
using Xunit;

namespace Avalonia.Skia.UnitTests;

public class SkiaSharpLeaseTests
{
    [Fact]
    public void Raster_Lease_Draws_Into_The_Target()
    {
        AssertLeaseDraws(null, null, null);
    }

    [Fact]
    public void Metal_Lease_Draws_Into_The_Target_Through_A_Shared_Texture()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "Metal is only available on macOS");

        using var device = new TestMetalDevice();
        using var gpu = new SkiaMetalGpu(device, null);

        AssertLeaseDraws(gpu, gpu.GrContext, GRBackend.Metal);
    }

    private static void AssertLeaseDraws(ISkiaGpu? gpu, GrDirectContext? grContext, GRBackend? expectedBackend)
    {
        using var target = new SurfaceRenderTarget(new SurfaceRenderTarget.CreateInfo
        {
            Width = 20,
            Height = 20,
            Dpi = new Vector(96, 96),
            GrContext = grContext,
            Gpu = gpu
        });

        using (var context = target.CreateDrawingContext())
        {
            context.Clear(Colors.Blue);

            var feature = Assert.IsAssignableFrom<ISkiaSharpApiLeaseFeature>(
                context.GetFeature(typeof(ISkiaSharpApiLeaseFeature)));

            using var lease = feature.Lease();
            Assert.Equal(expectedBackend, lease.GrContext?.Backend);

            using var paint = new SKPaint { Color = SKColors.Red };
            lease.SkCanvas.DrawRect(SKRect.Create(0, 0, 10, 20), paint);
        }

        using var image = target.SnapshotImage();
        using var bitmap = new SkBitmap();
        Assert.True(bitmap.TryAllocPixels(new SkImageInfo(20, 20, SkColorType.RGBA_8888, SkAlphaType.Premul)));
        Assert.True(bitmap.PeekPixels(out var pixmap));
        Assert.True(image.ReadPixels(grContext, pixmap, 0, 0));

        Assert.Equal(SkColors.Red, bitmap.GetColor(5, 10));
        Assert.Equal(SkColors.Blue, bitmap.GetColor(15, 10));
    }

    private sealed class TestMetalDevice : IMetalDevice
    {
        private const string ObjC = "/usr/lib/libobjc.dylib";

        public TestMetalDevice()
        {
            Device = MTLCreateSystemDefaultDevice();
            Assert.NotEqual(IntPtr.Zero, Device);
            CommandQueue = objc_msgSend(Device, sel_registerName("newCommandQueue"));
        }

        public IntPtr Device { get; }

        public IntPtr CommandQueue { get; }

        public bool IsLost => false;

        public IDisposable EnsureCurrent() => new Scope();

        public object? TryGetFeature(Type featureType) => null;

        public void Dispose()
        {
            var release = sel_registerName("release");
            objc_msgSend(CommandQueue, release);
            objc_msgSend(Device, release);
        }

        [DllImport("/System/Library/Frameworks/Metal.framework/Metal")]
        private static extern IntPtr MTLCreateSystemDefaultDevice();

        [DllImport(ObjC)]
        private static extern IntPtr sel_registerName(string name);

        [DllImport(ObjC)]
        private static extern IntPtr objc_msgSend(IntPtr receiver, IntPtr selector);

        private sealed class Scope : IDisposable
        {
            public void Dispose()
            {
            }
        }
    }
}
