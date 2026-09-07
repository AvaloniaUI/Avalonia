using System;
using System.Globalization;
using Avalonia.Input.TextInput;
using Avalonia.Media.TextFormatting;

namespace Avalonia.iOS;

/// <summary>What a <see cref="StructuredResponderSession"/> needs from the UIKit responder.</summary>
internal interface IStructuredResponderHost
{
    /// <summary>Tells UIKit that the text changed without it.</summary>
    void NotifyTextChanged();

    /// <summary>Tells UIKit that the selection or the marked text changed without it.</summary>
    void NotifySelectionChanged();

    /// <summary>Delivers text to the focused control as a keyboard does.</summary>
    void TypeText(string text);
}

/// <summary>
/// Answers UIKit's text input protocol from a structured client. It has no UIKit types, so it can be tested
/// without a device.
/// </summary>
/// <remarks>
/// The document UIKit sees is the linear scope around the selection: its ends are the beginning and end of
/// the document, and UIKit's offset arithmetic counts code units inside it. When the selection leaves the
/// scope, or the scope dissolves, UIKit is told the whole text changed; a composition keeps its scope until
/// it ends.
/// </remarks>
internal sealed class StructuredResponderSession
{
    private const char MaskCharacter = '\u2022';

    private readonly IStructuredTextInput _client;
    private readonly IStructuredResponderHost _host;
    private ILinearTextScope? _scope;
    private bool _scopeStale;

    // Depth of the UIKit calls that edit the document. UIKit knows about its own edits, so the change
    // notifications they cause are not reported back to it.
    private int _editDepth;

    private bool _isAffinityBackward;

    // Whether the client was seen to put the current composition into its text.
    private bool _composesInDocument;

    // The marked text of a client that cannot hold uncommitted text: it was typed, and is replaced by typing
    // again.
    private ITrackedTextRange? _typedRange;
    private string _typedText = string.Empty;

    public StructuredResponderSession(IStructuredTextInput client, IStructuredResponderHost host)
    {
        _client = client;
        _host = host;
    }

    /// <summary>The part of the document UIKit sees.</summary>
    public ITextRange Document => Scope().Range;

    /// <summary>The text being composed, or null.</summary>
    public ITextRange? MarkedRange => _typedRange ?? _client.CompositionRange;

    public ITextRange SelectedRange
    {
        get
        {
            var selection = _client.GetSelection();
            return _client.Document.GetRange(selection.Start, selection.End);
        }
    }

    /// <summary>
    /// Whether the selection extends backward. A value set for a caret applies to the next selection UIKit
    /// makes.
    /// </summary>
    public bool IsAffinityBackward
    {
        get => _client.GetSelection() is { IsEmpty: false } selection ? selection.IsReversed : _isAffinityBackward;
        set => _isAffinityBackward = value;
    }

    /// <summary>Starts reporting the client's changes to UIKit.</summary>
    public void Attach()
    {
        _client.Document.TextChanged += OnTextChanged;
        _client.SelectionChanged += OnSelectionChanged;
        _client.CompositionChanged += OnSelectionChanged;
    }

    public void Detach()
    {
        _client.Document.TextChanged -= OnTextChanged;
        _client.SelectionChanged -= OnSelectionChanged;
        _client.CompositionChanged -= OnSelectionChanged;
        DropTypedText();
        DetachScope();
    }

    /// <summary>
    /// Starts an edit UIKit makes itself, whose changes are not reported back; <see cref="EndEdit"/> ends it.
    /// </summary>
    public void BeginEdit() => _editDepth++;

    public void EndEdit() => _editDepth--;

    public void InsertText(string text)
    {
        using var _ = new Edit(this);

        if (_typedRange is { } typed)
        {
            if (text == _typedText)
            {
                SetCaret(Offset(typed.End));
            }
            else
            {
                RetypeText(text);
            }

            DropTypedText();
        }
        else if (_client.CompositionRange is not null)
        {
            // Text typed while marked text is showing is the commit of that composition: it replaces the
            // composition, not the selection inside it.
            _client.CommitComposition(text);
        }
        else
        {
            _host.TypeText(text);
        }
    }

