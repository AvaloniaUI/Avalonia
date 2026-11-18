using System;
using System.Globalization;
using Avalonia.Input.TextInput;
using Avalonia.Media.TextFormatting;

namespace Avalonia.Android.Platform.Input
{
    /// <summary>What a <see cref="StructuredInputSession"/> tells the input method.</summary>
    internal interface IStructuredInputHost
    {
        /// <summary>Restarts input, so the IME asks for a new connection and re-reads the field.</summary>
        void RestartInput();

        /// <summary>
        /// Reports the selection and the composing region, which is (-1, -1) when nothing is composed.
        /// </summary>
        void UpdateSelection(int anchor, int active, int compositionStart, int compositionEnd);

        void UpdateExtractedText(in StructuredExtract extract);
    }

    /// <summary>
    /// Text extracted for the IME. A partial extract replaces [PartialStart, PartialEnd) of the text the IME
    /// has; both are -1 when the extract is the whole text from StartOffset on.
    /// </summary>
    internal readonly record struct StructuredExtract(string Text, int StartOffset, int PartialStart, int PartialEnd,
        int SelectionStart, int SelectionEnd);

    /// <summary>
    /// Applies the operations of an Android input connection to a structured client. It has no Android
    /// types, so it can be tested without a device.
    /// </summary>
    /// <remarks>
    /// The editable text the IME sees is the linear scope around the selection, so every offset is an offset
    /// inside that scope. When the selection leaves the scope, or the scope dissolves, input restarts and a
    /// new session serves the scope the selection is in now; a composition pins the scope until it ends.
    /// Any edit can run application code that moves the focus or resets the input method. That detaches the
    /// session, and everything it still does afterwards has no effect.
    /// </remarks>
    internal sealed class StructuredInputSession
    {
        private const char MaskCharacter = '\u2022';

        private readonly TextInputMethodClient _client;
        private readonly IStructuredTextInput _structured;
        private readonly IStructuredInputHost _host;
        private ILinearTextScope _scope;
        private bool _scopeStale;
        private bool _detached;
        private int _batchLevel;

        // Set by a change inside a batch: the state is reported once when the outermost batch ends.
        private bool _statePending;

        // Set when a batch went on in another scope than the one the IME knows.
        private bool _restartPending;

        // Whether the client's composition is existing text the IME only marked, not text it composed.
        private bool _compositionIsRegion;

        // Whether the client was seen to put the current composition into its text.
        private bool _composesInDocument;

        // The composition of a client that cannot hold uncommitted text: it was typed, and is replaced by
        // typing again.
        private ITrackedTextRange? _typedRange;
        private string _typedText = string.Empty;

        // The changes since the IME's extract base, merged into one region: it starts at _changeStart,
        // covered _changeOldLength code units in the base and covers _changeNewLength now. A partial
        // extract of that region carries the final text with the final selection.
        private bool _hasExtractBase;
        private bool _hasPendingChange;
        private int _changeStart;
        private int _changeOldLength;
        private int _changeNewLength;

        // HintMaxChars from the monitoring request (0 = the IME wants the whole scope). When > 0 the IME
        // asked for a bounded view, so extracts are windowed around the selection and re-sent whole.
        private int _extractHintChars;

        // Partial extract updates cost the size of the edit, not of the scope. False sends the whole extract
        // on every change, for an IME that mishandles partial updates.
        internal static bool UseDiffExtractedText = true;

        /// <param name="client">The focused client, which implements <see cref="IStructuredTextInput"/>.</param>
        /// <param name="host">Receives the state for the IME.</param>
        public StructuredInputSession(TextInputMethodClient client, IStructuredInputHost host)
        {
            _client = client;
            _structured = (IStructuredTextInput)client;
            _host = host;
            _scope = _structured.Document.GetLinearScope(_structured.GetSelection().Active);
            ListenToScope();

            // SelectionChanged is not among them: it describes the text without the composition, so it is
            // silent while the client composes.
            _client.SurroundingTextChanged += OnClientChanged;
            _structured.SelectionChanged += OnClientChanged;
            _structured.CompositionChanged += OnClientChanged;
        }

        /// <summary>
        /// Whether the field is a password or other sensitive input. Text reads then answer with mask
        /// characters of the same length, so the IME keeps consistent offsets without the field's text
        /// leaving the control.
        /// </summary>
        public bool IsSecure { get; set; }

        public bool IsInBatchEdit => _batchLevel > 0;

        /// <summary>Whether the IME asked to be sent the text as it changes.</summary>
        public bool IsInMonitorMode { get; private set; }

