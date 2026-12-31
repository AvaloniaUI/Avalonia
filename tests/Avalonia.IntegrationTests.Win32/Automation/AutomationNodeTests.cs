using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Platform;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;
using Avalonia.Win32.Automation;
using Avalonia.Win32.Automation.Marshalling;
using Xunit;
using UIA = Avalonia.Win32.Automation.Interop;

namespace Avalonia.IntegrationTests.Win32.Automation;

public class AutomationNodeTests
{
    [Fact]
    public async Task Toggle_Pattern_Is_Available_For_Checkable_MenuItem_From_Another_Thread()
    {
        var node = await CreateMenuItemNodeAsync(isChecked: false);

        var provider = await Task.Run(
            () => node.GetPatternProvider((int)UIA.UiaPatternId.Toggle),
            TestContext.Current.CancellationToken);

        Assert.Same(node, provider);
    }

    [Fact]
    public async Task Toggle_State_Of_Checkable_MenuItem_Can_Be_Read_From_Another_Thread()
    {
        var node = await CreateMenuItemNodeAsync(isChecked: true);

        var state = await Task.Run(
            () => ((UIA.IToggleProvider)node).GetToggleState(),
            TestContext.Current.CancellationToken);

        Assert.Equal(ToggleState.On, state);
    }

    [Fact]
    public async Task Invoke_Returns_Without_Waiting_For_Click_Handler_Running_Nested_Frame()
    {
        var clicked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var (node, frame) = await Dispatcher.UIThread.InvokeAsync(
            () =>
            {
                var frame = new DispatcherFrame();
                var button = new Button();

                button.Click += (_, _) =>
                {
                    clicked.TrySetResult();
                    Dispatcher.UIThread.PushFrame(frame);
                };

                return (CreateNode(new ButtonAutomationPeer(button)), frame);
            },
            DispatcherPriority.Normal,
            TestContext.Current.CancellationToken);

        try
        {
            var invokeTask = Task.Run(
                () => ((UIA.IInvokeProvider)node).Invoke(),
                TestContext.Current.CancellationToken);

            await invokeTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            await clicked.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        }
        finally
        {
            frame.Continue = false;
        }
    }

    [Fact]
    public async Task Invoke_Throws_ElementNotEnabled_For_Disabled_Button()
    {
        var node = await Dispatcher.UIThread.InvokeAsync(
            () => CreateNode(new ButtonAutomationPeer(new Button { IsEnabled = false })),
            DispatcherPriority.Normal,
            TestContext.Current.CancellationToken);

        var exception = await Assert.ThrowsAsync<COMException>(
            () => Task.Run(() => ((UIA.IInvokeProvider)node).Invoke(), TestContext.Current.CancellationToken));

        Assert.Equal(UIA.UiaCoreProviderApi.UIA_E_ELEMENTNOTENABLED, exception.HResult);
    }

    [Fact]
    public async Task Toggle_Throws_ElementNotEnabled_For_Disabled_ToggleButton()
    {
        var node = await Dispatcher.UIThread.InvokeAsync(
            () => CreateNode(new ToggleButtonAutomationPeer(new ToggleButton { IsEnabled = false })),
            DispatcherPriority.Normal,
            TestContext.Current.CancellationToken);

        var exception = await Assert.ThrowsAsync<COMException>(
            () => Task.Run(() => ((UIA.IToggleProvider)node).Toggle(), TestContext.Current.CancellationToken));

        Assert.Equal(UIA.UiaCoreProviderApi.UIA_E_ELEMENTNOTENABLED, exception.HResult);
    }

    [Theory]
    [InlineData('\0', false, false)]
    [InlineData('*', false, true)]
    [InlineData('*', true, false)]
    public async Task GetPropertyValue_IsPassword_Reflects_TextBox_Masking(char passwordChar, bool revealPassword, bool expected)
    {
        var node = await Dispatcher.UIThread.InvokeAsync(
            () => CreateNode(new TextBoxAutomationPeer(
                new TextBox { PasswordChar = passwordChar, RevealPassword = revealPassword })),
            DispatcherPriority.Normal,
            TestContext.Current.CancellationToken);

        var value = await Task.Run(
            () => node.GetPropertyValue((int)UIA.UiaPropertyId.IsPassword),
            TestContext.Current.CancellationToken);

        Assert.Equal(expected, value);
    }

