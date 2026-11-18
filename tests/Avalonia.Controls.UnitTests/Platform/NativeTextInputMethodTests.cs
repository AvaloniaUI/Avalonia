using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Harfbuzz;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Native;
using Avalonia.Native.Interop;
using Avalonia.Platform;
using Avalonia.UnitTests;
using Avalonia.VisualTree;
using Moq;
using Xunit;

namespace Avalonia.Controls.UnitTests.Platform;

/// <summary>
/// Drives the macOS input method client the way the native view does when AppKit calls NSTextInputClient.
/// </summary>
public class NativeTextInputMethodTests : ScopedTestBase
{
    [Fact]
    public void Text_Inserted_Over_A_Range_Is_Raised_As_Text_Input()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "cafe", CaretIndex = 4 };
        var client = Attach(textBox);
        var inputs = new List<string?>();
        textBox.AddHandler(InputElement.TextInputEvent, (_, e) => inputs.Add(e.Text), handledEventsToo: true);

        // The accent popup replaces the letter that was typed before it opened.
        Assert.NotEqual(0, client.InsertText("\u00e9", 3, 1));

        Assert.Equal(["\u00e9"], inputs);
        Assert.Equal("caf\u00e9", textBox.Text);
        Assert.Equal(4, textBox.CaretIndex);
    }

    [Fact]
    public void Rejecting_Text_Inserted_Over_A_Range_Keeps_The_Range()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "cafe", CaretIndex = 4 };
        var client = Attach(textBox);
        textBox.AddHandler(InputElement.TextInputEvent, (_, e) => e.Handled = true,
            Interactivity.RoutingStrategies.Tunnel);

        client.InsertText("\u00e9", 3, 1);

        Assert.Equal("cafe", textBox.Text);
        Assert.Equal((4, 4), (textBox.SelectionStart, textBox.SelectionEnd));
        Assert.Equal(-1, GetMarkedRange(client).Start);
    }

    [Fact]
    public void Inserting_Nothing_Over_A_Range_Deletes_It()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "cafe", CaretIndex = 4 };
        var client = Attach(textBox);

        client.InsertText("", 1, 2);

        Assert.Equal("ce", textBox.Text);
        Assert.Equal(-1, GetMarkedRange(client).Start);
    }

    [Fact]
    public void Composing_Over_A_Mask_Reports_Marked_Text()
    {
        using var app = Start();
        var textBox = new MaskedTextBox { Mask = "0000", Text = "1234", CaretIndex = 1 };
        var client = Attach(textBox);

        client.SetMarkedText("\u304b\u306a", 0, 2, -1, 0);

        Assert.Equal((1, 2), GetMarkedRange(client));
        // The clause is not in the document, so nothing there is selected.
        Assert.Equal((1, 1), (textBox.SelectionStart, textBox.SelectionEnd));

        client.SetMarkedText("", 0, 0, -1, 0);
        Assert.Equal(-1, GetMarkedRange(client).Start);
    }

    [Fact]
    public void Composing_In_A_Full_Text_Box_Reports_Marked_Text()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "full", MaxLength = 4, CaretIndex = 4 };
        var client = Attach(textBox);

        client.SetMarkedText("\u304b\u306a", 2, 0, -1, 0);

        Assert.Equal("full", textBox.Text);
        Assert.Equal((4, 2), GetMarkedRange(client));
    }

    [Fact]
    public void Clause_Selection_Ends_With_A_Composition_Cut_By_The_Length_Limit()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "tail", MaxLength = 6, CaretIndex = 0 };
        var client = Attach(textBox);

        client.SetMarkedText("abcd", 0, 4, -1, 0);

        Assert.Equal("abtail", textBox.Text);
        Assert.Equal("ab", textBox.SelectedText);
    }

    [Fact]
    public void Unmarking_Keeps_The_Text_And_Drops_The_Clause_Selection()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "xy", CaretIndex = 1 };
        var client = Attach(textBox);
        client.SetMarkedText("abcd", 1, 2, -1, 0);
        Assert.Equal("bc", textBox.SelectedText);

        client.UnmarkText();

        Assert.Equal("xabcdy", textBox.Text);
        Assert.Equal((5, 5), (textBox.SelectionStart, textBox.SelectionEnd));
    }

    [Fact]
    public void Only_Points_On_A_Character_Have_An_Index()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "ab" };
        var client = Attach(textBox);
        var rect = GetRect(client, 1, 1);
        Assert.True(rect is { Width: > 0, Height: > 0 });

        var y = rect.Y + rect.Height / 2;
        Assert.Equal(0, client.GetCharacterIndexFromPoint(new AvnPoint { X = rect.X - 1, Y = y }));
        Assert.Equal(1, client.GetCharacterIndexFromPoint(new AvnPoint { X = rect.X + 1, Y = y }));
        Assert.Equal(1, client.GetCharacterIndexFromPoint(
            new AvnPoint { X = rect.X + rect.Width * 0.75, Y = y }));

        Assert.Equal(-1, client.GetCharacterIndexFromPoint(new AvnPoint { X = rect.X + rect.Width + 50, Y = y }));
        Assert.Equal(-1, client.GetCharacterIndexFromPoint(
            new AvnPoint { X = rect.X + 1, Y = rect.Y + rect.Height + 50 }));
    }

    [Fact]
    public unsafe void First_Rect_Ends_At_The_End_Of_A_Wrapped_Line()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "aaaa bbbb cccc", TextWrapping = Media.TextWrapping.Wrap, Width = 60 };
        var client = Attach(textBox);
        textBox.Measure(new Size(60, double.PositiveInfinity));
        textBox.Arrange(new Rect(textBox.DesiredSize));
        var lines = textBox.GetVisualDescendants().OfType<TextPresenter>().Single().TextLayout.TextLines;
        Assert.True(lines.Count > 1);

        AvnRect rect;
        int actualStart, actualLength;
        client.GetFirstRectForRange(0, textBox.Text.Length, &rect, &actualStart, &actualLength);

        Assert.Equal((0, lines[0].Length), (actualStart, actualLength));
    }

    private static IAvnTextInputMethodClient Attach(TextBox textBox)
    {
        textBox.Template = CreateTemplate();
        var root = new TestRoot { ClientSize = new Size(500, 300), Child = textBox };
        textBox.ApplyTemplate();
        root.LayoutManager.ExecuteInitialLayoutPass();

        var request = new TextInputMethodClientRequestedEventArgs
        {
            RoutedEvent = InputElement.TextInputMethodClientRequestedEvent
        };
        textBox.RaiseEvent(request);

        var native = new FakeNativeInputMethod();
        new AvaloniaNativeTextInputMethod(native).SetClient(request.Client);
        return native.Client!;
    }

    private static unsafe (int Start, int Length) GetMarkedRange(IAvnTextInputMethodClient client)
    {
        int start, length;
        client.GetMarkedRange(&start, &length);
        return (start, length);
    }

    private static unsafe AvnRect GetRect(IAvnTextInputMethodClient client, int start, int length)
    {
        AvnRect rect;
        int actualStart, actualLength;
        client.GetFirstRectForRange(start, length, &rect, &actualStart, &actualLength);
        return rect;
    }

    private static IDisposable Start() => UnitTestApplication.Start(TestServices.MockThreadingInterface.With(
        standardCursorFactory: Mock.Of<ICursorFactory>(),
        renderInterface: new HeadlessPlatformRenderInterface(),
        textShaperImpl: new HarfBuzzTextShaper(),
        fontManagerImpl: new TestFontManager(),
        assetLoader: new StandardAssetLoader()));

    private static FuncControlTemplate<TextBox> CreateTemplate() => new((control, scope) => new TextPresenter
    {
        Name = "PART_TextPresenter",
        [!!TextPresenter.TextProperty] = control[!!TextBox.TextProperty],
        [!!TextPresenter.CaretIndexProperty] = control[!!TextBox.CaretIndexProperty]
    }.RegisterInNameScope(scope));

    private sealed class FakeNativeInputMethod : IAvnTextInputMethod
    {
        public IAvnTextInputMethodClient? Client { get; private set; }

        public void SetClient(IAvnTextInputMethodClient? client) => Client = client;

        public void Reset() => Client?.UnmarkText();

        public void SetCursorRect(AvnRect rect)
        {
        }

        public void SetSurroundingText(string text, int start, int end)
        {
        }

        public void SetSelectionInSurroundingText(int start, int end)
        {
        }

        public void Dispose()
        {
        }
    }
}
