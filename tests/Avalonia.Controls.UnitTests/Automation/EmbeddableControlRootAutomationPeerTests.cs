using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls.Embedding;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.UnitTests;
using Xunit;

#nullable enable

namespace Avalonia.Controls.UnitTests.Automation
{
    public class EmbeddableControlRootAutomationPeerTests : ScopedTestBase
    {
        [Fact]
        public void Peer_Provides_IRootProvider()
        {
            using var services = new CompositorTestServices();
            var peer = ControlAutomationPeer.CreatePeerForElement(services.TopLevel);

            var rootProvider = peer.GetProvider<IRootProvider>();

            Assert.NotNull(rootProvider);
            Assert.Same(peer, rootProvider);
        }

        [Fact]
        public void Peer_Still_Provides_IEmbeddedRootProvider()
        {
            using var services = new CompositorTestServices();
            var peer = ControlAutomationPeer.CreatePeerForElement(services.TopLevel);

            var embeddedRootProvider = peer.GetProvider<IEmbeddedRootProvider>();

            Assert.NotNull(embeddedRootProvider);
        }

        [Fact]
        public void IRootProvider_PlatformImpl_Returns_Owner_PlatformImpl()
        {
            using var services = new CompositorTestServices();
            var peer = ControlAutomationPeer.CreatePeerForElement(services.TopLevel);

            var rootProvider = peer.GetProvider<IRootProvider>();

            Assert.NotNull(rootProvider);
            Assert.Same(services.TopLevel.PlatformImpl, rootProvider!.PlatformImpl);
        }

        [Fact]
        public void GetFocus_Returns_Focused_Control_In_Descendant_Popup()
        {
            using var app = UnitTestApplication.Start(TestServices.StyledWindow.With(
                keyboardDevice: () => new KeyboardDevice(),
                keyboardNavigation: () => new KeyboardNavigationHandler()));

            var target = new Button();
            var popupButton = new Button();
            var popup = new Popup { PlacementTarget = target, Child = popupButton };
            var root = new EmbeddableControlRoot(MockWindowingPlatform.CreateWindowMock().Object)
            {
                Content = new StackPanel { Children = { target, popup } }
            };
            root.Prepare();
            var rootPeer = ControlAutomationPeer.CreatePeerForElement(root).GetProvider<IRootProvider>()!;

            target.Focus();
            popup.Open();
            var popupRoot = Assert.IsType<PopupRoot>(popup.Host);
            var popupRootPeer = ControlAutomationPeer.CreatePeerForElement(popupRoot).GetProvider<IRootProvider>();
            Assert.NotNull(popupRootPeer);

            var rootRaised = 0;
            var popupRootRaised = 0;
            rootPeer.FocusChanged += (_, _) => ++rootRaised;
            popupRootPeer.FocusChanged += (_, _) => ++popupRootRaised;

            popupButton.Focus();

            Assert.Same(ControlAutomationPeer.CreatePeerForElement(popupButton), rootPeer.GetFocus());
            Assert.Equal(1, rootRaised);
            Assert.Equal(0, popupRootRaised);
        }
    }
}
