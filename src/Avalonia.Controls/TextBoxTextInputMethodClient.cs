using System;
using System.Collections.Generic;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Media.TextFormatting;
using Avalonia.Reactive;

namespace Avalonia.Controls
{
    /// <summary>
    /// The input method client of a <see cref="TextBox"/>. Platform input methods compose in the
    /// TextBox's document through <see cref="IStructuredTextInput"/>; legacy backends that only set a
    /// preedit string land in the same composition.
    /// </summary>
    /// <remarks>
    /// The view is the TextBox's own <see cref="TextBoxTextView"/> over its real text. Every
    /// edit goes through the TextBox's input rules, and one composition is one undo step. The members of
    /// <see cref="TextInputMethodClient"/> serve backends that keep the preedit apart from the text, so
    /// they report the document without the composition.
    /// </remarks>
    internal class TextBoxTextInputMethodClient : TextInputMethodClient, IStructuredTextInput
    {
        private TextBox? _parent;
        private TextPresenter? _presenter;
        private bool _selectionChanged;
        private bool _isInChange;
        private EventHandler? _caretBoundsChangedHandler;
        private TextBoxTextView? _view;
        private ITrackedTextRange? _composition;
        private string _textBeforeComposition = string.Empty;
        private TextSelection _replacedByComposition;
        private TextSelection _selectionBeforeComposition;
        private bool _compositionHasText;
        private bool _compositionUndoStepTaken;
        private bool _applyingEdit;
        private bool _committing;
        private bool _commitsTextAsItIs;
        private IReadOnlyList<TextInputDecoration> _inputDecorations = Array.Empty<TextInputDecoration>();

        public event EventHandler? CompositionChanged;
        public event EventHandler? IsReadOnlyChanged;
        public event EventHandler? InputDecorationsChanged;

        public override Visual TextViewVisual => _presenter!;

        public override string SurroundingText
        {
            get
            {
                if (_parent is null)
                {
                    return "";
                }

                if (_presenter is not null && _parent.CaretIndex != _presenter.CaretIndex)
                {
                    _presenter.SetCurrentValue(TextPresenter.CaretIndexProperty, _parent.CaretIndex);
                }

                if (_presenter is not null && _parent.Text != _presenter.Text)
                {
                    _presenter.SetCurrentValue(TextPresenter.TextProperty, _parent.Text);
                }

                return _composition is null ? _parent.Text ?? string.Empty : _textBeforeComposition;
            }
        }

        public override Rect CursorRectangle
        {
            get
            {
                if (_parent == null || _presenter == null)
                {
                    return default;
                }

                var transform = _presenter.TransformToVisual(_parent);

                if (transform == null)
                {
                    return default;
                }

                return _presenter.CursorRectangle.TransformToAABB(transform.Value);
            }
        }

        public override TextSelection Selection
        {
            get
            {
                if (_parent is null)
                {
                    return default;
                }

                return _composition is null ?
                    new TextSelection(_parent.SelectionStart, _parent.SelectionEnd) :
                    _selectionBeforeComposition;
            }
            set
            {
                if (_parent is null)
                {
                    return;
                }

                using (BeginChange())
                {
                    _parent.SelectionStart = FromSurroundingTextOffset(value.Start);
                    _parent.SelectionEnd = FromSurroundingTextOffset(value.End);
                }
            }
        }

        // A backend that only sets a preedit string still composes in the document, so it may keep
        // delivering preedit text.
        public override bool SupportsPreedit => true;

        public override bool SupportsSurroundingText => true;

        internal bool HasActiveComposition => _composition is not null;

        private TextBoxTextView View =>
            _view ?? throw new InvalidOperationException("The input method client is not attached to a TextBox.");

        private PlainTextDocument Document => View.Document;