    [Theory]
    [InlineData('\0', false, "secret")]
    [InlineData('*', false, "")]
    [InlineData('*', true, "secret")]
    public async Task Value_Of_TextBox_Is_Empty_While_Masked(char passwordChar, bool revealPassword, string expected)
    {
        var node = await Dispatcher.UIThread.InvokeAsync(
            () => CreateNode(new TextBoxAutomationPeer(
                new TextBox { PasswordChar = passwordChar, RevealPassword = revealPassword, Text = "secret" })),
            DispatcherPriority.Normal,
            TestContext.Current.CancellationToken);

        var value = await Task.Run(
            () => ((UIA.IValueProvider)node).GetValue(),
            TestContext.Current.CancellationToken);

        Assert.Equal(expected, value);
    }

    [Fact]
    public async Task GetPropertyValue_LabeledBy_Returns_Label_AutomationNode()
    {
        var (textBoxNode, labelNode) = await Dispatcher.UIThread.InvokeAsync(
            () =>
            {
                var label = new TextBlock { Text = "Label" };
                var textBox = new TextBox();
                AutomationProperties.SetLabeledBy(textBox, label);

                var textBoxNode = CreateNode(ControlAutomationPeer.CreatePeerForElement(textBox));
                var labelNode = CreateNode(ControlAutomationPeer.CreatePeerForElement(label));
                return (textBoxNode, labelNode);
            },
            DispatcherPriority.Normal,
            TestContext.Current.CancellationToken);

        var value = await Task.Run(
            () => textBoxNode.GetPropertyValue((int)UIA.UiaPropertyId.LabeledBy),
            TestContext.Current.CancellationToken);

        Assert.Same(labelNode, value);

        var variant = ComVariantMarshaller.ConvertToUnmanaged(value);
        try
        {
            Assert.Equal(VarEnum.VT_UNKNOWN, variant.VarType);
            Assert.Same(labelNode, ComVariantMarshaller.ConvertToManaged(variant));
        }
        finally
        {
            ComVariantMarshaller.Free(variant);
        }
    }

    [Fact]
    public async Task GetPropertyValue_LabeledBy_Returns_Null_When_Not_Set()
    {
        var textBoxNode = await Dispatcher.UIThread.InvokeAsync(
            () => CreateNode(ControlAutomationPeer.CreatePeerForElement(new TextBox())),
            DispatcherPriority.Normal,
            TestContext.Current.CancellationToken);

        var value = await Task.Run(
            () => textBoxNode.GetPropertyValue((int)UIA.UiaPropertyId.LabeledBy),
            TestContext.Current.CancellationToken);

        Assert.Null(value);
    }

    [Fact]
    public async Task GetPropertyValue_PositionInSet_And_SizeOfSet_Return_Values_Provided_By_Peer()
    {
        var node = await Dispatcher.UIThread.InvokeAsync(
            () => CreateNode(new PositionedItemAutomationPeer(new ListBoxItem(), 4213, 100000)),
            DispatcherPriority.Normal,
            TestContext.Current.CancellationToken);

        var (position, size) = await Task.Run(
            () => (
                node.GetPropertyValue((int)UIA.UiaPropertyId.PositionInSet),
                node.GetPropertyValue((int)UIA.UiaPropertyId.SizeOfSet)),
            TestContext.Current.CancellationToken);

        Assert.Equal(4213, position);
        Assert.Equal(100000, size);
    }

