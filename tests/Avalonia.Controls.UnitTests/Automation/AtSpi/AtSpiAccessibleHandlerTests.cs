using System;
using System.Globalization;
using System.Threading.Tasks;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls.Automation.Peers;
using Avalonia.Controls.Primitives;
using Avalonia.FreeDesktop.AtSpi;
using Avalonia.FreeDesktop.AtSpi.DBusXml;
using Avalonia.FreeDesktop.AtSpi.Handlers;
using Avalonia.Platform;
using Avalonia.UnitTests;
using Moq;
using Xunit;

namespace Avalonia.Controls.UnitTests.Automation.AtSpi
{
    public class AtSpiAccessibleHandlerTests : ScopedTestBase
    {
        private const uint HeadingRole = 83;
        private const int DocumentRole = 82;
        private const int LinkRole = 88;
        private const int TreeItemRole = 91;
        private const int TitleBarRole = 104;

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        [InlineData(5)]
        [InlineData(6)]
        public async Task Exposes_Heading_Role_And_Level(int level)
        {
            var control = new TextBlock { Text = "Section" };
            AutomationProperties.SetHeadingLevel(control, level);
            await using var server = new AtSpiServer();
            var handler = CreateHandler(control, server);

            Assert.Equal(HeadingRole, (uint)AtSpiRole.Heading);
            Assert.Equal((uint)AtSpiRole.Heading, await handler.GetRoleAsync());
            Assert.Equal("heading", await handler.GetRoleNameAsync());
            Assert.Equal("heading", await handler.GetLocalizedRoleNameAsync());
            Assert.Equal(level.ToString(CultureInfo.InvariantCulture), (await handler.GetAttributesAsync())["level"]);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        public async Task Unset_Heading_Preserves_Label_Role(int level)
        {
            var control = new TextBlock { Text = "Label" };
            AutomationProperties.SetHeadingLevel(control, level);
            await using var server = new AtSpiServer();
            var handler = CreateHandler(control, server);

            Assert.Equal((uint)AtSpiRole.Label, await handler.GetRoleAsync());
            Assert.Equal("label", await handler.GetRoleNameAsync());
            Assert.False((await handler.GetAttributesAsync()).ContainsKey("level"));
        }

        [Fact]
        public async Task Exposes_Password_Text_Role_For_Masked_TextBox()
        {
            var control = new TextBox { PasswordChar = '*' };
            await using var server = new AtSpiServer();
            var handler = CreateHandler(control, server);

            Assert.Equal((uint)AtSpiRole.PasswordText, await handler.GetRoleAsync());
            Assert.Equal("password text", await handler.GetRoleNameAsync());
        }

        [Theory]
        [InlineData('\0', false)]
        [InlineData('*', true)]
        public async Task Exposes_Entry_Role_For_Unmasked_TextBox(char passwordChar, bool revealPassword)
        {
            var control = new TextBox { PasswordChar = passwordChar, RevealPassword = revealPassword };
            await using var server = new AtSpiServer();
            var handler = CreateHandler(control, server);

            Assert.Equal((uint)AtSpiRole.Entry, await handler.GetRoleAsync());
            Assert.Equal("entry", await handler.GetRoleNameAsync());
        }

        [Fact]
        public async Task Exposes_List_Position_And_Size()
        {
            var control = new ListBoxItem();
            AutomationProperties.SetPositionInSet(control, 3);
            AutomationProperties.SetSizeOfSet(control, 10);
            await using var server = new AtSpiServer();
            var handler = CreateHandler(control, server);
            var attributes = await handler.GetAttributesAsync();

            Assert.Equal("3", attributes["posinset"]);
            Assert.Equal("10", attributes["setsize"]);
            Assert.Equal((uint)AtSpiRole.ListItem, await handler.GetRoleAsync());
        }

        [Fact]
        public async Task Exposes_List_Position_And_Size_Provided_By_Peer()
        {
            var peer = new PositionedItemAutomationPeer(new ListBoxItem(), 4213, 100000);
            await using var server = new AtSpiServer();
            var handler = new AtSpiAccessibleHandler(server, server.GetOrCreateNode(peer));
            var attributes = await handler.GetAttributesAsync();

            Assert.Equal("4213", attributes["posinset"]);
            Assert.Equal("100000", attributes["setsize"]);
        }

        [Theory]
        [InlineData(AutomationControlType.Document, DocumentRole)]
        [InlineData(AutomationControlType.Hyperlink, LinkRole)]
        [InlineData(AutomationControlType.TreeItem, TreeItemRole)]
        [InlineData(AutomationControlType.TitleBar, TitleBarRole)]
        public void Uses_AtSpi_Role_Ids(AutomationControlType controlType, int expected)
        {
            Assert.Equal(expected, (int)AtSpiNode.ToAtSpiRole(controlType));
        }

        [Fact]
        public async Task Window_Has_Frame_Role()
        {
            using var app = UnitTestApplication.Start(TestServices.StyledWindow);
            await using var server = new AtSpiServer();
            var handler = CreateHandler(new Window(), server);

            Assert.Equal((uint)AtSpiRole.Frame, await handler.GetRoleAsync());
            Assert.Equal("frame", await handler.GetRoleNameAsync());
        }

        [Fact]
        public async Task Window_Exposes_X11_Window_Handle()
        {
            using var app = UnitTestApplication.Start(TestServices.StyledWindow);
            var window = new Window();
            Mock.Get(window.PlatformImpl!).Setup(x => x.Handle).Returns(new PlatformHandle(new IntPtr(42), "XID"));
            await using var server = new AtSpiServer();

            Assert.Equal("42", (await CreateHandler(window, server).GetAttributesAsync())["avalonia-window-handle"]);
        }

        [Fact]
        public async Task PopupRoot_Has_Window_Role()
        {
            using var app = UnitTestApplication.Start(TestServices.StyledWindow);
            var window = new Window();
            var popup = new PopupRoot(window, window.PlatformImpl!.CreatePopup()!);
            await using var server = new AtSpiServer();
            var handler = CreateHandler(popup, server);

            Assert.Equal((uint)AtSpiRole.Window, await handler.GetRoleAsync());
            Assert.Equal("window", await handler.GetRoleNameAsync());
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(0)]
        public async Task Omits_Unset_List_Position_And_Size(int value)
        {
            var control = new ListBoxItem();
            AutomationProperties.SetPositionInSet(control, value);
            AutomationProperties.SetSizeOfSet(control, value);
            await using var server = new AtSpiServer();
            var attributes = await CreateHandler(control, server).GetAttributesAsync();

            Assert.False(attributes.ContainsKey("posinset"));
            Assert.False(attributes.ContainsKey("setsize"));
        }

        [Theory]
        [InlineData(3, -1, "3", null)]
        [InlineData(-1, 10, null, "10")]
        public async Task Exposes_List_Position_And_Size_Independently(
            int position, int size, string? expectedPosition, string? expectedSize)
        {
            var control = new ListBoxItem();
            AutomationProperties.SetPositionInSet(control, position);
            AutomationProperties.SetSizeOfSet(control, size);
            await using var server = new AtSpiServer();
            var attributes = await CreateHandler(control, server).GetAttributesAsync();

            Assert.Equal(expectedPosition, attributes.TryGetValue("posinset", out var actualPosition) ? actualPosition : null);
            Assert.Equal(expectedSize, attributes.TryGetValue("setsize", out var actualSize) ? actualSize : null);
        }

        [Fact]
        public async Task Reads_Updated_Metadata()
        {
            var control = new TextBlock { Text = "Section" };
            await using var server = new AtSpiServer();
            var handler = CreateHandler(control, server);
            Assert.False((await handler.GetAttributesAsync()).ContainsKey("level"));

            AutomationProperties.SetHeadingLevel(control, 2);
            AutomationProperties.SetPositionInSet(control, 1);
            AutomationProperties.SetSizeOfSet(control, 4);
            var attributes = await handler.GetAttributesAsync();

            Assert.Equal("2", attributes["level"]);
            Assert.Equal("1", attributes["posinset"]);
            Assert.Equal("4", attributes["setsize"]);
            Assert.Equal((uint)AtSpiRole.Heading, await handler.GetRoleAsync());

            control.ClearValue(AutomationProperties.HeadingLevelProperty);
            control.ClearValue(AutomationProperties.PositionInSetProperty);
            control.ClearValue(AutomationProperties.SizeOfSetProperty);
            attributes = await handler.GetAttributesAsync();

            Assert.False(attributes.ContainsKey("level"));
            Assert.False(attributes.ContainsKey("posinset"));
            Assert.False(attributes.ContainsKey("setsize"));
            Assert.Equal((uint)AtSpiRole.Label, await handler.GetRoleAsync());
        }

        [Theory]
        [InlineData("level", "2", true)]
        [InlineData("posinset", "3", true)]
        [InlineData("setsize", "4", true)]
        [InlineData("level", "1", false)]
        public async Task Collection_Matches_Heading_And_List_Attributes(string key, string value, bool expected)
        {
            var heading = new TextBlock { Text = "Section" };
            AutomationProperties.SetHeadingLevel(heading, 2);
            AutomationProperties.SetPositionInSet(heading, 3);
            AutomationProperties.SetSizeOfSet(heading, 4);
            await using var server = new AtSpiServer();
            var node = server.GetOrCreateNode(ControlAutomationPeer.CreatePeerForElement(heading));
            var rule = new AtSpiMatchRule(
                States: [],
                StateMatchType: 0,
                Attributes: new AtSpiAttributeSet { [key] = value },
                AttributeMatchType: 1,
                Roles: [],
                RoleMatchType: 0,
                Interfaces: [],
                InterfaceMatchType: 0,
                Invert: false);

            Assert.Equal(expected, AtSpiCollectionHandler.MatchesRule(node, rule));
        }

        [Fact]
        public async Task Window_Has_Active_State_Only_When_Active()
        {
            using var app = UnitTestApplication.Start(TestServices.StyledWindow);
            var window = new Window();
            await using var server = new AtSpiServer();
            var handler = CreateHandler(window, server);
            var active = 1u << (int)AtSpiState.Active;

            Assert.Equal(0u, (await handler.GetStateAsync())[0] & active);
            window.PlatformImpl!.Activated!();
            Assert.Equal(active, (await handler.GetStateAsync())[0] & active);
        }

        [Fact]
        public async Task NativeControlHost_Interop_Peer_Is_Not_Exposed()
        {
            var host = new NativeControlHost { NativeControlHandle = new PlatformHandle(new IntPtr(1), "Test") };
            var peer = ControlAutomationPeer.CreatePeerForElement(host);
            var interop = Assert.IsType<InteropAutomationPeer>(Assert.Single(peer.GetChildren()));
            await using var server = new AtSpiServer();
            var node = server.GetOrCreateNode(peer);
            node.Attach(null);

            Assert.Empty(node.EnsureChildren());
            Assert.Null(server.TryGetNode(interop));
        }

        private static AtSpiAccessibleHandler CreateHandler(Control control, AtSpiServer server)
        {
            var peer = ControlAutomationPeer.CreatePeerForElement(control);
            return new AtSpiAccessibleHandler(server, server.GetOrCreateNode(peer));
        }

        private sealed class PositionedItemAutomationPeer(ListBoxItem owner, int positionInSet, int sizeOfSet)
            : ListItemAutomationPeer(owner)
        {
            protected override int GetPositionInSetCore() => positionInSet;
            protected override int GetSizeOfSetCore() => sizeOfSet;
        }
    }
}
