using System;
using System.Linq;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Themes.Fluent2;
using Avalonia.Themes.UnitTests.Utilities;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Xunit;

namespace Avalonia.Themes.UnitTests;

public class Fluent2SplitViewTests() : ThemeTestBase(typeof(Fluent2Theme))
{
    [Theory]
    [InlineData(SplitViewDisplayMode.Inline, SplitViewDisplayMode.CompactInline, false)]
    [InlineData(SplitViewDisplayMode.Inline, SplitViewDisplayMode.CompactInline, true)]
    [InlineData(SplitViewDisplayMode.Overlay, SplitViewDisplayMode.CompactOverlay, false)]
    [InlineData(SplitViewDisplayMode.Overlay, SplitViewDisplayMode.CompactOverlay, true)]
    public void Pane_Is_Visible_In_Compact_Mode_After_Closing_In_Non_Compact_Mode(
        SplitViewDisplayMode closedMode,
        SplitViewDisplayMode compactMode,
        bool isPaneOpen)
    {
        CreateAttachedTheme();
        var clock = new TestClock();
        var target = new SplitView
        {
            DisplayMode = closedMode,
            IsPaneOpen = true,
            OpenPaneLength = 200,
            CompactPaneLength = 48,
            Pane = new Border(),
            Content = new Border(),
        };
        var window = new Window { Width = 800, Height = 400, Content = target, Clock = clock };
        window.Show();
        Settle(clock);

        var paneRoot = target.GetVisualDescendants().OfType<Panel>().Single(x => x.Name == "PART_PaneRoot");

        target.IsPaneOpen = false;
        Settle(clock);

        Assert.False(paneRoot.IsVisible);

        target.DisplayMode = compactMode;
        target.IsPaneOpen = isPaneOpen;
        Settle(clock);

        Assert.True(paneRoot.IsVisible);
        Assert.Equal(isPaneOpen ? 200 : 48, paneRoot.Bounds.Width);
    }

    private static void Settle(TestClock clock)
    {
        for (var i = 0; i < 10; i++)
        {
            Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);
            clock.Step(TimeSpan.FromMilliseconds(50));
        }

        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);
    }

    private class TestClock : ClockBase
    {
        private TimeSpan _time;

        public void Step(TimeSpan delta)
        {
            _time += delta;
            Pulse(_time);
        }
    }
}