    public void ReplaceText(ITextRange range, string text)
    {
        using var _ = new Edit(this);

        if (MarkedRange is { } marked && !(IsSameRange(marked, range) && _typedRange is null))
        {
            EndComposition();
        }

        if (text.Length == 0)
        {
            _client.ReplaceText(range, text);
            return;
        }

        // Text for a range is committed as a composition over it, so the control sees it as text input and can
        // change or reject it, as it does with typed text.
        if (_client.CompositionRange is null)
        {
            _client.CompositionRange = range;
        }

        _client.CommitComposition(text);
    }

    /// <param name="text">The marked text, which replaces the current one or the selection.</param>
    /// <param name="selectionStart">The selection in the marked text, or null for a caret behind it.</param>
    /// <param name="selectionLength">The length of the clause being converted, or 0.</param>
    public void SetMarkedText(string? text, long? selectionStart, long selectionLength)
    {
        using var _ = new Edit(this);

        if (string.IsNullOrEmpty(text))
        {
            // UIKit marks an empty string when the user deleted the whole composition, so its text goes
            // rather than coming back as the text it replaced.
            if (_typedRange is not null)
            {
                RetypeText(string.Empty);
            }
            else if (_client.CompositionRange is not null)
            {
                _client.CommitComposition(string.Empty);
            }

            return;
        }

        var caret = (int)Math.Clamp(selectionStart ?? text.Length, 0, text.Length);

        if (_typedRange is not null)
        {
            RetypeText(text);
        }
        else
        {
            if (_client.CompositionRange is null)
            {
                _composesInDocument = false;
            }

            var version = _client.Document.DocumentVersion;
            _client.SetCompositionText(text, caret);

            // Without a composition the client turned the edit down.
            if (_client.CompositionRange is not { } composition)
            {
                return;
            }

            _composesInDocument |= _client.Document.DocumentVersion != version;

            if (_composesInDocument || _client.Document.GetText(composition) == text)
            {
                SelectClause(composition, caret, selectionStart is null ? 0 : selectionLength);
                return;
            }

            // The client draws the composition over its text, as a box with a mask does. UIKit reads the marked
            // text back and would not find it, so the text is typed instead.
            var (start, end) = (Offset(composition.Start), Offset(composition.End));
            _client.SetCompositionText(null, 0);
            TypeText(start, end, text, start, text);
        }

        if (caret < text.Length && _typedRange is { } typed)
        {
            SetCaret(Math.Min(Offset(typed.Start) + caret, Offset(typed.End)));
        }
    }

    public void UnmarkText()
    {
        using var _ = new Edit(this);
        EndComposition();
    }

    /// <summary>
    /// Commits the marked text as it stands, before a key that acts on the text reaches the control. The
    /// control leaves keys to the input method while it composes and takes typed text for the result. UIKit
    /// did not ask for it, so it is told.
    /// </summary>
    public void FinishComposition()
    {
        if (_typedRange is not null)
        {
            DropTypedText();
            _host.NotifySelectionChanged();
        }
        else if (_client.CompositionRange is not null)
        {
            EndComposition();
        }
    }

    /// <summary>
    /// The text of a range. A secure field answers with mask characters of the same length, so the tokenizer
    /// and dictation see consistent offsets but never the text.
    /// </summary>
    public string GetText(ITextRange range, bool isSecure)
    {
        var text = _client.Document.GetText(range);
        return isSecure ? new string(MaskCharacter, text.Length) : text;
    }

    public void SelectRange(ITextRange? range)
    {
        using var _ = new Edit(this);

        if (range is null)
        {
            var caret = _client.GetSelection().Active;
            _client.SetSelection(new TextSelectionRange(caret, caret));
            return;
        }

        // UIKit keeps the direction a selection extends in as the selection affinity.
        _client.SetSelection(_isAffinityBackward
            ? new TextSelectionRange(range.End, range.Start)
            : new TextSelectionRange(range.Start, range.End));
    }

