using Avalonia.Platform;
using Avalonia.Rendering;
using Avalonia.UnitTests;
using Moq;
using Xunit;

namespace Avalonia.Base.UnitTests.Rendering;

public class CompositorIdleTests : CompositorTestsBase
{
    [Fact]
    public void Graphics_Context_Is_Notified_Once_When_The_Last_Target_Stops_And_Rendering_Goes_Idle()
    {
        var idle = new Mock<IPlatformGraphicsContextIdleFeature>();
        var context = new Mock<IPlatformGraphicsContext>();
        context.Setup(x => x.TryGetFeature(typeof(IPlatformGraphicsContextIdleFeature))).Returns(idle.Object);
        var graphics = Mock.Of<IPlatformGraphics>(x => x.CreateContext() == context.Object);
        using var services = new CompositorTestServices(graphics: graphics);
        var loop = (IRenderLoopTask)services.Compositor.Server;
        var second = services.Compositor.CreateCompositionTarget(() => []);
        second.IsEnabled = true;
        services.RunJobs();

        services.TopLevel.StopRendering();
        Drain();
        idle.Verify(x => x.OnAllTargetsIdle(), Times.Never);

        second.IsEnabled = false;
        services.RunJobs();
        idle.Verify(x => x.OnAllTargetsIdle(), Times.Never);
        services.TopLevel.StartRendering();
        Drain();
        idle.Verify(x => x.OnAllTargetsIdle(), Times.Never);

        services.TopLevel.StopRendering();
        Drain();
        Assert.False(loop.Render());
        idle.Verify(x => x.OnAllTargetsIdle(), Times.Once);

        services.TopLevel.StartRendering();
        services.RunJobs();
        services.TopLevel.StopRendering();
        Drain();
        idle.Verify(x => x.OnAllTargetsIdle(), Times.Exactly(2));

        void Drain()
        {
            services.RunJobs();
            for (var i = 0; i < 100; i++)
                if (!loop.Render())
                    return;
            Assert.Fail("The compositor did not go idle.");
        }
    }
}
