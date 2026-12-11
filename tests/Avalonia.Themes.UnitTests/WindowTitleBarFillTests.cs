using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Media;
using Avalonia.Themes.Fluent;
using Avalonia.Themes.Fluent2;
using Avalonia.Themes.Simple;
using Avalonia.Themes.UnitTests.Utilities;
using Avalonia.Threading;
using Avalonia.UnitTests;
using Avalonia.VisualTree;
using Xunit;

namespace Avalonia.Themes.UnitTests;

public class FluentWindowTitleBarFillTests() : WindowTitleBarFillTests(typeof(FluentTheme));

public class Fluent2WindowTitleBarFillTests() : WindowTitleBarFillTests(typeof(Fluent2Theme));

public class SimpleWindowTitleBarFillTests() : WindowTitleBarFillTests(typeof(SimpleTheme));

public abstract class WindowTitleBarFillTests(Type typeEntryPoint) : ThemeTestBase(typeEntryPoint)
{
    [Fact]
    public void Title_Bar_Is_Filled_Only_While_Client_Area_Is_Not_Extended()
    {
        CreateAttachedTheme();
        var windowImpl = MockWindowingPlatform.CreateWindowMock();
        windowImpl.Setup(x => x.NeedsManagedDecorations).Returns(true);
        windowImpl.Setup(x => x.RequestedDrawnDecorations).Returns(PlatformRequestedDrawnDecoration.TitleBar);
        var window = new Window(windowImpl.Object);
        window.Show();
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);

        var underlay = window.TopLevelHost.Decorations!.Content!.Underlay!;
        var titleBar = underlay.GetVisualDescendants().Prepend(underlay).OfType<Panel>()
            .Single(x => x.Name == "PART_TitleBar");

        Assert.Equal(255, Assert.IsAssignableFrom<ISolidColorBrush>(titleBar.Background).Color.A);

        windowImpl.Object.ExtendClientAreaToDecorationsChanged?.Invoke(true);
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);

        Assert.Equal(Colors.Transparent, Assert.IsAssignableFrom<ISolidColorBrush>(titleBar.Background).Color);

        windowImpl.Object.ExtendClientAreaToDecorationsChanged?.Invoke(false);
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);

        Assert.Equal(255, Assert.IsAssignableFrom<ISolidColorBrush>(titleBar.Background).Color.A);
    }
}
