using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Skia.Helpers;
using SkiaSharp;
using Xunit;

namespace Avalonia.Skia.UnitTests
{
    public class RenderOptionsNestingTests
    {
        [Fact]
        public void Nested_PushRenderOptions_Should_Override_Outer_Values()
        {
            using var bitmap = new SKBitmap(10, 10);
            using var canvas = new SKCanvas(bitmap);
            using var target = CreateTarget(canvas);

            target.PushRenderOptions(new RenderOptions
            {
                BitmapInterpolationMode = BitmapInterpolationMode.HighQuality,
                EdgeMode = EdgeMode.Antialias
            });
            target.PushRenderOptions(new RenderOptions
            {
                BitmapInterpolationMode = BitmapInterpolationMode.None,
                EdgeMode = EdgeMode.Aliased
            });

            Assert.Equal(BitmapInterpolationMode.None, target.RenderOptions.BitmapInterpolationMode);
            Assert.Equal(EdgeMode.Aliased, target.RenderOptions.EdgeMode);

            target.PopRenderOptions();

            Assert.Equal(BitmapInterpolationMode.HighQuality, target.RenderOptions.BitmapInterpolationMode);
            Assert.Equal(EdgeMode.Antialias, target.RenderOptions.EdgeMode);
        }

        [Fact]
        public void Nested_PushRenderOptions_Should_Inherit_Unspecified_Values()
        {
            using var bitmap = new SKBitmap(10, 10);
            using var canvas = new SKCanvas(bitmap);
            using var target = CreateTarget(canvas);

            target.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.None });
            target.PushRenderOptions(new RenderOptions { EdgeMode = EdgeMode.Aliased });

            Assert.Equal(BitmapInterpolationMode.None, target.RenderOptions.BitmapInterpolationMode);
            Assert.Equal(EdgeMode.Aliased, target.RenderOptions.EdgeMode);
        }

        [Fact]
        public void Nested_PushTextOptions_Should_Override_Outer_Values()
        {
            using var bitmap = new SKBitmap(10, 10);
            using var canvas = new SKCanvas(bitmap);
            using var target = CreateTarget(canvas);

            target.PushTextOptions(new TextOptions { TextRenderingMode = TextRenderingMode.Antialias });
            target.PushTextOptions(new TextOptions { TextRenderingMode = TextRenderingMode.Alias });

            Assert.Equal(TextRenderingMode.Alias, target.TextOptions.TextRenderingMode);
        }

        private static DrawingContextImpl CreateTarget(SKCanvas canvas) =>
            (DrawingContextImpl)DrawingContextHelper.WrapSkiaCanvas(canvas, new Vector(96, 96));
    }
}
