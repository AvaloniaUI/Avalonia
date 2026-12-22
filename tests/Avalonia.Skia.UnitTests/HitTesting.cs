using System;
using System.Reflection;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.Composition;
using Avalonia.UnitTests;
using SkiaSharp;
using Xunit;

namespace Avalonia.Skia.UnitTests
{
    public class HitTesting
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Hit_Test_Should_Respect_Fill(bool rectangle)
        {
            using (AvaloniaLocator.EnterScope())
            {
                SkiaPlatform.Initialize();

                Shape shape = rectangle ? new Rectangle() : new Ellipse();
                shape.Width = 100;
                shape.Height = 100;
                shape.Fill = Brushes.Red;
                shape.HorizontalAlignment = HorizontalAlignment.Center;
                shape.VerticalAlignment = VerticalAlignment.Center;

                using var services = new CompositorTestServices(new Size(100, 100), 
                    AvaloniaLocator.Current.GetRequiredService<IPlatformRenderInterface>())
                {
                    TopLevel =
                    {
                        Content = shape
                    }
                };

                shape.Measure(new Size(100, 100));
                shape.Arrange(new Rect(0, 0, 100, 100));
                AssertGeometryCanBeShared(shape.RenderedGeometry?.PlatformImpl, new Point(50, 50));

                services.AssertHitTest(10, 10, null, rectangle ? [shape] : []);
                services.AssertHitTest(50, 50, null, shape);
                services.AssertHitTest(101, 50, null, Array.Empty<Visual>());
            }
        }

        [Fact]
        public void Hit_Test_Should_Respect_Stroke()
        {
            using (AvaloniaLocator.EnterScope())
            {
                SkiaPlatform.Initialize();

                using var services = new CompositorTestServices(new Size(100, 100),
                    AvaloniaLocator.Current.GetRequiredService<IPlatformRenderInterface>())
                {
                    TopLevel =
                    {
                        Content = new Ellipse
                        {
                            Width = 100,
                            Height = 100,
                            Stroke = Brushes.Red,
                            StrokeThickness = 5,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center
                        }
                    }
                };
                
                
                services.AssertHitTest(50, 50, null, Array.Empty<Visual>());
                services.AssertHitTest(1, 50, null, (Visual)services.TopLevel.Content);
            }
        }

        [Fact]
        public void Geometry_Hit_Test_Should_Detect_Stroke_Only_Shapes()
        {
            using (AvaloniaLocator.EnterScope())
            {
                SkiaPlatform.Initialize();

                Line? line = null;

                using var services = new CompositorTestServices(new Size(100, 100),
                    AvaloniaLocator.Current.GetRequiredService<IPlatformRenderInterface>())
                {
                    TopLevel =
                    {
                        Content = line = new Line
                        {
                            StartPoint = new Point(0, 0),
                            EndPoint = new Point(100,0),
                            Stroke = Brushes.Red,
                            StrokeThickness = 5,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center
                        }
                    }
                };


                services.AssertHitTest(new RectangleGeometry(new Rect(25, 25, 10, 10)), null);
                services.AssertHitTest(new RectangleGeometry(new Rect(45, 45, 10, 10)), null, new GeometryHitTestResult(line, IntersectionResult.Intersects));
            }
        }

        [Fact]
        public void Geometry_Hit_Test_Border_With_Background_And_Border()
        {
            using (AvaloniaLocator.EnterScope())
            {
                SkiaPlatform.Initialize();

                Border? border = null;

                using var services = new CompositorTestServices(new Size(400, 400),
                    AvaloniaLocator.Current.GetRequiredService<IPlatformRenderInterface>())
                {
                    TopLevel =
                    {
                        Content = border = new Border
                        {
                            Width = 200,
                            Height = 200,
                            Background = Brushes.Red,
                            BorderBrush = Brushes.Black,
                            BorderThickness = new Thickness(10),
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center
                        }
                    }
                };

                // Geometry fully inside the border -> FullyContains
                services.AssertHitTest(new RectangleGeometry(new Rect(100, 100, 50, 50)), null,
                    new GeometryHitTestResult(border, IntersectionResult.FullyContains));

                // Geometry overlapping the border stroke -> Intersects
                services.AssertHitTest(new RectangleGeometry(new Rect(195, 95, 10, 10)), null,
                    new GeometryHitTestResult(border, IntersectionResult.Intersects));

                // Geometry outside -> no hit
                services.AssertHitTest(new RectangleGeometry(new Rect(310, 310, 10, 10)), null);
            }
        }

