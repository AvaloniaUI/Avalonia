using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Themes.Fluent;
using Avalonia.Themes.Simple;
using Avalonia.Themes.UnitTests.Utilities;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Xunit;

namespace Avalonia.Themes.UnitTests;

public class FluentDrawerPageTests() : DrawerPageTests(typeof(FluentTheme));

public class SimpleDrawerPageTests() : DrawerPageTests(typeof(SimpleTheme));

public abstract class DrawerPageTests(Type typeEntryPoint) : ThemeTestBase(typeEntryPoint)
{
    private static readonly string[] s_paneButtonNames =
    [
        "PART_CompactPaneToggle",
        "PART_PaneButton",
        "PART_BottomPaneButton",
    ];

    [Theory]
    [InlineData(DrawerLayoutBehavior.Overlay, DrawerPlacement.Left)]
    [InlineData(DrawerLayoutBehavior.Split, DrawerPlacement.Left)]
    [InlineData(DrawerLayoutBehavior.CompactOverlay, DrawerPlacement.Left)]
    [InlineData(DrawerLayoutBehavior.CompactInline, DrawerPlacement.Left)]
    [InlineData(DrawerLayoutBehavior.Overlay, DrawerPlacement.Bottom)]
    [InlineData(DrawerLayoutBehavior.Split, DrawerPlacement.Bottom)]
    public void Control_Drawer_Icon_Is_Shown_When_Drawer_Toggles(DrawerLayoutBehavior layout, DrawerPlacement placement)
    {
        CreateAttachedTheme();
        var icon = new Border { Width = 16, Height = 16 };
        var target = new DrawerPage
        {
            DrawerLayoutBehavior = layout,
            DrawerPlacement = placement,
            DrawerIcon = icon,
            Drawer = new ListBox(),
            Content = new ContentPage(),
        };
        var window = new Window { Width = 800, Height = 400, Content = target };
        window.Show();
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);

        AssertIconIsShown(target, icon);

        target.IsOpen = true;
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);

        AssertIconIsShown(target, icon);

        target.IsOpen = false;
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);

        AssertIconIsShown(target, icon);
    }

    [Fact]
    public void Control_Drawer_Icon_Can_Be_Set_On_Shown_Drawer()
    {
        CreateAttachedTheme();
        var target = new DrawerPage
        {
            Drawer = new ListBox(),
            Content = new ContentPage(),
        };
        var window = new Window { Width = 800, Height = 400, Content = target };
        window.Show();
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);

        var icon = new Border { Width = 16, Height = 16 };
        target.DrawerIcon = icon;
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);

        AssertIconIsShown(target, icon);
    }

    private static void AssertIconIsShown(DrawerPage target, Control icon)
    {
        var buttonInView = target.GetVisualDescendants().OfType<ToggleButton>()
            .Any(x => s_paneButtonNames.Contains(x.Name) && x.TemplatedParent == target && x.IsEffectivelyVisible);

        Assert.Equal(buttonInView, icon.IsEffectivelyVisible && icon.GetVisualAncestors().Contains(target));
    }
}
