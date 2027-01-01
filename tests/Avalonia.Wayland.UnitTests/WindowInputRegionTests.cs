using Avalonia.Wayland.Server.Persistent;
using Xunit;

namespace Avalonia.Wayland.UnitTests;

public class WindowInputRegionTests
{
    [Fact]
    public void Large_Shadow_Respects_CanResize()
    {
        var surface = new PixelSize(408, 258);
        var geometry = new PixelRect(24, 24, 360, 210);

        Assert.Equal(new PixelRect(16, 16, 376, 226), WXdgTopLevel.GetInputBounds(surface, geometry, canResize: true));
        Assert.Equal(geometry, WXdgTopLevel.GetInputBounds(surface, geometry, canResize: false));
    }
}