        [Fact]
        public void Geometry_Hit_Test_Border_With_Background_And_Null_Border()
        {
            using (AvaloniaLocator.EnterScope())
            {
                SkiaPlatform.Initialize();

                Border? border = null;

                using var services = new CompositorTestServices(new Size(400, 400),
                    AvaloniaLocator.Current.GetRequiredService<IPlatformRenderInterface>())
                {
                    TopLevel =
                    {
                        Content = border = new Border
                        {
                            Width = 200,
                            Height = 200,
                            Background = Brushes.Red,
                            BorderBrush = null,
                            BorderThickness = new Thickness(0),
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center
                        }
                    }
                };

                // Geometry fully inside the border -> FullyContains
                services.AssertHitTest(new RectangleGeometry(new Rect(100, 100, 50, 50)), null,
                    new GeometryHitTestResult(border, IntersectionResult.FullyContains));

                // Geometry overlapping the border stroke -> Intersects
                services.AssertHitTest(new RectangleGeometry(new Rect(195, 95, 10, 10)), null,
                    new GeometryHitTestResult(border, IntersectionResult.Intersects));

                // Geometry outside -> no hit
                services.AssertHitTest(new RectangleGeometry(new Rect(310, 310, 10, 10)), null);
            }
        }

        [Fact]
        public void Geometry_Hit_Test_Border_Null_Background_With_BorderBrush()
        {
            using (AvaloniaLocator.EnterScope())
            {
                SkiaPlatform.Initialize();

                Border? border = null;

                using var services = new CompositorTestServices(new Size(400, 400),
                    AvaloniaLocator.Current.GetRequiredService<IPlatformRenderInterface>())
                {
                    TopLevel =
                    {
                        Content = border = new Border
                        {
                            Width = 200,
                            Height = 200,
                            Background = null,
                            BorderBrush = Brushes.Black,
                            BorderThickness = new Thickness(10),
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center
                        }
                    }
                };

                // Geometry fully inside (center) should NOT hit because background is null
                services.AssertHitTest(new RectangleGeometry(new Rect(150, 150, 50, 50)), null);

                // Geometry overlapping the border stroke -> Intersects
                services.AssertHitTest(new RectangleGeometry(new Rect(190, 105, 10, 10)), null,
                    new GeometryHitTestResult(border, IntersectionResult.Intersects));
            }
        }

        [Fact]
        public void Geometry_Hit_Test_Border_Null_Background_And_Null_BorderBrush_NoHit()
        {
            using (AvaloniaLocator.EnterScope())
            {
                SkiaPlatform.Initialize();

                Border? border = null;

                using var services = new CompositorTestServices(new Size(400, 400),
                    AvaloniaLocator.Current.GetRequiredService<IPlatformRenderInterface>())
                {
                    TopLevel =
                    {
                        Content = border = new Border
                        {
                            Width = 200,
                            Height = 200,
                            Background = null,
                            BorderBrush = null,
                            BorderThickness = new Thickness(10),
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center
                        }
                    }
                };

                // No background and no border brush -> no hit for any geometry
                services.AssertHitTest(new RectangleGeometry(new Rect(100, 100, 50, 50)), null);
                services.AssertHitTest(new RectangleGeometry(new Rect(195, 100, 10, 10)), null);
            }
        }

