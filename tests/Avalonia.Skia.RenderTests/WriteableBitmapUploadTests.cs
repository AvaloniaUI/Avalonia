using Avalonia.OpenGL;
using Avalonia.Platform;
using Avalonia.Skia.Vulkan;
using Avalonia.Vulkan;
using SkiaSharp;
using Xunit;

namespace Avalonia.Skia.RenderTests;

public class WriteableBitmapUploadTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_Small_First_GPU_Draw_Does_Not_Upload_A_Cacheable_Full_Image(bool drawOnCpuFirst)
    {
        if (!MesaSoftwareRenderer.VulkanEnabled)
            return;

        var dpi = new Vector(96, 96);
        var size = new PixelSize(1024, 1024);
        var bounds = new Rect(size.ToSize(1));
        using var bitmap = new WriteableBitmapImpl(size, dpi, PixelFormat.Bgra8888, AlphaFormat.Premul);

        if (drawOnCpuFirst)
        {
            using var raster = SKSurface.Create(new SKImageInfo(size.Width, size.Height));
            using var cpu = new DrawingContextImpl(new DrawingContextImpl.CreateInfo { Surface = raster, Dpi = dpi });
            cpu.DrawBitmap(bitmap, 1, bounds, bounds);
        }

        // A full draw on the first context must not suppress clipping on its replacement.
        for (var i = 0; i < 2; i++)
        {
            var context = (IVulkanPlatformGraphicsContext)MesaSoftwareRenderer.Vulkan.GetSharedContext();
            using var gpu = new VulkanSkiaGpu(context, 32 * 1024 * 1024, false);
            using var current = gpu.EnsureCurrent();
            using var surface = SKSurface.Create(gpu.GrContext, false,
                new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
            using var drawing = new DrawingContextImpl(new DrawingContextImpl.CreateInfo
            {
                Surface = surface, GrContext = gpu.GrContext, Dpi = dpi
            });

            gpu.GrContext.GetResourceCacheUsage(out _, out var before);
            drawing.PushClip(new Rect(12, 18, 32, 32));
            drawing.DrawBitmap(bitmap, 1, bounds, bounds);
            drawing.PopClip();
            surface.Flush();
            gpu.GrContext.GetResourceCacheUsage(out _, out var clipped);
            Assert.True(clipped - before < size.Width * size.Height * 4);

            drawing.DrawBitmap(bitmap, 1, bounds, bounds);
            surface.Flush();
            gpu.GrContext.GetResourceCacheUsage(out _, out var full);
            Assert.True(full - before >= size.Width * size.Height * 4);
        }
    }

    [Fact]
    public void Revisited_Clips_Use_Their_Own_Pixels_And_Observe_Writes_On_Vulkan()
    {
        if (!MesaSoftwareRenderer.VulkanEnabled)
            return;

        var context = (IVulkanPlatformGraphicsContext)MesaSoftwareRenderer.Vulkan.GetSharedContext();
        using var gpu = new VulkanSkiaGpu(context, 3 * 1024 * 1024, false);
        using var current = gpu.EnsureCurrent();
        var size = new PixelSize(1024, 1024);
        var dpi = new Vector(96, 96);
        var bounds = new Rect(0, 0, size.Width, size.Height);
        using var bitmap = new WriteableBitmapImpl(size, dpi, PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var surface = SKSurface.Create(gpu.GrContext, false,
            new SKImageInfo(200, 64, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var drawing = new DrawingContextImpl(new DrawingContextImpl.CreateInfo
        {
            Surface = surface, GrContext = gpu.GrContext, Dpi = dpi
        });

        foreach (var color in new[] { SKColors.Blue, SKColors.Green })
        {
            using (var fb = bitmap.Lock())
            using (var pixels = SKSurface.Create(new SKImageInfo(size.Width, size.Height,
                       SKColorType.Bgra8888, SKAlphaType.Premul), fb.Address, fb.RowBytes))
            {
                if (color == SKColors.Green)
                {
                    // A same-thread draw can repopulate the cache before the write completes.
                    drawing.PushClip(new Rect(16, 20, 32, 32));
                    drawing.DrawBitmap(bitmap, 1, bounds, bounds);
                    drawing.PopClip();
                    surface.Flush();
                }
                pixels.Canvas.Clear(color);
                using var paint = new SKPaint { Color = SKColors.Red };
                pixels.Canvas.DrawRect(128, 0, 128, 200, paint);
            }

            foreach (var x in new[] { 16, 144, 16 })
            {
                drawing.Clear(Media.Colors.Black);
                drawing.PushClip(new Rect(x, 20, 32, 32));
                drawing.DrawBitmap(bitmap, 1, bounds, bounds);
                drawing.PopClip();
                using var snapshot = surface.Snapshot();
                using var actual = SKBitmap.FromImage(snapshot);
                Assert.Equal(x == 16 ? color : SKColors.Red, actual.GetPixel(x, 20));
                Assert.Equal(SKColors.Black, actual.GetPixel(x - 1, 20));
            }
        }
    }

    [Theory]
    [InlineData(77, 53, 0)]
    [InlineData(0, 0, 0)]
    [InlineData(233, 183, 0)]
    [InlineData(77, 53, 1 << 27)]
    public void Clipped_Repaint_Matches_Full_Bitmap_After_Pixel_Changes(int x, int y, int offset)
    {
        if (!MesaSoftwareRenderer.GlEnabled)
            return;

        using var context = (IGlContext)MesaSoftwareRenderer.Gl.CreateContext();
        using var current = context.MakeCurrent();
        using var gpu = new GlSkiaGpu(context, 64 * 1024, false);
        var size = new PixelSize(256, 200);
        var dpi = new Vector(96, 96);
        using var bitmap = new WriteableBitmapImpl(size, dpi, PixelFormat.Bgra8888, AlphaFormat.Premul);
        var bounds = new Rect(0, 0, size.Width, size.Height);
        var clip = new Rect(x, y, 23, 17);
        using var surface = SKSurface.Create(gpu.GrContext, false,
            new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var drawing = new DrawingContextImpl(new DrawingContextImpl.CreateInfo
        {
            Surface = surface, GrContext = gpu.GrContext, Dpi = dpi
        });

        for (var frame = 0; frame < 2; frame++)
        {
            using (var fb = bitmap.Lock())
            using (var pixels = SKSurface.Create(new SKImageInfo(size.Width, size.Height,
                       SKColorType.Bgra8888, SKAlphaType.Premul), fb.Address, fb.RowBytes))
            {
                pixels.Canvas.Clear(frame == 0 ? SKColors.Blue : SKColors.Green);
                using var paint = new SKPaint { Color = SKColors.Red };
                pixels.Canvas.DrawRect(x + 1, y + 2, 11, 7, paint);
            }

            drawing.Clear(Media.Colors.Black);
            drawing.DrawBitmap(bitmap, 1, bounds, bounds);
            using var full = surface.Snapshot();
            using var expected = SKBitmap.FromImage(full);
            drawing.Clear(Media.Colors.Black);
            drawing.PushClip(clip);
            // A large translation can preserve the full bounds but lose precision at the clip edges.
            drawing.Transform = Matrix.CreateTranslation(-offset, 0);
            drawing.DrawBitmap(bitmap, 1, bounds, new Rect(offset, 0, size.Width, size.Height));
            drawing.Transform = Matrix.Identity;
            drawing.PopClip();
            using var cropped = surface.Snapshot();
            using var actual = SKBitmap.FromImage(cropped);
            Assert.Equal(frame == 0 ? SKColors.Blue : SKColors.Green, actual.GetPixel(x, y));
            for (var row = y; row < clip.Bottom; row++)
                for (var col = x; col < clip.Right; col++)
                    Assert.Equal(expected.GetPixel(col, row), actual.GetPixel(col, row));
            Assert.Equal(SKColors.Black, actual.GetPixel(x == 0 ? 23 : x - 1, y));
        }
    }
}
