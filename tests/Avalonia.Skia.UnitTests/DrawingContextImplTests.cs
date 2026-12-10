using Avalonia.Media;
using Avalonia.Skia.Helpers;
using Avalonia.NSkia;
using Xunit;

namespace Avalonia.Skia.UnitTests
{
    public class DrawingContextImplTests
    {
        [Fact]
        public void DrawLine_With_Zero_Thickness_Pen_Does_Not_Throw()
        {
            var target = CreateTarget();
            target.DrawLine(new Pen(Brushes.Black, 0), new Point(0, 0), new Point(10, 10));
        }

        [Fact]
        public void DrawRectangle_With_Zero_Thickness_Pen_Does_Not_Throw()
        {
            var target = CreateTarget();
            target.DrawRectangle(Brushes.Black, new Pen(Brushes.Black, 0), new RoundedRect(new Rect(0, 0, 100, 100), new CornerRadius(4)));
        }

        public static TheoryData<RoundedRect> RoundedClips => new()
        {
            new RoundedRect(new Rect(10.5, 7.25, 60, 40)),
            new RoundedRect(new Rect(10.5, 7.25, 60, 40), new CornerRadius(8)),
            new RoundedRect(new Rect(10.5, 7.25, 60, 40), new CornerRadius(3, 6, 9, 12)),
            new RoundedRect(new Rect(10.5, 7.25, 60, 40), new Vector(12, 4)),
            new RoundedRect(new Rect(10.5, 7.25, 60, 40),
                new Vector(2, 5), new Vector(7, 3), new Vector(11, 8), new Vector(4, 10)),
            new RoundedRect(new Rect(10.5, 7.25, 40, 30), new Vector(60, 60)),
            new RoundedRect(new Rect(10.5, 7.25, 0, 30), new CornerRadius(5))
        };

        [Theory]
        [MemberData(nameof(RoundedClips))]
        public void PushClip_RoundedRect_Clips_Like_The_Radii_Array_Reference(RoundedRect clip)
        {
            using var actual = CreateBitmap();
            using (var canvas = new SkCanvas(actual))
            {
                var target = (DrawingContextImpl)DrawingContextHelper.WrapSkiaCanvas(canvas, new Vector(96, 96));
                target.PushClip(clip);
                target.DrawRectangle(Brushes.Black, null, new RoundedRect(new Rect(0, 0, 100, 100)));
                target.PopClip();
            }

            using var expected = CreateBitmap();
            using (var canvas = new SkCanvas(expected))
            using (var paint = new SkPaint { Color = SkColors.Black })
            {
                var roundRect = default(SkRRect);
                roundRect.SetRectRadii(
                    new SkRect
                    {
                        Left = (float)clip.Rect.Left, Top = (float)clip.Rect.Top,
                        Right = (float)clip.Rect.Right, Bottom = (float)clip.Rect.Bottom
                    },
                    new[]
                    {
                        new SkPoint { X = (float)clip.RadiiTopLeft.X, Y = (float)clip.RadiiTopLeft.Y },
                        new SkPoint { X = (float)clip.RadiiTopRight.X, Y = (float)clip.RadiiTopRight.Y },
                        new SkPoint { X = (float)clip.RadiiBottomRight.X, Y = (float)clip.RadiiBottomRight.Y },
                        new SkPoint { X = (float)clip.RadiiBottomLeft.X, Y = (float)clip.RadiiBottomLeft.Y },
                    });
                canvas.ClipRRect(roundRect, doAntiAlias: true);
                canvas.DrawRect(new SkRect { Left = 0, Top = 0, Right = 100, Bottom = 100 }, paint);
            }

            // The clip must cut something, or the comparison proves nothing.
            Assert.Contains(Bytes(actual), b => b == 0);
            Assert.Equal(Bytes(expected), Bytes(actual));
        }

        private static DrawingContextImpl CreateTarget()
        {
            var canvas = new SkCanvas(CreateBitmap());
            return (DrawingContextImpl)DrawingContextHelper.WrapSkiaCanvas(canvas, new Vector(96, 96));
        }

        private static SkBitmap CreateBitmap()
        {
            var bitmap = new SkBitmap();
            Assert.True(bitmap.TryAllocN32Pixels(100, 100));
            return bitmap;
        }

        private static byte[] Bytes(SkBitmap bitmap)
        {
            Assert.True(bitmap.PeekPixels(out var pixmap));
            return pixmap.GetPixelBytes().ToArray();
        }
    }
}