        [Fact]
        public void Geometry_Hit_Test_Line_Intersects_RectangleGeometry()
        {
            using (AvaloniaLocator.EnterScope())
            {
                SkiaPlatform.Initialize();

                Line? line = null;

                using var services = new CompositorTestServices(new Size(100, 100),
                    AvaloniaLocator.Current.GetRequiredService<IPlatformRenderInterface>())
                {
                    TopLevel =
                    {
                        Content = line = new Line
                        {
                            StartPoint = new Point(0, 0),
                            EndPoint = new Point(100, 100),
                            Stroke = Brushes.Red,
                            StrokeThickness = 5,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center
                        }
                    }
                };

                // Rectangle away from the line -> no hit
                services.AssertHitTest(new RectangleGeometry(new Rect(0, 80, 10, 10)), null);

                // Rectangle overlapping the diagonal line -> Intersects
                services.AssertHitTest(new RectangleGeometry(new Rect(45, 45, 10, 10)), null,
                    new GeometryHitTestResult(line, IntersectionResult.Intersects));
            }
        }

        [Fact]
        public void Geometry_Hit_Test_Should_Combine_Nested_Transforms_And_Clips()
        {
            using (AvaloniaLocator.EnterScope())
            {
                SkiaPlatform.Initialize();

                using var child = DrawingRecording.Create(ctx =>
                {
                    using (ctx.PushClip(new Rect(0, 0, 100, 100)))
                    using (ctx.PushTransform(Matrix.CreateTranslation(50, 0)))
                    {
                        ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 20, 20));
                        // Hidden by the clip.
                        ctx.DrawRectangle(Brushes.Red, null, new Rect(70, 0, 50, 50));
                    }
                });
                using var parent = DrawingRecording.Create(ctx =>
                    ctx.DrawRecording(child, Matrix.CreateTranslation(200, 0)));

                IntersectionResult HitTest(double x, double y, double width, double height) =>
                    parent.HitTest(new RectangleGeometry(new Rect(x, y, width, height)));

