using System;
using Avalonia.Controls.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.UnitTests;
using Moq;
using Xunit;

namespace Avalonia.Controls.UnitTests;

public class MacOSTrafficLightsHostTests : ScopedTestBase
{
    private readonly Mock<IWindowImpl> _windowImpl;
    private readonly Mock<IMacOSOptionsTopLevelImpl> _macOS;
    private readonly IDisposable _app;

    public MacOSTrafficLightsHostTests()
    {
        _windowImpl = MockWindowingPlatform.CreateWindowMock();
        _macOS = _windowImpl.As<IMacOSOptionsTopLevelImpl>();
        _macOS.Setup(x => x.TrafficLightsSize).Returns(new Size(54, 16));
        _macOS.SetupProperty(x => x.TrafficLightsSizeChanged);
        _app = UnitTestApplication.Start(TestServices.StyledWindow.With(
            windowingPlatform: new MockWindowingPlatform(() => _windowImpl.Object)));
    }

    public override void Dispose()
    {
        _app.Dispose();
        base.Dispose();
    }

    [Fact]
    public void GetTrafficLightsSize_Should_Throw_For_Null_Window()
    {
        Assert.Throws<ArgumentNullException>(() => MacOSTrafficLightsHost.GetTrafficLightsSize(null!));
    }

    [Fact]
    public void GetTrafficLightsSize_Should_Return_Platform_Traffic_Lights_Size()
    {
        var window = new Window();

        Assert.Equal(new Size(54, 16), MacOSTrafficLightsHost.GetTrafficLightsSize(window));
    }

    [Fact]
    public void GetTrafficLightsSize_Should_Follow_Platform_Changes()
    {
        var window = new Window();
        _macOS.Setup(x => x.TrafficLightsSize).Returns(new Size(60, 20));

        var size = MacOSTrafficLightsHost.GetTrafficLightsSize(window);

        Assert.Equal(new Size(60, 20), size);
    }

    [Fact]
    public void GetTrafficLightsSize_Should_Return_Zero_On_Unsupported_Platform()
    {
        var window = new Window(MockWindowingPlatform.CreateWindowMock().Object);

        Assert.Equal(default, MacOSTrafficLightsHost.GetTrafficLightsSize(window));
    }

    [Fact]
    public void Window_Without_Host_Should_Not_Subscribe_To_Traffic_Lights_Size_Changes()
    {
        var window = CreateWindow(new Canvas());

        window.Show();

        Assert.Null(_macOS.Object.TrafficLightsSizeChanged);
    }

    [Fact]
    public void Removing_Active_Host_Should_Switch_To_Remaining_Host()
    {
        var first = new MacOSTrafficLightsHost();
        var second = new MacOSTrafficLightsHost();
        var canvas = CreateCanvas(first, 10, 20);
        canvas.Children.Add(second);
        Canvas.SetLeft(second, 200);
        Canvas.SetTop(second, 20);
        var window = CreateWindow(canvas);
        window.Show();

        canvas.Children.Remove(first);
        window.LayoutManager.ExecuteLayoutPass();

        Assert.NotNull(_macOS.Object.TrafficLightsSizeChanged);
        _macOS.Verify(m => m.SetTrafficLightsPosition(new Point(200, 20)));
    }

    [Fact]
    public void Closing_Window_Should_Unsubscribe_Without_Restoring_System_Layout()
    {
        var window = CreateWindow(CreateCanvas(new MacOSTrafficLightsHost(), 10, 20));
        window.Show();

        window.Close();

        Assert.Null(_macOS.Object.TrafficLightsSizeChanged);
        _macOS.Verify(m => m.SetTrafficLightsPosition(null), Times.Never);
    }

    [Fact]
    public void Moving_Host_Between_Windows_Should_Transfer_Placement_And_Subscription()
    {
        var host = new MacOSTrafficLightsHost();
        var source = CreateCanvas(host, 10, 20);
        var first = CreateWindow(source);
        first.Show();

        var otherImpl = MockWindowingPlatform.CreateWindowMock();
        var otherMacOS = otherImpl.As<IMacOSOptionsTopLevelImpl>();
        otherMacOS.Setup(x => x.TrafficLightsSize).Returns(new Size(60, 20));
        otherMacOS.SetupProperty(x => x.TrafficLightsSizeChanged);
        var destination = new Canvas();
        var second = new Window(otherImpl.Object) { Content = destination };
        second.Show();

        source.Children.Remove(host);
        destination.Children.Add(host);
        second.LayoutManager.ExecuteLayoutPass();

        Assert.Null(_macOS.Object.TrafficLightsSizeChanged);
        _macOS.Verify(m => m.SetTrafficLightsPosition(null));
        Assert.NotNull(otherMacOS.Object.TrafficLightsSizeChanged);
        Assert.Equal(new Size(60, 20), host.Bounds.Size);
        otherMacOS.Verify(m => m.SetTrafficLightsPosition(new Point(10, 20)));
    }

