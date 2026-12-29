using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Avalonia.Headless.UnitTests;

public class InputTests
{
    [Fact]
    public Task Should_Click_Button_On_Window() => TestSession.Run(() =>
    {
        var window = CreateWindow();
        var buttonClicked = false;
        var button = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch
        };

        button.Click += (_, _) => buttonClicked = true;

        window.Content = button;
        window.Show();

        window.MouseDown(new Point(50, 50), MouseButton.Left);
        window.MouseUp(new Point(50, 50), MouseButton.Left);

        Assert.True(buttonClicked);

        window.Close();
    });

    [Fact]
    public Task Pressed_Button_Should_Keep_IsPointerOver_While_Pointer_Moves_Within_It() => TestSession.Run(() =>
    {
        var window = CreateWindow();
        var text = new TextBlock { Text = "Text", Background = Brushes.Green, HorizontalAlignment = HorizontalAlignment.Center };
        var button = new Button
        {
            Padding = new Thickness(20),
            Content = text,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };

        window.Content = button;
        window.Show();

        var onPadding = new Point(5, 5);
        var onText = text.TranslatePoint(new Point(text.Bounds.Width / 2, text.Bounds.Height / 2), window)!.Value;

        window.MouseDown(onPadding, MouseButton.Left);
        window.MouseMove(onText, RawInputModifiers.LeftMouseButton);

        Assert.True(button.IsPointerOver);
        Assert.False(text.IsPointerOver);

        window.MouseUp(onText, MouseButton.Left);

        Assert.True(text.IsPointerOver);

        window.MouseDown(onText, MouseButton.Left);
        window.MouseMove(onPadding, RawInputModifiers.LeftMouseButton);

        Assert.True(button.IsPointerOver);
        Assert.False(text.IsPointerOver);

        window.MouseUp(onPadding, MouseButton.Left);

        window.Close();
    });

    [Fact]
    public Task Pressed_Pointer_Should_Not_Set_IsPointerOver_On_Other_Button() => TestSession.Run(() =>
    {
        var window = CreateWindow();
        var button = new Button { Width = 40, Height = 40 };
        var container = new Panel { Background = Brushes.Red, Children = { button } };

        window.Content = container;
        window.Show();

        var onContainer = new Point(5, 5);
        var onButton = new Point(50, 50);

        window.MouseDown(onContainer, MouseButton.Left);
        window.MouseMove(onButton, RawInputModifiers.LeftMouseButton);

        Assert.True(container.IsPointerOver);
        Assert.False(button.IsPointerOver);

        window.MouseUp(onButton, MouseButton.Left);

        Assert.True(button.IsPointerOver);

        window.Close();
    });

    [Fact]
    public Task Dragged_Slider_Should_Keep_IsPointerOver_While_Pointer_Is_Over_Its_Track() => TestSession.Run(() =>
    {
        var window = CreateWindow();
        var slider = new Slider
        {
            Maximum = 100,
            Value = 50,
            IsSnapToTickEnabled = true,
            TickFrequency = 50,
            VerticalAlignment = VerticalAlignment.Center
        };
        var outside = new Panel { Background = Brushes.Red, Children = { slider } };

        window.Content = outside;
        window.Show();

        var thumb = slider.GetVisualDescendants().OfType<Thumb>().First();
        var onThumb = thumb.TranslatePoint(new Point(thumb.Bounds.Width / 2, thumb.Bounds.Height / 2), window)!.Value;
        var onTrack = onThumb + new Point(thumb.Bounds.Width, 0);
        var outsideSlider = new Point(onThumb.X, 1);

        window.MouseDown(onThumb, MouseButton.Left);
        window.MouseMove(onTrack, RawInputModifiers.LeftMouseButton);

        Assert.True(slider.IsPointerOver);
        Assert.False(thumb.IsPointerOver);

        window.MouseMove(outsideSlider, RawInputModifiers.LeftMouseButton);

        Assert.False(slider.IsPointerOver);
        Assert.True(outside.IsPointerOver);

        window.MouseUp(outsideSlider, MouseButton.Left);

        window.Close();
    });

    [Fact]
    public Task Change_Window_Position() => TestSession.Run(() =>
    {
        var window = CreateWindow();
        var newWindowPosition = new PixelPoint(100, 150);
        window.Position = newWindowPosition;
        window.Show();
        Assert.Equal(newWindowPosition, window.Position);

        window.Close();
    });

    [Fact]
    public Task Should_Click_Button_After_Explicit_RunJobs() => TestSession.Run(() =>
    {
        var window = CreateWindow();
        // Regression test for https://github.com/AvaloniaUI/Avalonia/issues/20309
        // Ensure that calling Dispatcher.UIThread.RunJobs() before MouseDown does not throw
        var button = new Button { Content = "Test content" };
        window.Content = button;
        window.Show();

        Dispatcher.UIThread.RunJobs();

        var clickCount = 0;
        button.Click += (_, _) => clickCount++;

        var point = new Point(button.Bounds.Width / 2, button.Bounds.Height / 2);
        var translatePoint = button.TranslatePoint(point, window);

        // Move
        window.MouseMove(translatePoint!.Value);

        // Click
        window.MouseDown(translatePoint.Value, MouseButton.Left);
        window.MouseUp(translatePoint.Value, MouseButton.Left);

        Assert.Equal(1, clickCount);

        window.Close();
    });

    [Fact]
    public Task Touch_Contact_Raises_Touch_Pointer_Events() => TestSession.Run(() =>
    {
        var window = CreateWindow();
        var pressedCount = 0;
        var movedCount = 0;
        var releasedCount = 0;
        PointerType pressedPointerType = default;

        var border = new Border { Background = Brushes.Red };
        border.PointerPressed += (_, e) =>
        {
            pressedCount++;
            pressedPointerType = e.Pointer.Type;
        };
        border.PointerMoved += (_, _) => movedCount++;
        border.PointerReleased += (_, _) => releasedCount++;

        window.Content = border;
        window.Show();

        var touch = window.TouchBegin(new Point(50, 50));
        window.TouchMove(touch, new Point(60, 60));
        window.TouchEnd(touch, new Point(60, 60));

        Assert.Equal(1, pressedCount);
        Assert.Equal(1, movedCount);
        Assert.Equal(1, releasedCount);
        Assert.Equal(PointerType.Touch, pressedPointerType);

        window.Close();
    });

    [Fact]
    public Task Multiple_Touch_Contacts_Are_Distinct_Pointers() => TestSession.Run(() =>
    {
        var window = CreateWindow();
        var pointerIds = new HashSet<int>();

        var border = new Border { Background = Brushes.Red };
        border.PointerPressed += (_, e) => pointerIds.Add(e.Pointer.Id);

        window.Content = border;
        window.Show();

        var touch1 = window.TouchBegin(new Point(30, 30));
        var touch2 = window.TouchBegin(new Point(70, 70));
        window.TouchEnd(touch1, new Point(30, 30));
        window.TouchEnd(touch2, new Point(70, 70));

        Assert.Equal(2, pointerIds.Count);

        window.Close();
    });

    [Fact]
    public Task Disposing_Touch_Pointer_Cancels_Contact() => TestSession.Run(() =>
    {
        var window = CreateWindow();
        var captureLostCount = 0;
        var releasedCount = 0;

        var border = new Border { Background = Brushes.Red };
        border.PointerCaptureLost += (_, _) => captureLostCount++;
        border.PointerReleased += (_, _) => releasedCount++;

        window.Content = border;
        window.Show();

        using (window.TouchBegin(new Point(50, 50)))
        {
        }

        Assert.Equal(1, captureLostCount);
        Assert.Equal(0, releasedCount);

        window.Close();
    });

    [Fact]
    public Task Queued_Press_And_Release_Should_Click_Button_When_Input_Does_Not_Run_Jobs() => TestSession.Run(() =>
    {
        var window = CreateWindow();
        var clickCount = 0;
        var button = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch
        };
        button.Click += (_, _) => clickCount++;

        window.Content = button;
        window.Show();
        RenderForHitTesting(window);

        Dispatcher.UIThread.Post(() => window.MouseDown(new Point(50, 50), MouseButton.Left));
        Dispatcher.UIThread.Post(() => window.MouseUp(new Point(50, 50), MouseButton.Left));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(1, clickCount);
        Assert.False(button.IsPressed);

        window.Close();
    }, TestApplication.Options(o => o.RunJobsOnInput = false));

    [Theory, InlineData(true), InlineData(false)]
    public Task Input_Should_Run_Pending_Jobs_Only_When_Requested(bool runJobsOnInput) => TestSession.Run(() =>
    {
        var window = CreateWindow();
        var pressedCount = 0;
        var border = new Border { Background = Brushes.Red };
        border.PointerPressed += (_, _) => pressedCount++;

        window.Content = border;
        window.Show();
        RenderForHitTesting(window);

        var jobRan = false;
        Dispatcher.UIThread.Post(() => jobRan = true);

        window.MouseDown(new Point(50, 50), MouseButton.Left);

        Assert.Equal(1, pressedCount);
        Assert.Equal(runJobsOnInput, jobRan);

        window.Close();
    }, TestApplication.Options(o => o.RunJobsOnInput = runJobsOnInput));

    [Fact]
    public Task Touch_Should_Not_Run_Pending_Jobs_When_Disabled() => TestSession.Run(() =>
    {
        var window = CreateWindow();
        var events = new List<string>();
        var border = new Border { Background = Brushes.Red };
        border.PointerPressed += (_, _) => events.Add("pressed");
        border.PointerMoved += (_, _) => events.Add("moved");
        border.PointerReleased += (_, _) => events.Add("released");
        border.PointerCaptureLost += (_, _) => events.Add("capture lost");

        window.Content = border;
        window.Show();
        RenderForHitTesting(window);

        var jobRan = false;
        Dispatcher.UIThread.Post(() => jobRan = true);

        var touch = window.TouchBegin(new Point(50, 50));
        window.TouchMove(touch, new Point(60, 60));
        window.TouchEnd(touch, new Point(60, 60));
        window.TouchBegin(new Point(50, 50)).Dispose();

        Assert.Equal(["pressed", "moved", "released", "capture lost", "pressed", "capture lost"], events);
        Assert.False(jobRan);

        window.Close();
    }, TestApplication.Options(o => o.RunJobsOnInput = false));

    [Fact]
    public Task CaptureRenderedFrame_Should_Run_Jobs_When_Input_Does_Not() => TestSession.Run(() =>
    {
        var window = CreateWindow();
        window.Show();

        var jobRan = false;
        Dispatcher.UIThread.Post(() => jobRan = true);

        using var frame = window.CaptureRenderedFrame();

        Assert.NotNull(frame);
        Assert.True(jobRan);

        window.Close();
    }, TestApplication.Options(o => o.RunJobsOnInput = false));

    private static Window CreateWindow() => new() { Width = 100, Height = 100 };

    // Hit testing needs a rendered frame, and direct input does not render one.
    private static void RenderForHitTesting(Window window) => window.CaptureRenderedFrame()?.Dispose();
}
