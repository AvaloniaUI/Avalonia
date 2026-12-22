#nullable enable

using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;

namespace Avalonia.Headless.UnitTests;

/// <summary>
/// The pointer-over state has to be a part of the frame that displays the layout it belongs to.
/// </summary>
/// <remarks>
/// The tests render a frame when they ask for it. The render timer still ticks once per second if all jobs are run,
/// so the assertions after that don't depend on a frame not being rendered yet.
/// </remarks>
public class PointerOverTests
{
    // Rgba8888 pixels read as little-endian integers
    private const uint Red = 0xFF0000FF;
    private const uint Lime = 0xFF00FF00;
    private const uint Blue = 0xFFFF0000;

    private static readonly AvaloniaHeadlessPlatformOptions s_options = TestApplication.Options(o => o.Fps = 1);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Pointer_Over_Should_Follow_Layout_In_The_First_Frame(bool recycle) => TestSession.Run(() =>
    {
        var (window, first, second) = CreateRows();
        if (recycle)
        {
            // A virtualizing panel can detach and attach its containers in a single layout pass
            var canvas = (Canvas)window.Content!;
            canvas.Children.Clear();
            canvas.Children.Add(first);
            canvas.Children.Add(second);
        }

        Swap(first, second);
        Dispatcher.UIThread.RunJobs(DispatcherPriority.Render);
        Assert.True(second.IsPointerOver);
        Assert.False(first.IsPointerOver);

        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        using var frame = window.GetLastRenderedFrame()!;
        Assert.Equal(Lime, GetPixel(frame, 50, 25));
        Assert.Equal(Blue, GetPixel(frame, 50, 75));
        window.Close();
    }, s_options);

    [Fact]
    public Task Pointer_Over_Should_Not_Return_To_The_Displayed_Element_Before_The_Frame_Is_Rendered() =>
        TestSession.Run(() =>
        {
            var (window, first, second) = CreateRows();
            // Render a frame without running the input job that reports it
            window.Background = Brushes.Blue;
            Dispatcher.UIThread.RunJobs(DispatcherPriority.Render);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();

            Swap(first, second);
            Dispatcher.UIThread.RunJobs();
            Assert.True(second.IsPointerOver);

            // A pointer event doesn't render the frame
            ((IHeadlessWindow)window.PlatformImpl!).MouseMove(new Point(51, 25));
            Assert.True(second.IsPointerOver);
            Assert.False(first.IsPointerOver);
            window.Close();
        }, s_options);

    [Fact]
    public Task Pointer_Over_Should_Follow_A_Layout_Change_Made_By_Its_Own_Handler() => TestSession.Run(() =>
    {
        var (window, first, second) = CreateRows();
        // The handler moves the row away from the pointer again
        second.PointerEntered += (_, _) => second.Width = 25;
        Canvas.SetTop(second, 0);

        Dispatcher.UIThread.RunJobs(DispatcherPriority.Render);
        Assert.Equal(25, second.Bounds.Width);
        Assert.False(second.IsPointerOver);
        Assert.True(first.IsPointerOver);
        window.Close();
    }, s_options);

    [Fact]
    public Task Frame_Should_Be_Rendered_After_A_Pointer_Over_Handler_Throws() => TestSession.Run(() =>
    {
        var (window, first, second) = CreateRows();
        second.PointerEntered += (_, _) =>
        {
            second.Background = Brushes.Red;
            throw new InvalidOperationException();
        };
        DispatcherUnhandledExceptionEventHandler handler = (_, e) => e.Handled = true;
        Dispatcher.UIThread.UnhandledException += handler;

        Swap(first, second);
        Dispatcher.UIThread.RunJobs(DispatcherPriority.Render);
        Dispatcher.UIThread.UnhandledException -= handler;

        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        using var frame = window.GetLastRenderedFrame()!;
        Assert.Equal(Red, GetPixel(frame, 50, 25));
        window.Close();
    }, s_options);

