using System;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Platform;
using Avalonia.UnitTests;
using Xunit;

namespace Avalonia.Controls.UnitTests.Automation;

public class WindowBaseAutomationPeerTests : ScopedTestBase
{
    [Fact]
    public void GetFocus_Returns_Focused_Control_In_Window()
    {
        using var app = CreateServices();

        var target = new Button();
        var window = ShowWindow(target);
        var windowPeer = GetRootProvider(window);

        target.Focus();

        Assert.Same(GetPeer(target), windowPeer.GetFocus());
    }

    [Fact]
    public void GetFocus_Returns_Focused_Control_In_Descendant_Popup()
    {
        using var app = CreateServices();

        var target = new Button();
        var popupButton = new Button();
        var popup = new Popup { PlacementTarget = target, Child = popupButton };
        var window = ShowWindow(new StackPanel { Children = { target, popup } });
        var windowPeer = GetRootProvider(window);

        target.Focus();
        OpenInPopupRoot(popup);
        popupButton.Focus();

        Assert.Same(GetPeer(popupButton), windowPeer.GetFocus());
    }

    [Fact]
    public void GetFocus_Returns_Focused_Control_In_Descendant_Popup_When_Peer_Is_Created_Afterwards()
    {
        using var app = CreateServices();

        var target = new Button();
        var popupButton = new Button();
        var popup = new Popup { PlacementTarget = target, Child = popupButton };
        var window = ShowWindow(new StackPanel { Children = { target, popup } });

        target.Focus();
        OpenInPopupRoot(popup);
        popupButton.Focus();

        Assert.Same(GetPeer(popupButton), GetRootProvider(window).GetFocus());
    }

    [Fact]
    public void GetFocus_Returns_Focused_Control_In_Nested_Descendant_Popup()
    {
        using var app = CreateServices();

        var target = new Button();
        var outerButton = new Button();
        var innerButton = new Button();
        var innerPopup = new Popup { PlacementTarget = outerButton, Child = innerButton };
        var outerPopup = new Popup
        {
            PlacementTarget = target,
            Child = new StackPanel { Children = { outerButton, innerPopup } }
        };
        var window = ShowWindow(new StackPanel { Children = { target, outerPopup } });
        var windowPeer = GetRootProvider(window);

        target.Focus();
        var outerRoot = OpenInPopupRoot(outerPopup);
        var outerRootPeer = GetRootProvider(outerRoot);
        outerButton.Focus();
        var innerRoot = OpenInPopupRoot(innerPopup);
        innerButton.Focus();

        Assert.Same(outerRoot, innerRoot.ParentTopLevel);
        Assert.Same(GetPeer(innerButton), windowPeer.GetFocus());
        Assert.Same(GetPeer(innerButton), outerRootPeer.GetFocus());
        Assert.Same(GetPeer(innerButton), GetRootProvider(innerRoot).GetFocus());
    }

    [Fact]
    public void GetFocus_Returns_Null_When_Focus_Is_In_Popup_Of_Another_Window()
    {
        using var app = CreateServices();

        var target = new Button();
        var popupButton = new Button();
        var popup = new Popup { PlacementTarget = target, Child = popupButton };
        ShowWindow(new StackPanel { Children = { target, popup } });
        var otherWindow = ShowWindow(new Button());
        var otherWindowPeer = GetRootProvider(otherWindow);

        target.Focus();
        OpenInPopupRoot(popup);
        popupButton.Focus();

        Assert.Null(otherWindowPeer.GetFocus());
    }

    [Fact]
    public void GetFocus_Does_Not_Return_Control_In_Descendant_Popup_After_Popup_Is_Closed()
    {
        using var app = CreateServices();

        var target = new Button();
        var popupButton = new Button();
        var popup = new Popup { PlacementTarget = target, Child = popupButton };
        var window = ShowWindow(new StackPanel { Children = { target, popup } });
        var windowPeer = GetRootProvider(window);

        target.Focus();
        OpenInPopupRoot(popup);
        popupButton.Focus();
        popup.Close();

        Assert.NotSame(GetPeer(popupButton), windowPeer.GetFocus());
    }

    [Fact]
    public void FocusChanged_Is_Raised_Only_By_Window_For_Focus_In_Descendant_Popup()
    {
        using var app = CreateServices();

        var target = new Button();
        var popupButton1 = new Button();
        var popupButton2 = new Button();
        var popup = new Popup
        {
            PlacementTarget = target,
            Child = new StackPanel { Children = { popupButton1, popupButton2 } }
        };
        var window = ShowWindow(new StackPanel { Children = { target, popup } });
        var windowPeer = GetRootProvider(window);

        target.Focus();
        var popupRootPeer = GetRootProvider(OpenInPopupRoot(popup));

        var windowRaised = 0;
        var popupRootRaised = 0;
        windowPeer.FocusChanged += (_, _) => ++windowRaised;
        popupRootPeer.FocusChanged += (_, _) => ++popupRootRaised;

        popupButton1.Focus();

        Assert.Equal(1, windowRaised);
        Assert.Equal(0, popupRootRaised);
        Assert.Same(GetPeer(popupButton1), windowPeer.GetFocus());

        popupButton2.Focus();

        Assert.Equal(2, windowRaised);
        Assert.Equal(0, popupRootRaised);
        Assert.Same(GetPeer(popupButton2), windowPeer.GetFocus());
        Assert.Same(GetPeer(popupButton2), popupRootPeer.GetFocus());
    }

