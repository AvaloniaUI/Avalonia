#nullable enable

using System;
using System.Threading.Tasks;

namespace Avalonia.Headless.UnitTests;

internal static class TestSession
{
    public static HeadlessUnitTestSession Start(
        AvaloniaTestIsolationLevel isolationLevel = AvaloniaTestIsolationLevel.PerTest,
        AvaloniaHeadlessPlatformOptions? options = null)
    {
        options ??= TestApplication.DefaultOptions();
        return HeadlessUnitTestSession.StartNew(() => TestApplication.BuildAvaloniaApp(options), isolationLevel);
    }

    /// <summary>
    /// Runs <paramref name="body"/> in a single dispatch of a new session, then disposes the session.
    /// </summary>
    public static async Task Run(Action body, AvaloniaHeadlessPlatformOptions? options = null)
    {
        await using var session = Start(options: options);
        await session.Dispatch(body, TestContext.Current.CancellationToken);
    }

    /// <inheritdoc cref="Run(Action, AvaloniaHeadlessPlatformOptions?)"/>
    public static async Task Run(Func<Task> body, AvaloniaHeadlessPlatformOptions? options = null)
    {
        await using var session = Start(options: options);
        await session.Dispatch(async () =>
        {
            await body();
            return 0;
        }, TestContext.Current.CancellationToken);
    }
}
