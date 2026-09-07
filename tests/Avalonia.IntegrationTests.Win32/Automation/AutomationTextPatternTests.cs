using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Threading.Tasks;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input.TextInput;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.Win32.Automation;
using ComVariantMarshaller = Avalonia.Win32.Automation.Marshalling.ComVariantMarshaller;
using Xunit;
using AAP = Avalonia.Automation.Provider;
using UIA = Avalonia.Win32.Automation.Interop;

namespace Avalonia.IntegrationTests.Win32.Automation;

public partial class AutomationTextPatternTests
{
    private const int FontSizeAttribute = 40006;
    private const int UnknownAttribute = 40000;
    private const int InvalidOperation = unchecked((int)0x80131509);

    [Theory]
    [InlineData("3589c92c-63f3-4367-99bb-ada653b77cf2")]
    [InlineData("0dc5e6ed-3e16-4bf1-8f9a-a979878bc195")]
    public async Task RangeFromPoint_Takes_The_Point_As_A_Native_Client_Passes_It(string interfaceId)
    {
        await WithTextBoxAsync(new TextBox { Text = "hello world" }, node =>
        {
            var provider = (UIA.ITextProvider)node;
            var target = provider.FindText("world");
            var rect = target.GetBoundingRectangles();

            var hit = RangeFromPoint(node, new Guid(interfaceId), new NativePoint
            {
                X = rect[0] + 1,
                Y = rect[1] + rect[3] / 2
            });

            Assert.Equal(0, hit.CompareEndpoints(
                UIA.TextPatternRangeEndpoint.Start, target, UIA.TextPatternRangeEndpoint.Start));
        });
    }

    [Theory]
    [InlineData(FlowDirection.LeftToRight, 0)]
    [InlineData(FlowDirection.RightToLeft, 0)]
    [InlineData(FlowDirection.LeftToRight, 60)]
    public async Task Text_Rectangles_And_Hit_Testing_Agree_With_The_Screen(FlowDirection direction, double offset)
    {
        var window = new Window { FlowDirection = direction, RenderTransform = new TranslateTransform(offset, offset) };
        var textBox = new TextBox { Text = "hello world", VerticalAlignment = VerticalAlignment.Top };

        await WithTextBoxAsync(textBox, node =>
        {
            var bounds = node.GetBoundingRectangle();
            var provider = (UIA.ITextProvider)node;
            var target = provider.FindText("world");
            var rect = target.GetBoundingRectangles();
            Assert.Equal(4, rect.Length);
            var textBounds = new Rect(rect[0], rect[1], rect[2], rect[3]);

            Assert.True(bounds.Contains(textBounds), $"{textBounds} is outside of {bounds}");
            // The text is short, so it stays in the half of the text box that it is aligned to.
            Assert.Equal(direction == FlowDirection.RightToLeft, textBounds.Center.X > bounds.Center.X);

            var hit = provider.RangeFromPoint(new UIA.UiaPoint(textBounds.X + 1, textBounds.Center.Y));
            Assert.Equal(0, hit.CompareEndpoints(
                UIA.TextPatternRangeEndpoint.Start, target, UIA.TextPatternRangeEndpoint.Start));
        }, window);
    }

    [Fact]
    public async Task Text_Pattern_Is_Not_Available_While_The_Text_Is_Masked()
    {
        var textBox = new TextBox { Text = "secret" };

        await WithTextBoxAsync(textBox, node =>
        {
            var provider = (UIA.ITextProvider)node;
            var range = provider.GetDocumentRange();
            Assert.Same(node, node.GetPatternProvider((int)UIA.UiaPatternId.Text));
            Assert.Same(node, node.GetPatternProvider((int)UIA.UiaPatternId.Text2));

            textBox.PasswordChar = '*';

            Assert.Null(node.GetPatternProvider((int)UIA.UiaPatternId.Text));
            Assert.Null(node.GetPatternProvider((int)UIA.UiaPatternId.Text2));

            // A client can hold on to what it got before the text was masked.
            Assert.Throws<NotSupportedException>(() => provider.GetDocumentRange());
            Assert.Throws<NotSupportedException>(() => ((UIA.ITextProvider2)node).GetCaretRange(out _));
            Assert.Throws<NotSupportedException>(() => range.GetText(-1));
            Assert.Throws<NotSupportedException>(() => range.Move(UIA.TextUnit.Character, 100));
            Assert.Throws<NotSupportedException>(() => range.GetBoundingRectangles());

            textBox.RevealPassword = true;

            Assert.Same(node, node.GetPatternProvider((int)UIA.UiaPatternId.Text));
            Assert.Equal("secret", range.GetText(-1));
        });
    }

    [Fact]
    public async Task Retained_Range_Does_Not_Keep_Removed_Page_Alive()
    {
        var host = new StackPanel();
        var window = new Window { Content = host };

        try
        {
            window.Show();
            await window.WhenLoadedAsync();
            var (page, range) = ShowAndRemovePage(host);
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle,
                TestContext.Current.CancellationToken);

            Collect();

            Assert.False(page.IsAlive);
            var error = Assert.Throws<COMException>(() => range.GetText(-1));
            Assert.Equal(UIA.UiaCoreTypesApi.UIA_E_ELEMENTNOTAVAILABLE, error.HResult);
        }
        finally
        {
            window.Close();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static (WeakReference, UIA.ITextRangeProvider) ShowAndRemovePage(StackPanel host)
        {
            var textBox = new TextBox { Text = "hello" };
            var page = new Border { Child = textBox };
            host.Children.Add(page);
            var node = AutomationNode.GetOrCreate(ControlAutomationPeer.CreatePeerForElement(textBox));
            var range = ((UIA.ITextProvider)node).GetDocumentRange();
            Assert.Equal("hello", range.GetText(-1));
            host.Children.Remove(page);
            return (new WeakReference(page), range);
        }
    }

