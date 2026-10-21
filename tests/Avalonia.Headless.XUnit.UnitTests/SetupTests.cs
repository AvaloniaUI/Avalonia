using System;
using Avalonia.Threading;

namespace Avalonia.Headless.XUnit.UnitTests;

public class SetupTests : IDisposable
{
    private static int s_instanceCount;
    private readonly Application _setupApp;

    public SetupTests()
    {
        Dispatcher.UIThread.VerifyAccess();
        _setupApp = Application.Current;
        ++s_instanceCount;
    }

    [AvaloniaTheory, InlineData(1), InlineData(2)]
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage(
        "Usage",
        "xUnit1026:Theory methods should use all of their parameters",
        Justification = "Used to run the test several times")]
    public void Setup_TearDown_Should_Work(int index)
    {
        Assert.Equal(1, s_instanceCount);
    }

    [AvaloniaFact]
    public void Setup_Runs_In_The_Same_Application_As_Test()
    {
        Assert.IsType<TestApplication>(_setupApp);
        Assert.Same(_setupApp, Application.Current);
    }

    public void Dispose()
    {
        Dispatcher.UIThread.VerifyAccess();
        Assert.Same(_setupApp, Application.Current);
        --s_instanceCount;
    }
}
