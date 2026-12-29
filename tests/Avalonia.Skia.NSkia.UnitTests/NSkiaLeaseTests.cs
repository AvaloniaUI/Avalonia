using System;
using System.IO;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.NSkia;
using Avalonia.NSkia.Gpu.Ganesh;
using Avalonia.Platform;
using SkiaSharp;
using Xunit;

namespace Avalonia.Skia.NSkia.UnitTests;

public class NSkiaLeaseTests
{
    public static TheoryData<TestBackend> Backends { get; } = new(Enum.GetValues<TestBackend>());

    public static TheoryData<TestBackend> GpuBackends { get; } =
        new(TestBackend.Gl, TestBackend.Vulkan, TestBackend.Metal);

    [Theory, MemberData(nameof(Backends))]
    public void Lease_Draws_Into_The_Target(TestBackend backend)
    {
        using var target = new Target(backend);

        target.Draw(context =>
        {
            context.Clear(Colors.Blue);

            using var lease = Lease(context);
            Assert.Equal(target.IsGpu, lease.GrContext != null);
            Fill(lease, SkColors.Red, 0, 0, 10, 20);
        });

        target.AssertPixel(Colors.Red, 5, 10);
        target.AssertPixel(Colors.Blue, 15, 10);
    }

    [Theory, MemberData(nameof(Backends))]
    public void Lease_Applies_The_Transform_And_Clip(TestBackend backend)
    {
        using var target = new Target(backend);

        target.Draw(context =>
        {
            context.Clear(Colors.Blue);
            context.Transform = Matrix.CreateScale(2, 2) * Matrix.CreateTranslation(4, 6);
            context.PushClip(new Rect(1, 1, 3, 3));

            using (var lease = Lease(context))
            {
                Assert.Equal(new PixelSize(6, 6), new PixelSize(lease.SkSurface.Width, lease.SkSurface.Height));
                Fill(lease, SkColors.Red, 0, 0, 2, 100);
                Fill(lease, SkColors.Green, 2, 0, 100, 100);
            }

            context.PopClip();
        });

        // The clip covers 6..12 by 8..14.
        target.AssertPixel(Colors.Red, 6, 8);
        target.AssertPixel(Colors.Red, 7, 13);
        target.AssertPixel(Colors.Lime, 8, 8);
        target.AssertPixel(Colors.Lime, 11, 13);
        target.AssertPixel(Colors.Blue, 5, 10);
        target.AssertPixel(Colors.Blue, 12, 10);
        target.AssertPixel(Colors.Blue, 8, 7);
        target.AssertPixel(Colors.Blue, 8, 14);
    }

    [Theory, MemberData(nameof(Backends))]
    public void Leases_Keep_The_Order_Of_The_Drawing(TestBackend backend)
    {
        using var target = new Target(backend);

        for (var frame = 0; frame < 3; frame++)
        {
            target.Draw(context =>
            {
                context.Clear(Colors.Blue);

                using (var lease = Lease(context))
                    Fill(lease, SkColors.Red, 0, 0, 20, 20);

                context.DrawRectangle(new ImmutableSolidColorBrush(Colors.Yellow), null, new Rect(0, 0, 20, 10));

                // Another size gives another texture.
                context.PushClip(new Rect(0, 0, 10, 20));

                using (var lease = Lease(context))
                    Fill(lease, SkColors.Green, 0, 5, 20, 5);

                context.PopClip();

                using (var lease = Lease(context))
                    Fill(lease, SkColors.White, 0, 15, 20, 5);
            });

            target.AssertPixel(Colors.Yellow, 5, 2);
            target.AssertPixel(Colors.Lime, 5, 7);
            target.AssertPixel(Colors.Yellow, 15, 7);
            target.AssertPixel(Colors.Red, 5, 12);
            target.AssertPixel(Colors.White, 5, 17);
        }
    }

    [Theory, MemberData(nameof(Backends))]
    public void NSkia_And_SkiaSharp_Leases_Draw_Into_The_Same_Target(TestBackend backend)
    {
        using var target = new Target(backend);

        target.Draw(context =>
        {
            context.Clear(Colors.Blue);

            using (var lease = Lease(context))
                Fill(lease, SkColors.Red, 0, 0, 10, 20);

            using (var lease = ((ISkiaSharpApiLeaseFeature)context.GetFeature(typeof(ISkiaSharpApiLeaseFeature))!).Lease())
            using (var paint = new SKPaint { Color = SKColors.Lime })
                lease.SkCanvas.DrawRect(5, 0, 5, 20, paint);

            using (var lease = Lease(context))
                Fill(lease, SkColors.Yellow, 0, 10, 20, 10);
        });

        target.AssertPixel(Colors.Red, 2, 5);
        target.AssertPixel(Colors.Lime, 7, 5);
        target.AssertPixel(Colors.Blue, 15, 5);
        target.AssertPixel(Colors.Yellow, 7, 15);
    }

    [Theory, MemberData(nameof(GpuBackends))]
    public void Leases_Share_One_Context_That_Ends_With_The_Device(TestBackend backend)
    {
        GrDirectContext? first = null, second = null;

        using (var target = new Target(backend))
        {
            target.Draw(context =>
            {
                using (var lease = Lease(context))
                    first = lease.GrContext;

                using (var lease = Lease(context))
                    second = lease.GrContext;
            });

            Assert.NotNull(first);
            Assert.Same(first, second);
            Assert.False(first.Abandoned());
        }

        Assert.Throws<ObjectDisposedException>(() => first.Abandoned());
    }