    [Fact]
    public async Task GetPropertyValue_PositionInSet_And_SizeOfSet_Return_Null_When_Not_Set()
    {
        var node = await Dispatcher.UIThread.InvokeAsync(
            () => CreateNode(ControlAutomationPeer.CreatePeerForElement(new ListBoxItem())),
            DispatcherPriority.Normal,
            TestContext.Current.CancellationToken);

        var (position, size) = await Task.Run(
            () => (
                node.GetPropertyValue((int)UIA.UiaPropertyId.PositionInSet),
                node.GetPropertyValue((int)UIA.UiaPropertyId.SizeOfSet)),
            TestContext.Current.CancellationToken);

        Assert.Null(position);
        Assert.Null(size);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task GetPropertyValue_PositionInSet_And_SizeOfSet_Return_Null_For_Non_Positive_Values(int value)
    {
        var node = await Dispatcher.UIThread.InvokeAsync(
            () =>
            {
                var item = new ListBoxItem();
                AutomationProperties.SetPositionInSet(item, value);
                AutomationProperties.SetSizeOfSet(item, value);
                return CreateNode(ControlAutomationPeer.CreatePeerForElement(item));
            },
            DispatcherPriority.Normal,
            TestContext.Current.CancellationToken);

        var (position, size) = await Task.Run(
            () => (
                node.GetPropertyValue((int)UIA.UiaPropertyId.PositionInSet),
                node.GetPropertyValue((int)UIA.UiaPropertyId.SizeOfSet)),
            TestContext.Current.CancellationToken);

        Assert.Null(position);
        Assert.Null(size);
    }

    [Fact]
    public async Task Retained_Root_Provider_Does_Not_Keep_Closed_Window_Alive()
    {
        var (window, root, rendered) = ShowAndCloseWindow();

        // Closing the native window doesn't drain queued composition updates. Wait for
        // the batch and its dispatcher callbacks before testing what the provider retains.
        var cancellationToken = TestContext.Current.CancellationToken;
        await rendered.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle, cancellationToken);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.False(window.IsAlive);
        var error = Assert.Throws<COMException>(() => root.GetFocus());
        Assert.Equal(UIA.UiaCoreTypesApi.UIA_E_ELEMENTNOTAVAILABLE, error.HResult);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static (WeakReference, RootAutomationNode, Task) ShowAndCloseWindow()
        {
            var window = new Window();
            window.Show();
            var compositor = ElementComposition.GetElementVisual(window)!.Compositor;
            var root = Assert.IsType<RootAutomationNode>(
                AutomationNode.GetOrCreate(ControlAutomationPeer.CreatePeerForElement(window)));
            window.Close();
            return (new WeakReference(window), root, compositor.RequestCompositionBatchCommitAsync().Rendered);
        }
    }

    [Fact]
    public async Task Retained_Providers_Do_Not_Keep_Removed_Page_Alive()
    {
        var host = new StackPanel();
        var window = new Window { Content = host };

        try
        {
            window.Show();
            await window.WhenLoadedAsync();
            var root = Assert.IsType<RootAutomationNode>(
                AutomationNode.GetOrCreate(ControlAutomationPeer.CreatePeerForElement(window)));
            var (page, pageNode, buttonNode) = ShowAndRemovePage(host, root);
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle,
                TestContext.Current.CancellationToken);

            // A client can retain the focused provider and its ancestors without navigating again.
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            Assert.False(page.IsAlive);
            foreach (var node in new[] { pageNode, buttonNode })
            {
                var error = await Assert.ThrowsAsync<COMException>(() => Task.Run(
                    () => node.GetPropertyValue((int)UIA.UiaPropertyId.Name), TestContext.Current.CancellationToken));
                Assert.Equal(UIA.UiaCoreTypesApi.UIA_E_ELEMENTNOTAVAILABLE, error.HResult);
            }

            var next = new Button();
            host.Children.Add(next);
            Assert.True(next.Focus());
            Assert.Same(AutomationNode.GetOrCreate(ControlAutomationPeer.CreatePeerForElement(next)), root.GetFocus());
        }
        finally
        {
            window.Close();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static (WeakReference, AutomationNode, AutomationNode) ShowAndRemovePage(StackPanel host, RootAutomationNode root)
        {
            var button = new Button();
            var page = new Border { Child = button };
            host.Children.Add(page);
            Assert.True(button.Focus());
            var buttonNode = Assert.IsType<AutomationNode>(root.GetFocus());
            var pageNode = Assert.IsType<AutomationNode>(buttonNode.Navigate(UIA.NavigateDirection.Parent));
            Assert.Same(ControlAutomationPeer.CreatePeerForElement(page), pageNode.Peer);
            host.Children.Remove(page);
            return (new WeakReference(page), pageNode, buttonNode);
        }
    }

