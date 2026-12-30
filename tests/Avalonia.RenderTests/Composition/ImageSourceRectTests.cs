#if AVALONIA_SKIA
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.UnitTests;
using SkiaSharp;
using Xunit;

namespace Avalonia.Skia.RenderTests;

public class ImageSourceRectTests : TestBase
{
    public ImageSourceRectTests() : base("Composition/ImageSourceRect") { }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Multiple_Writes_Repaint_The_Source_Without_Replacing_The_Draw_List(bool cached, bool pause)
    {
        using var bitmap = new WriteableBitmap(new PixelSize(80, 40), new Vector(96, 96),
            PixelFormat.Bgra8888, AlphaFormat.Premul);
        var image = new Image { Source = bitmap, Width = 80, Height = 40, Stretch = Stretch.Fill };
        if (cached)
            image.CacheMode = new BitmapCache();
        Canvas.SetLeft(image, 10);
        Canvas.SetTop(image, 20);
        using var fixture = new FramebufferCompositionFixture(200, 120) { Canvas = { Children = { image } } };
        fixture.Retained(true);
        fixture.Frame();
        fixture.Frame();
        var original = image.CompositionVisual!.DrawList;
        Assert.NotNull(original);
        var events = new CompositorTestServices.DebugEvents();
        fixture.Renderer.CompositionTarget.Server.DebugEvents = events;

        if (pause)
            fixture.Renderer.Stop();
        foreach (var x in new[] { 20, 32 })
        {
            using (var fb = bitmap.Lock())
            using (var surface = SKSurface.Create(new SKImageInfo(80, 40, SKColorType.Bgra8888,
                       SKAlphaType.Premul), fb.Address, fb.RowBytes))
            using (var paint = new SKPaint { Color = SKColors.Red })
                surface.Canvas.DrawRect(x, 10, 4, 4, paint);
            image.InvalidateSourceRect(new PixelRect(x, 10, 4, 4));
            if (pause)
                fixture.Frame();
        }
        if (pause)
            fixture.Renderer.Start();
        fixture.Frame();
        Assert.Equal(SKColors.Red, fixture.Px(32, 32));
        Assert.Equal(SKColors.Red, fixture.Px(44, 32));
        Assert.Equal(0, fixture.Px(38, 32).Alpha);
        if (!pause)
            Assert.Same(original, image.CompositionVisual.DrawList);
        if (!cached)
            Assert.Equal(new Rect(29, 29, 18, 6), Assert.Single(events.Rects));
    }

    [Theory]
    [InlineData("scale")]
    [InlineData("rotate")]
    [InlineData("fractional")]
    [InlineData("stretch")]
    [InlineData("filter")]
    public void Unsafe_Mappings_Request_A_Full_Repaint(string kind)
    {
        using var bitmap = new WriteableBitmap(new PixelSize(80, 40), new Vector(96, 96),
            PixelFormat.Bgra8888, AlphaFormat.Premul);
        var image = new Image { Source = bitmap, Width = 80, Height = 40, Stretch = Stretch.Fill };
        using var fixture = new FramebufferCompositionFixture(200, 120) { Canvas = { Children = { image } } };
        switch (kind)
        {
            case "scale": image.RenderTransform = new ScaleTransform(.975, .975); break;
            case "rotate": fixture.Canvas.RenderTransform = new RotateTransform(7); break;
            case "fractional": image.RenderTransform = new TranslateTransform(.5, 0); break;
            case "stretch": image.Width = 160; break;
            case "filter": RenderOptions.SetBitmapInterpolationMode(fixture.Canvas, BitmapInterpolationMode.HighQuality); break;
        }
        fixture.Retained(true);
        fixture.Frame();
        fixture.Frame();
        var original = image.CompositionVisual!.DrawList;
        Assert.NotNull(original);
        image.InvalidateSourceRect(new PixelRect(20, 10, 4, 4));
        fixture.Frame();
        Assert.NotSame(original, image.CompositionVisual.DrawList);
    }

    [Fact]
    public void A_Full_Invalidation_Takes_Precedence_Over_An_Earlier_Pixel_Update()
    {
        using var bitmap = new WriteableBitmap(new PixelSize(80, 40), new Vector(96, 96),
            PixelFormat.Bgra8888, AlphaFormat.Premul);
        var image = new Image { Source = bitmap, Width = 80, Height = 40 };
        using var fixture = new FramebufferCompositionFixture(80, 40) { Canvas = { Children = { image } } };
        fixture.Retained(true);
        fixture.Frame();
        fixture.Frame();
        using (var fb = bitmap.Lock())
        using (var surface = SKSurface.Create(new SKImageInfo(80, 40, SKColorType.Bgra8888,
                   SKAlphaType.Premul), fb.Address, fb.RowBytes))
            surface.Canvas.Clear(SKColors.Green);
        image.InvalidateSourceRect(new PixelRect(12, 12, 8, 8));
        image.InvalidateVisual();
        fixture.Frame();
        Assert.Equal(SKColors.Green, fixture.Px(79, 39));
    }
}
#endif