    public ITextRange GetRange(ITextPointer a, ITextPointer b) =>
        a.CompareTo(b) <= 0 ? _client.Document.GetRange(a, b) : _client.Document.GetRange(b, a);

    /// <summary>The position a number of code units away, or null outside the document.</summary>
    public ITextPointer? GetPosition(ITextPointer from, long offset)
    {
        var scope = Scope();
        var target = Offset(from) + offset;

        if (target < 0 || target > scope.Length)
        {
            return null;
        }

        // An offset inside a surrogate pair moves on in the direction of the step; snapping back to where the
        // step began would stop a caller that walks unit by unit.
        var position = scope.GetPosition((int)target,
            offset < 0 ? LogicalDirection.Backward : LogicalDirection.Forward);

        return _client.Document.WithGravity(position, LogicalDirection.Forward);
    }

    /// <summary>The position a number of characters away, or null outside the document.</summary>
    public ITextPointer? MoveByCharacters(ITextPointer from, long count) => InDocument(
        _client.Document.GetPosition(from, TextUnit.Character, (int)Math.Clamp(count, -int.MaxValue, int.MaxValue)));

    /// <summary>
    /// The position a number of lines below, or above when negative, or null outside the document.
    /// </summary>
    public ITextPointer? MoveByLines(ITextPointer from, long count)
    {
        // Vertical movement keeps the caret's horizontal position, so it hit-tests a point lines above or
        // below instead of stepping by line units, which would land on a line start.
        var caret = _client.GetCaretRect(from);
        var y = caret.Center.Y + count * Math.Max(1, caret.Height);

        return _client.GetPositionFromPoint(new Point(caret.X, y)) is { } hit ? InDocument(hit) : null;
    }

    /// <summary>The number of code units between two positions of the document.</summary>
    public int GetOffset(ITextPointer from, ITextPointer to) => Offset(to) - Offset(from);

    /// <summary>The character under a point, or null when there is none.</summary>
    public ITextRange? GetCharacterRangeAtPoint(Point point)
    {
        // The client answers with the nearest character, but the view covers the whole window.
        return _client.GetCharacterRangeAtPoint(point) is { } character &&
            _client.GetFirstRectForRange(character).Contains(point) ? character : null;
    }

    private void OnTextChanged(object? sender, TextChange change)
    {
        if (_editDepth > 0)
        {
            return;
        }

        RescopeIfNeeded();
        _host.NotifyTextChanged();
    }

    private void OnSelectionChanged(object? sender, EventArgs e)
    {
        // A new scope means new text to UIKit, even when UIKit moved the selection itself.
        if (RescopeIfNeeded())
        {
            _host.NotifyTextChanged();
        }

        if (_editDepth == 0)
        {
            // The direction UIKit asked for belonged to the selection it made.
            _isAffinityBackward = false;
            _host.NotifySelectionChanged();
        }
    }

    private ILinearTextScope Scope()
    {
        if (_scope is null || _scopeStale || !_scope.IsValid)
        {
            AttachScope();
        }

        return _scope!;
    }

    private void AttachScope()
    {
        DetachScope();
        _scope = _client.Document.GetLinearScope(_client.GetSelection().Active);
        _scope.Invalidated += OnScopeInvalidated;
    }

    private void DetachScope()
    {
        if (_scope is not null)
        {
            _scope.Invalidated -= OnScopeInvalidated;
            _scope = null;
        }

        _scopeStale = false;
    }

    private void OnScopeInvalidated(object? sender, EventArgs e) => _scopeStale = true;

    // Moves to the scope that holds the selection when it left the current one. Returns true when the scope
    // changed, which to UIKit is a replacement of the whole text.
    private bool RescopeIfNeeded()
    {
        if (_scope is { IsValid: true } scope && !_scopeStale)
        {
            if (MarkedRange is not null)
            {
                return false;
            }

            var active = _client.GetSelection().Active;
            if (active.CompareTo(scope.Range.Start) >= 0 && active.CompareTo(scope.Range.End) <= 0)
            {
                return false;
            }
        }

        // Without a scope UIKit has not asked for the document yet, so there is nothing to replace.
        var isReplaced = _scope is not null;
        AttachScope();
        return isReplaced;
    }