        /// <summary>The selection inside the scope, for the editor info the connection is created with.</summary>
        public (int Anchor, int Active) InitialSelection => SelectionOffsets();

        private bool IsComposing => !_detached && (_typedRange is not null || _structured.CompositionRange is not null);

        /// <summary>
        /// Stops serving the client: the connection was closed or replaced, so the session neither touches
        /// the document nor reports to the IME again.
        /// </summary>
        public void Detach()
        {
            if (_detached)
            {
                return;
            }

            _detached = true;
            DropTypedComposition();
            StopListeningToScope();
            _client.SurroundingTextChanged -= OnClientChanged;
            _structured.SelectionChanged -= OnClientChanged;
            _structured.CompositionChanged -= OnClientChanged;
        }

        public void BeginBatchEdit() => _batchLevel++;

        public void EndBatchEdit()
        {
            _batchLevel = Math.Max(0, _batchLevel - 1);

            if (!IsInBatchEdit && _statePending)
            {
                UpdateState();
            }
        }

        /// <summary>
        /// Starts the delivery of a key event to the control; <see cref="EndBatchEdit"/> ends it.
        /// </summary>
        /// <param name="endsComposition">
        /// Whether the key acts on the text. The control leaves keys to the IME while it composes and takes
        /// typed text for the result, so the composition is committed as it stands first.
        /// </param>
        public void BeginKey(bool endsComposition)
        {
            BeginBatchEdit();

            if (endsComposition && IsComposing)
            {
                FinishComposingText();
            }
        }

        /// <summary>Reports the state to the IME, or notes that the current batch has to when it ends.</summary>
        public void UpdateState()
        {
            if (_detached)
            {
                return;
            }

            if (IsInBatchEdit)
            {
                _statePending = true;
                return;
            }

            _statePending = false;

            if (_restartPending || NeedsRescope())
            {
                // The new connection reports the new scope; offsets of this one mean nothing there.
                Detach();
                _host.RestartInput();
                return;
            }

            if (IsInMonitorMode)
            {
                FlushExtractedText();
            }

            var (anchor, active) = SelectionOffsets();
            var (compositionStart, compositionEnd) = CompositionOffsets();

            _host.UpdateSelection(anchor, active, compositionStart, compositionEnd);
        }

        public void SetComposingRegion(int start, int end)
        {
            using var _ = BeginEdit();

            // After a change of scope inside a batch the IME's offsets still count in the old one.
            if (_detached || _restartPending)
            {
                return;
            }

            start = Math.Clamp(start, 0, _scope.Length);
            end = Math.Clamp(end, 0, _scope.Length);
            (start, end) = (Math.Min(start, end), Math.Max(start, end));

            // Marking the composition again must not turn it into committed text.
            if (start < end && (start, end) == CompositionOffsets())
            {
                return;
            }

            DropTypedComposition();

            // An empty region ends the composition and keeps its text, as finishComposingText does.
            _compositionIsRegion = start < end;
            _structured.CompositionRange = start < end ? ScopeRange(start, end) : null;
        }

        public void SetComposingText(string text, int newCursorPosition)
        {
            using var _ = BeginEdit();

            if (_detached)
            {
                return;
            }

            // newCursorPosition counts from the end of the text when positive (1 = just after it) and from
            // its start otherwise, and may point outside the composition.
            var cursor = newCursorPosition > 0 ? (long)text.Length + newCursorPosition - 1 : newCursorPosition;

            if (text.Length == 0)
            {
                DeleteComposition(cursor);
                return;
            }

            if (_typedRange is null)
            {
                if (_structured.CompositionRange is null || _compositionIsRegion)
                {
                    _composesInDocument = false;
                }

                _compositionIsRegion = false;
                var version = _structured.Document.DocumentVersion;
                _structured.SetCompositionText(text, (int)Math.Clamp(cursor, 0, text.Length));

                // Without a composition the client turned the edit down.
                if (_detached || _structured.CompositionRange is not { } composition)
                {
                    return;
                }

                _composesInDocument |= _structured.Document.DocumentVersion != version;

                if (_composesInDocument || _structured.Document.GetText(composition) == text)
                {
                    if (cursor < 0 || cursor > text.Length)
                    {
                        SetCaretAround(Offset(composition.Start), Offset(composition.End), cursor, text.Length);
                    }

                    return;
                }

                // The client draws the composition over its text, as a box with a mask does. The IME reads the
                // text back and would not find what it composed, so the text is typed instead.
                var (start, end) = (Offset(composition.Start), Offset(composition.End));
                _structured.SetCompositionText(null, 0);

                if (_detached)
                {
                    return;
                }

                TypeText(start, end, text);
            }
            else
            {
                RetypeComposition(text);
            }

            if (!_detached && cursor != text.Length && _typedRange is { } typed)
            {
                SetCaretAround(Offset(typed.Start), Offset(typed.End), cursor, text.Length);
            }
        }

