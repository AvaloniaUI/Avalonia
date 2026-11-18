using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Android.Platform.Input;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Harfbuzz;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Interactivity;
using Avalonia.Media.TextFormatting;
using Avalonia.Platform;
using Avalonia.UnitTests;
using Moq;
using Xunit;

namespace Avalonia.Controls.UnitTests.Platform;

/// <summary>
/// Drives a text box the way an Android input method does through its input connection.
/// </summary>
public class AndroidStructuredInputTests : ScopedTestBase
{
    [Fact]
    public void Key_Sent_By_The_Input_Method_Is_Reported()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "abc", CaretIndex = 3 };
        var (session, host) = Attach(textBox);
        session.GetExtractedText(0, monitor: true);

        session.BeginKey(endsComposition: true);
        PressKey(textBox, Key.Back);
        session.EndBatchEdit();

        Assert.Equal("ab", textBox.Text);
        Assert.Equal([(2, 2, -1, -1)], host.Selections);
        Assert.Equal([new StructuredExtract("", 0, 2, 3, 2, 2)], host.Extracts);
    }

    [Fact]
    public void Key_Inside_A_Batch_Is_Reported_When_The_Batch_Ends()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "abc", CaretIndex = 3 };
        var (session, host) = Attach(textBox);

        session.BeginBatchEdit();
        session.BeginKey(endsComposition: true);
        PressKey(textBox, Key.Back);
        session.EndBatchEdit();
        Assert.Empty(host.Selections);
        session.EndBatchEdit();

        Assert.Equal([(2, 2, -1, -1)], host.Selections);
    }

    [Fact]
    public void Change_Made_By_The_Control_Inside_A_Batch_Is_Reported_When_The_Batch_Ends()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "abc", CaretIndex = 3 };
        var (session, host) = Attach(textBox);

        session.BeginBatchEdit();
        textBox.SelectAll();
        session.EndBatchEdit();

        Assert.Equal([(0, 3, -1, -1)], host.Selections);
    }

    [Fact]
    public void Typing_A_Key_While_Composing_Continues_The_Composed_Text()
    {
        using var app = Start();
        var textBox = new TextBox();
        var (session, host) = Attach(textBox);
        session.SetComposingText("hel", 1);

        session.BeginKey(endsComposition: true);
        TypeText(textBox, "p");
        session.EndBatchEdit();

        Assert.Equal("help", textBox.Text);
        Assert.Equal((4, 4, -1, -1), host.Selections.Last());
    }

    [Fact]
    public void Backspace_Key_While_Composing_Deletes_A_Character()
    {
        using var app = Start();
        var textBox = new TextBox();
        var (session, _) = Attach(textBox);
        session.SetComposingText("hel", 1);

        session.BeginKey(endsComposition: true);
        PressKey(textBox, Key.Back);
        session.EndBatchEdit();

        Assert.Equal("he", textBox.Text);
    }

    [Fact]
    public void Modifier_Key_Keeps_The_Composition()
    {
        using var app = Start();
        var textBox = new TextBox();
        var (session, host) = Attach(textBox);
        session.SetComposingText("hel", 1);

        session.BeginKey(endsComposition: false);
        session.EndBatchEdit();
        session.SetComposingText("help", 1);

        Assert.Equal("help", textBox.Text);
        Assert.Equal((4, 4, 0, 4), host.Selections.Last());
    }

    [Fact]
    public void Detached_Session_Neither_Reads_Edits_Nor_Reports()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "abc", CaretIndex = 1 };
        var (session, host) = Attach(textBox);
        session.Detach();

        session.CommitText("x", 1);
        session.SetComposingText("x", 1);
        session.SetComposingRegion(0, 2);
        session.SetSelection(0, 2);
        session.DeleteSurroundingText(1, 1, inCodePoints: false);
        session.FinishComposingText();
        session.BeginBatchEdit();
        session.EndBatchEdit();
        session.UpdateState();
        textBox.Text = "other";

        Assert.Equal("other", textBox.Text);
        Assert.Null(session.GetSelectedText());
        Assert.Equal("", session.GetTextBeforeCursor(10));
        Assert.Equal("", session.GetTextAfterCursor(10));
        Assert.Null(session.GetTextForCapsMode());
        Assert.Empty(host.Selections);
        Assert.Equal(0, host.Restarts);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(0)]
    [InlineData(1)]
    public void Commit_That_Moves_The_Focus_Leaves_The_Old_Field_Alone(int newCursorPosition)
    {
        using var app = Start();
        var textBox = new TextBox();
        var (session, host) = Attach(textBox);
        textBox.AddHandler(InputElement.TextInputEvent, (_, _) => session.Detach(), RoutingStrategies.Tunnel);

        session.CommitText("1", newCursorPosition);

        Assert.Equal("1", textBox.Text);
        Assert.Empty(host.Selections);
    }

    [Fact]
    public void Deletion_That_Moves_The_Focus_Stops()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "abc", CaretIndex = 1 };
        var (session, host) = Attach(textBox);
        DetachOnTextChange(textBox, session);

        session.DeleteSurroundingText(1, 1, inCodePoints: false);

        Assert.Equal("ac", textBox.Text);
        Assert.Empty(host.Selections);
    }

    [Fact]
    public void Composition_That_Moves_The_Focus_Stops()
    {
        using var app = Start();
        var textBox = new TextBox();
        var (session, host) = Attach(textBox);
        DetachOnTextChange(textBox, session);

        session.SetComposingText("a", 5);

        Assert.Equal("a", textBox.Text);
        Assert.Empty(host.Selections);
    }

    [Fact]
    public void Text_Composed_Before_A_Surrounding_Deletion_Is_Raised_As_Text_Input()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "abz", CaretIndex = 2 };
        var (session, host) = Attach(textBox);
        var inputs = new List<string?>();
        textBox.AddHandler(InputElement.TextInputEvent, (_, e) => inputs.Add(e.Text), handledEventsToo: true);
        session.SetComposingText("cd", 1);

        Assert.True(session.DeleteSurroundingText(1, 1, inCodePoints: false));

        Assert.Equal("acd", textBox.Text);
        Assert.Equal((3, 3, 1, 3), host.Selections.Last());
        Assert.Empty(inputs);

        session.FinishComposingText();
        Assert.Equal(["cd"], inputs);
        Assert.Equal("acd", textBox.Text);
    }

    [Fact]
    public void Rejecting_A_Composition_After_A_Surrounding_Deletion_Removes_It()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "abXYz", SelectionStart = 2, SelectionEnd = 4 };
        var (session, _) = Attach(textBox);
        textBox.AddHandler(InputElement.TextInputEvent, (_, e) => e.Handled = true, RoutingStrategies.Tunnel);
        session.SetComposingText("cde", 1);
        session.DeleteSurroundingText(1, 1, inCodePoints: false);
        Assert.Equal("acde", textBox.Text);

        session.FinishComposingText();

        // The rejected text gives way to the selection it replaced.
        Assert.Equal("aXY", textBox.Text);
        Assert.Equal("XY", textBox.SelectedText);
    }

    [Fact]
    public void Surrounding_Deletion_Keeps_A_Composing_Region_And_The_Selection()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "one two three", CaretIndex = 5 };
        var (session, host) = Attach(textBox);
        session.SetComposingRegion(4, 7);

        session.DeleteSurroundingText(1, 2, inCodePoints: false);

        Assert.Equal("onetwohree", textBox.Text);
        Assert.Equal((4, 4, 3, 6), host.Selections.Last());

        session.SetComposingText("TWO", 1);
        Assert.Equal("oneTWOhree", textBox.Text);
    }

    [Fact]
    public void Edits_In_One_Batch_Follow_The_Caret_Into_A_New_Block()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "ab", CaretIndex = 2, AcceptsReturn = true };
        var (session, host) = Attach(textBox, client => new BlockClient(client));

        session.BeginBatchEdit();
        session.CommitText("\n", 1);
        session.CommitText("x", 1);
        Assert.Equal("x", session.GetTextBeforeCursor(10));
        session.DeleteSurroundingText(1, 0, inCodePoints: false);
        // Offsets the input method computed for the old block mean nothing in the new one.
        session.SetSelection(0, 0);
        session.SetComposingRegion(0, 1);
        session.CommitText("y", 1);
        Assert.Equal(0, host.Restarts);
        session.EndBatchEdit();

        Assert.Equal("ab\ny", textBox.Text!.Replace("\r", ""));
        Assert.Equal(1, host.Restarts);
        Assert.Empty(host.Selections);
    }

    [Fact]
    public void Commit_That_Splits_The_Block_Keeps_The_Caret_In_The_New_One()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "ab", CaretIndex = 1, AcceptsReturn = true };
        var (session, host) = Attach(textBox, client => new BlockClient(client));

        session.CommitText("\n", 2);

        Assert.Equal(2, textBox.CaretIndex);
        Assert.Equal(1, host.Restarts);
    }

    [Fact]
    public void Composing_In_A_Masked_Box_Types_The_Text()
    {
        using var app = Start();
        var textBox = new MaskedTextBox { Mask = "0000", CaretIndex = 0 };
        var (session, host) = Attach(textBox);

        session.SetComposingText("1", 1);
        Assert.Equal("1___", textBox.Text);
        Assert.Equal((1, 1, 0, 1), host.Selections.Last());
        Assert.Equal("1", session.GetTextBeforeCursor(10));

        session.SetComposingText("12", 1);
        Assert.Equal("12__", textBox.Text);
        Assert.Equal((2, 2, 0, 2), host.Selections.Last());

        session.SetComposingText("1", 1);
        Assert.Equal("1___", textBox.Text);
        Assert.Equal((1, 1, 0, 1), host.Selections.Last());

        session.CommitText("34", 1);
        Assert.Equal("34__", textBox.Text);
        Assert.Equal((2, 2, -1, -1), host.Selections.Last());
    }

    [Fact]
    public void Finishing_A_Composition_In_A_Masked_Box_Types_Nothing_More()
    {
        using var app = Start();
        var textBox = new MaskedTextBox { Mask = "(000) 000", CaretIndex = 0 };
        var (session, host) = Attach(textBox);
        var inputs = new List<string?>();
        textBox.AddHandler(InputElement.TextInputEvent, (_, e) => inputs.Add(e.Text), handledEventsToo: true);

        session.SetComposingText("1", 1);
        session.SetComposingText("12", 1);
        session.FinishComposingText();
        session.SetComposingText("3", 1);
        session.CommitText("3", 1);

        Assert.Equal("(123) ___", textBox.Text);
        Assert.Equal(["1", "2", "3"], inputs);
        Assert.Equal(-1, host.Selections.Last().CompositionStart);
    }

    [Fact]
    public void Character_The_Mask_Refuses_Leaves_No_Composition()
    {
        using var app = Start();
        var textBox = new MaskedTextBox { Mask = "0000", CaretIndex = 0 };
        var (session, host) = Attach(textBox);

        session.SetComposingText("a", 1);

        Assert.Equal("____", textBox.Text);
        Assert.Equal((0, 0, -1, -1), host.Selections.Last());
    }

    [Fact]
    public void Surrounding_Deletion_Keeps_Text_Composed_In_A_Masked_Box()
    {
        using var app = Start();
        var textBox = new MaskedTextBox { Mask = "0000", Text = "12", CaretIndex = 2 };
        var (session, host) = Attach(textBox);
        session.SetComposingText("34", 1);

        session.DeleteSurroundingText(1, 0, inCodePoints: false);
        session.FinishComposingText();

        Assert.Equal("134_", textBox.Text);
        Assert.Equal((3, 3, -1, -1), host.Selections.Last());
    }

    [Fact]
    public void Composition_In_A_Text_Box_Is_Raised_As_Text_Input_Once()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "xy", CaretIndex = 1 };
        var (session, host) = Attach(textBox);
        var inputs = new List<string?>();
        textBox.AddHandler(InputElement.TextInputEvent, (_, e) => inputs.Add(e.Text), handledEventsToo: true);

        session.SetComposingText("a", 1);
        session.SetComposingText("ab", 1);
        session.CommitText("ab ", 1);

        Assert.Equal("xab y", textBox.Text);
        Assert.Equal(["ab "], inputs);
        Assert.Equal([(2, 2, 1, 2), (3, 3, 1, 3), (4, 4, -1, -1)], host.Selections);
    }

    [Fact]
    public void Composing_Up_To_The_Length_Limit_Keeps_The_Part_That_Fits()
    {
        using var app = Start();
        var textBox = new TextBox { MaxLength = 2 };
        var (session, host) = Attach(textBox);

        session.SetComposingText("ab", 1);
        session.SetComposingText("abc", 1);
        Assert.Equal("ab", textBox.Text);
        Assert.Equal((2, 2, 0, 2), host.Selections.Last());

        session.SetComposingText("c", 1);
        session.FinishComposingText();
        Assert.Equal("c", textBox.Text);
    }

    [Fact]
    public void Sensitive_Field_Reads_As_Mask_Characters()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "secret", SelectionStart = 2, SelectionEnd = 4 };
        var (session, _) = Attach(textBox);
        session.IsSecure = true;

        Assert.Equal("\u2022\u2022", session.GetSelectedText());
        Assert.Equal("\u2022\u2022", session.GetTextBeforeCursor(int.MaxValue));
        Assert.Equal("\u2022\u2022", session.GetTextAfterCursor(int.MaxValue));
        Assert.Equal(new string('\u2022', 6), session.GetExtractedText(0, monitor: false).Text);
        Assert.Null(session.GetTextForCapsMode());
    }

    [Fact]
    public void Edits_Of_One_Batch_Are_Reported_As_One_Partial_Extract()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "abcdef", CaretIndex = 3 };
        var (session, host) = Attach(textBox);
        session.GetExtractedText(0, monitor: true);
        session.GetExtractedText(0, monitor: false);

        session.BeginBatchEdit();
        session.DeleteSurroundingText(1, 0, inCodePoints: false);
        session.CommitText("XYZ", 1);
        session.EndBatchEdit();

        Assert.Equal("abXYZdef", textBox.Text);
        Assert.Equal([(5, 5, -1, -1)], host.Selections);
        Assert.Equal([new StructuredExtract("XYZ", 0, 2, 3, 5, 5)], host.Extracts);
    }

    [Fact]
    public void Deleting_Code_Points_Does_Not_Split_A_Surrogate_Pair()
    {
        using var app = Start();
        var textBox = new TextBox { Text = "a\U0001F600b\U0001F600c", CaretIndex = 3 };
        var (session, _) = Attach(textBox);

        session.DeleteSurroundingText(1, 2, inCodePoints: true);

        Assert.Equal("ac", textBox.Text);
        Assert.Equal(1, textBox.CaretIndex);
    }

    [Theory]
    [InlineData(1, 3)]
    [InlineData(0, 1)]
    [InlineData(-1, 0)]
    [InlineData(2, 4)]
    [InlineData(int.MaxValue, 5)]
    [InlineData(int.MinValue, 0)]
    public void New_Cursor_Position_Counts_From_The_Ends_Of_The_Text(int newCursorPosition, int expected)
    {
        using var app = Start();
        var textBox = new TextBox { Text = "xyz", CaretIndex = 1 };
        var (session, _) = Attach(textBox);

        session.SetComposingText("ab", newCursorPosition);
        Assert.Equal(expected, textBox.CaretIndex);

        session.CommitText("ab", newCursorPosition);
        Assert.Equal(expected, textBox.CaretIndex);
    }

    private static void DetachOnTextChange(TextBox textBox, StructuredInputSession session) =>
        textBox.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty)
            {
                session.Detach();
            }
        };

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

    private static (StructuredInputSession Session, FakeHost Host) Attach(TextBox textBox,
        Func<TextInputMethodClient, TextInputMethodClient>? wrap = null)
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

        var host = new FakeHost();
        var client = request.Client!;
        return (new StructuredInputSession(wrap?.Invoke(client) ?? client, host), host);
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

    private sealed class FakeHost : IStructuredInputHost
    {
        public List<(int Anchor, int Active, int CompositionStart, int CompositionEnd)> Selections { get; } = [];

        public List<StructuredExtract> Extracts { get; } = [];

        public int Restarts { get; private set; }

        public void RestartInput() => Restarts++;

        public void UpdateSelection(int anchor, int active, int compositionStart, int compositionEnd) =>
            Selections.Add((anchor, active, compositionStart, compositionEnd));

        public void UpdateExtractedText(in StructuredExtract extract) => Extracts.Add(extract);
    }

    /// <summary>
    /// A text box's client whose every line is a block of its own, as in a document of paragraphs.
    /// </summary>
    private sealed class BlockClient : TextInputMethodClient, IStructuredTextInput
    {
        private readonly TextInputMethodClient _client;
        private readonly IStructuredTextInput _inner;

        public BlockClient(TextInputMethodClient client)
        {
            _client = client;
            _inner = (IStructuredTextInput)client;
            Document = new BlockDocument(_inner.Document);
        }

        public override Visual TextViewVisual => _client.TextViewVisual;
        public override bool SupportsPreedit => true;
        public override bool SupportsSurroundingText => true;
        public override string SurroundingText => _client.SurroundingText;
        public override Rect CursorRectangle => _client.CursorRectangle;
        public override TextSelection Selection { get => _client.Selection; set => _client.Selection = value; }

        public ITextPointer CaretPosition => _inner.CaretPosition;
        public ITextRange? CompositionRange { get => _inner.CompositionRange; set => _inner.CompositionRange = value; }
        public bool IsReadOnly => _inner.IsReadOnly;
        public IReadOnlyList<TextInputDecoration> InputDecorations => _inner.InputDecorations;
        public void ReplaceText(ITextRange range, string text) => _inner.ReplaceText(range, text);
        public void SetCompositionText(string? text, int cursorOffset) => _inner.SetCompositionText(text, cursorOffset);
        public void CommitComposition(string? text) => _inner.CommitComposition(text);
        public Rect GetFirstRectForRange(ITextRange range) => _inner.GetFirstRectForRange(range);
        public Rect GetCaretRect(ITextPointer position) => _inner.GetCaretRect(position);
        public ITextPointer? GetPositionFromPoint(Point point, ITextRange range) => _inner.GetPositionFromPoint(point, range);
        public ITextRange? GetCharacterRangeAtPoint(Point point) => _inner.GetCharacterRangeAtPoint(point);
        public void SetInputDecorations(IReadOnlyList<TextInputDecoration> decorations) => _inner.SetInputDecorations(decorations);
        public ITextDocument Document { get; }
        public TextSelectionRange GetSelection() => _inner.GetSelection();
        public void SetSelection(TextSelectionRange selection) => _inner.SetSelection(selection);
        public ITextRange GetCaret() => _inner.GetCaret();
        public ITextRange GetLine(ITextPointer position) => _inner.GetLine(position);
        public ITextPointer MoveByLine(ITextPointer origin, int count) => _inner.MoveByLine(origin, count);
        public Rect[] GetBoundingRectangles(ITextRange range) => _inner.GetBoundingRectangles(range);
        public ITextPointer? GetPositionFromPoint(Point point) => _inner.GetPositionFromPoint(point);
        public ITextRange? GetVisibleRange() => _inner.GetVisibleRange();
        public void ScrollIntoView(ITextRange range) => _inner.ScrollIntoView(range);

        public new event EventHandler? SelectionChanged
        {
            add => _inner.SelectionChanged += value;
            remove => _inner.SelectionChanged -= value;
        }

        public event EventHandler? CompositionChanged
        {
            add => _inner.CompositionChanged += value;
            remove => _inner.CompositionChanged -= value;
        }

        public event EventHandler? IsReadOnlyChanged { add { } remove { } }
        public event EventHandler? InputDecorationsChanged { add { } remove { } }
    }

    private sealed class BlockDocument : ITextDocument
    {
        private readonly ITextDocument _inner;

        public BlockDocument(ITextDocument inner) => _inner = inner;

        public ITextPointer DocumentStart => _inner.DocumentStart;
        public ITextPointer DocumentEnd => _inner.DocumentEnd;
        public ITextRange DocumentRange => _inner.DocumentRange;
        public long DocumentVersion => _inner.DocumentVersion;
        public ITextPointer GetPosition(ITextPointer origin, TextUnit unit, int count) => _inner.GetPosition(origin, unit, count);
        public ITextPointer WithGravity(ITextPointer position, LogicalDirection gravity) => _inner.WithGravity(position, gravity);
        public ITextRange GetRangeEnclosing(ITextPointer position, TextUnit unit) => _inner.GetRangeEnclosing(position, unit);
        public ITextRange GetRange(ITextPointer a, ITextPointer b) => _inner.GetRange(a, b);
        public string GetText(ITextRange range) => _inner.GetText(range);
        public ITrackedTextRange TrackRange(ITextRange range) => _inner.TrackRange(range);
        public ILinearTextScope GetLinearScope(ITextPointer position) => new BlockScope(_inner.GetLinearScope(position), position);

        public event EventHandler<TextChange>? TextChanged
        {
            add => _inner.TextChanged += value;
            remove => _inner.TextChanged -= value;
        }
    }

    private sealed class BlockScope : ILinearTextScope
    {
        private readonly ILinearTextScope _document;
        private readonly int _start;

        public BlockScope(ILinearTextScope document, ITextPointer position)
        {
            _document = document;
            var text = document.GetText(0, document.Length);
            var offset = document.GetOffset(position);
            _start = offset == 0 ? 0 : text.LastIndexOf('\n', offset - 1) + 1;
            var end = text.IndexOf('\n', offset);
            Length = (end < 0 ? text.Length : end) - _start;
            document.TextChanged += OnTextChanged;
        }

        public int Length { get; private set; }
        public bool IsValid { get; private set; } = true;
        public ITextRange Range => _document.GetRange(_start, Length);
        public event EventHandler<LinearTextChange>? TextChanged;
        public event EventHandler? Invalidated;
        public int GetOffset(ITextPointer position) => _document.GetOffset(position) - _start;

        public ITextPointer GetPosition(int offset, LogicalDirection gravity) =>
            _document.GetPosition(_start + Math.Clamp(offset, 0, Length), gravity);

        public ITextRange GetRange(int start, int length)
        {
            start = Math.Clamp(start, 0, Length);
            return _document.GetRange(_start + start, Math.Clamp(length, 0, Length - start));
        }

        public string GetText(int start, int length)
        {
            start = Math.Clamp(start, 0, Length);
            return _document.GetText(_start + start, Math.Clamp(length, 0, Length - start));
        }

        private void OnTextChanged(object? sender, LinearTextChange change)
        {
            if (!IsValid)
            {
                return;
            }

            if (change.Start < _start || change.Start + change.OldLength > _start + Length ||
                _document.GetText(change.Start, change.NewLength).IndexOfAny(['\r', '\n']) >= 0)
            {
                IsValid = false;
                Invalidated?.Invoke(this, EventArgs.Empty);
                return;
            }

            Length += change.NewLength - change.OldLength;
            TextChanged?.Invoke(this, new LinearTextChange(change.Start - _start, change.OldLength, change.NewLength));
        }
    }
}
