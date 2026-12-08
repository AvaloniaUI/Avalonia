#nullable enable

using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Avalonia.Headless.UnitTests;

public class FramebufferTests
{
    // Rgba8888 pixels read as a little-endian integer.
    private const uint Transparent = 0;
    private const uint Red = 0xFF0000FF;
    private const uint Lime = 0xFF00FF00;
    private const uint Blue = 0xFFFF0000;

    private static uint GetPixel(WriteableBitmap bitmap, int x, int y)
    {
        using var framebuffer = bitmap.Lock();
        return GetPixel(framebuffer, x, y);
    }

    private static uint GetPixel(ILockedFramebuffer framebuffer, int x, int y) =>
        (uint)Marshal.ReadInt32(framebuffer.Address, y * framebuffer.RowBytes + x * 4);

    private static void SetPixel(ILockedFramebuffer framebuffer, int x, int y, uint value) =>
        Marshal.WriteInt32(framebuffer.Address, y * framebuffer.RowBytes + x * 4, (int)value);

#if NUNIT
    [AvaloniaTest]
#elif XUNIT
    [AvaloniaFact]
#endif
    public void Should_Reuse_Framebuffers_And_Hand_Them_Out_Transparent()
    {
        var window = new Window { Content = new Border { Background = Brushes.Red }, Width = 100, Height = 50 };
        window.Show();
        window.CaptureRenderedFrame()!.Dispose();
        var impl = (HeadlessWindowImpl)window.PlatformImpl!;

        var addresses = new IntPtr[6];
        for (var i = 0; i < addresses.Length; i++)
        {
            using var framebuffer = impl.Lock();
            addresses[i] = framebuffer.Address;
            AssertHelper.Equal(new PixelSize(100, 50), framebuffer.Size);
            AssertHelper.Equal(Transparent, GetPixel(framebuffer, 0, 0));
            AssertHelper.Equal(Transparent, GetPixel(framebuffer, 99, 49));
            SetPixel(framebuffer, 0, 0, Red);
            SetPixel(framebuffer, 99, 49, Red);
        }

        // The buffer being drawn is never the one that holds the last completed frame.
        AssertHelper.NotEqual(addresses[0], addresses[1]);
        for (var i = 2; i < addresses.Length; i++)
            AssertHelper.Equal(addresses[i - 2], addresses[i]);

        window.Close();
    }

#if NUNIT
    [AvaloniaTest]
#elif XUNIT
    [AvaloniaFact]
#endif
    public void Should_Not_Change_A_Captured_Frame_When_Later_Frames_Render()
    {
        var border = new Border { Background = Brushes.Red };
        var window = new Window { Content = border, Width = 100, Height = 50 };
        window.Show();

        using var first = window.CaptureRenderedFrame()!;
        AssertHelper.Equal(Red, GetPixel(first, 50, 25));

        border.Background = Brushes.Lime;
        using var second = window.CaptureRenderedFrame()!;
        border.Background = Brushes.Blue;
        using var third = window.CaptureRenderedFrame()!;
        border.Background = Brushes.Red;
        using var fourth = window.CaptureRenderedFrame()!;

        AssertHelper.Equal(Red, GetPixel(first, 50, 25));
        AssertHelper.Equal(Lime, GetPixel(second, 50, 25));
        AssertHelper.Equal(Blue, GetPixel(third, 50, 25));
        AssertHelper.Equal(Red, GetPixel(fourth, 50, 25));

        window.Close();
    }

#if NUNIT
    [AvaloniaTest]
#elif XUNIT
    [AvaloniaFact]
#endif
    public void Should_Not_Keep_Pixels_From_Earlier_Frames()
    {
        var first = new Border
        {
            Background = Brushes.Red,
            Width = 40,
            Height = 40,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top
        };
        var second = new Border
        {
            Background = Brushes.Blue,
            Width = 40,
            Height = 40,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            IsVisible = false
        };
        var window = new Window
        {
            Content = new Panel { Children = { first, second } },
            Width = 200,
            Height = 100,
            Background = Brushes.Transparent,
            TransparencyLevelHint = [WindowTransparencyLevel.Transparent]
        };
        window.Show();

        // Both buffers hold the red square.
        using (var frame = window.CaptureRenderedFrame()!)
            AssertHelper.Equal(Red, GetPixel(frame, 20, 20));
        first.Margin = new Thickness(1);
        using (var frame = window.CaptureRenderedFrame()!)
            AssertHelper.Equal(Red, GetPixel(frame, 20, 20));

        first.IsVisible = false;
        using (var frame = window.CaptureRenderedFrame()!)
        {
            AssertHelper.Equal(Transparent, GetPixel(frame, 20, 20));
            AssertHelper.Equal(Transparent, GetPixel(frame, 180, 80));
        }

        second.IsVisible = true;
        using (var frame = window.CaptureRenderedFrame()!)
        {
            AssertHelper.Equal(Transparent, GetPixel(frame, 20, 20));
            AssertHelper.Equal(Blue, GetPixel(frame, 180, 80));
        }

        window.Close();
    }

#if NUNIT
    [AvaloniaTheory, TestCase(160, 120), TestCase(60, 40), TestCase(100, 51)]
#elif XUNIT
    [AvaloniaTheory, InlineData(160, 120), InlineData(60, 40), InlineData(100, 51)]
#endif
    public void Should_Render_At_The_New_Size_After_A_Resize(int width, int height)
    {
        var border = new Border { Background = Brushes.Red };
        var window = new Window { Content = border, Width = 100, Height = 50 };
        window.Show();

        // Both buffers have the old size.
        window.CaptureRenderedFrame()!.Dispose();
        border.Background = Brushes.Lime;
        window.CaptureRenderedFrame()!.Dispose();

        window.Width = width;
        window.Height = height;

        foreach (var (brush, pixel) in new[] { (Brushes.Blue, Blue), (Brushes.Red, Red), (Brushes.Lime, Lime) })
        {
            border.Background = brush;
            using var frame = window.CaptureRenderedFrame()!;
            AssertHelper.Equal(new PixelSize(width, height), frame.PixelSize);
            AssertHelper.Equal(pixel, GetPixel(frame, 0, 0));
            AssertHelper.Equal(pixel, GetPixel(frame, width - 1, height - 1));
        }

        window.Close();
    }

#if NUNIT
    [AvaloniaTest]
#elif XUNIT
    [AvaloniaFact]
#endif
    public void Should_Release_Framebuffers_When_The_Window_Closes()
    {
        var border = new Border { Background = Brushes.Red };
        var window = new Window { Content = border, Width = 100, Height = 50 };
        window.Show();
        window.CaptureRenderedFrame()!.Dispose();
        border.Background = Brushes.Lime;
        window.CaptureRenderedFrame()!.Dispose();

        var impl = (HeadlessWindowImpl)window.PlatformImpl!;
        using var captured = impl.GetLastRenderedFrame();
        AssertHelper.NotNull(captured);

        // A frame can still be in progress when the window closes.
        var inProgress = impl.Lock();
        window.Close();
        AssertHelper.Null(impl.GetLastRenderedFrame());

        inProgress.Dispose();
        AssertHelper.Null(impl.GetLastRenderedFrame());
        Assert.Throws<ObjectDisposedException>(() => impl.Lock());
    }

#if PERTEST
    // A PerAssembly session keeps its application in the root locator for the whole run:
    // a PerTest session started next to it would reset the dispatcher that application runs on.
#if NUNIT
    [Test]
#elif XUNIT
    [Fact]
#endif
    public async Task Should_Not_Capture_A_Frame_That_Is_Being_Drawn()
    {
        await using var session = HeadlessUnitTestSession.StartNew(typeof(RenderThreadEntryPoint));

#if NUNIT
        var cancellationToken = CancellationToken.None;
#elif XUNIT
        var cancellationToken = TestContext.Current.CancellationToken;
#endif

        await session.Dispatch(Body, cancellationToken);

        return;

        static void Body()
        {
            const int width = 300;
            const int height = 200;
            var brushes = new[] { Brushes.Red, Brushes.Lime, Brushes.Blue };
            var border = new Border { Background = brushes[0] };
            var window = new Window { Content = border, Width = width, Height = height };
            window.Show();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            var impl = (HeadlessWindowImpl)window.PlatformImpl!;

            var stop = false;
            var captured = 0;
            Exception? failure = null;
            var reader = new Thread(() =>
            {
                try
                {
                    while (!Volatile.Read(ref stop))
                    {
                        using var frame = impl.GetLastRenderedFrame();
                        if (frame is null)
                            continue;

                        captured++;
                        var pixel = GetPixel(frame, 0, 0);
                        AssertHelper.True(pixel is Red or Lime or Blue);
                        AssertHelper.Equal(pixel, GetPixel(frame, width / 2, height / 2));
                        AssertHelper.Equal(pixel, GetPixel(frame, width - 1, height - 1));
                    }
                }
                catch (Exception e)
                {
                    failure = e;
                }
            });
            reader.Start();

            try
            {
                for (var i = 1; i <= 60 && failure is null; i++)
                {
                    border.Background = brushes[i % brushes.Length];
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                }

                window.Close();
            }
            finally
            {
                Volatile.Write(ref stop, true);
                reader.Join();
            }

            AssertHelper.Null(failure);
            AssertHelper.True(captured > 0);
        }
    }

    private static class RenderThreadEntryPoint
    {
        public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<TestApplication>()
            .UseHarfBuzz()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions
            {
                UseHeadlessDrawing = false,
                ShouldRenderOnUIThread = false
            });
    }
#endif
}
