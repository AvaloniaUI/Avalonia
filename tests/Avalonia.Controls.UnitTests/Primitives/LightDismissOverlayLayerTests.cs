using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.UnitTests;
using Xunit;

namespace Avalonia.Controls.UnitTests.Primitives;

public class LightDismissOverlayLayerTests : ScopedTestBase
{
    [Fact]
    public void Offset_Layer_Should_Pass_Through_To_InputPassThroughElement()
    {
        using var services = new CompositorTestServices(new Size(200, 200));

        var item = CreateItem();
        var passThrough = CreatePassThrough(item);
        var layerManager = new VisualLayerManager { Child = new Panel { Children = { passThrough } } };
        services.TopLevel.Content = new Border { Margin = new Thickness(16), Child = layerManager };
        services.RunJobs();

        var layer = layerManager.LightDismissOverlayLayer;
        using var registration = layer.Register(passThrough);

        services.AssertHitTestFirst(new Point(26, 26), null, item);
        services.AssertHitTestFirst(new Point(150, 150), null, layer);
    }

    [Fact]
    public void Nested_Layers_Should_Each_Pass_Through_To_Their_InputPassThroughElement()
    {
        using var services = new CompositorTestServices(new Size(200, 200));

        var item = CreateItem();
        var innerPassThrough = CreatePassThrough(item);
        var innerLayerManager = new VisualLayerManager { Child = new Panel { Children = { innerPassThrough } } };
        var outerPassThrough = new Border { Margin = new Thickness(16), Child = innerLayerManager };
        var outerLayerManager = new VisualLayerManager { Child = outerPassThrough };
        services.TopLevel.Content = outerLayerManager;
        services.RunJobs();

        var outerLayer = outerLayerManager.LightDismissOverlayLayer;
        var innerLayer = innerLayerManager.LightDismissOverlayLayer;
        using var outerRegistration = outerLayer.Register(outerPassThrough);
        using var innerRegistration = innerLayer.Register(innerPassThrough);

        services.AssertHitTestFirst(new Point(26, 26), null, item);
        services.AssertHitTestFirst(new Point(150, 150), null, innerLayer);
    }

    private static Border CreateItem()
        => new()
        {
            Width = 50,
            Height = 20,
            Background = Brushes.Red
        };

    private static Border CreatePassThrough(Control child)
        => new()
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Child = child
        };
}
