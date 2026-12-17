using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.Themes.Fluent2;
using Avalonia.Themes.UnitTests.Utilities;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Xunit;

namespace Avalonia.Themes.UnitTests;

public class Fluent2NavigationPageTests() : ThemeTestBase(typeof(Fluent2Theme))
{
    [Fact]
    public void Modal_Page_Is_Presented_On_Opaque_Background()
    {
        CreateAttachedTheme();
        var target = new NavigationPage { ModalTransition = null };
        var window = new Window { Width = 400, Height = 300, Content = target };
        window.Show();
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);

        _ = target.PushAsync(new ContentPage());
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);
        _ = target.PushModalAsync(new ContentPage());
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);

        var presenters = target.GetVisualDescendants().OfType<ContentPresenter>()
            .Where(x => x.Name is "PART_ModalPresenter" or "PART_ModalBackPresenter")
            .ToList();

        Assert.Equal(2, presenters.Count);
        Assert.Contains(presenters, x => x.IsVisible);

        foreach (var presenter in presenters)
        {
            var background = Assert.IsAssignableFrom<ISolidColorBrush>(presenter.Background);
            Assert.Equal(255, background.Color.A);
        }
    }
}
