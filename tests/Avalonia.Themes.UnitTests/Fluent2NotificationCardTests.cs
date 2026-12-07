using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Notifications;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent2;
using Avalonia.Themes.UnitTests.Utilities;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Xunit;

namespace Avalonia.Themes.UnitTests;

public class Fluent2NotificationCardTests() : ThemeTestBase(typeof(Fluent2Theme))
{
    [Theory]
    [InlineData(NotificationType.Information, false)]
    [InlineData(NotificationType.Success, false)]
    [InlineData(NotificationType.Warning, false)]
    [InlineData(NotificationType.Error, false)]
    [InlineData(NotificationType.Information, true)]
    [InlineData(NotificationType.Success, true)]
    [InlineData(NotificationType.Warning, true)]
    [InlineData(NotificationType.Error, true)]
    public void Card_Background_Is_Opaque(NotificationType type, bool dark)
    {
        CreateAttachedTheme();
        var target = new NotificationCard { Content = "Content", NotificationType = type };
        var window = new Window
        {
            Content = target,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };
        window.Show();
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);

        var border = target.GetVisualDescendants().OfType<Border>().Single(x => x.Name == "CardBorder");
        var brush = Assert.IsAssignableFrom<ISolidColorBrush>(border.Background);

        Assert.Equal(255, brush.Color.A);
    }
}