    [Fact]
    public Task Frame_Should_Be_Rendered_In_A_Nested_Dispatcher_Loop_Of_A_Pointer_Over_Handler() =>
        TestSession.Run(() =>
        {
            var (window, first, second) = CreateRows();
            var exits = 0;
            uint pixel = 0;
            first.PointerExited += (_, _) =>
            {
                exits++;
                // A modal dialog shown by the handler would run the render passes like this
                Dispatcher.UIThread.RunJobs(DispatcherPriority.Render);
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                using var frame = window.GetLastRenderedFrame()!;
                pixel = GetPixel(frame, 50, 25);
            };

            Swap(first, second);
            Dispatcher.UIThread.RunJobs(DispatcherPriority.Render);
            // The second row is at the top, and wasn't entered yet
            Assert.Equal(Blue, pixel);
            Assert.Equal(1, exits);
            Assert.True(second.IsPointerOver);
            window.Close();
        }, s_options);

    [Fact]
    public Task Pointer_Over_Handler_Can_Close_A_Window_That_Is_Updated_In_The_Same_Pass() => TestSession.Run(() =>
    {
        var (window, first, second) = CreateRows();
        var (other, otherFirst, otherSecond) = CreateRows();
        Assert.True(first.IsPointerOver);
        // The window that is updated first closes the other one
        second.PointerEntered += (_, _) => other.Close();
        otherSecond.PointerEntered += (_, _) => window.Close();

        Swap(first, second);
        Swap(otherFirst, otherSecond);
        Dispatcher.UIThread.RunJobs(DispatcherPriority.Render);
        Assert.NotEqual(second.IsPointerOver, otherSecond.IsPointerOver);
        window.Close();
        other.Close();
    }, s_options);

    [Fact]
    public Task Pointer_Over_Should_Pass_Through_An_Overlay_That_Is_No_Longer_Hit_Test_Visible() => TestSession.Run(() =>
    {
        var (window, first, _) = CreateRows();
        var overlay = new Border { Width = 100, Height = 100, Background = Brushes.Red };
        ((Canvas)window.Content!).Children.Add(overlay);
        window.CaptureRenderedFrame()!.Dispose();
        Assert.False(first.IsPointerOver);

        // The hit test visibility doesn't change the frame, but the opacity does
        overlay.IsHitTestVisible = false;
        overlay.Opacity = 0.5;
        Dispatcher.UIThread.RunJobs(DispatcherPriority.Render);
        Assert.True(first.IsPointerOver);
        window.Close();
    }, s_options);

    [Fact]
    public Task Disabled_Element_Should_Not_Get_Pointer_Over_When_It_Moves_Under_The_Pointer() => TestSession.Run(() =>
    {
        var (window, first, second) = CreateRows();
        second.IsEnabled = false;
        window.CaptureRenderedFrame()!.Dispose();

        Canvas.SetTop(second, 0);
        Dispatcher.UIThread.RunJobs(DispatcherPriority.Render);
        Assert.True(first.IsPointerOver);
        window.CaptureRenderedFrame()!.Dispose();
        Assert.True(first.IsPointerOver);
        window.Close();
    }, s_options);

    [Fact]
    public Task Pointer_Event_Should_Find_The_Enabled_Ancestor_Of_A_Disabled_Element_In_The_Next_Frame() =>
        TestSession.Run(() =>
        {
            var (window, first, second) = CreateRows();
            second.IsEnabled = false;
            window.CaptureRenderedFrame()!.Dispose();

            Canvas.SetTop(second, 0);
            Dispatcher.UIThread.RunJobs(DispatcherPriority.Render);
            // The same as a pointer event does once the frame is rendered
            ((IHeadlessWindow)window.PlatformImpl!).MouseMove(new Point(51, 25));
            Assert.True(((Canvas)window.Content!).IsPointerOver);
            Assert.False(first.IsPointerOver);
            Assert.False(second.IsPointerOver);
            window.Close();
        }, s_options);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Pointer_Over_Should_Not_Change_When_Offset_And_Transform_Cancel_Out(bool moveParent) =>
        TestSession.Run(() =>
        {
            var row = CreateRow();
            var host = new Canvas { Width = 100, Height = 50, Children = { row } };
            var window = new Window { Width = 100, Height = 100, Content = new Canvas { Children = { host } } };
            window.Show();
            window.MouseMove(new Point(50, 25));
            var exits = 0;
            row.PointerExited += (_, _) => exits++;

            Canvas.SetTop(moveParent ? host : row, 50);
            row.RenderTransform = new TranslateTransform(0, -50);
            Dispatcher.UIThread.RunJobs(DispatcherPriority.Render);
            Assert.True(row.IsPointerOver);
            window.CaptureRenderedFrame()!.Dispose();
            Assert.Equal(0, exits);
            window.Close();
        }, s_options);

