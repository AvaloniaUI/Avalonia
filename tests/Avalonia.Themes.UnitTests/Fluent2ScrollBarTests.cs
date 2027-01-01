using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Themes.Fluent2;
using Avalonia.Themes.UnitTests.Utilities;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Xunit;

namespace Avalonia.Themes.UnitTests;

public class Fluent2ScrollBarTests() : ThemeTestBase(typeof(Fluent2Theme))
{
    [Theory]
    [InlineData(Orientation.Vertical)]
    [InlineData(Orientation.Horizontal)]
    public void Collapsed_Thumb_Can_Be_Dragged_From_Its_Center(Orientation orientation)
    {
        CreateAttachedTheme();
        var isVertical = orientation == Orientation.Vertical;
        var scrollViewer = new ScrollViewer
        {
            Width = 200,
            Height = 200,
            HorizontalScrollBarVisibility = isVertical ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = isVertical ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,
            Content = new Border { Width = isVertical ? 100 : 1000, Height = isVertical ? 1000 : 100 }
        };
        var window = new Window { Width = 300, Height = 300, Content = scrollViewer };
        window.Show();
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);

        var scrollBar = scrollViewer.GetVisualDescendants().OfType<ScrollBar>().Single(x => x.Orientation == orientation);
        var track = scrollBar.GetVisualDescendants().OfType<Track>().Single();
        var thumb = track.Thumb!;
        var drawn = thumb.GetVisualDescendants().OfType<Border>().Single();
        var drawnBounds = new Rect(drawn.Bounds.Size).TransformToAABB(drawn.TransformToVisual(track)!.Value);
        var start = track.TranslatePoint(thumb.Bounds.Center, window)!.Value;
        var end = start + (isVertical ? new Point(0, 40) : new Point(40, 0));
        var startOffset = isVertical ? thumb.Bounds.Y : thumb.Bounds.X;

        Assert.False(scrollBar.IsExpanded);
        Assert.True(isVertical ? drawnBounds.Width < thumb.Bounds.Width : drawnBounds.Height < thumb.Bounds.Height);
        Assert.False(drawnBounds.Contains(thumb.Bounds.Center));

        window.MouseMove(start);
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(end);
        window.MouseUp(end, MouseButton.Left);
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);

        Assert.Equal(40, (isVertical ? thumb.Bounds.Y : thumb.Bounds.X) - startOffset, 0.5);
    }
}