    [Fact]
    public void Host_Without_Size_Should_Fit_Traffic_Lights()
    {
        var host = new MacOSTrafficLightsHost();
        var window = CreateWindow(new Canvas { Children = { host } });

        window.Show();

        Assert.Equal(new Size(54, 16), host.Bounds.Size);
    }

    [Fact]
    public void Host_Should_Follow_Traffic_Lights_Size_Changes()
    {
        var host = new MacOSTrafficLightsHost();
        var window = CreateWindow(new Canvas { Children = { host } });
        window.Show();

        _macOS.Object.TrafficLightsSizeChanged!(new Size(60, 20));
        window.LayoutManager.ExecuteLayoutPass();

        Assert.Equal(new Size(60, 20), host.Bounds.Size);
    }

    [Fact]
    public void Explicit_Smaller_Size_Should_Apply_Naturally()
    {
        var host = new MacOSTrafficLightsHost { Width = 20, Height = 10 };
        var window = CreateWindow(new Canvas { Children = { host } });

        window.Show();

        Assert.Equal(new Size(20, 10), host.Bounds.Size);
    }

    [Fact]
    public void Style_Width_Should_Apply_Naturally()
    {
        var host = new MacOSTrafficLightsHost();
        var window = CreateWindow(new Canvas { Children = { host } });
        window.Styles.Add(new Style(x => x.OfType<MacOSTrafficLightsHost>())
        {
            Setters = { new Setter(Layoutable.WidthProperty, 20d) }
        });

        window.Show();

        Assert.Equal(20, host.Bounds.Width);
    }

    [Fact]
    public void PreMeasured_Host_Should_Update_Size_When_Attached_And_Detached()
    {
        var host = new MacOSTrafficLightsHost();
        host.Measure(Size.Infinity);
        Assert.Equal(default, host.DesiredSize);

        var canvas = new Canvas { Children = { host } };
        var window = CreateWindow(canvas);
        window.Show();
        Assert.Equal(new Size(54, 16), host.DesiredSize);

        canvas.Children.Remove(host);
        host.Measure(Size.Infinity);
        Assert.Equal(default, host.DesiredSize);
    }

    [Theory]
    [InlineData(100, 40, 33, 32)]
    [InlineData(100, 16, 33, 20)]
    [InlineData(54, 40, 10, 32)]
    [InlineData(54, 16, 10, 20)]
    public void Traffic_Lights_Should_Be_Centered_In_Host(double width, double height, double x, double y)
    {
        var host = new MacOSTrafficLightsHost { Width = width, Height = height };
        var window = CreateWindow(CreateCanvas(host, 10, 20));

        window.Show();

        _macOS.Verify(m => m.SetTrafficLightsPosition(new Point(x, y)));
    }

    [Fact]
    public void Traffic_Lights_Should_Align_To_Top_Leading_Corner_Of_Smaller_Host()
    {
        var host = new MacOSTrafficLightsHost { Width = 20, Height = 10 };
        var window = CreateWindow(CreateCanvas(host, 10, 20));

        window.Show();

        _macOS.Verify(m => m.SetTrafficLightsPosition(new Point(10, 20)));
    }

    [Theory]
    [InlineData(-8, 20)]
    [InlineData(12, -4)]
    [InlineData(-12, -20)]
    public void Traffic_Lights_Should_Preserve_Negative_Coordinates(double x, double y)
    {
        var window = CreateWindow(CreateCanvas(new MacOSTrafficLightsHost(), x, y));

        window.Show();

        _macOS.Verify(m => m.SetTrafficLightsPosition(new Point(x, y)));
    }

    [Fact]
    public void Traffic_Lights_Should_Follow_Host_Position()
    {
        var host = new MacOSTrafficLightsHost { Width = 100, Height = 40 };
        var window = CreateWindow(CreateCanvas(host, 10, 20));
        window.Show();

        Canvas.SetLeft(host, 50);
        window.LayoutManager.ExecuteLayoutPass();

        _macOS.Verify(m => m.SetTrafficLightsPosition(new Point(73, 32)));
    }

    [Theory]
    [InlineData(FlowDirection.LeftToRight, FlowDirection.LeftToRight, 33)]
    [InlineData(FlowDirection.RightToLeft, FlowDirection.LeftToRight, 313)]
    [InlineData(FlowDirection.LeftToRight, FlowDirection.RightToLeft, 313)]
    [InlineData(FlowDirection.RightToLeft, FlowDirection.RightToLeft, 33)]
    public void Traffic_Lights_Should_Use_Titlebar_Direction_Independently_Of_Content_Direction(
        FlowDirection titlebarDirection, FlowDirection contentDirection, double x)
    {
        _macOS.Setup(m => m.TitlebarFlowDirection).Returns(titlebarDirection);
        var host = new MacOSTrafficLightsHost { Width = 100, Height = 40 };
        var canvas = CreateCanvas(host, 10, 20);
        canvas.FlowDirection = contentDirection;
        var window = CreateWindow(canvas);

        window.Show();

        _macOS.Verify(m => m.SetTrafficLightsPosition(new Point(x, 32)));
    }

