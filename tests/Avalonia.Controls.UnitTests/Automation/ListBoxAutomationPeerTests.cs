using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.UnitTests;
using Avalonia.VisualTree;
using Xunit;

namespace Avalonia.Controls.UnitTests.Automation;

public class ListBoxAutomationPeerTests : ScopedTestBase
{
    [Fact]
    public void Scroll_Provider_Reports_ScrollViewer_State()
    {
        using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

        var target = CreateListBox();
        Prepare(target);

        var provider = GetScrollProvider(target);

        Assert.False(provider.HorizontallyScrollable);
        Assert.Equal(ScrollPatternIdentifiers.NoScroll, provider.HorizontalScrollPercent);
        Assert.Equal(100, provider.HorizontalViewSize);
        Assert.True(provider.VerticallyScrollable);
        Assert.Equal(0, provider.VerticalScrollPercent);
        Assert.Equal(10, provider.VerticalViewSize);
    }

    [Fact]
    public void Scroll_Provider_Reports_Offset_Changes()
    {
        using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

        var target = CreateListBox();
        Prepare(target);
        var provider = GetScrollProvider(target);

        GetScrollViewer(target).Offset = new Vector(0, 450);

        Assert.Equal(50, provider.VerticalScrollPercent);
    }

    [Fact]
    public void Scroll_Scrolls_ScrollViewer()
    {
        using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

        var target = CreateListBox();
        Prepare(target);

        GetScrollProvider(target).Scroll(ScrollAmount.NoAmount, ScrollAmount.LargeIncrement);

        Assert.Equal(new Vector(0, 100), GetScrollViewer(target).Offset);
    }

    [Fact]
    public void SetScrollPercent_Scrolls_ScrollViewer()
    {
        using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

        var target = CreateListBox();
        Prepare(target);

        GetScrollProvider(target).SetScrollPercent(ScrollPatternIdentifiers.NoScroll, 50);

        Assert.Equal(new Vector(0, 450), GetScrollViewer(target).Offset);
    }

    [Fact]
    public void Scroll_Provider_Is_Found_When_Peer_Is_Queried_Before_Template_Is_Applied()
    {
        using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

        var target = CreateListBox();
        var peer = ControlAutomationPeer.CreatePeerForElement(target);

        Assert.False(Assert.IsAssignableFrom<IScrollProvider>(peer).VerticallyScrollable);

        Prepare(target);

        Assert.True(GetScrollProvider(target).VerticallyScrollable);
    }

    [Fact]
    public void Scroll_Provider_Follows_Template_Change()
    {
        using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

        var target = CreateListBox();
        Prepare(target);
        var oldScrollViewer = GetScrollViewer(target);

        GetScrollProvider(target).SetScrollPercent(ScrollPatternIdentifiers.NoScroll, 50);

        target.Template = ListBoxTemplate();
        target.GetLayoutManager()!.ExecuteLayoutPass();
        var newScrollViewer = GetScrollViewer(target);

        Assert.NotSame(oldScrollViewer, newScrollViewer);

        GetScrollProvider(target).SetScrollPercent(ScrollPatternIdentifiers.NoScroll, 100);

        Assert.Equal(new Vector(0, 450), oldScrollViewer.Offset);
        Assert.Equal(new Vector(0, 900), newScrollViewer.Offset);
    }

    private static ListBox CreateListBox()
    {
        var target = new ListBox
        {
            Template = ListBoxTemplate(),
            Width = 100,
            Height = 100,
        };

        for (var i = 0; i < 50; ++i)
            target.Items.Add(new ListBoxItem { Height = 20 });

        return target;
    }

    private static void Prepare(ListBox target)
    {
        var root = new TestRoot(target);
        root.LayoutManager.ExecuteInitialLayoutPass();
    }

    private static IScrollProvider GetScrollProvider(ListBox target)
    {
        var provider = ControlAutomationPeer.CreatePeerForElement(target).GetProvider<IScrollProvider>();
        Assert.NotNull(provider);
        return provider;
    }

    private static ScrollViewer GetScrollViewer(ListBox target)
        => Assert.IsType<ScrollViewer>(target.Scroll);

    private static FuncControlTemplate ListBoxTemplate()
        => new FuncControlTemplate<ListBox>((parent, scope) =>
            new ScrollViewer
            {
                Name = "PART_ScrollViewer",
                Template = ScrollViewerTemplate(),
                Content = new ItemsPresenter
                {
                    Name = "PART_ItemsPresenter",
                    [~ItemsPresenter.ItemsPanelProperty] = parent.GetObservable(ItemsControl.ItemsPanelProperty).ToBinding(),
                }.RegisterInNameScope(scope)
            }.RegisterInNameScope(scope));

    private static FuncControlTemplate ScrollViewerTemplate()
        => new FuncControlTemplate<ScrollViewer>((_, scope) =>
            new ScrollContentPresenter
            {
                Name = "PART_ContentPresenter",
            }.RegisterInNameScope(scope));
}
