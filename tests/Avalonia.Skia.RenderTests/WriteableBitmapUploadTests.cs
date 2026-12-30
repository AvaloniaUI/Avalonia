using Avalonia.OpenGL;
using Avalonia.Platform;
using SkiaSharp;
using Xunit;

namespace Avalonia.Skia.RenderTests;

public class WriteableBitmapUploadTests
{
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
