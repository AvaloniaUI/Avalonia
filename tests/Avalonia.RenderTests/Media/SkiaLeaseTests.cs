#if AVALONIA_SKIA
using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.NSkia;
using SkiaSharp;
using Xunit;

namespace Avalonia.Skia.RenderTests;

public class SkiaLeaseTests() : TestBase(@"Media\SkiaLease")
{
    [Fact]
    public async Task SkiaSharp_Lease_Draws_With_Transform_And_Clip()
    {
        await RenderToFile(CreateTarget(new SkiaSharpDraw()));
        CompareImages();
    }

    [Fact]
    public async Task NSkia_Lease_Draws_With_Transform_And_Clip()
    {
        await RenderToFile(CreateTarget(new NSkiaDraw()));
        CompareImages();
    }

    [Fact]
    public async Task SkiaSharp_Lease_Draws_Between_Drawing_Context_Calls()
    {
        var target = new Decorator
        {
            Width = 100,
            Height = 100,
            Child = new LeaseControl(new SkiaSharpDraw(), drawAround: true)
        };

        await RenderToFile(target);
        CompareImages();
    }

    private static Control CreateTarget(ICustomDraw draw) =>
        new Border
        {
            Width = 200,
            Height = 200,
            Background = Brushes.White,
            Padding = new Thickness(20),
            Child = new Border
            {
                ClipToBounds = true,
                RenderTransform = new RotateTransform(15),
                Child = new LeaseControl(draw, drawAround: false)
            }
        };

    private interface ICustomDraw
    {
        void Draw(ImmediateDrawingContext context, Rect bounds);
    }

    private sealed class SkiaSharpDraw : ICustomDraw
    {
        public void Draw(ImmediateDrawingContext context, Rect bounds)
        {
            var feature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>()
                          ?? throw new InvalidOperationException("No SkiaSharp lease");
            using var lease = feature.Lease();
            using var paint = new SKPaint { Color = SKColors.Red, IsAntialias = false };
            lease.SkCanvas.DrawRect(SKRect.Create(-20, -20, (float)bounds.Width, (float)bounds.Height / 2), paint);
            paint.Color = SKColors.Blue;
            lease.SkCanvas.DrawCircle((float)bounds.Width / 2, (float)bounds.Height * 3 / 4, 30, paint);
        }
    }

    private sealed class NSkiaDraw : ICustomDraw
    {
        public void Draw(ImmediateDrawingContext context, Rect bounds)
        {
            var feature = context.TryGetFeature<INSkiaApiLeaseFeature>()
                          ?? throw new InvalidOperationException("No NSkia lease");
            using var lease = feature.Lease();
            using var paint = new SkPaint { Color = SkColors.Red, AntiAlias = false };
            lease.SkCanvas.DrawRect(SkRect.MakeXYWH(-20, -20, (float)bounds.Width, (float)bounds.Height / 2),
                paint);
            paint.Color = SkColors.Blue;
            lease.SkCanvas.DrawCircle((float)bounds.Width / 2, (float)bounds.Height * 3 / 4, 30, paint);
        }
    }

    private sealed class LeaseControl(ICustomDraw draw, bool drawAround) : Control
    {
        public override void Render(DrawingContext context)
        {
            var bounds = new Rect(Bounds.Size);

            if (drawAround)
                context.FillRectangle(Brushes.Green, bounds);

            context.Custom(new DrawOperation(draw, bounds));

            if (drawAround)
                context.FillRectangle(Brushes.Yellow, new Rect(0, 60, 100, 20));
        }
    }

    private sealed class DrawOperation(ICustomDraw draw, Rect bounds) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;

        public bool HitTest(Point p) => false;

        public bool Equals(ICustomDrawOperation? other) => false;

        public void Render(ImmediateDrawingContext context) => draw.Draw(context, bounds);

        public void Dispose()
        {
        }
    }
}
#endif