        public void CommitText(string text, int newCursorPosition)
        {
            using var _ = BeginEdit();

            if (_detached)
            {
                return;
            }

            int start;

            if (_typedRange is { } typed)
            {
                start = Offset(typed.Start);

                if (text == _typedText)
                {
                    SetCaret(Offset(typed.End));
                }
                else
                {
                    RetypeComposition(text);
                }

                DropTypedComposition();
            }
            else
            {
                start = Offset(_structured.CompositionRange?.Start ?? _structured.GetSelection().Start);

                // One change: the commit replaces the composition, or the selection when none is active.
                _structured.CommitComposition(text);
            }

            // When the text split the scope, the caret already is where the text continues.
            if (_detached || newCursorPosition == 1 || _structured.IsReadOnly || NeedsRescope())
            {
                return;
            }

            SetCaret(newCursorPosition > 0
                ? (long)SelectionOffsets().Active + newCursorPosition - 1
                : (long)start + newCursorPosition);
        }

        public void FinishComposingText()
        {
            using var _ = BeginEdit();

            if (_detached)
            {
                return;
            }

            if (_typedRange is not null)
            {
                DropTypedComposition();
                return;
            }

            _structured.CommitComposition(null);
        }

        public void SetSelection(int start, int end)
        {
            using var _ = BeginEdit();

            // Out-of-range requests are ignored, as an Android text view ignores them. So are offsets the IME
            // computed for the scope it was in before the batch left it.
            if (_detached || _restartPending || start < 0 || end < 0 || start > _scope.Length || end > _scope.Length)
            {
                return;
            }

            // start is the anchor and end the active end, so a backward selection stays backward.
            SelectOffsets(start, end);
        }

        /// <summary>
        /// Deletes text before and after the selection and the composition, which both survive.
        /// </summary>
        /// <returns>False when a length is negative.</returns>
        public bool DeleteSurroundingText(int beforeLength, int afterLength, bool inCodePoints)
        {
            if (beforeLength < 0 || afterLength < 0)
            {
                return false;
            }

            using var _ = BeginEdit();

            if (_detached)
            {
                return true;
            }

            var (anchor, active) = SelectionOffsets();
            var (compositionStart, compositionEnd) = CompositionOffsets();
            var hasComposition = compositionStart >= 0;

            var start = Math.Min(anchor, active);
            var end = Math.Max(anchor, active);
            if (hasComposition)
            {
                start = Math.Min(start, compositionStart);
                end = Math.Max(end, compositionEnd);
            }

            var deleteStart = inCodePoints ? StepCodePointsBackward(start, beforeLength) : start - Math.Min(beforeLength, start);
            var deleteEnd = inCodePoints
                ? StepCodePointsForward(end, afterLength)
                : end + Math.Min(afterLength, _scope.Length - end);

            if (deleteStart == start && deleteEnd == end)
            {
                return true;
            }

            // Replacing text ends the client's composition and would leave the composed text behind as if it
            // had been committed. Cancelling it first and composing again afterwards keeps it uncommitted.
            var restoresComposition = hasComposition && _typedRange is null;
            string? composedText = null;
            var grown = 0;
            var (selectionAnchor, selectionActive) = (anchor, active);

            if (restoresComposition && !_compositionIsRegion)
            {
                composedText = _scope.GetText(compositionStart, compositionEnd - compositionStart);
                var length = _scope.Length;
                _structured.SetCompositionText(null, 0);

                if (_detached || NeedsRescope())
                {
                    return true;
                }

                grown = _scope.Length - length;
                (selectionAnchor, selectionActive) = SelectionOffsets();
            }

            // The text after goes first, so the offsets before it still hold for the second deletion.
            if (deleteEnd > end)
            {
                _structured.ReplaceText(ScopeRange(end + grown, deleteEnd + grown), string.Empty);

                if (_detached || NeedsRescope())
                {
                    return true;
                }
            }

            var shift = start - deleteStart;
            if (shift > 0)
            {
                _structured.ReplaceText(ScopeRange(deleteStart, start), string.Empty);

                if (_detached || NeedsRescope())
                {
                    return true;
                }
            }

            if (restoresComposition)
            {
                // Cancelling the composition later brings this selection back.
                SelectOffsets(selectionAnchor - shift, selectionActive - shift);
                _structured.CompositionRange =
                    ScopeRange(compositionStart - shift, compositionEnd + grown - shift);

                if (!_detached && composedText is not null)
                {
                    _structured.SetCompositionText(composedText,
                        Math.Clamp(active - compositionStart, 0, composedText.Length));
                }

                if (_detached)
                {
                    return true;
                }
            }

            SelectOffsets(anchor - shift, active - shift);
            return true;
        }

