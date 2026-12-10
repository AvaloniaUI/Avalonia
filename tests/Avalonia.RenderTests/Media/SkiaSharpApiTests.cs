#if AVALONIA_SKIA
using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.OpenGL;
using Avalonia.Skia.Helpers;
using SkiaSharp;
using Xunit;

namespace Avalonia.Skia.RenderTests;

public class SkiaSharpApiTests() : TestBase(@"Media\SkiaSharpApi")
{
    [Fact]
    public async Task RenderAsync_Draws_Visual_Into_Raster_SKCanvas()
    {
        using var surface = SKSurface.Create(new SKImageInfo(40, 40, SKColorType.Rgba8888, SKAlphaType.Premul))!;

        await RenderVisual(surface);

        AssertVisualPixels(surface);
    }

    [Fact]
    public async Task RenderAsync_Draws_Clip_Rect_At_Canvas_Origin()
    {
        using var surface = SKSurface.Create(new SKImageInfo(40, 40, SKColorType.Rgba8888, SKAlphaType.Premul))!;
        surface.Canvas.Clear(SKColors.White);

        await DrawingContextHelper.RenderAsync(surface.Canvas, CreateVisual(), new Rect(20, 0, 20, 40),
            SkiaPlatform.DefaultDpi);

        using var bitmap = ReadPixels(surface);
        Assert.Equal(SKColors.Red, bitmap.GetPixel(10, 20));
        Assert.Equal(SKColors.White, bitmap.GetPixel(30, 20));
    }

    [Fact]
    public async Task RenderAsync_Draws_Visual_Into_Gl_SKCanvas()
    {
        Assert.SkipUnless(MesaSoftwareRenderer.GlEnabled, "Mesa GL is not available");

        using var gl = (IGlContext)MesaSoftwareRenderer.Gl.CreateContext();
        using (gl.EnsureCurrent())
        {
            using var grContext = CreateGrContext(gl);
            using var surface = SKSurface.Create(grContext, false,
                new SKImageInfo(40, 40, SKColorType.Rgba8888, SKAlphaType.Premul))!;

            await RenderVisual(surface);
            surface.Flush(true);

            AssertVisualPixels(surface);
        }
    }

    [Fact]
    public void SaveImage_Encodes_Raster_SKImage()
    {
        using var surface = SKSurface.Create(new SKImageInfo(10, 10, SKColorType.Rgba8888, SKAlphaType.Premul))!;
        surface.Canvas.Clear(SKColors.Red);
        using var image = surface.Snapshot();

        AssertSavedImageIsRed(image);
    }

    [Fact]
    public void SaveImage_Encodes_Gl_SKImage()
    {
        Assert.SkipUnless(MesaSoftwareRenderer.GlEnabled, "Mesa GL is not available");

        using var gl = (IGlContext)MesaSoftwareRenderer.Gl.CreateContext();
        using (gl.EnsureCurrent())
        {
            using var grContext = CreateGrContext(gl);
            using var surface = SKSurface.Create(grContext, false,
                new SKImageInfo(10, 10, SKColorType.Rgba8888, SKAlphaType.Premul))!;
            surface.Canvas.Clear(SKColors.Red);
            using var image = surface.Snapshot();
            Assert.True(image.IsTextureBacked);

            AssertSavedImageIsRed(image);
        }
    }

    private static GRContext CreateGrContext(IGlContext gl)
    {
        using var iface = gl.Version.Type == GlProfileType.OpenGL
            ? GRGlInterface.CreateOpenGl(proc => gl.GlInterface.GetProcAddress(proc))
            : GRGlInterface.CreateGles(proc => gl.GlInterface.GetProcAddress(proc));
        return GRContext.CreateGl(iface) ?? throw new InvalidOperationException("Unable to create a GL GRContext");
    }

    // A 40x40 visual, blue on the left and red on the right.
    private static Border CreateVisual()
    {
        var target = new Border
        {
            Width = 40,
            Height = 40,
            Background = Brushes.Red,
            Child = new Border { Width = 20, HorizontalAlignment = HorizontalAlignment.Left, Background = Brushes.Blue }
        };
        target.Measure(Size.Infinity);
        target.Arrange(new Rect(target.DesiredSize));
        return target;
    }

    private static Task RenderVisual(SKSurface surface)
    {
        var target = CreateVisual();
        surface.Canvas.Clear(SKColors.White);
        return DrawingContextHelper.RenderAsync(surface.Canvas, target, target.Bounds, new Vector(192, 192));
    }

    private static SKBitmap ReadPixels(SKSurface surface)
    {
        var bitmap = new SKBitmap(new SKImageInfo(40, 40, SKColorType.Rgba8888, SKAlphaType.Premul));
        Assert.True(surface.ReadPixels(bitmap.Info, bitmap.GetPixels(), bitmap.RowBytes, 0, 0));
        return bitmap;
    }

    private static void AssertVisualPixels(SKSurface surface)
    {
        using var bitmap = ReadPixels(surface);
        Assert.Equal(SKColors.Blue, bitmap.GetPixel(10, 20));
        Assert.Equal(SKColors.Red, bitmap.GetPixel(30, 20));
    }

    private static void AssertSavedImageIsRed(SKImage image)
    {
        using var stream = new MemoryStream();
        ImageSavingHelper.SaveImage(image, stream, PngBitmapEncoderOptions.Default);

        stream.Position = 0;
        using var decoded = SKBitmap.Decode(stream);
        Assert.Equal(10, decoded.Width);
        Assert.Equal(SKColors.Red, decoded.GetPixel(5, 5));
    }
}
#endif