    [Fact]
    public Task Content_Of_An_Empty_Clip_Should_Not_Get_Pointer_Over() => TestSession.Run(() =>
    {
        var (window, first, second) = CreateRows();
        var canvas = (Canvas)window.Content!;
        canvas.Children.Remove(second);
        // Nothing of the row is displayed, but the pointer is exactly on the edge of the clip
        var clip = new Canvas { Width = 0, Height = 50, ClipToBounds = true, Children = { second } };
        Canvas.SetTop(second, 0);
        Canvas.SetTop(clip, 50);
        Canvas.SetLeft(clip, 50);
        canvas.Children.Add(clip);
        window.CaptureRenderedFrame()!.Dispose();
        var enters = 0;
        second.PointerEntered += (_, _) => enters++;

        Canvas.SetTop(clip, 0);
        window.CaptureRenderedFrame()!.Dispose();
        Assert.Equal(0, enters);
        Assert.True(first.IsPointerOver);
        window.Close();
    }, s_options);

    [Fact]
    public Task Element_Should_Not_Get_Pointer_Over_Before_Its_Animation_Moves_It_Under_The_Pointer() =>
        TestSession.Run(() =>
        {
            var (window, _, second) = CreateRows();
            // The row is arranged before the animation starts, because a new offset would stop it
            Canvas.SetTop(second, 0);
            window.CaptureRenderedFrame()!.Dispose();
            second.IsVisible = false;
            window.CaptureRenderedFrame()!.Dispose();
            var enters = 0;
            second.PointerEntered += (_, _) => enters++;

            // The layout position is under the pointer, but the render thread displays the row at the bottom
            var visual = ElementComposition.GetElementVisual(second)!;
            var animation = visual.Compositor.CreateVector3DKeyFrameAnimation();
            animation.InsertKeyFrame(0, new Vector3D(0, 90, 0));
            animation.InsertKeyFrame(1, new Vector3D(0, 0, 0));
            animation.Duration = TimeSpan.FromHours(1);
            visual.StartAnimation("Offset", animation);
            second.IsVisible = true;
            window.CaptureRenderedFrame()!.Dispose();
            Assert.Equal(0, enters);
            window.Close();
        }, s_options);