        /// <param name="hintMaxChars">The most text the IME wants, or 0 for all of it.</param>
        /// <param name="monitor">Whether the IME wants updates of this text from now on.</param>
        public StructuredExtract GetExtractedText(int hintMaxChars, bool monitor)
        {
            FollowSelection();

            hintMaxChars = Math.Max(0, hintMaxChars);
            var extract = CreateExtract(hintMaxChars);

            // A one-off read leaves an established monitoring session in place. A monitoring pull is the
            // IME's new base: changes before it are already in it.
            if (monitor)
            {
                IsInMonitorMode = true;
                _extractHintChars = hintMaxChars;
                _hasExtractBase = true;
                _hasPendingChange = false;
            }

            return extract;
        }

        /// <summary>
        /// The text before the caret that decides about capitalization, or null when the field does not
        /// disclose it.
        /// </summary>
        public string? GetTextForCapsMode()
        {
            FollowSelection();

            if (IsSecure || _detached)
            {
                return null;
            }

            // Caps mode looks back only to the start of the current sentence, a caps-reset point, so the
            // sentence before the caret answers as the whole text would. Backward gravity keeps the
            // terminator of the previous sentence in the slice when the caret sits on a boundary.
            var caretPosition = _structured.GetSelection().Start;
            var caret = Offset(caretPosition);
            var sentence = _structured.Document.GetRangeEnclosing(
                _structured.Document.WithGravity(caretPosition, LogicalDirection.Backward), TextUnit.Sentence);
            var from = Math.Min(Offset(sentence.Start), caret);

            return _scope.GetText(from, caret - from);
        }

        /// <summary>
        /// The selected text, or null when nothing is selected: some keyboards key their word recapture off
        /// a null result.
        /// </summary>
        public string? GetSelectedText()
        {
            FollowSelection();

            var (anchor, active) = SelectionOffsets();
            return anchor == active ? null : ReadText(Math.Min(anchor, active), Math.Abs(active - anchor));
        }

        public string GetTextAfterCursor(int length)
        {
            FollowSelection();

            var (anchor, active) = SelectionOffsets();
            var end = Math.Max(anchor, active);

            // length may be int.MaxValue, so it is clamped by subtraction rather than added to the offset.
            return ReadText(end, _detached ? 0 : Math.Clamp(length, 0, _scope.Length - end));
        }

        public string GetTextBeforeCursor(int length)
        {
            FollowSelection();

            var (anchor, active) = SelectionOffsets();
            var start = Math.Min(anchor, active);
            length = Math.Clamp(length, 0, start);

            return ReadText(start - length, length);
        }

        private void ListenToScope()
        {
            _scope.TextChanged += OnScopeTextChanged;
            _scope.Invalidated += OnScopeInvalidated;
        }

        private void StopListeningToScope()
        {
            _scope.TextChanged -= OnScopeTextChanged;
            _scope.Invalidated -= OnScopeInvalidated;
        }

        private void OnScopeInvalidated(object? sender, EventArgs e) => _scopeStale = true;

        private void OnClientChanged(object? sender, EventArgs e) => UpdateState();

        private void OnScopeTextChanged(object? sender, LinearTextChange change)
        {
            if (!IsInMonitorMode || !_hasExtractBase)
            {
                return;
            }

            if (!_hasPendingChange)
            {
                _hasPendingChange = true;
                _changeStart = change.Start;
                _changeOldLength = change.OldLength;
                _changeNewLength = change.NewLength;
                return;
            }

            // Union of the merged region and this change, in the coordinates before this change. Inside the
            // merged region the base had _changeOldLength units where there are _changeNewLength now;
            // outside it the two coordinates differ only by a shift.
            var start = Math.Min(_changeStart, change.Start);
            var end = Math.Max(_changeStart + _changeNewLength, change.Start + change.OldLength);
            var length = end - start;

            _changeOldLength = length - _changeNewLength + _changeOldLength;
            _changeNewLength = length - change.OldLength + change.NewLength;
            _changeStart = start;
        }

