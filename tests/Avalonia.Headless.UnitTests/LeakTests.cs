using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Avalonia.Headless.UnitTests;

public class LeakTests
{
    [Fact]
    public async Task Previous_FontManager_Should_Be_Collected()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var session = TestSession.Start(AvaloniaTestIsolationLevel.PerTest);

        WeakReference previousFontManager = null;
        for (var i = 0; i < 50; i++)
        {
            var previous = previousFontManager;
            var content = i.ToString();

            previousFontManager = await session.Dispatch(() =>
            {
                // Arrange
                var fontManager = new WeakReference(FontManager.Current);
                var button = new Button { Content = content };
                var window = new Window
                {
                    Content = button
                };

                // Act, just some interaction, to make sure the FontManager is actually used
                window.Show();
                button.Focus();
                window.MouseDown(new Point(1, 1), MouseButton.Left);
                window.Close();

                // Assert
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();

                if (previous is not null)
                {
                    Assert.False(previous.IsAlive, "FontManager of the previous dispatch should have been collected.");
                }

                return fontManager;
            }, ct);
        }
    }
}
