using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Themes.Fluent2;
using Avalonia.Themes.UnitTests.Utilities;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Xunit;

namespace Avalonia.Themes.UnitTests;

public class Fluent2DrawerPageTests() : ThemeTestBase(typeof(Fluent2Theme))
{
    [Theory]
    [InlineData(DrawerPlacement.Left, "PART_PaneButton")]
    [InlineData(DrawerPlacement.Bottom, "PART_BottomPaneButton")]
    public void Pane_Button_Is_Visible_When_Split_Drawer_Is_Closed(DrawerPlacement placement, string buttonName)
    {
        CreateAttachedTheme();
        var target = new DrawerPage
        {
            DrawerLayoutBehavior = DrawerLayoutBehavior.Split,
            DrawerPlacement = placement,
            IsOpen = true,
            Drawer = new ListBox(),
            Content = new ContentPage(),
        };
        var window = new Window { Width = 800, Height = 400, Content = target };
        window.Show();
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);

        var button = target.GetVisualDescendants().OfType<ToggleButton>()
            .Single(x => x.Name == buttonName && x.TemplatedParent == target);

        Assert.Equal(SplitViewDisplayMode.Inline, target.DisplayMode);
        Assert.False(button.IsEffectivelyVisible);

        target.IsOpen = false;
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);

        Assert.True(button.IsEffectivelyVisible);
    }
}
