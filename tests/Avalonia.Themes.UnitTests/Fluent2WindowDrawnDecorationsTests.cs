using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Controls.Platform;
using Avalonia.Themes.Fluent2;
using Avalonia.Themes.UnitTests.Utilities;
using Avalonia.Threading;
using Avalonia.UnitTests;
using Avalonia.VisualTree;
using Xunit;

namespace Avalonia.Themes.UnitTests;

public class Fluent2WindowDrawnDecorationsTests() : ThemeTestBase(typeof(Fluent2Theme))
{
    [Fact]
    public void Maximize_Button_Shows_Restore_Glyph_When_Window_Is_Maximized()
    {
        CreateAttachedTheme();
        var windowImpl = MockWindowingPlatform.CreateWindowMock();
        windowImpl.Setup(x => x.NeedsManagedDecorations).Returns(true);
        windowImpl.Setup(x => x.RequestedDrawnDecorations).Returns(PlatformRequestedDrawnDecoration.TitleBar);
        windowImpl.Setup(x => x.AllowedWindowActions).Returns(PlatformAllowedWindowActions.All);
        var window = new Window(windowImpl.Object);
        window.Show();
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);

        var decorations = Assert.IsType<WindowDrawnDecorations>(window.TopLevelHost.Decorations);
        var glyph = decorations.Content!.Overlay!.GetVisualDescendants().OfType<PathIcon>()
            .Single(x => x.Name == "RestoreButtonPath");
        var maximizeGlyph = glyph.Data;

        window.WindowState = WindowState.Maximized;
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);

        Assert.NotNull(glyph.Data);
        Assert.NotSame(maximizeGlyph, glyph.Data);

        window.WindowState = WindowState.Normal;
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);

        Assert.Same(maximizeGlyph, glyph.Data);
    }
}