    [Fact]
    public async Task Root_Overrides_NativeControlHost_Window_With_Interop_Node()
    {
        var host = new NativeControlHost();
        var window = new Window { Content = host };

        try
        {
            window.Show();
            await window.WhenLoadedAsync();

            var root = Assert.IsType<RootAutomationNode>(
                AutomationNode.GetOrCreate(ControlAutomationPeer.CreatePeerForElement(window)));
            var windowHandle = Assert.IsAssignableFrom<IPlatformHandle>(window.TryGetPlatformHandle()).Handle;
            var holder = UnmanagedMethods.GetWindow(windowHandle, UnmanagedMethods.GW_CHILD);
            Assert.NotEqual(IntPtr.Zero, holder);

            var provider = await Task.Run(
                () => root.GetOverrideProviderForHwnd(holder),
                TestContext.Current.CancellationToken);

            Assert.IsType<InteropAutomationNode>(provider);
        }
        finally
        {
            window.Close();
        }
    }

    [Fact]
    public async Task Selecting_One_Item_Raises_ElementSelected_On_That_Item()
    {
        var sender = await ChangeSelectionAndGetEventSenderAsync(
            UIA.UiaEventId.SelectionItem_ElementSelected,
            listBox => listBox.SelectedIndex = 1);

        Assert.Equal("Bar", sender);
    }

    [Fact]
    public async Task Selecting_Several_Items_Raises_Selection_Invalidated_On_The_List()
    {
        var sender = await ChangeSelectionAndGetEventSenderAsync(
            UIA.UiaEventId.Selection_Invalidated,
            listBox => listBox.SelectAll());

        Assert.Equal("List", sender);
    }

    [Fact]
    public async Task Clearing_The_Selection_Raises_Selection_Invalidated_On_The_List()
    {
        var sender = await ChangeSelectionAndGetEventSenderAsync(
            UIA.UiaEventId.Selection_Invalidated,
            listBox => listBox.UnselectAll());

        Assert.Equal("List", sender);
    }

    private static async Task<string> ChangeSelectionAndGetEventSenderAsync(
        UIA.UiaEventId eventId,
        Action<ListBox> changeSelection)
    {
        var listBox = new ListBox
        {
            ItemsSource = new[] { "Foo", "Bar", "Baz" },
            SelectionMode = SelectionMode.Multiple,
            SelectedIndex = 0,
        };
        AutomationProperties.SetName(listBox, "List");

        var window = new Window { Content = listBox };

        try
        {
            window.Show();
            await window.WhenLoadedAsync();

            var windowHandle = Assert.IsAssignableFrom<IPlatformHandle>(window.TryGetPlatformHandle()).Handle;
            await using var listener = await UiaEventListener.AddAsync(windowHandle, eventId);

            changeSelection(listBox);

            return await listener.SenderName.WaitAsync(
                TimeSpan.FromSeconds(5),
                TestContext.Current.CancellationToken);
        }
        finally
        {
            window.Close();
        }
    }

    // Standalone test peers don't have a live visual tree to keep them alive.
    private readonly List<AutomationPeer> _peers = new();

    private AutomationNode CreateNode(AutomationPeer peer)
    {
        _peers.Add(peer);
        return AutomationNode.GetOrCreate(peer);
    }

    private async Task<AutomationNode> CreateMenuItemNodeAsync(bool isChecked)
    {
        return await Dispatcher.UIThread.InvokeAsync(
            () => CreateNode(new MenuItemAutomationPeer(new MenuItem
            {
                ToggleType = MenuItemToggleType.CheckBox,
                IsChecked = isChecked
            })),
            DispatcherPriority.Normal,
            TestContext.Current.CancellationToken);
    }

    private sealed class PositionedItemAutomationPeer(ListBoxItem owner, int positionInSet, int sizeOfSet)
        : ListItemAutomationPeer(owner)
    {
        protected override int GetPositionInSetCore() => positionInSet;
        protected override int GetSizeOfSetCore() => sizeOfSet;
    }
}
