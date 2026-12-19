using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Themes.Fluent2;
using Avalonia.Themes.UnitTests.Utilities;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Xunit;

namespace Avalonia.Themes.UnitTests;

public class Fluent2TextBoxTests() : ThemeTestBase(typeof(Fluent2Theme))
{
    [Fact]
    public void Clear_Button_Background_Follows_Its_Corner_Radius()
    {
        var target = ShowTextBox("clearButton");

        Assert.True(target.Focus());
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);

        AssertBackgroundCorners(Assert.IsType<Button>(target.InnerRightContent));
    }

    [Fact]
    public void Reveal_Password_Button_Background_Follows_Its_Corner_Radius()
    {
        var target = ShowTextBox("revealPasswordButton");

        AssertBackgroundCorners(Assert.IsType<ToggleButton>(target.InnerRightContent));
    }

    private TextBox ShowTextBox(string buttonClass)
    {
        CreateAttachedTheme();
        var target = new TextBox { Text = "Text", PasswordChar = '*' };
        target.Classes.Add(buttonClass);
        var window = new Window { Content = target };
        window.Show();
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);
        return target;
    }

    private static void AssertBackgroundCorners(Button button)
    {
        Assert.NotEqual(default, button.CornerRadius);

        var presenter = button.GetVisualChildren().OfType<ContentPresenter>().Single();
        Assert.Equal(button.CornerRadius, presenter.CornerRadius);
    }
}
