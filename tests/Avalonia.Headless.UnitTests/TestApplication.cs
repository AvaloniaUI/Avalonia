#nullable enable

using System;
using Avalonia.Themes.Simple;

namespace Avalonia.Headless.UnitTests;

public class TestApplication : Application
{
    public TestApplication()
    {
        Styles.Add(new SimpleTheme());
    }

    public static AvaloniaHeadlessPlatformOptions DefaultOptions() => new()
    {
        UseHeadlessDrawing = false, OverlayPopups = false
    };

    public static AvaloniaHeadlessPlatformOptions Options(Action<AvaloniaHeadlessPlatformOptions> configure)
    {
        var options = DefaultOptions();
        configure(options);
        return options;
    }

    public static AppBuilder BuildAvaloniaApp(AvaloniaHeadlessPlatformOptions options) =>
        AppBuilder.Configure<TestApplication>()
            .UseHarfBuzz()
            .UseSkia()
            .UseHeadless(options);
}
