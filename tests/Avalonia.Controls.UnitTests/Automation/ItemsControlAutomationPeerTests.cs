using System;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.UnitTests;
using Xunit;

namespace Avalonia.Controls.UnitTests.Automation;

public class ItemsControlAutomationPeerTests : ScopedTestBase
{
    [Theory]
    [InlineData(typeof(ItemsControl))]
    [InlineData(typeof(ComboBox))]
    [InlineData(typeof(TabControl))]
    [InlineData(typeof(TreeView))]
    [InlineData(typeof(TreeViewItem))]
    public void ItemsControl_Without_Scroller_Reports_Not_Scrollable(Type type)
    {
        var target = (ItemsControl)Activator.CreateInstance(type)!;
        var peer = ControlAutomationPeer.CreatePeerForElement(target);
        var provider = Assert.IsAssignableFrom<IScrollProvider>(peer);

        Assert.False(provider.HorizontallyScrollable);
        Assert.False(provider.VerticallyScrollable);
        Assert.Equal(ScrollPatternIdentifiers.NoScroll, provider.HorizontalScrollPercent);
        Assert.Equal(ScrollPatternIdentifiers.NoScroll, provider.VerticalScrollPercent);
    }
}
