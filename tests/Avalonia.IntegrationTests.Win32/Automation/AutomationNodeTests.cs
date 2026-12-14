using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Platform;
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

                return (new AutomationNode(new ButtonAutomationPeer(button)), frame);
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
            () => new AutomationNode(new ButtonAutomationPeer(new Button { IsEnabled = false })),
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
            () => new AutomationNode(new ToggleButtonAutomationPeer(new ToggleButton { IsEnabled = false })),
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
            () => new AutomationNode(new TextBoxAutomationPeer(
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
            () => new AutomationNode(new TextBoxAutomationPeer(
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

                var textBoxNode = AutomationNode.GetOrCreate(ControlAutomationPeer.CreatePeerForElement(textBox));
                var labelNode = AutomationNode.GetOrCreate(ControlAutomationPeer.CreatePeerForElement(label));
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
            () => AutomationNode.GetOrCreate(ControlAutomationPeer.CreatePeerForElement(new TextBox())),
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
            () => AutomationNode.GetOrCreate(new PositionedItemAutomationPeer(new ListBoxItem(), 4213, 100000)),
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
            () => AutomationNode.GetOrCreate(ControlAutomationPeer.CreatePeerForElement(new ListBoxItem())),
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
                return AutomationNode.GetOrCreate(ControlAutomationPeer.CreatePeerForElement(item));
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

    private static async Task<AutomationNode> CreateMenuItemNodeAsync(bool isChecked)
    {
        return await Dispatcher.UIThread.InvokeAsync(
            () => new AutomationNode(new MenuItemAutomationPeer(new MenuItem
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