    [Theory, MemberData(nameof(GpuBackends))]
    public void Canvas_Is_Unavailable_While_The_Platform_Api_Is_Leased(TestBackend backend)
    {
        using var target = new Target(backend);

        target.Draw(context =>
        {
            context.Clear(Colors.Blue);

            using var lease = Lease(context);
            Fill(lease, SkColors.Red, 0, 0, 10, 20);

            using (var platform = lease.TryLeasePlatformGraphicsApi())
            {
                Assert.Same(target.GraphicsContext, platform!.Context);
                Assert.Throws<InvalidOperationException>(() => lease.SkCanvas);
            }

            Fill(lease, SkColors.Green, 0, 10, 10, 10);
        });

        target.AssertPixel(Colors.Red, 5, 5);
        target.AssertPixel(Colors.Lime, 5, 15);
        target.AssertPixel(Colors.Blue, 15, 10);
    }

    [Theory, MemberData(nameof(Backends))]
    public void Drawing_Context_Is_Unavailable_During_The_Lease(TestBackend backend)
    {
        using var target = new Target(backend);

        target.Draw(context =>
        {
            var lease = Lease(context);
            Assert.Throws<InvalidOperationException>(() => context.Clear(Colors.Blue));
            Assert.Throws<InvalidOperationException>(() => Lease(context));
            lease.Dispose();
            lease.Dispose();
            Assert.Throws<ObjectDisposedException>(() => lease.SkCanvas);
            context.Clear(Colors.Blue);
        });

        target.AssertPixel(Colors.Blue, 5, 5);
    }

    [Theory, MemberData(nameof(Backends))]
    public unsafe void Memory_Lease_Draws_Only_When_Presented(TestBackend backend)
    {
        using var target = new Target(backend);

        target.Draw(context =>
        {
            context.Clear(Colors.Blue);
            var feature = (ISkiaTextureLeaseFeature)context.GetFeature(typeof(ISkiaTextureLeaseFeature))!;

            void FillWhite(bool present)
            {
                using var lease = feature.LeaseMemory();
                var memory = Assert.IsType<SkiaMemoryTexture>(lease.Texture);
                new Span<byte>((void*)memory.Address, memory.RowBytes * memory.Size.Height).Fill(255);

                if (present)
                    lease.Present();
            }

            FillWhite(false);
            context.PushClip(new Rect(0, 0, 10, 20));
            FillWhite(true);
            context.PopClip();
        });

        target.AssertPixel(Colors.White, 5, 10);
        target.AssertPixel(Colors.Blue, 15, 10);
    }

    [Theory, MemberData(nameof(GpuBackends))]
    public void Texture_Is_Of_The_Backend(TestBackend backend)
    {
        using var target = new Target(backend);

        target.Draw(context =>
        {
            var feature = (ISkiaTextureLeaseFeature)context.GetFeature(typeof(ISkiaTextureLeaseFeature))!;
            using var lease = feature.Lease();

            Assert.Equal(new PixelSize(20, 20), lease.Texture.Size);
            Assert.IsType(backend switch
            {
                TestBackend.Gl => typeof(SkiaGlTexture),
                TestBackend.Vulkan => typeof(SkiaVulkanTexture),
                _ => typeof(SkiaMetalTexture)
            }, lease.Texture);
        });
    }

    [Fact]
    public void Other_Drawing_Contexts_Have_No_Lease() => Assert.Null(new NoFeatures().TryLeaseNSkia());

    private static NSkiaLease Lease(IDrawingContextImpl context)
    {
        var lease = new Features(context).TryLeaseNSkia();
        Assert.NotNull(lease);
        return lease;
    }

    private static void Fill(NSkiaLease lease, SkColor color, float x, float y, float width, float height)
    {
        using var paint = new SkPaint { Color = color };
        lease.SkCanvas.DrawRect(SkRect.MakeXYWH(x, y, width, height), paint);
    }

    private sealed class Features(IDrawingContextImpl context) : IOptionalFeatureProvider
    {
        public object? TryGetFeature(Type featureType) => context.GetFeature(featureType);
    }

    private sealed class NoFeatures : IOptionalFeatureProvider
    {
        public object? TryGetFeature(Type featureType) => null;
    }

    private sealed class Target : IDisposable
    {
        private readonly IPlatformRenderInterfaceContext _context;
        private readonly IDrawingContextLayerImpl _layer;

        static Target() => SkiaPlatform.Initialize();

        public Target(TestBackend backend)
        {
            GraphicsContext = TestGpu.Create(backend);
            _context = AvaloniaLocator.Current.GetRequiredService<IPlatformRenderInterface>()
                .CreateBackendContext(GraphicsContext);

            using (GraphicsContext?.EnsureCurrent())
                _layer = _context.CreateOffscreenRenderTarget(new PixelSize(20, 20), new Vector(1, 1), true);
        }

        public IPlatformGraphicsContext? GraphicsContext { get; }

        public bool IsGpu => GraphicsContext != null;

        public void Draw(Action<IDrawingContextImpl> draw)
        {
            using (GraphicsContext?.EnsureCurrent())
            using (var context = _layer.CreateDrawingContext())
                draw(context);
        }

        public void AssertPixel(Color expected, int x, int y)
        {
            using var stream = new MemoryStream();

            using (GraphicsContext?.EnsureCurrent())
                _layer.Save(stream, new PngBitmapEncoderOptions());

            using var bitmap = SKBitmap.Decode(stream.ToArray());
            var actual = bitmap.GetPixel(x, y);
            Assert.Equal(expected, Color.FromArgb(actual.Alpha, actual.Red, actual.Green, actual.Blue));
        }

        public void Dispose()
        {
            using (GraphicsContext?.EnsureCurrent())
            {
                _layer.Dispose();
                _context.Dispose();
            }
        }
    }
}