    [Fact]
    public void FocusChanged_Is_Raised_By_Window_For_Focus_In_Descendant_Popup_Without_Popup_Root_Peer()
    {
        using var app = CreateServices();

        var target = new Button();
        var popupButton = new Button();
        var popup = new Popup { PlacementTarget = target, Child = popupButton };
        var window = ShowWindow(new StackPanel { Children = { target, popup } });
        var windowPeer = GetRootProvider(window);

        target.Focus();
        OpenInPopupRoot(popup);

        var windowRaised = 0;
        windowPeer.FocusChanged += (_, _) => ++windowRaised;

        popupButton.Focus();

        Assert.Equal(1, windowRaised);
        Assert.Same(GetPeer(popupButton), windowPeer.GetFocus());
    }

    [Fact]
    public void FocusChanged_Is_Raised_Only_By_Window_For_Focus_In_Nested_Descendant_Popup()
    {
        using var app = CreateServices();

        var target = new Button();
        var outerButton = new Button();
        var innerButton = new Button();
        var innerPopup = new Popup { PlacementTarget = outerButton, Child = innerButton };
        var outerPopup = new Popup
        {
            PlacementTarget = target,
            Child = new StackPanel { Children = { outerButton, innerPopup } }
        };
        var window = ShowWindow(new StackPanel { Children = { target, outerPopup } });
        var windowPeer = GetRootProvider(window);

        target.Focus();
        var outerRootPeer = GetRootProvider(OpenInPopupRoot(outerPopup));
        outerButton.Focus();
        var innerRootPeer = GetRootProvider(OpenInPopupRoot(innerPopup));

        var windowRaised = 0;
        var outerRootRaised = 0;
        var innerRootRaised = 0;
        windowPeer.FocusChanged += (_, _) => ++windowRaised;
        outerRootPeer.FocusChanged += (_, _) => ++outerRootRaised;
        innerRootPeer.FocusChanged += (_, _) => ++innerRootRaised;

        innerButton.Focus();

        Assert.Equal(1, windowRaised);
        Assert.Equal(0, outerRootRaised);
        Assert.Equal(0, innerRootRaised);
    }

    [Fact]
    public void FocusChanged_Is_Raised_By_Window_When_Focus_Returns_From_Descendant_Popup()
    {
        using var app = CreateServices();

        var target = new Button();
        var popupButton = new Button();
        var popup = new Popup { PlacementTarget = target, Child = popupButton };
        var window = ShowWindow(new StackPanel { Children = { target, popup } });
        var windowPeer = GetRootProvider(window);

        target.Focus();
        OpenInPopupRoot(popup);
        popupButton.Focus();

        var windowRaised = 0;
        windowPeer.FocusChanged += (_, _) => ++windowRaised;

        target.Focus();

        Assert.Equal(1, windowRaised);
        Assert.Same(GetPeer(target), windowPeer.GetFocus());
    }

    private static IDisposable CreateServices()
        => UnitTestApplication.Start(TestServices.StyledWindow.With(
            windowingPlatform: new MockWindowingPlatform(() =>
            {
                var mock = MockWindowingPlatform.CreateWindowMock();
                mock.Setup(x => x.CreatePopup()).Returns(() => CreatePopupImpl(mock.Object));
                return mock.Object;
            }),
            keyboardDevice: () => new KeyboardDevice(),
            keyboardNavigation: () => new KeyboardNavigationHandler()));

    private static IPopupImpl CreatePopupImpl(IWindowBaseImpl parent)
    {
        var mock = MockWindowingPlatform.CreatePopupMock(parent);
        mock.Setup(x => x.CreatePopup()).Returns(() => CreatePopupImpl(mock.Object));
        return mock.Object;
    }

    private static Window ShowWindow(object content)
    {
        var window = new Window { Content = content };
        window.Show();
        return window;
    }

    private static PopupRoot OpenInPopupRoot(Popup popup)
    {
        popup.Open();
        return Assert.IsType<PopupRoot>(popup.Host);
    }

    private static AutomationPeer GetPeer(Control control)
        => ControlAutomationPeer.CreatePeerForElement(control);

    private static IRootProvider GetRootProvider(Control root)
    {
        var provider = GetPeer(root).GetProvider<IRootProvider>();
        Assert.NotNull(provider);
        return provider;
    }
}