        public void SetPresenter(TextPresenter? presenter, TextBox? parent)
        {
            // A composition does not outlive the presenter it was drawn in; its text stays.
            if (_composition is not null && (presenter is null || !ReferenceEquals(parent, _parent)))
            {
                EndComposition();
            }

            if (_parent != null)
            {
                _parent.PropertyChanged -= OnParentPropertyChanged;
                _parent.Tapped -= OnParentTapped;
            }

            _parent = parent;

            if (_parent != null)
            {
                _parent.PropertyChanged += OnParentPropertyChanged;
                _parent.Tapped += OnParentTapped;
                EnsureView(_parent);
            }

            var oldPresenter = _presenter;

            if (oldPresenter != null)
            {
                oldPresenter.CurrentImClient = null;
                oldPresenter.ClearValue(TextPresenter.PreeditTextProperty);
                oldPresenter.SetCompositionRegion(null);

                if (_caretBoundsChangedHandler is not null)
                {
                    oldPresenter.CaretBoundsChanged -= _caretBoundsChangedHandler;
                }
            }

            _presenter = presenter;

            if (_presenter != null)
            {
                _presenter.CurrentImClient = this;
                _caretBoundsChangedHandler ??= OnPresenterCaretBoundsChanged;
                _presenter.CaretBoundsChanged += _caretBoundsChangedHandler;
                PushCompositionToPresenter();
            }

            RaiseTextViewVisualChanged();

            RaiseCursorRectangleChanged();
        }

        // The client belongs to one TextBox for its whole life, so the view is made once.
        private void EnsureView(TextBox parent)
        {
            if (_view is not null)
            {
                return;
            }

            _view = new TextBoxTextView(parent, showsMask: false);
            _view.Document.TextChanged += OnDocumentTextChanged;
        }

        // Layout moves the caret's rectangle, not its position, so only the geometry is reported.
        private void OnPresenterCaretBoundsChanged(object? sender, EventArgs e) => RaiseCursorRectangleChanged();

        private void OnParentTapped(object? sender, TappedEventArgs e)
        {
            RaiseInputPaneActivationRequested();
        }

        public override void SetPreeditText(string? preeditText) => SetPreeditText(preeditText, null);

        public override void SetPreeditText(string? preeditText, int? cursorPos)
        {
            // A legacy backend's preedit becomes the in-document composition. An empty preedit cancels it.
            if (string.IsNullOrEmpty(preeditText))
            {
                ((IStructuredTextInput)this).SetCompositionText(null, 0);
                return;
            }

            ((IStructuredTextInput)this).SetCompositionText(preeditText, cursorPos ?? preeditText.Length);
        }

        ITextPointer IStructuredTextInput.CaretPosition => Document.GetPosition(_parent?.CaretIndex ?? 0);

        ITextRange? IStructuredTextInput.CompositionRange
        {
            get => _composition;
            set
            {
                if (value is null)
                {
                    EndComposition();
                    return;
                }

                var (start, end) = Document.GetOffsets(value);
                // Marking another range while composing keeps the text composed so far, which then counts as
                // surrounding text.
                var surroundingText = SurroundingText;
                var selection = Selection;

                BeginComposition(start, end);
                PushCompositionToPresenter();
                CompositionChanged?.Invoke(this, EventArgs.Empty);
                ReportSurroundingTextChanges(surroundingText, selection);
            }
        }

        bool IStructuredTextInput.IsReadOnly => _parent?.IsReadOnly ?? true;

        void IStructuredTextInput.ReplaceText(ITextRange range, string text)
        {
            if (_parent is not { IsReadOnly: false } parent)
            {
                return;
            }

            var (start, end) = Document.GetOffsets(range);

            using var _ = parent.BeginChange();

            if (!parent.ComposesInDocument)
            {
                EndPreeditOverlay();
                ReplaceWithTypedText(parent, start, end, text);
                return;
            }

            if (Apply(start, end, text, startsUndoStep: true) is { } caret)
            {
                MoveCaret(caret);
            }

            if (_composition is not null)
            {
                EndComposition();
            }
        }