                Assert.Equal(IntersectionResult.FullyContains, HitTest(255, 5, 5, 5));
                Assert.Equal(IntersectionResult.Intersects, HitTest(260, 5, 200, 5));
                Assert.Equal(IntersectionResult.FullyInside, HitTest(190, -10, 300, 200));
                Assert.Equal(IntersectionResult.Empty, HitTest(290, 0, 60, 10));
                Assert.Equal(IntersectionResult.Empty, HitTest(55, 5, 5, 5));
            }
        }

        internal static void AssertGeometryCanBeShared(IGeometryImpl? geometry, Point inside)
        {
            var impl = Assert.IsAssignableFrom<GeometryImpl>(geometry);
            var fill = Assert.IsType<SKPath>(impl.FillPath);

            // Check SkiaSharp 4.x's pending builder before a read can flush it, so a
            // regression fails an assertion instead of crashing in native code.
            if (typeof(SKPath).Assembly.GetName().Version?.Major >= 4)
            {
                var builderField = typeof(SKPath).GetField("_builder", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.NotNull(builderField);
                if (impl.StrokePath is { } stroke)
                    Assert.Null(builderField.GetValue(stroke));
                Assert.Null(builderField.GetValue(fill));
            }

            using var bitmap = new SKBitmap(128, 128);
            using var canvas = new SKCanvas(bitmap);
            using var paint = new SKPaint { Color = SKColors.Black };
            canvas.Clear();

            Parallel.Invoke(
                () => Assert.True(impl.FillContains(inside)),
                () => canvas.DrawPath(fill, paint));

            Assert.Equal(SKColors.Black, bitmap.GetPixel((int)inside.X, (int)inside.Y));
        }

        private static IntersectionResult HitTestRecording(Action<DrawingContext> record, Geometry geometry)
        {
            using var recording = DrawingRecording.Create(record);
            return recording.HitTest(geometry);
        }

        [Theory]
        [InlineData(1, 100, 10, 10, 20, 20, IntersectionResult.FullyContains)]
        [InlineData(1, 100, 80, 10, 60, 20, IntersectionResult.Intersects)]
        [InlineData(1, 100, 110, 10, 20, 20, IntersectionResult.Empty)]
        [InlineData(1, 100, -10, -10, 200, 200, IntersectionResult.FullyInside)]
        [InlineData(10, 10, 12, 12, 2, 2, IntersectionResult.FullyContains)]
        public void Geometry_Hit_Test_Should_Find_Enlarged_Recordings(double size, double scale,
            double x, double y, double width, double height, IntersectionResult expected)
        {
            using (AvaloniaLocator.EnterScope())
            {
                SkiaPlatform.Initialize();
                using var child = DrawingRecording.Create(ctx =>
                    ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, size, size)));

                Assert.Equal(expected, HitTestRecording(
                    ctx => ctx.DrawRecording(child, Matrix.CreateScale(scale, scale)),
                    new RectangleGeometry(new Rect(x, y, width, height))));
            }
        }

        public enum ThinShape { Rectangle, Line, Outline, WideRectangle, EmptyGeometry }

        [Theory]
        [InlineData(ThinShape.Rectangle)]
        [InlineData(ThinShape.Line)]
        [InlineData(ThinShape.Outline)]
        [InlineData(ThinShape.WideRectangle)]
        [InlineData(ThinShape.EmptyGeometry)]
        public void Geometry_Hit_Test_Should_Enclose_Thin_Shapes(ThinShape shape)
        {
            using (AvaloniaLocator.EnterScope())
            {
                SkiaPlatform.Initialize();
                var pen = new Pen(Brushes.Black, 0.4);
                var width = shape == ThinShape.WideRectangle ? 5000 : 50;

                Assert.Equal(IntersectionResult.FullyInside, HitTestRecording(ctx =>
                {
                    ctx.DrawRectangle(Brushes.Red, null, new Rect(20, 20, 50, 50));
                    switch (shape)
                    {
                        case ThinShape.Rectangle:
                        case ThinShape.WideRectangle:
                            ctx.DrawRectangle(Brushes.Black, null, new Rect(20, 80, width, 0.4));
                            break;
                        case ThinShape.Line:
                            ctx.DrawLine(pen, new Point(25, 40), new Point(60, 40));
                            break;
                        case ThinShape.Outline:
                            ctx.DrawRectangle(null, pen, new Rect(25, 25, 30, 30));
                            break;
                        case ThinShape.EmptyGeometry:
                            ctx.DrawGeometry(Brushes.Black, null, new StreamGeometry());
                            break;
                    }
                }, new RectangleGeometry(new Rect(0, 0, width + 50, 100))));
            }
        }

        [Fact]
        public void Geometry_Hit_Test_Should_Ignore_Content_Hidden_By_A_Clip()
        {
            using (AvaloniaLocator.EnterScope())
            {
                SkiaPlatform.Initialize();
                var clip = new Rect(0, 0, 100, 100);

                Assert.Equal(IntersectionResult.FullyInside, HitTestRecording(ctx =>
                {
                    using (ctx.PushClip(clip))
                    {
                        ctx.DrawRectangle(Brushes.Red, null, new Rect(20, 20, 10, 10));
                        ctx.DrawRectangle(Brushes.Red, null, new Rect(200, 200, 10, 10));
                    }
                }, new RectangleGeometry(new Rect(10, 10, 50, 50))));

                Assert.Equal(IntersectionResult.FullyInside, HitTestRecording(ctx =>
                {
                    using (ctx.PushClip(clip))
                        ctx.DrawRectangle(Brushes.Red, null, new Rect(80, 10, 50, 50));
                }, new RectangleGeometry(new Rect(70, 5, 200, 80))));

                Assert.Equal(IntersectionResult.FullyInside, HitTestRecording(ctx =>
                {
                    ctx.DrawRectangle(Brushes.Red, null, new Rect(20, 20, 10, 10));
                    using (ctx.PushClip(new Rect(200, 200, 10, 10)))
                        ctx.DrawRectangle(Brushes.Red, null, new Rect(300, 20, 10, 10));
                }, new RectangleGeometry(new Rect(10, 10, 50, 50))));
            }
        }

        [Theory]
        [InlineData(0.01)]
        [InlineData(1)]
        [InlineData(100)]
        public void Geometry_Comparison_Should_Not_Depend_On_The_Scale(double scale)
        {
            using (AvaloniaLocator.EnterScope())
            {
                SkiaPlatform.Initialize();
                var circle = new EllipseGeometry(new Rect(0, 0, 100 * scale, 100 * scale));

                IntersectionResult? Compare(double x, double y, double size) =>
                    new RectangleGeometry(new Rect(x * scale, y * scale, size * scale, size * scale))
                        .GetFillIntersectionResult(circle);

                Assert.Equal(IntersectionResult.FullyInside, Compare(-10, -10, 120));
                Assert.Equal(IntersectionResult.FullyInside, Compare(0, 0, 100));
                Assert.Equal(IntersectionResult.FullyContains, Compare(40, 40, 20));
                Assert.Equal(IntersectionResult.Intersects, Compare(50, 50, 100));
                // Inside the bounds of the circle, but outside its curve.
                Assert.Equal(IntersectionResult.Empty, Compare(2, 2, 8));
            }
        }

        [Fact]
        public void Geometry_Hit_Test_Should_Apply_A_Clip_To_Rotated_Content()
        {
            using (AvaloniaLocator.EnterScope())
            {
                SkiaPlatform.Initialize();

                IntersectionResult HitTest(Rect hidden, Rect geometry) => HitTestRecording(ctx =>
                {
                    using (ctx.PushClip(new Rect(0, 0, 100, 100)))
                    using (ctx.PushTransform(Matrix.CreateRotation(Math.PI / 4)))
                    {
                        // Appears around the vertical line at x = 0 that the clip cuts it at.
                        ctx.DrawRectangle(Brushes.Red, null, new Rect(20, 20, 20, 20));
                        ctx.DrawRectangle(Brushes.Red, null, hidden);
                    }
                }, new RectangleGeometry(geometry));

                var hidden = new Rect(200, 20, 20, 20);
                Assert.Equal(IntersectionResult.FullyInside, HitTest(hidden, new Rect(-1, 20, 40, 50)));
                Assert.Equal(IntersectionResult.Intersects, HitTest(hidden, new Rect(5, 20, 40, 50)));
                Assert.Equal(IntersectionResult.Empty, HitTest(hidden, new Rect(-20, 20, 15, 50)));
                Assert.Equal(IntersectionResult.Intersects,
                    HitTest(new Rect(80, 20, 10, 10), new Rect(-1, 20, 40, 50)));
            }
        }

        [Theory]
        [InlineData(0, 0)]
        [InlineData(double.NegativeInfinity, double.NegativeInfinity)]
        public void Geometry_Hit_Test_Should_Find_Rotated_Content_In_An_Unbounded_Clip(double x, double y)
        {
            using (AvaloniaLocator.EnterScope())
            {
                SkiaPlatform.Initialize();

                Assert.Equal(IntersectionResult.FullyInside, HitTestRecording(ctx =>
                {
                    using (ctx.PushClip(new Rect(x, y, double.PositiveInfinity, double.PositiveInfinity)))
                    using (ctx.PushTransform(Matrix.CreateRotation(0.1)))
                        ctx.DrawRectangle(Brushes.Red, null, new Rect(20, 20, 10, 10));
                }, new RectangleGeometry(new Rect(0, 0, 60, 60))));
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Geometry_Hit_Test_Should_Ignore_Shapes_That_Paint_Nothing(bool figure)
        {
            using (AvaloniaLocator.EnterScope())
            {
                SkiaPlatform.Initialize();
                var geometry = figure
                    ? new PathGeometry
                    {
                        Figures =
                        [
                            new PathFigure
                            {
                                StartPoint = new Point(100, 10), IsFilled = false, IsClosed = true,
                                Segments =
                                [
                                    new LineSegment { Point = new Point(180, 10) },
                                    new LineSegment { Point = new Point(180, 80) }
                                ]
                            }
                        ]
                    }
                    : (Geometry)new LineGeometry(new Point(100, 10), new Point(180, 80));

                Assert.Equal(IntersectionResult.Empty, HitTestRecording(
                    ctx => ctx.DrawGeometry(Brushes.Red, null, geometry),
                    new RectangleGeometry(new Rect(90, 0, 100, 100))));
                Assert.Equal(IntersectionResult.FullyInside, HitTestRecording(ctx =>
                {
                    ctx.DrawRectangle(Brushes.Red, null, new Rect(10, 10, 20, 20));
                    ctx.DrawGeometry(Brushes.Red, null, geometry);
                }, new RectangleGeometry(new Rect(0, 0, 50, 50))));
            }
        }
    }
}