    private readonly struct Edit : IDisposable
    {
        private readonly StructuredResponderSession _session;

        public Edit(StructuredResponderSession session)
        {
            _session = session;
            session.BeginEdit();
        }

        public void Dispose() => _session.EndEdit();
    }

    // Commits the marked text as it stands.
    private void EndComposition()
    {
        if (_typedRange is not null)
        {
            DropTypedText();
            return;
        }

        // The clause being converted is selected. Left selected, the next typed character would replace it.
        if (_client.CompositionRange is { IsEmpty: false } composition && !_client.GetSelection().IsEmpty)
        {
            _client.SetSelection(new TextSelectionRange(composition.End, composition.End));
        }

        _client.CommitComposition(null);
    }

    // A non-empty selection inside the marked text is the clause being converted. The document can hold less
    // than the marked text, and what follows the composition is not part of the clause.
    private void SelectClause(ITextRange composition, int start, long length)
    {
        var compositionStart = Offset(composition.Start);
        var available = Offset(composition.End) - compositionStart - start;

        if (length > 0 && available > 0)
        {
            var scope = Scope();
            start += compositionStart;
            _client.SetSelection(new TextSelectionRange(
                scope.GetPosition(start, LogicalDirection.Forward),
                scope.GetPosition(start + (int)Math.Min(length, available), LogicalDirection.Forward)));
        }
    }

    // Replaces the typed marked text, typing only what is new when the text continues it.
    private void RetypeText(string text)
    {
        var (start, end) = (Offset(_typedRange!.Start), Offset(_typedRange.End));

        if (text.StartsWith(_typedText, StringComparison.Ordinal))
        {
            TypeText(end, end, text.Substring(_typedText.Length), start, text);
        }
        else
        {
            TypeText(start, end, text, start, text);
        }
    }

    // Replaces [start, end) with text, one character at a time as a keyboard delivers it, because a mask
    // decides about each. What is then between markedStart and the caret is the marked text.
    private void TypeText(int start, int end, string text, int markedStart, string markedText)
    {
        DropTypedText();

        if (start < end)
        {
            _client.ReplaceText(Scope().GetRange(start, end - start), string.Empty);
        }

        SetCaret(start);

        var characters = StringInfo.GetTextElementEnumerator(text);
        while (characters.MoveNext())
        {
            _client.CommitComposition(characters.GetTextElement());
        }

        var caret = Offset(_client.GetSelection().Active);
        if (caret > markedStart)
        {
            _typedRange = _client.Document.TrackRange(Scope().GetRange(markedStart, caret - markedStart));
            _typedText = markedText;
        }
    }

    // The text stays, committed as it was typed.
    private void DropTypedText()
    {
        _typedRange?.Dispose();
        _typedRange = null;
        _typedText = string.Empty;
    }

    private void SetCaret(int offset)
    {
        var caret = Scope().GetPosition(offset, LogicalDirection.Forward);
        _client.SetSelection(new TextSelectionRange(caret, caret));
    }

    private ITextPointer? InDocument(ITextPointer position)
    {
        var document = Scope().Range;
        return position.CompareTo(document.Start) < 0 || position.CompareTo(document.End) > 0 ? null : position;
    }

    private int Offset(ITextPointer position)
    {
        var scope = Scope();

        if (position.CompareTo(scope.Range.Start) <= 0)
        {
            return 0;
        }

        return position.CompareTo(scope.Range.End) >= 0 ? scope.Length : scope.GetOffset(position);
    }

    private static bool IsSameRange(ITextRange a, ITextRange b) =>
        a.Start.CompareTo(b.Start) == 0 && a.End.CompareTo(b.End) == 0;
}