    [Fact]
    public void First_Visible_Host_Should_Receive_Traffic_Lights()
    {
        var hiddenHost = new MacOSTrafficLightsHost { Width = 100, Height = 40, IsVisible = false };
        var visibleHost = new MacOSTrafficLightsHost { Width = 100, Height = 40 };
        var canvas = CreateCanvas(hiddenHost, 10, 20);
        canvas.Children.Add(visibleHost);
        Canvas.SetLeft(visibleHost, 200);
        Canvas.SetTop(visibleHost, 20);
        var window = CreateWindow(canvas);

        window.Show();

        _macOS.Verify(m => m.SetTrafficLightsPosition(new Point(223, 32)));
    }

    [Fact]
    public void Hiding_Host_Should_Restore_System_Layout()
    {
        var host = new MacOSTrafficLightsHost { Width = 100, Height = 40 };
        var window = CreateWindow(CreateCanvas(host, 10, 20));
        window.Show();

        host.IsVisible = false;
        window.LayoutManager.ExecuteLayoutPass();

        _macOS.Verify(m => m.SetTrafficLightsPosition(null));
    }

    [Fact]
    public void Removing_Host_Should_Restore_System_Layout_And_Unsubscribe()
    {
        var host = new MacOSTrafficLightsHost { Width = 100, Height = 40 };
        var canvas = CreateCanvas(host, 10, 20);
        var window = CreateWindow(canvas);
        window.Show();

        canvas.Children.Remove(host);

        Assert.Null(_macOS.Object.TrafficLightsSizeChanged);
        _macOS.Verify(m => m.SetTrafficLightsPosition(null));
    }

    [Fact]
    public void Zero_Traffic_Lights_Size_Should_Collapse_Host_And_Restore_System_Layout()
    {
        var host = new MacOSTrafficLightsHost();
        var window = CreateWindow(CreateCanvas(host, 10, 20));
        window.Show();

        _macOS.Object.TrafficLightsSizeChanged!(default);
        window.LayoutManager.ExecuteLayoutPass();

        Assert.Equal(default, host.Bounds.Size);
        _macOS.Verify(m => m.SetTrafficLightsPosition(null));
    }

    [Fact]
    public void Host_Should_Apply_Placement_When_Initially_Zero_Size_Becomes_Available()
    {
        _macOS.Setup(x => x.TrafficLightsSize).Returns(default(Size));
        var host = new MacOSTrafficLightsHost();
        var window = CreateWindow(CreateCanvas(host, 10, 20));
        window.Show();

        _macOS.Object.TrafficLightsSizeChanged!(new Size(54, 16));
        window.LayoutManager.ExecuteLayoutPass();

        Assert.Equal(new Size(54, 16), host.Bounds.Size);
        _macOS.Verify(m => m.SetTrafficLightsPosition(new Point(10, 20)), Times.Once);
    }

    [Fact]
    public void Host_Should_Restore_Placement_When_Size_Recovers_From_Zero()
    {
        var host = new MacOSTrafficLightsHost();
        var window = CreateWindow(CreateCanvas(host, 10, 20));
        window.Show();
        _macOS.Object.TrafficLightsSizeChanged!(default);
        window.LayoutManager.ExecuteLayoutPass();

        _macOS.Object.TrafficLightsSizeChanged!(new Size(54, 16));
        window.LayoutManager.ExecuteLayoutPass();

        Assert.Equal(new Size(54, 16), host.Bounds.Size);
        _macOS.Verify(m => m.SetTrafficLightsPosition(new Point(10, 20)), Times.Exactly(2));
    }

    [Fact]
    public void Unsupported_Platform_Should_Measure_Host_To_Zero()
    {
        var host = new MacOSTrafficLightsHost();
        var window = new Window(MockWindowingPlatform.CreateWindowMock().Object)
        {
            Content = new Canvas { Children = { host } }
        };

        window.Show();

        Assert.Equal(default, host.Bounds.Size);
    }

    private static Window CreateWindow(Control content) => new()
    {
        Width = 400,
        Height = 200,
        ExtendClientAreaToDecorationsHint = true,
        Content = content
    };

    private static Canvas CreateCanvas(Control host, double left, double top)
    {
        Canvas.SetLeft(host, left);
        Canvas.SetTop(host, top);
        return new Canvas { Children = { host } };
    }
}