        void IStructuredTextInput.SetCompositionText(string? text, int cursorOffset)
        {
            if (_parent is not { } parent)
            {
                return;
            }

            if (text is null)
            {
                SetPreeditOverlay(null, null);
                CancelComposition();
                return;
            }

            if (parent.IsReadOnly)
            {
                return;
            }

            using var _ = parent.BeginChange();

            var started = false;
            if (_composition is null)
            {
                var selection = View.GetSelection();
                BeginComposition(Document.GetOffset(selection.Start), Document.GetOffset(selection.End));
                started = true;
            }

            if (!parent.ComposesInDocument)
            {
                _compositionHasText = true;
                SetPreeditOverlay(text, cursorOffset);

                if (started)
                {
                    CompositionChanged?.Invoke(this, EventArgs.Empty);
                }

                return;
            }

            var (start, end) = Document.GetOffsets(_composition!);
            var previousText = parent.Text ?? string.Empty;

            if (Apply(start, end, text, startsUndoStep: !_compositionUndoStepTaken) is not { } compositionEnd)
            {
                // The control turned the edit into something else, so nothing is left to compose in.
                EndComposition();
                RequestReset();
                return;
            }

            _compositionHasText = true;

            if ((parent.Text ?? string.Empty) != previousText)
            {
                _compositionUndoStepTaken = true;

                // The clauses described the previous text; the input method sends the new ones after it.
                SetInputDecorationsCore(Array.Empty<TextInputDecoration>());
            }

            TrackComposition(start, compositionEnd);
            MoveCaret(start + Math.Clamp(cursorOffset, 0, compositionEnd - start));
            PushCompositionToPresenter();

            if (started || end != compositionEnd)
            {
                CompositionChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        void IStructuredTextInput.CommitComposition(string? text)
        {
            if (_parent is not { } parent)
            {
                return;
            }

            using var _ = parent.BeginChange();

            if (!parent.ComposesInDocument)
            {
                if (text is null && _presenter?.PreeditText is { Length: > 0 } preeditText)
                {
                    text = preeditText;
                }

                var selection = View.GetSelection();
                var (replacedStart, replacedEnd) = _composition is not null ?
                    Document.GetOffsets(_composition) :
                    (Document.GetOffset(selection.Start), Document.GetOffset(selection.End));
                var replaces = text is not null && (_composition is not null || text.Length > 0);

                EndPreeditOverlay();

                if (replaces)
                {
                    ReplaceWithTypedText(parent, replacedStart, replacedEnd, text!);
                }

                return;
            }

            var result = text;
            if (result is null && _composition is not null && _compositionHasText)
            {
                result = Document.GetText(_composition);
            }

            if (string.IsNullOrEmpty(result) || parent.IsReadOnly)
            {
                if (text is not null && _composition is not null)
                {
                    ReplaceComposition(text);
                }

                EndComposition();
                return;
            }

            // The result is text input like any other, so handlers can observe, change or reject it.
            // The control answers with CommitTextInput.
            _committing = true;
            _commitsTextAsItIs = text is null;
            try
            {
                RaiseTextInput(parent, result);
            }
            finally
            {
                _committing = false;
                _commitsTextAsItIs = false;
            }

            // Still composing means that a handler rejected the result.
            CancelComposition();
        }

        /// <summary>
        /// Commits text input as the result of the composition.
        /// </summary>
        /// <returns>False when the text is not a composition's result, and nothing was changed.</returns>
        internal bool CommitTextInput(string text)
        {
            if (_parent is not { ComposesInDocument: true } parent || _composition is null ||
                !(_compositionHasText || _committing))
            {
                return false;
            }

            using var _ = parent.BeginChange();

            // Ending a composition with its text as it is leaves the caret where the input method put it.
            if (!_commitsTextAsItIs || Document.GetText(_composition) != text)
            {
                ReplaceComposition(text);
            }

            EndComposition();
            return true;
        }

        private void ReplaceComposition(string text)
        {
            var (start, end) = Document.GetOffsets(_composition!);
            if (Apply(start, end, text, startsUndoStep: !_compositionUndoStepTaken) is { } caret)
            {
                MoveCaret(caret);
            }
        }

        IReadOnlyList<TextInputDecoration> IStructuredTextInput.InputDecorations => _inputDecorations;

        void IStructuredTextInput.SetInputDecorations(IReadOnlyList<TextInputDecoration> decorations)
        {
            decorations ??= Array.Empty<TextInputDecoration>();

            // A decoration from another document is rejected before anything is painted.
            foreach (var decoration in decorations)
            {
                _ = Document.GetOffsets(decoration.Range);
            }

            SetInputDecorationsCore(decorations);
        }

        private void SetInputDecorationsCore(IReadOnlyList<TextInputDecoration> decorations)
        {
            if (ReferenceEquals(_inputDecorations, decorations) ||
                (_inputDecorations.Count == 0 && decorations.Count == 0))
            {
                return;
            }

            _inputDecorations = decorations;
            PushCompositionToPresenter();
            InputDecorationsChanged?.Invoke(this, EventArgs.Empty);
        }

        Rect IStructuredTextInput.GetFirstRectForRange(ITextRange range)
        {
            if (_parent?.GetCurrentTextLayout() is not { } textLayout)
            {
                return default;
            }

            var (start, end) = Document.GetOffsets(range);
            if (start == end)
            {
                return ((IStructuredTextInput)this).GetCaretRect(Document.GetPosition(start));
            }

            foreach (var rect in textLayout.HitTestTextRange(start, end - start))
            {
                return TransformPresenterRect(rect);
            }

            return default;
        }

        Rect IStructuredTextInput.GetCaretRect(ITextPointer position)
        {
            if (_parent?.GetCurrentTextLayout() is not { } textLayout)
            {
                return default;
            }

            var rect = textLayout.HitTestTextPosition(Document.GetOffset(position));

            return TransformPresenterRect(rect);
        }

        // Keeps which of two lines or runs was hit, which the control's own offsets cannot tell.
        ITextPointer? ITextView.GetPositionFromPoint(Point point)
        {
            if (_parent?.GetCurrentTextLayout() is not { } textLayout)
            {
                return null;
            }

            var hit = textLayout.HitTestPoint(TransformPointToPresenter(point));

            return Document.GetPosition(
                hit.TextPosition, hit.IsTrailing ? LogicalDirection.Backward : LogicalDirection.Forward);
        }

        ITextPointer? IStructuredTextInput.GetPositionFromPoint(Point point, ITextRange withinRange)
        {
            var closest = ((ITextView)this).GetPositionFromPoint(point);
            if (closest is null)
            {
                return null;
            }

            var (start, end) = Document.GetOffsets(withinRange);
            return Document.GetPosition(Math.Clamp(Document.GetOffset(closest), start, end), closest.Gravity);
        }

        ITextRange? IStructuredTextInput.GetCharacterRangeAtPoint(Point point)
        {
            if (_parent?.GetCurrentTextLayout() is not { } textLayout)
            {
                return null;
            }

            // The character that was hit, not the caret position closest to the point, which lies behind
            // the character on its trailing half.
            var hit = textLayout.HitTestPoint(TransformPointToPresenter(point)).CharacterHit;

            // The whole user-perceived character, so a surrogate pair or a combining sequence is not split.
            return Document.GetRangeEnclosing(
                Document.GetPosition(hit.FirstCharacterIndex, LogicalDirection.Forward), TextUnit.Character);
        }

        ITextDocument ITextView.Document => Document;

        TextSelectionRange ITextView.GetSelection() => View.GetSelection();

        void ITextView.SetSelection(TextSelectionRange selection) => View.SetSelection(selection);

        ITextRange ITextView.GetCaret() => View.GetCaret();

        event EventHandler? ITextView.SelectionChanged
        {
            add => View.SelectionChanged += value;
            remove => View.SelectionChanged -= value;
        }

        ITextRange ITextView.GetLine(ITextPointer position) => View.GetLine(position);

        ITextPointer ITextView.MoveByLine(ITextPointer origin, int count) => View.MoveByLine(origin, count);

        Rect[] ITextView.GetBoundingRectangles(ITextRange range) => View.GetBoundingRectangles(range);

        ITextRange? ITextView.GetVisibleRange() => View.GetVisibleRange();

        void ITextView.ScrollIntoView(ITextRange range) => View.ScrollIntoView(range);

        public override void ExecuteContextMenuAction(ContextMenuAction action)
        {
            base.ExecuteContextMenuAction(action);

            switch (action)
            {
                case ContextMenuAction.Copy:
                    _parent?.Copy();
                    break;
                case ContextMenuAction.Cut:
                    _parent?.Cut();
                    break;
                case ContextMenuAction.Paste:
                    _parent?.Paste();
                    break;
                case ContextMenuAction.SelectAll:
                    _parent?.SelectAll();
                    break;
            }
        }

        private void OnParentPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            // Neither the surrounding text nor the selection outside the composition changes while the
            // input method composes. The end of the composition reports what became of them.
            if (e.Property == TextBox.TextProperty && _composition is null)
            {
                RaiseSurroundingTextChanged();
            }

            if (e.Property == TextBox.IsReadOnlyProperty)
            {
                IsReadOnlyChanged?.Invoke(this, EventArgs.Empty);
            }

            if ((e.Property == TextBox.SelectionStartProperty || e.Property == TextBox.SelectionEndProperty) &&
                _composition is null)
            {
                ReportSelectionChange();
            }
        }

        private void ReportSelectionChange()
        {
            if (_isInChange)
                _selectionChanged = true;
            else
                RaiseSelectionChanged();
        }

        // An edit that did not come from the input method (a binding, undo, an automation client)
        // invalidates what the input method believes the composition is, so the composition ends with
        // its text as it stands and the input method is asked to start over.
        private void OnDocumentTextChanged(object? sender, TextChange e)
        {
            if (_applyingEdit || _composition is null)
            {
                return;
            }

            EndComposition();
            RequestReset();
        }

        internal IDisposable BeginChange()
        {
            if (_isInChange)
                return Disposable.Empty;

            _isInChange = true;
            return Disposable.Create(RaiseEvents);
        }

        private void RaiseEvents()
        {
            _isInChange = false;

            if (_selectionChanged)
                RaiseSelectionChanged();

            _selectionChanged = false;
        }

        // Maps an offset in the text without the composition to the document.
        private int FromSurroundingTextOffset(int offset)
        {
            if (_composition is null || offset <= _replacedByComposition.Start)
            {
                return offset;
            }

            var (start, end) = Document.GetOffsets(_composition);

            return offset >= _replacedByComposition.End ?
                offset - _replacedByComposition.End + end :
                Math.Min(offset, end);
        }

        private void SetPreeditOverlay(string? text, int? cursorOffset)
        {
            _presenter?.SetCurrentValue(TextPresenter.PreeditTextProperty, text);
            _presenter?.SetCurrentValue(TextPresenter.PreeditTextCursorPositionProperty, cursorOffset);
        }

        /// <summary>
        /// Ends a composition that is drawn over the text instead of being part of it, and drops its text.
        /// </summary>
        internal void EndPreeditOverlay()
        {
            SetPreeditOverlay(null, null);
            EndComposition();
        }

        // Goes through the control's own text input handling, for controls whose text only it can edit.
        private void ReplaceWithTypedText(TextBox parent, int start, int end, string text)
        {
            if (parent.IsReadOnly)
            {
                return;
            }

            View.SetSelection(new TextSelectionRange(
                Document.GetPosition(start), Document.GetPosition(end)));

            if (start < end)
            {
                parent.SelectedText = string.Empty;
            }

            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            RaiseTextInput(parent, text);
        }

        private static void RaiseTextInput(TextBox parent, string text)
        {
            parent.RaiseEvent(new TextInputEventArgs
            {
                RoutedEvent = InputElement.TextInputEvent,
                Source = parent,
                Text = text
            });
        }

        private int? Apply(int start, int end, string text, bool startsUndoStep, bool verbatim = false)
        {
            _applyingEdit = true;
            try
            {
                return _parent?.ReplaceTextFromInput(start, end, text, startsUndoStep, verbatim);
            }
            finally
            {
                _applyingEdit = false;
            }
        }

        private void MoveCaret(int offset)
        {
            _presenter?.MoveCaretToTextPosition(offset);
            _parent?.SetCurrentValue(TextBox.CaretIndexProperty, offset);

            // CaretIndex collapses the selection only when it changes, and a selected clause can already
            // end at the caret's new position.
            _parent?.SetCurrentValue(TextBox.SelectionStartProperty, offset);
            _parent?.SetCurrentValue(TextBox.SelectionEndProperty, offset);
        }

        private void BeginComposition(int start, int end)
        {
            var text = _parent?.Text ?? string.Empty;
            start = Math.Clamp(start, 0, text.Length);
            end = Math.Clamp(end, start, text.Length);

            _selectionBeforeComposition = new TextSelection(_parent?.SelectionStart ?? 0, _parent?.SelectionEnd ?? 0);
            _textBeforeComposition = text;
            _replacedByComposition = new TextSelection(start, end);
            _compositionHasText = false;
            _compositionUndoStepTaken = false;
            TrackComposition(start, end);
        }

        // The composition is re-tracked after every update rather than left to follow the edit, so an
        // empty composition that just received its first text covers that text instead of collapsing.
        private void TrackComposition(int start, int end)
        {
            var previous = _composition;
            _composition = Document.TrackRange(Document.GetRange(
                Document.GetPosition(start), Document.GetPosition(end, LogicalDirection.Backward)));
            previous?.Dispose();
        }

        // Cancelling puts back what the composition replaced (nothing for a fresh composition, the
        // original text for a reconversion) and the selection, because a backend that clears the preedit
        // before it types the result expects that result to replace the selection.
        private void CancelComposition()
        {
            if (_composition is null || _parent is not { } parent)
            {
                return;
            }

            using var _ = parent.BeginChange();

            if (_compositionHasText && !parent.IsReadOnly && parent.ComposesInDocument)
            {
                var (start, end) = Document.GetOffsets(_composition);
                var replaced = _textBeforeComposition.Substring(
                    _replacedByComposition.Start, _replacedByComposition.End - _replacedByComposition.Start);

                // The text was in the document already, so the rules for typed text do not cut it.
                if (Apply(start, end, replaced, startsUndoStep: false, verbatim: true) is not null)
                {
                    View.SetSelection(new TextSelectionRange(
                        Document.GetPosition(_selectionBeforeComposition.Start),
                        Document.GetPosition(_selectionBeforeComposition.End)));
                }
            }

            EndComposition();
        }

        private void EndComposition()
        {
            if (_composition is null)
            {
                return;
            }

            var surroundingText = _textBeforeComposition;
            var selection = _selectionBeforeComposition;

            _composition.Dispose();
            _composition = null;
            _textBeforeComposition = string.Empty;
            _replacedByComposition = default;
            _selectionBeforeComposition = default;
            _compositionHasText = false;
            _compositionUndoStepTaken = false;

            // Transient decorations belong to the composition session, so they do not survive it.
            SetInputDecorationsCore(Array.Empty<TextInputDecoration>());
            PushCompositionToPresenter();
            CompositionChanged?.Invoke(this, EventArgs.Empty);

            ReportSurroundingTextChanges(surroundingText, selection);
            _parent?.OnCompositionEnded();
        }

        private void ReportSurroundingTextChanges(string previousText, TextSelection previousSelection)
        {
            if (SurroundingText != previousText)
            {
                RaiseSurroundingTextChanged();
            }

            if (Selection != previousSelection)
            {
                ReportSelectionChange();
            }
        }

        // The composition region always renders decorated: explicit clause decorations
        // when the IME supplied them, the default underline over the whole region
        // otherwise. The presenter draws from resolved offsets so it stays free of the
        // document vocabulary.
        private void PushCompositionToPresenter()
        {
            if (_presenter is null)
            {
                return;
            }

            // A preedit drawn over the text brings its own underline.
            if (_composition is not { } range || _parent is { ComposesInDocument: false })
            {
                _presenter.SetCompositionRegion(null);
                return;
            }

            var (start, end) = Document.GetOffsets(range);
            var highlights = new List<TextPresenter.CompositionHighlight>();

            foreach (var decoration in _inputDecorations)
            {
                var (decorationStart, decorationEnd) = Document.GetOffsets(decoration.Range);
                if (decorationStart >= decorationEnd)
                {
                    continue;
                }

                highlights.Add(new TextPresenter.CompositionHighlight(
                    decorationStart,
                    decorationEnd,
                    decoration.Foreground,
                    decoration.Background,
                    // An error stands out unless the input method asked for an underline of its own.
                    decoration is { Kind: TextInputDecorationKind.InputError, Underline: TextInputUnderline.None } ?
                        TextInputUnderline.Wavy :
                        decoration.Underline,
                    decoration.Kind is TextInputDecorationKind.ConvertedTarget or TextInputDecorationKind.ReconversionTarget));
            }

            if (highlights.Count == 0 && start < end)
            {
                highlights.Add(new TextPresenter.CompositionHighlight(start, end, null, null, TextInputUnderline.None, false));
            }

            _presenter.SetCompositionRegion(highlights);
        }

        // The structured geometry contract is top-level coordinates, so rects go from the
        // presenter to the visual root and inbound points come back the same way.

        private Rect TransformPresenterRect(Rect rect)
        {
            if (_presenter is null || _presenter.VisualRoot is not Visual root)
            {
                return rect;
            }

            var transform = _presenter.TransformToVisual(root);
            if (transform is null)
            {
                return rect;
            }

            return rect.TransformToAABB(transform.Value);
        }

        private Point TransformPointToPresenter(Point point)
        {
            if (_presenter is null || _presenter.VisualRoot is not Visual root)
            {
                return point;
            }

            var transform = root.TransformToVisual(_presenter);
            if (transform is null)
            {
                return point;
            }

            return point.Transform(transform.Value);
        }
    }
}