    [Fact]
    public async Task Retained_Range_Works_While_Its_Control_Is_Alive()
    {
        await WithTextBoxAsync(new TextBox { Text = "hello world" }, node =>
        {
            var range = ((UIA.ITextProvider)node).FindText("world");

            Collect();

            Assert.Equal("world", range.GetText(-1));
        });
    }

    [Fact]
    public async Task Font_Size_Is_Reported_In_Points()
    {
        await WithTextBoxAsync(new TextBox { Text = "hello", FontSize = 16 }, node =>
        {
            var range = ((UIA.ITextProvider)node).GetDocumentRange();

            Assert.Equal(12d, range.GetAttributeValue(FontSizeAttribute));
            Assert.NotNull(range.FindAttribute(FontSizeAttribute, 12d, false));
            Assert.Null(range.FindAttribute(FontSizeAttribute, 16d, false));
        });
    }

    [Fact]
    public async Task Unsupported_Attribute_Reports_The_Reserved_Value()
    {
        await WithTextBoxAsync(new TextBox { Text = "hello" }, node =>
        {
            var value = ((UIA.ITextProvider)node).GetDocumentRange().GetAttributeValue(UnknownAttribute);

            Marshal.ThrowExceptionForHR(UiaGetReservedNotSupportedValue(out var expected));
            AssertUnknown(expected, value);
        });
    }

    [Fact]
    public async Task Mixed_Attribute_Reports_The_Reserved_Value()
    {
        await WithTextBoxAsync(new TextBox { Text = "hello" }, node =>
        {
            var mixed = DispatchProxy.Create<AAP.ITextRangeProvider, MixedRange>();
            var value = new AutomationTextRangeProvider(node, mixed).GetAttributeValue(FontSizeAttribute);

            Marshal.ThrowExceptionForHR(UiaGetReservedMixedAttributeValue(out var expected));
            AssertUnknown(expected, value);
        });
    }

    [Fact]
    public async Task Changing_A_Selection_Of_Several_Ranges_Is_An_Invalid_Operation()
    {
        var textBox = new TextBox { Text = "hello world", SelectionStart = 0, SelectionEnd = 5 };

        await WithTextBoxAsync(textBox, node =>
        {
            var range = ((UIA.ITextProvider)node).FindText("world");

            var add = Assert.Throws<InvalidOperationException>(() => range.AddToSelection());
            var remove = Assert.Throws<InvalidOperationException>(() => range.RemoveFromSelection());

            Assert.Equal(InvalidOperation, add.HResult);
            Assert.Equal(InvalidOperation, remove.HResult);
            Assert.Equal("hello", textBox.SelectedText);
        });
    }

    private static async Task WithTextBoxAsync(TextBox textBox, Action<AutomationNode> test,
        Window? window = null)
    {
        window ??= new Window();
        window.Content = textBox;
        window.Width = 600;
        window.Height = 200;

        try
        {
            window.Show();
            await window.WhenLoadedAsync();
            test(AutomationNode.GetOrCreate(ControlAutomationPeer.CreatePeerForElement(textBox)));
        }
        finally
        {
            window.Close();
        }
    }

    private static void Collect()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    private static void AssertUnknown(IntPtr expected, object? value)
    {
        var variant = ComVariantMarshaller.ConvertToUnmanaged(value);
        try
        {
            Assert.Equal(VarEnum.VT_UNKNOWN, variant.VarType);
            // The type field and the reserved words take the first eight bytes of a VARIANT.
            Assert.Equal(expected, MemoryMarshal.Read<IntPtr>(
                MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref variant, 1))[8..]));
        }
        finally
        {
            ComVariantMarshaller.Free(variant);
            Marshal.Release(expected);
        }
    }

    // Calls through the vtable with the signature of UIAutomationCore.h, as UIA does.
    private static unsafe UIA.ITextRangeProvider RangeFromPoint(AutomationNode node, Guid interfaceId, NativePoint point)
    {
        const int rangeFromPointSlot = 6;

        var unknown = (IntPtr)ComInterfaceMarshaller<UIA.IRawElementProviderSimple>.ConvertToUnmanaged(node);
        IntPtr provider = default, range = default;
        try
        {
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(unknown, in interfaceId, out provider));
            var method = (delegate* unmanaged<IntPtr, NativePoint, IntPtr*, int>)
                (*(IntPtr**)provider)[rangeFromPointSlot];
            Marshal.ThrowExceptionForHR(method(provider, point, &range));
            Assert.True(ComWrappers.TryGetObject(range, out var result));
            return Assert.IsAssignableFrom<UIA.ITextRangeProvider>(result);
        }
        finally
        {
            foreach (var pointer in new[] { range, provider, unknown })
            {
                if (pointer != IntPtr.Zero)
                    Marshal.Release(pointer);
            }
        }
    }

    [LibraryImport("UIAutomationCore.dll")]
    private static partial int UiaGetReservedNotSupportedValue(out IntPtr value);

    [LibraryImport("UIAutomationCore.dll")]
    private static partial int UiaGetReservedMixedAttributeValue(out IntPtr value);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public double X;
        public double Y;
    }

    // A range over text whose attributes all vary.
    public class MixedRange : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            Assert.Equal(nameof(AAP.ITextRangeProvider.GetAttributeValue), method?.Name);
            args![1] = true;
            return null;
        }
    }
}

internal static class TextProviderExtensions
{
    public static UIA.ITextRangeProvider FindText(this UIA.ITextProvider provider, string text)
        => provider.GetDocumentRange().FindText(text, false, false);
}