        private bool NeedsRescope()
        {
            if (_scopeStale || !_scope.IsValid)
            {
                return true;
            }

            // A composition never spans two scopes, so it keeps the current one until it ends.
            if (IsComposing)
            {
                return false;
            }

            var active = _structured.GetSelection().Active;
            return active.CompareTo(_scope.Range.Start) < 0 || active.CompareTo(_scope.Range.End) > 0;
        }

        // Moves on to the scope of the selection when an earlier operation of the batch left the current one.
        // The IME learns about it when the batch ends and input restarts.
        private void FollowSelection()
        {
            if (_detached || !NeedsRescope())
            {
                return;
            }

            StopListeningToScope();
            _scope = _structured.Document.GetLinearScope(_structured.GetSelection().Active);
            _scopeStale = false;
            _hasExtractBase = false;
            _hasPendingChange = false;
            _restartPending = true;
            _statePending = true;
            ListenToScope();
        }

        // Runs one IME operation as a batch, so the client's change notifications during the edit are held
        // and the IME learns the outcome once.
        private Edit BeginEdit()
        {
            BeginBatchEdit();
            FollowSelection();
            _statePending = true;
            return new Edit(this);
        }

        private readonly struct Edit : IDisposable
        {
            private readonly StructuredInputSession _session;

            public Edit(StructuredInputSession session) => _session = session;

            public void Dispose() => _session.EndBatchEdit();
        }

        // Empty composing text deletes the composition rather than restoring what it replaced.
        private void DeleteComposition(long cursor)
        {
            int start;

            if (_typedRange is { } typed)
            {
                start = Offset(typed.Start);
                RetypeComposition(string.Empty);
            }
            else
            {
                var selection = _structured.GetSelection();
                start = Offset(_structured.CompositionRange?.Start ?? selection.Start);

                if (_structured.CompositionRange is not null)
                {
                    _structured.CommitComposition(string.Empty);
                }
                else if (!selection.IsEmpty)
                {
                    _structured.ReplaceText(_structured.Document.GetRange(selection.Start, selection.End), string.Empty);
                }
            }

            if (!_detached && cursor != 0)
            {
                SetCaret(start + cursor);
            }
        }

        // Replaces the typed composition, typing only what is new when the text continues it.
        private void RetypeComposition(string text)
        {
            var (start, end) = (Offset(_typedRange!.Start), Offset(_typedRange.End));

            if (text.StartsWith(_typedText, StringComparison.Ordinal))
            {
                TypeText(end, end, text.Substring(_typedText.Length), start, text);
            }
            else
            {
                TypeText(start, end, text);
            }
        }

        private void TypeText(int start, int end, string text) => TypeText(start, end, text, start, text);

        // Replaces [start, end) with text, one character at a time as a keyboard delivers it, because a mask
        // decides about each. What is then between compositionStart and the caret is the composition.
        private void TypeText(int start, int end, string text, int compositionStart, string compositionText)
        {
            DropTypedComposition();

            if (start < end)
            {
                _structured.ReplaceText(ScopeRange(start, end), string.Empty);

                if (_detached)
                {
                    return;
                }
            }

            SetCaret(start);

            var characters = StringInfo.GetTextElementEnumerator(text);
            while (characters.MoveNext())
            {
                _structured.CommitComposition(characters.GetTextElement());

                if (_detached)
                {
                    return;
                }
            }

            var caret = SelectionOffsets().Active;
            if (caret > compositionStart)
            {
                _typedRange = _structured.Document.TrackRange(ScopeRange(compositionStart, caret));
                _typedText = compositionText;
            }
        }

        // The text stays, committed as it was typed.
        private void DropTypedComposition()
        {
            _typedRange?.Dispose();
            _typedRange = null;
            _typedText = string.Empty;
        }

        private void FlushExtractedText()
        {
            if (!_hasPendingChange)
            {
                return;
            }

            _hasPendingChange = false;

            if (_extractHintChars > 0 || !UseDiffExtractedText)
            {
                _host.UpdateExtractedText(CreateExtract(_extractHintChars));
                return;
            }

            var (anchor, active) = SelectionOffsets();

            _host.UpdateExtractedText(new StructuredExtract(ReadText(_changeStart, _changeNewLength), 0,
                _changeStart, _changeStart + _changeOldLength, anchor, active));
        }

