using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Automation.Peers;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.UnitTests;
using Xunit;

namespace Avalonia.Controls.UnitTests.Automation.AtSpi;

public class AtSpiChildrenChangedTests : ScopedTestBase
{
    [Fact]
    public async Task ListBox_Reports_Added_Item()
    {
        using var app = CreateServices();
        await using var connection = new AtSpiTestConnection();

        var items = new ObservableCollection<string> { "a", "b" };
        var listBox = CreateListBox(items);
        var window = ShowWindow(listBox);
        connection.ReadTree(GetPeer(window));
        var listNode = connection.GetNode(listBox);
        connection.TakeEvents();

        items.Add("c");
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);

        Assert.Equal(
            [new AtSpiTestEvent(listNode.Path, "ChildrenChanged", "add", 2)],
            connection.TakeEvents());
        Assert.Equal(3, listNode.EnsureChildren().Count);
    }

    [Fact]
    public async Task ListBox_Reports_Removed_Item()
    {
        using var app = CreateServices();
        await using var connection = new AtSpiTestConnection();

        var items = new ObservableCollection<string> { "a", "b" };
        var listBox = CreateListBox(items);
        var window = ShowWindow(listBox);
        connection.ReadTree(GetPeer(window));
        var listNode = connection.GetNode(listBox);
        connection.TakeEvents();

        items.RemoveAt(0);
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);

        Assert.Equal(
            [new AtSpiTestEvent(listNode.Path, "ChildrenChanged", "remove", 0)],
            connection.TakeEvents().Where(x => x.Path == listNode.Path));
        Assert.Single(listNode.EnsureChildren());
    }

    [Fact]
    public async Task ListBox_Reports_Nothing_Until_Its_Children_Are_Read()
    {
        using var app = CreateServices();
        await using var connection = new AtSpiTestConnection();

        var items = new ObservableCollection<string> { "a", "b" };
        var listBox = CreateListBox(items);
        ShowWindow(listBox);
        var listNode = connection.Server.GetOrCreateNode(GetPeer(listBox));
        Assert.True(connection.Server.AttachNode(listNode, parent: null));

        items.Add("c");
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);

        Assert.Empty(connection.TakeEvents());
        Assert.Equal(3, listNode.EnsureChildren().Count);
    }

    [Fact]
    public async Task Children_Changes_Are_Reported_Once_By_A_Posted_Update()
    {
        using var app = CreateServices();
        await using var connection = new AtSpiTestConnection();

        var items = new ObservableCollection<string> { "a", "b" };
        var listBox = CreateListBox(items);
        var window = ShowWindow(listBox);
        connection.ReadTree(GetPeer(window));
        var listNode = connection.GetNode(listBox);
        connection.TakeEvents();

        items.Add("c");
        items.Add("d");
        items.RemoveAt(0);

        Assert.DoesNotContain(connection.TakeEvents(), x => x.Member == "ChildrenChanged");

        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);

        Assert.Equal(
            [
                new AtSpiTestEvent(listNode.Path, "ChildrenChanged", "remove", 0),
                new AtSpiTestEvent(listNode.Path, "ChildrenChanged", "add", 1),
                new AtSpiTestEvent(listNode.Path, "ChildrenChanged", "add", 2)
            ],
            connection.TakeEvents().Where(x => x.Path == listNode.Path));
    }

    [Fact]
    public async Task Children_Changes_That_Cancel_Out_Are_Not_Reported()
    {
        using var app = CreateServices();
        await using var connection = new AtSpiTestConnection();

        var items = new ObservableCollection<string> { "a", "b" };
        var listBox = CreateListBox(items);
        var window = ShowWindow(listBox);
        connection.ReadTree(GetPeer(window));
        connection.TakeEvents();

        items.Add("c");
        items.RemoveAt(2);
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);

        Assert.Empty(connection.TakeEvents());
    }

    [Fact]
    public async Task ComboBox_Reports_Its_Items_When_It_Opens_And_When_One_Is_Added()
    {
        using var app = CreateServices();
        await using var connection = new AtSpiTestConnection();

        var items = new ObservableCollection<string> { "a", "b" };
        var comboBox = new ComboBox { Template = CreateComboBoxTemplate(), ItemsSource = items };
        var window = ShowWindow(comboBox);
        connection.ReadTree(GetPeer(window));
        var comboNode = connection.GetNode(comboBox);
        connection.TakeEvents();

        comboBox.IsDropDownOpen = true;
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);

        var opened = connection.TakeEvents().Where(x => x.Path == comboNode.Path && x.Kind == "add").ToArray();
        Assert.Equal([0, 1], opened.Select(x => x.Detail));
        Assert.All(comboNode.EnsureChildren(), x => Assert.IsType<ListItemAutomationPeer>(x.Peer));

        items.Add("c");
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);

        Assert.Equal(
            [new AtSpiTestEvent(comboNode.Path, "ChildrenChanged", "add", 2)],
            connection.TakeEvents().Where(x => x.Path == comboNode.Path));
        Assert.All(comboNode.EnsureChildren(), x => Assert.Same(comboNode, x.Parent));
    }

    [Fact]
    public async Task Focus_Is_Reported_For_A_Control_Added_And_Focused_Together()
    {
        using var app = CreateServices();
        await using var connection = new AtSpiTestConnection();

        var panel = new StackPanel { Children = { new Button() } };
        var window = ShowWindow(panel);
        connection.ReadTree(GetPeer(window));
        connection.TakeEvents();

        var target = new Button();
        panel.Children.Add(new Border { Child = target });
        target.Focus();
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);

        var targetNode = connection.GetNode(target);
        Assert.Contains(
            new AtSpiTestEvent(targetNode.Path, "StateChanged", "focused", 1),
            connection.TakeEvents());
    }

    private static ListBox CreateListBox(ObservableCollection<string> items)
        => new()
        {
            Template = new FuncControlTemplate<ListBox>(
                (_, scope) => new ItemsPresenter { Name = "PART_ItemsPresenter" }.RegisterInNameScope(scope)),
            ItemsSource = items
        };

    private static FuncControlTemplate CreateComboBoxTemplate()
        => new FuncControlTemplate<ComboBox>((parent, scope) => new Panel
        {
            Children =
            {
                new Popup
                {
                    Name = "PART_Popup",
                    [!!Popup.IsOpenProperty] = parent[!!ComboBox.IsDropDownOpenProperty],
                    Child = new ItemsPresenter { Name = "PART_ItemsPresenter" }.RegisterInNameScope(scope)
                }.RegisterInNameScope(scope)
            }
        });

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

    private static Window ShowWindow(Control content)
    {
        var window = new Window { Content = content };
        window.Show();
        return window;
    }

    private static AutomationPeer GetPeer(Control control)
        => ControlAutomationPeer.CreatePeerForElement(control);
}
