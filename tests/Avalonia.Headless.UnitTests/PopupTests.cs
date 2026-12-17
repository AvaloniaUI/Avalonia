using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Avalonia.Headless.UnitTests;

public class PopupTests
{
    [Fact]
    public Task Point_To_Screen_Respects_Window_Position() => TestSession.Run(() =>
    {
        var window = new Window { Width = 100, Height = 100, Position = new PixelPoint(100, 200) };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new PixelPoint(110, 220), window.PointToScreen(new Point(10, 20)));
        Assert.Equal(new Point(10, 20), window.PointToClient(new PixelPoint(110, 220)));

        window.Close();
    });

    [Fact]
    public Task Popup_Uses_Dedicated_TopLevel() => TestSession.Run(() =>
    {
        var target = new Border { Background = Brushes.Red };
        var popup = new Popup { PlacementTarget = target, Child = new Border { Width = 20, Height = 20 } };
        var window = new Window { Width = 100, Height = 100, Content = new Panel { Children = { target, popup } } };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.False(popup.IsOpen);
        Assert.False(popup.IsUsingOverlayLayer);
        Assert.Null(GetPopupTopLevel(popup));

        popup.Open();
        Dispatcher.UIThread.RunJobs();

        Assert.True(popup.IsOpen);
        Assert.False(popup.IsUsingOverlayLayer);
        Assert.True(GetPopupTopLevel(popup) is PopupRoot);

        window.Close();

        Assert.False(popup.IsOpen);
        Assert.False(popup.IsUsingOverlayLayer);
        Assert.Null(GetPopupTopLevel(popup));
    });

    [Fact]
    public Task Popup_Placement_Respects_Window_Position() => TestSession.Run(() =>
    {
        var target = new Border
        {
            Width = 20,
            Height = 20,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Background = Brushes.Red
        };
        var popup = new Popup
        {
            PlacementTarget = target,
            Placement = PlacementMode.Bottom,
            Child = new Border { Width = 20, Height = 20 }
        };
        var window = new Window
        {
            Width = 100,
            Height = 100,
            Content = new Panel { Children = { target, popup } },
            Position = new PixelPoint(100, 200)
        };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        popup.Open();
        Dispatcher.UIThread.RunJobs();

        var popupRoot = GetPopupTopLevel(popup);
        Assert.NotNull(popupRoot);

        var expected = target.PointToScreen(new Point(0, target.Bounds.Height));
        Assert.Equal(expected, popupRoot.PointToScreen(default));

        window.Close();
    });

    [Fact]
    public Task Can_Click_Button_Inside_Platform_Popup() => TestSession.Run(() =>
    {
        var clickCount = 0;
        var button = new Button { Width = 80, Height = 30 };
        button.Click += (_, _) => clickCount++;

        var target = new Border { Background = Brushes.Red };
        var popup = new Popup { PlacementTarget = target, Child = button };
        var window = new Window { Width = 100, Height = 100, Content = new Panel { Children = { target, popup } } };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        popup.Open();
        Dispatcher.UIThread.RunJobs();

        var popupRoot = GetPopupTopLevel(popup);
        Assert.NotNull(popupRoot);

        popupRoot.MouseDown(new Point(40, 15), MouseButton.Left);
        popupRoot.MouseUp(new Point(40, 15), MouseButton.Left);

        Assert.Equal(1, clickCount);

        window.Close();
    });

    [Fact]
    public Task Nested_Popup_Is_Owned_By_Parent_Popup() => TestSession.Run(() =>
    {
        var nestedTarget = new Border { Width = 20, Height = 20, Background = Brushes.Green };
        var nestedPopup = new Popup { PlacementTarget = nestedTarget, Child = new Border { Width = 10, Height = 10 } };
        var target = new Border { Background = Brushes.Red };
        var popup = new Popup
        {
            PlacementTarget = target, Child = new Panel { Children = { nestedTarget, nestedPopup } }
        };
        var window = new Window { Width = 100, Height = 100, Content = new Panel { Children = { target, popup } } };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        popup.Open();
        Dispatcher.UIThread.RunJobs();
        nestedPopup.Open();
        Dispatcher.UIThread.RunJobs();

        Assert.Same(popup, Assert.Single(window.OpenedPopups));

        Assert.Same(nestedPopup, Assert.Single(popup.OpenedPopups));
        Assert.Empty(nestedPopup.OpenedPopups);

        // The nested popup is hosted in the parent popup's own top level.
        Assert.Same(GetPopupTopLevel(popup), TopLevel.GetTopLevel(nestedTarget));

        nestedPopup.Close();
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(popup.OpenedPopups);
        Assert.Single(window.OpenedPopups);

        popup.Close();
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(window.OpenedPopups);

        window.Close();
    });

    [Fact]
    public Task Nested_Popup_Placement_Respects_Parent_Popup_Position() => TestSession.Run(() =>
    {
        var nestedTarget = new Border
        {
            Width = 20,
            Height = 20,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(10, 5, 0, 0),
            Background = Brushes.Green
        };
        var nestedPopup = new Popup
        {
            PlacementTarget = nestedTarget,
            Placement = PlacementMode.Bottom,
            Child = new Border { Width = 20, Height = 20 }
        };
        var target = new Border
        {
            Width = 20,
            Height = 20,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(30, 40, 0, 0),
            Background = Brushes.Red
        };
        var popup = new Popup
        {
            PlacementTarget = target,
            Placement = PlacementMode.Bottom,
            Child = new Panel { Width = 20, Height = 50, Children = { nestedTarget, nestedPopup } }
        };
        var window = new Window
        {
            Width = 100,
            Height = 100,
            Content = new Panel { Children = { target, popup } },
            Position = new PixelPoint(100, 200)
        };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        popup.Open();
        Dispatcher.UIThread.RunJobs();
        nestedPopup.Open();
        Dispatcher.UIThread.RunJobs();

        var popupRoot = GetPopupTopLevel(popup);
        var nestedRoot = GetPopupTopLevel(nestedPopup);
        Assert.Equal(target.PointToScreen(new Point(0, 20)), popupRoot.PointToScreen(default));
        Assert.Equal(nestedTarget.PointToScreen(new Point(0, 20)), nestedRoot.PointToScreen(default));

        window.Close();
    });

    [Fact]
    public Task Popup_Placement_Respects_Render_Scaling() => TestSession.Run(() =>
    {
        var target = new Border
        {
            Width = 20,
            Height = 20,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(30, 40, 0, 0),
            Background = Brushes.Red
        };
        var popup = new Popup
        {
            PlacementTarget = target,
            Placement = PlacementMode.Bottom,
            Child = new Border { Width = 20, Height = 20 }
        };
        var window = new Window
        {
            Width = 100,
            Height = 100,
            Content = new Panel { Children = { target, popup } },
            Position = new PixelPoint(100, 200)
        };
        window.Show();
        window.SetRenderScaling(2);
        Dispatcher.UIThread.RunJobs();

        popup.Open();
        Dispatcher.UIThread.RunJobs();

        var popupRoot = GetPopupTopLevel(popup);
        Assert.Equal(target.PointToScreen(new Point(0, 20)), popupRoot.PointToScreen(default));
        Assert.Equal(2, popupRoot.RenderScaling);

        window.Close();
    });

    [Fact]
    public Task Popup_Follows_Window_Move() => TestSession.Run(() =>
    {
        var target = new Border
        {
            Width = 20,
            Height = 20,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(30, 40, 0, 0),
            Background = Brushes.Red
        };
        var popup = new Popup
        {
            PlacementTarget = target,
            Placement = PlacementMode.Bottom,
            Child = new Border { Width = 20, Height = 20 }
        };
        var window = new Window
        {
            Width = 100,
            Height = 100,
            Content = new Panel { Children = { target, popup } },
            Position = new PixelPoint(100, 200)
        };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        popup.Open();
        Dispatcher.UIThread.RunJobs();

        window.Position = new PixelPoint(300, 400);
        Dispatcher.UIThread.RunJobs();

        var popupRoot = GetPopupTopLevel(popup);
        Assert.Equal(new PixelPoint(330, 460), popupRoot.PointToScreen(default));

        window.Close();
    });

    [Fact]
    public Task Window_Position_Is_Fixed_When_Positioning_Is_Not_Supported() => TestSession.Run(() =>
    {
        var target = new Border
        {
            Width = 20,
            Height = 20,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(30, 40, 0, 0),
            Background = Brushes.Red
        };
        var popup = new Popup
        {
            PlacementTarget = target,
            Placement = PlacementMode.Bottom,
            Child = new Border { Width = 20, Height = 20 }
        };
        var window = new Window
        {
            Width = 100,
            Height = 100,
            Content = new Panel { Children = { target, popup } },
            Position = new PixelPoint(100, 200)
        };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(PixelPoint.Origin, window.Position);
        Assert.Equal(new PixelPoint(10, 20), window.PointToScreen(new Point(10, 20)));

        popup.Open();
        Dispatcher.UIThread.RunJobs();

        var popupRoot = GetPopupTopLevel(popup);
        Assert.Equal(new PixelPoint(30, 60), popupRoot.PointToScreen(default));

        window.Close();
    }, TestApplication.Options(o => o.SupportsWindowPositioning = false));

    [Fact]
    public Task Desktop_Coordinates_Are_Logical_When_Enabled() => TestSession.Run(() =>
    {
        var target = new Border
        {
            Width = 20,
            Height = 20,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(30, 40, 0, 0),
            Background = Brushes.Red
        };
        var popup = new Popup
        {
            PlacementTarget = target,
            Placement = PlacementMode.Bottom,
            Child = new Border { Width = 20, Height = 20 }
        };
        var window = new Window
        {
            Width = 100,
            Height = 100,
            Content = new Panel { Children = { target, popup } },
            Position = new PixelPoint(100, 200)
        };
        window.Show();
        window.SetRenderScaling(2);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(2, window.RenderScaling);
        Assert.Equal(1, window.DesktopScaling);
        Assert.Equal(new PixelPoint(110, 220), window.PointToScreen(new Point(10, 20)));
        Assert.Equal(new Point(10, 20), window.PointToClient(new PixelPoint(110, 220)));

        popup.Open();
        Dispatcher.UIThread.RunJobs();

        var popupRoot = GetPopupTopLevel(popup);
        Assert.Equal(2, popupRoot.RenderScaling);
        Assert.Equal(new PixelPoint(130, 260), popupRoot.PointToScreen(default));

        window.Close();
    }, TestApplication.Options(o => o.UseLogicalDesktopCoordinates = true));

    internal static TopLevel GetPopupTopLevel(Popup popup)
    {
        Assert.NotNull(popup.Child);
        var topLevel = TopLevel.GetTopLevel(popup.Child);
        return topLevel;
    }
}