        private StructuredExtract CreateExtract(int hintChars)
        {
            var (windowStart, windowEnd) = ComputeExtractWindow(hintChars);
            var (anchor, active) = SelectionOffsets();
            var length = windowEnd - windowStart;

            return new StructuredExtract(ReadText(windowStart, length), windowStart, -1, -1,
                Math.Clamp(anchor - windowStart, 0, length), Math.Clamp(active - windowStart, 0, length));
        }

        // The extract window: the whole scope when hintChars <= 0, otherwise at most hintChars units around
        // the selection that always contain the whole selection, so the IME keeps the caret.
        private (int Start, int End) ComputeExtractWindow(int hintChars)
        {
            if (_detached)
            {
                return (0, 0);
            }

            var length = _scope.Length;

            if (hintChars <= 0)
            {
                return (0, length);
            }

            var (anchor, active) = SelectionOffsets();
            var selectionStart = Math.Min(anchor, active);
            var selectionEnd = Math.Max(anchor, active);

            var start = Math.Max(0, selectionStart - hintChars / 2);
            var end = Math.Max(selectionEnd, start + Math.Min(hintChars, length - start));

            if (end - start < hintChars)
            {
                start = Math.Max(0, end - hintChars);
            }

            return (start, end);
        }

        // Scope text for the IME; a secure field answers with mask characters of the same length.
        private string ReadText(int start, int length)
        {
            if (_detached || length <= 0)
            {
                return string.Empty;
            }

            return IsSecure ? new string(MaskCharacter, length) : _scope.GetText(start, length);
        }

        // The offset of a position in the scope, clamped to the scope's ends.
        private int Offset(ITextPointer position)
        {
            if (position.CompareTo(_scope.Range.Start) <= 0)
            {
                return 0;
            }

            return position.CompareTo(_scope.Range.End) >= 0 ? _scope.Length : _scope.GetOffset(position);
        }

        private ITextRange ScopeRange(int start, int end)
        {
            var from = Math.Clamp(start, 0, _scope.Length);
            return _scope.GetRange(from, Math.Clamp(end, from, _scope.Length) - from);
        }

        private void SelectOffsets(int anchor, int active) =>
            _structured.SetSelection(new TextSelectionRange(
                _scope.GetPosition(anchor, LogicalDirection.Forward),
                _scope.GetPosition(active, LogicalDirection.Forward)));

        private void SetCaret(long offset)
        {
            var caret = (int)Math.Clamp(offset, 0, _scope.Length);
            SelectOffsets(caret, caret);
        }

        // Places the caret for a cursor counted in the text the IME sent. The control can have kept less or
        // more than that in [start, end), so a cursor behind the text counts from the end.
        private void SetCaretAround(int start, int end, long cursor, int textLength) =>
            SetCaret(cursor <= 0 ? start + cursor
                : cursor >= textLength ? end + cursor - textLength
                : Math.Min(start + cursor, end));

        private (int Anchor, int Active) SelectionOffsets()
        {
            if (_detached)
            {
                return (0, 0);
            }

            var selection = _structured.GetSelection();
            return (Offset(selection.Anchor), Offset(selection.Active));
        }

        private (int Start, int End) CompositionOffsets()
        {
            var composition = _typedRange ?? _structured.CompositionRange;
            return composition is null ? (-1, -1) : (Offset(composition.Start), Offset(composition.End));
        }

        // Steps count code points from offset, reading only the 2 * count + 1 units a step can cover. The
        // Android API counts code points, not the grapheme clusters a character unit steps over.
        private int StepCodePointsBackward(int offset, int count)
        {
            var windowStart = Math.Max(0, offset - Math.Min(offset, count) * 2 - 1);
            var text = _scope.GetText(windowStart, offset - windowStart);
            var index = text.Length;

            for (var i = 0; i < count && index > 0; i++)
            {
                index--;
                if (index > 0 && char.IsLowSurrogate(text[index]) && char.IsHighSurrogate(text[index - 1]))
                {
                    index--;
                }
            }

            return windowStart + index;
        }

        private int StepCodePointsForward(int offset, int count)
        {
            var available = _scope.Length - offset;
            var text = _scope.GetText(offset, Math.Min(available, Math.Min(count, available) * 2 + 1));
            var index = 0;

            for (var i = 0; i < count && index < text.Length; i++)
            {
                index += index + 1 < text.Length && char.IsHighSurrogate(text[index]) && char.IsLowSurrogate(text[index + 1])
                    ? 2
                    : 1;
            }

            return offset + index;
        }
    }
}
