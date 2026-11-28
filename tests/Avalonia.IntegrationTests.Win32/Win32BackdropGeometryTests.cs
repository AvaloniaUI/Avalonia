using Avalonia.Win32.WinRT.Composition;
using Xunit;

namespace Avalonia.IntegrationTests.Win32;

public class Win32BackdropGeometryTests
{
    [Theory]
    [InlineData(1.25, 400, 225, 16.25, 21.25, 357.5, 172.5, 17.5)]
    [InlineData(1.5, 480, 270, 19.5, 25.5, 429, 207, 21)]
    public void Asymmetric_Insets_And_Radius_Are_Scaled_Without_Rounding(
        double scaling, int width, int height, double x, double y, double clipWidth, double clipHeight,
        double radius)
    {
        var geometry = new Win32BackdropGeometry(new Thickness(13, 17, 21, 25), 14);

        var clip = geometry.ToPixels(new PixelSize(width, height), scaling, 0);

        Assert.Equal(new RoundedRect(new Rect(x, y, clipWidth, clipHeight), radius), clip);
    }

    [Theory]
    [InlineData(null, 12)]
    [InlineData(0d, 0)]
    [InlineData(100d, 25)]
    public void Unset_Radius_Uses_The_Pixel_Default_While_Explicit_Radius_Is_Clamped(
        double? localRadius, double expectedRadius)
    {
        var geometry = new Win32BackdropGeometry(new Thickness(10), localRadius);

        var clip = geometry.ToPixels(new PixelSize(100, 80), 1.5, 12);

        Assert.Equal(new RoundedRect(new Rect(15, 15, 70, 50), expectedRadius), clip);
    }

    [Fact]
    public void Insets_That_Consume_The_Surface_Produce_An_Empty_Clip()
    {
        var geometry = new Win32BackdropGeometry(new Thickness(10, 0, 10, 0), 5);

        Assert.Equal(default(RoundedRect), geometry.ToPixels(new PixelSize(30, 50), 1.5, 0));
    }

    [Fact]
    public void No_Local_Settings_Keep_The_Full_Surface_And_The_Legacy_Pixel_Radius()
    {
        var clip = Win32BackdropGeometry.Default.ToPixels(new PixelSize(120, 80), 1.5, 16);

        Assert.Equal(new RoundedRect(new Rect(0, 0, 120, 80), 16), clip);
    }
}
