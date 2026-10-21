using Avalonia.Threading;

namespace Avalonia.Headless.NUnit.UnitTests;

public class SetupTests
{
    private static int s_instanceCount;
    private Application _setupApp;

    [SetUp]
    public void SetUp()
    {
        Dispatcher.UIThread.VerifyAccess();
        _setupApp = Application.Current;
        ++s_instanceCount;
    }

    [AvaloniaTest, TestCase(1), TestCase(2)]
    public void Setup_TearDown_Should_Work(int index)
    {
        Assert.That(s_instanceCount, Is.EqualTo(1));
    }

    [AvaloniaTest]
    public void Setup_Runs_In_The_Same_Application_As_Test()
    {
        Assert.That(_setupApp, Is.TypeOf<TestApplication>());
        Assert.That(Application.Current, Is.SameAs(_setupApp));
    }

    [TearDown]
    public void TearDown()
    {
        Dispatcher.UIThread.VerifyAccess();
        Assert.That(Application.Current, Is.SameAs(_setupApp));
        --s_instanceCount;
    }
}
