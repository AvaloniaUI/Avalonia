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
using Avalonia.Interactivity;
using Avalonia.iOS;
using Avalonia.Media.TextFormatting;
using Avalonia.Platform;
using Avalonia.UnitTests;
using Moq;
using Xunit;

namespace Avalonia.Controls.UnitTests.Platform;

/// <summary>
/// Drives a text box the way UIKit does through the UITextInput protocol.
/// </summary>
public class IosStructuredInputTests : ScopedTestBase
{
    [Fact]
    public void Typing_Is_Not_Reported_Back()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "a", CaretIndex = 1 };
        var (session, host, _) = Attach(textBox);

        session.InsertText("b");

        Assert.Equal("ab", textBox.Text);
        Assert.Empty(host.Notifications);
    }

    [Fact]
    public void Edits_Of_The_Application_Are_Reported()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "abc", CaretIndex = 3 };
        var (_, host, _) = Attach(textBox);

        textBox.CaretIndex = 1;
        Assert.Equal(["selection"], host.Notifications);

        host.Notifications.Clear();
        textBox.Text = "xyz";
        Assert.Contains("text", host.Notifications);
    }

    [Fact]
    public void Stepping_Back_Passes_A_Surrogate_Pair()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "a\U0001F600b", CaretIndex = 3 };
        var (session, _, client) = Attach(textBox);
        var scope = client.Document.GetLinearScope(client.Document.DocumentStart);
        var afterEmoji = scope.GetPosition(3, LogicalDirection.Forward);

        Assert.Equal(1, scope.GetOffset(session.GetPosition(afterEmoji, -1)!));
        Assert.Equal(1, scope.GetOffset(session.GetPosition(afterEmoji, -2)!));
        Assert.Equal(3, scope.GetOffset(session.GetPosition(session.GetPosition(afterEmoji, -2)!, 1)!));
        Assert.Equal(4, scope.GetOffset(session.GetPosition(afterEmoji, 1)!));
        Assert.Null(session.GetPosition(afterEmoji, 2));
        Assert.Null(session.GetPosition(afterEmoji, -4));
    }

    [Fact]
    public void Backspace_While_Composing_Deletes_A_Character()
    {
        using var app = Start();
        var textBox = new TextBox();
        var (session, host, _) = Attach(textBox);
        session.SetMarkedText("ab", 2, 0);

        session.FinishComposition();
        // UIKit still believes that the text is marked.
        Assert.Equal(["selection"], host.Notifications);
        PressKey(textBox, Key.Back);

        Assert.Equal("a", textBox.Text);
        Assert.Null(session.MarkedRange);
    }

    [Fact]
    public void Key_Typed_While_Composing_Continues_The_Marked_Text()
    {
        using var app = Start();
        var textBox = new TextBox();
        var (session, _, _) = Attach(textBox);
        session.SetMarkedText("ab", 0, 2);

        session.FinishComposition();
        TypeText(textBox, "c");

        Assert.Equal("abc", textBox.Text);
    }

    [Fact]
    public void Unmarking_Drops_The_Clause_Selection()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "xy", CaretIndex = 1 };
        var (session, host, _) = Attach(textBox);
        session.SetMarkedText("abcd", 1, 2);
        Assert.Equal("bc", textBox.SelectedText);

        session.UnmarkText();

        Assert.Equal("xabcdy", textBox.Text);
        Assert.Equal((5, 5), (textBox.SelectionStart, textBox.SelectionEnd));
        Assert.Empty(host.Notifications);
    }

    [Fact]
    public void Replacement_Is_Raised_As_Text_Input()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "teh cat", CaretIndex = 7 };
        var (session, host, client) = Attach(textBox);
        var inputs = new List<string?>();
        textBox.AddHandler(InputElement.TextInputEvent, (_, e) => inputs.Add(e.Text), handledEventsToo: true);

        session.ReplaceText(Range(client, 0, 3), "the");

        Assert.Equal("the cat", textBox.Text);
        Assert.Equal(["the"], inputs);
        Assert.Null(session.MarkedRange);
        Assert.Empty(host.Notifications);

        session.ReplaceText(Range(client, 3, 4), "");
        Assert.Equal("the", textBox.Text);
    }

    [Fact]
    public void Rejecting_A_Replacement_Keeps_The_Text()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "teh cat", CaretIndex = 7 };
        var (session, _, client) = Attach(textBox);
        textBox.AddHandler(InputElement.TextInputEvent, (_, e) => e.Handled = true, RoutingStrategies.Tunnel);

        session.ReplaceText(Range(client, 0, 3), "the");

        Assert.Equal("teh cat", textBox.Text);
        Assert.Equal(7, textBox.CaretIndex);
    }

    [Fact]
    public void Replacement_While_Composing_Commits_The_Marked_Text_First()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "teh ", CaretIndex = 4 };
        var (session, _, client) = Attach(textBox);
        var inputs = new List<string?>();
        textBox.AddHandler(InputElement.TextInputEvent, (_, e) => inputs.Add(e.Text), handledEventsToo: true);
        session.SetMarkedText("ca", 2, 0);

        session.ReplaceText(Range(client, 0, 3), "the");
        Assert.Equal("the ca", textBox.Text);
        Assert.Equal(["ca", "the"], inputs);

        inputs.Clear();
        textBox.CaretIndex = 6;
        session.SetMarkedText("ts", 2, 0);
        session.ReplaceText(session.MarkedRange!, "t");
        Assert.Equal("the cat", textBox.Text);
        Assert.Equal(["t"], inputs);
    }

    [Fact]
    public void Clause_Selection_Ends_With_A_Composition_Cut_By_The_Length_Limit()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "tail", MaxLength = 6, CaretIndex = 0 };
        var (session, _, _) = Attach(textBox);

        session.SetMarkedText("abcd", 0, 4);
        Assert.Equal("abtail", textBox.Text);
        Assert.Equal("ab", textBox.SelectedText);

        session.SetMarkedText("abcd", 3, 1);
        Assert.Equal("abtail", textBox.Text);
        Assert.Equal("", textBox.SelectedText);
    }

    [Fact]
    public void Marked_Text_In_A_Masked_Box_Can_Be_Read_Back()
    {
        using var app = Start();
        var textBox = new MaskedTextBox { Mask = "0000", Text = "", CaretIndex = 0 };
        var (session, _, client) = Attach(textBox);

        session.SetMarkedText("1", 1, 0);
        Assert.Equal("1", session.GetText(session.MarkedRange!, isSecure: false));

        session.SetMarkedText("12", 2, 0);
        Assert.Equal("12", session.GetText(session.MarkedRange!, isSecure: false));
        Assert.Equal("12__", textBox.Text);
        Assert.Equal(2, textBox.CaretIndex);

        session.SetMarkedText("1", 1, 0);
        Assert.Equal("1___", textBox.Text);

        session.InsertText("34");
        Assert.Equal("34__", textBox.Text);
        Assert.Null(session.MarkedRange);

        session.SetMarkedText("5", 1, 0);
        session.UnmarkText();
        Assert.Equal("345_", textBox.Text);
        Assert.Null(session.MarkedRange);

        session.SetMarkedText("6", 1, 0);
        session.SetMarkedText("", 0, 0);
        Assert.Equal("345_", textBox.Text);
        Assert.Null(session.MarkedRange);
    }

    [Fact]
    public void Replacement_In_A_Masked_Box_Follows_The_Mask()
    {
        using var app = Start();
        var textBox = new MaskedTextBox { Mask = "0000", Text = "1234", CaretIndex = 4 };
        var (session, _, client) = Attach(textBox);

        session.ReplaceText(Range(client, 1, 1), "9");

        Assert.Equal("1934", textBox.Text);
        Assert.Null(session.MarkedRange);
    }

    [Fact]
    public void Clause_In_A_Masked_Box_Does_Not_Select_Other_Text()
    {
        using var app = Start();
        var textBox = new MaskedTextBox { Mask = "0000", Text = "1234", CaretIndex = 1 };
        var (session, _, _) = Attach(textBox);

        session.SetMarkedText("ab", 0, 2);

        Assert.Equal("1234", textBox.Text);
        Assert.Equal((1, 1), (textBox.SelectionStart, textBox.SelectionEnd));
    }

    [Fact]
    public void Selection_Direction_Follows_The_Selection()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "abcdef", CaretIndex = 0 };
        var (session, _, client) = Attach(textBox);

        session.IsAffinityBackward = true;
        session.SelectRange(Range(client, 1, 2));
        Assert.True(session.IsAffinityBackward);
        Assert.Equal((3, 1), (textBox.SelectionStart, textBox.SelectionEnd));

        // The user selects forward in the control.
        client.SetSelection(new TextSelectionRange(Range(client, 2, 2).Start, Range(client, 2, 2).End));
        Assert.False(session.IsAffinityBackward);

        session.SelectRange(Range(client, 4, 1));
        Assert.False(session.IsAffinityBackward);
        Assert.Equal((4, 5), (textBox.SelectionStart, textBox.SelectionEnd));
    }

    [Fact]
    public void Only_Points_On_A_Character_Have_A_Range()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "ab" };
        var (session, _, client) = Attach(textBox);
        var rect = client.GetFirstRectForRange(Range(client, 1, 1));
        Assert.True(rect is { Width: > 0, Height: > 0 });

        Assert.Equal("b", client.Document.GetText(session.GetCharacterRangeAtPoint(rect.Center)!));
        Assert.Null(session.GetCharacterRangeAtPoint(new Point(rect.Right + 50, rect.Center.Y)));
        Assert.Null(session.GetCharacterRangeAtPoint(new Point(rect.Center.X, rect.Bottom + 50)));
    }

    [Fact]
    public void Composition_Is_Raised_As_Text_Input_Once()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "xy", CaretIndex = 1 };
        var (session, host, _) = Attach(textBox);
        var inputs = new List<string?>();
        textBox.AddHandler(InputElement.TextInputEvent, (_, e) => inputs.Add(e.Text), handledEventsToo: true);

        session.SetMarkedText("a", null, 0);
        session.SetMarkedText("ab", 2, 0);
        Assert.Equal("ab", session.GetText(session.MarkedRange!, isSecure: false));
        Assert.Equal("\u2022\u2022", session.GetText(session.MarkedRange!, isSecure: true));
        session.InsertText("ab ");

        Assert.Equal("xab y", textBox.Text);
        Assert.Equal(["ab "], inputs);
        Assert.Empty(host.Notifications);
    }

    [Fact]
    public void Moving_By_Characters_And_Lines()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "ab\ncd", AcceptsReturn = true };
        var (session, _, client) = Attach(textBox);
        var b = Range(client, 1, 0).Start;

        Assert.Equal(0, session.GetOffset(b, session.MoveByLines(b, 0)!));
        Assert.Equal(3, session.GetOffset(b, session.MoveByLines(b, 1)!));
        Assert.Equal(1, session.GetOffset(b, session.MoveByCharacters(b, 1)!));
        Assert.Equal(-1, session.GetOffset(b, session.MoveByCharacters(b, long.MinValue)!));
    }

    private static ITextRange Range(IStructuredTextInput client, int start, int length) =>
        client.Document.GetLinearScope(client.Document.DocumentStart).GetRange(start, length);

    private static void PressKey(TextBox textBox, Key key) => textBox.RaiseEvent(new KeyEventArgs
    {
        RoutedEvent = InputElement.KeyDownEvent,
        Key = key
    });

    private static void TypeText(TextBox textBox, string text) => textBox.RaiseEvent(new TextInputEventArgs
    {
        RoutedEvent = InputElement.TextInputEvent,
        Text = text
    });

    private static (StructuredResponderSession Session, FakeHost Host, IStructuredTextInput Client) Attach(TextBox textBox)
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

        var host = new FakeHost(textBox);
        var client = (IStructuredTextInput)request.Client!;
        var session = new StructuredResponderSession(client, host);
        session.Attach();
        return (session, host, client);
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
        [!TextPresenter.CaretIndexProperty] = control[!TextBox.CaretIndexProperty]
    }.RegisterInNameScope(scope));

    private sealed class FakeHost(TextBox textBox) : IStructuredResponderHost
    {
        public List<string> Notifications { get; } = [];

        public void NotifyTextChanged() => Notifications.Add("text");

        public void NotifySelectionChanged() => Notifications.Add("selection");

        public void TypeText(string text) => IosStructuredInputTests.TypeText(textBox, text);
    }
}