    // A panel with this many children finds them by their rendered bounds, which a moved child doesn't have yet
    [Theory]
    [InlineData(39, true, true)] // Moves in above the row under the pointer
    [InlineData(0, true, false)] // Moves in below the row under the pointer
    [InlineData(39, false, false)] // Moves away and uncovers the row under the pointer
    public Task Pointer_Over_Should_Follow_A_Child_That_Moves_In_A_Large_Panel(int index, bool moveIn, bool hovered) =>
        TestSession.Run(() =>
        {
            var canvas = new Canvas();
            for (var i = 0; i < 40; i++)
            {
                // The content of a tile is found instead of the tile itself
                var tile = CreateRow();
                tile.Child = new Border { Background = Brushes.Blue };
                Canvas.SetTop(tile, i == 20 ? 0 : 200);
                canvas.Children.Add(tile);
            }
            var row = canvas.Children[20];
            var moving = canvas.Children[index];
            Canvas.SetTop(moving, moveIn ? 100 : 0);
            var window = new Window { Width = 100, Height = 100, Content = canvas };
            window.Show();
            window.MouseMove(new Point(50, 25));
            Assert.Equal(moveIn, row.IsPointerOver);

            Canvas.SetTop(moving, moveIn ? 0 : 100);
            Dispatcher.UIThread.RunJobs(DispatcherPriority.Render);
            Assert.Equal(hovered, moving.IsPointerOver);
            Assert.Equal(!hovered, row.IsPointerOver);
            window.Close();
        }, s_options);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Pointer_Over_Should_Not_Be_Lost_When_A_Control_Draws_A_New_Geometry(bool resize) =>
        TestSession.Run(() =>
        {
            var shape = new EllipseControl { Width = 100, Height = 100 };
            var window = new Window { Width = 200, Height = 200, Content = new Canvas { Children = { shape } } };
            window.Show();
            window.MouseMove(new Point(50, 50));
            Assert.True(shape.IsPointerOver);
            var exits = 0;
            shape.PointerExited += (_, _) => exits++;

            for (var i = 0; i < 3; i++)
            {
                if (resize)
                    shape.Height++;
                else
                    shape.InvalidateVisual();
                Dispatcher.UIThread.RunJobs(DispatcherPriority.Render);
                ((IHeadlessWindow)window.PlatformImpl!).MouseMove(new Point(51 + i, 50));
                window.CaptureRenderedFrame()!.Dispose();
            }

            Assert.Equal(0, exits);
            window.Close();
        }, s_options);

    [Fact]
    public Task Renderer_Should_Not_Stop_After_A_Paint_From_Visual_Render() => TestSession.Run(() =>
    {
        var other = new Window { Width = 100, Height = 100 };
        other.Show();
        var row = CreateRow();
        var painter = new PaintingControl { Width = 1, Height = 1 };
        var window = new Window { Width = 100, Height = 100, Content = new Canvas { Children = { row, painter } } };
        window.Show();
        window.MouseMove(new Point(50, 25));

        // The platform paints the other window while this one records its visuals
        painter.Paint = () => ((HeadlessWindowImpl)other.PlatformImpl!).Paint!(null);
        painter.InvalidateVisual();
        window.CaptureRenderedFrame()!.Dispose();
        Assert.Null(painter.Paint);

        Canvas.SetTop(row, 50);
        using var frame = window.CaptureRenderedFrame()!;
        Assert.Equal(Blue, GetPixel(frame, 50, 75));
        window.Close();
        other.Close();
    }, s_options);

    private static uint GetPixel(WriteableBitmap bitmap, int x, int y)
    {
        using var framebuffer = bitmap.Lock();
        return (uint)Marshal.ReadInt32(framebuffer.Address, y * framebuffer.RowBytes + x * 4);
    }

    /// <summary>
    /// Creates a blue row that is lime while the pointer is over it.
    /// </summary>
    private static Border CreateRow()
    {
        var row = new Border { Width = 100, Height = 50, Background = Brushes.Blue };
        row.PointerEntered += (_, _) => row.Background = Brushes.Lime;
        row.PointerExited += (_, _) => row.Background = Brushes.Blue;
        return row;
    }

    /// <summary>
    /// Shows two rows in a column, with the pointer resting over the first one.
    /// </summary>
    private static (Window window, Border first, Border second) CreateRows()
    {
        var first = CreateRow();
        var second = CreateRow();
        Canvas.SetTop(second, 50);
        var window = new Window { Width = 100, Height = 100, Content = new Canvas { Children = { first, second } } };
        window.Show();
        window.MouseMove(new Point(50, 25));
        Assert.True(first.IsPointerOver);
        return (window, first, second);
    }

    private static void Swap(Border first, Border second)
    {
        Canvas.SetTop(first, 50);
        Canvas.SetTop(second, 0);
    }

    private sealed class EllipseControl : Control
    {
        public override void Render(DrawingContext context) =>
            context.DrawGeometry(Brushes.Blue, null, new EllipseGeometry(new Rect(Bounds.Size)));
    }

    private sealed class PaintingControl : Control
    {
        public Action? Paint { get; set; }

        public override void Render(DrawingContext context)
        {
            var paint = Paint;
            Paint = null;
            paint?.Invoke();
        }
    }
}
