using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Skia.Helpers;
using SkiaSharp;
using Xunit;

namespace Avalonia.Skia.UnitTests;

public class DrawingContextImplOpacityMaskTests
{
    [Fact]
    public void Opacity_Mask_Below_PushOpacity_Applies_The_Opacity_Once()
    {
        Assert.InRange(DrawBlackOnWhite(opacity: 0.5, maskOpacity: 1), 122, 132);
    }

    [Fact]
    public void Opacity_Mask_Applies_Its_Own_Opacity()
    {
        Assert.InRange(DrawBlackOnWhite(opacity: 1, maskOpacity: 0.5), 122, 132);
    }

    [Fact]
    public void Opacity_Mask_Below_PushOpacity_Applies_Both_Opacities()
    {
        // 25% black over white.
        Assert.InRange(DrawBlackOnWhite(opacity: 0.5, maskOpacity: 0.5), 186, 196);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Opacity_Mask_Replaces_The_Masked_Content_In_Pdf(bool recordFirst)
    {
        // Skia writes DstIn as an erase followed by a masked draw. Content shows through twice if both use the same group.
        var pdf = DrawGradientMaskToPdf(recordFirst);
        var erase = Regex.Match(pdf, @"/S /Alpha\s+/G (\d+) 0 R\s+/TR ");
        var draw = Regex.Match(pdf, @"/S /Alpha\s+/G (\d+) 0 R>>");

        Assert.True(erase.Success);
        Assert.True(draw.Success);
        Assert.NotEqual(erase.Groups[1].Value, draw.Groups[1].Value);
    }

    private static string DrawGradientMaskToPdf(bool recordFirst)
    {
        const int size = 100;
        using var stream = new MemoryStream();
        using (var document = SKDocument.CreatePdf(stream))
        {
            var page = document.BeginPage(size, size);
            if (recordFirst)
            {
                using var recorder = new SKPictureRecorder();
                Draw(recorder.BeginRecording(new SKRect(0, 0, size, size)));
                using var picture = recorder.EndRecording();
                page.DrawPicture(picture);
            }
            else
                Draw(page);

            document.EndPage();
            document.Close();
        }

        return Encoding.Latin1.GetString(stream.ToArray());

        static void Draw(SKCanvas canvas)
        {
            using var ctx = DrawingContextHelper.WrapSkiaCanvas(canvas, new Vector(96, 96));
            var bounds = new Rect(0, 0, size, size);
            var mask = new ImmutableLinearGradientBrush(
                [new ImmutableGradientStop(0, Colors.Black), new ImmutableGradientStop(1, Colors.Transparent)]);

            ctx.PushOpacityMask(mask, bounds);
            ctx.DrawRectangle(Brushes.Black, null, bounds);
            ctx.PopOpacityMask();
        }
    }

    // Draws a black rectangle on white through an opacity and an opacity mask. Returns the red channel.
    private static byte DrawBlackOnWhite(double opacity, double maskOpacity)
    {
        const int size = 16;
        using var bitmap = new SKBitmap(new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var surface = SKSurface.Create(bitmap.Info, bitmap.GetPixels(), bitmap.RowBytes);
        using var ctx = new DrawingContextImpl(
            new DrawingContextImpl.CreateInfo { Surface = surface, Dpi = new Vector(96, 96) });

        surface.Canvas.Clear(SKColors.White);
        var bounds = new Rect(0, 0, size, size);
        ctx.PushOpacity(opacity, bounds);
        ctx.PushOpacityMask(new ImmutableSolidColorBrush(Colors.Black, maskOpacity), bounds);
        ctx.DrawRectangle(Brushes.Black, null, bounds);
        ctx.PopOpacityMask();
        ctx.PopOpacity();
        surface.Canvas.Flush();

        return bitmap.GetPixel(size / 2, size / 2).Red;
    }
}
