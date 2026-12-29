using System;
using System.Collections.Generic;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Input.TextInput;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace Avalonia.Controls
{
    /// <summary>
    /// The view of a <see cref="TextBox"/> that the automation peer and the accessibility text providers read.
    /// Its document holds the text as drawn, so a masked password stays hidden.
    /// </summary>
    internal sealed class TextBoxTextView : IAccessibleText, IAccessibleTextViewport
    {
        private readonly TextBox _textBox;
        private readonly StringTextStore _store;
        private readonly PlainTextDocument _document;
        private (int Anchor, int Active, int Caret) _reportedSelection;

        public TextBoxTextView(TextBox textBox)
        {
            _textBox = textBox ?? throw new ArgumentNullException(nameof(textBox));
            _store = new StringTextStore(GetDrawnText());
            _document = new PlainTextDocument(_store);
            _reportedSelection = CurrentSelection();
            _textBox.PropertyChanged += OnTextBoxPropertyChanged;
            _textBox.TextCommitted += (_, editStart) => _store.SetText(GetDrawnText(), editStart);
            _textBox.SelectionSettled += OnSelectionSettled;
        }

        public ITextDocument Document => _document;

        public bool IsMasked => _textBox.PasswordChar != default && !_textBox.RevealPassword;

        public event EventHandler? SelectionChanged;

        public ITextRange GetLine(ITextPointer position)
        {
            var offset = _document.GetOffset(position);

            if (_textBox.GetVisualLines() is not { Count: > 0 } lines)
            {
                return _document.GetRangeEnclosing(position, TextUnit.Line);
            }

            var line = lines[FindVisualLine(lines, offset, position.Gravity)];
            return _document.GetRange(line.Start, line.ContentEnd);
        }

        public ITextPointer MoveByLine(ITextPointer origin, int count)
        {
            if (count == 0 || _textBox.GetVisualLines() is not { Count: > 0 } lines)
            {
                return _document.GetPosition(origin, TextUnit.Line, count);
            }

            var forward = count > 0;
            var current = _document.GetOffset(origin);

            for (var remaining = Math.Abs((long)count); remaining > 0; remaining--)
            {
                var next = forward
                    ? lines[FindVisualLine(lines, current, LogicalDirection.Forward)].End
                    : lines[FindVisualLine(lines, current, LogicalDirection.Backward)].Start;
                if (next == current)
                {
                    break;
                }

                current = next;
            }

            return _document.GetPosition(current, forward ? LogicalDirection.Forward : LogicalDirection.Backward);
        }

        // The last line that starts at or before the offset; with backward gravity, a line starting
        // exactly there gives way to the one before it.
        private static int FindVisualLine(
            List<(int Start, int ContentEnd, int End)> lines,
            int offset,
            LogicalDirection gravity)
        {
            var index = 0;
            var last = lines.Count - 1;

            while (index < last)
            {
                var middle = index + (last - index + 1) / 2;

                if (gravity == LogicalDirection.Forward ? lines[middle].Start <= offset : lines[middle].Start < offset)
                {
                    index = middle;
                }
                else
                {
                    last = middle - 1;
                }
            }

            return index;
        }

        public void SetSelection(TextSelectionRange selection)
        {
            var anchor = _document.GetOffset(selection.Anchor);
            var active = _document.GetOffset(selection.Active);

            // A non-empty selection does not move CaretIndex, so everything collapses to the active end
            // first. Setting CaretIndex does that unless the caret is already there; an old SelectionEnd
            // left in place could then equal the anchor and pull the caret to it. SelectionEnd is the end
            // the TextBox extends from the keyboard, so it takes the active end. The change scope keeps
            // the collapsed state in between from being reported.
            using var _ = _textBox.BeginChange();
            _textBox.CaretIndex = active;
            _textBox.SelectionEnd = active;
            _textBox.SelectionStart = active;
            _textBox.SelectionStart = anchor;
        }

        public TextSelectionRange GetSelection()
            => new(_document.GetPosition(_textBox.SelectionStart), _document.GetPosition(_textBox.SelectionEnd));

        public ITextRange GetCaret()
        {
            var caret = _document.GetPosition(_textBox.CaretIndex);
            return _document.GetRange(caret, caret);
        }

        public Rect[] GetBoundingRectangles(ITextRange range)
        {
            var (start, end) = _document.GetOffsets(range);
            return _textBox.GetTextRangeBounds(start, end - start);
        }

        public Rect? GetViewport() => _textBox.GetTextViewport();

        public ITextPointer? GetPositionFromPoint(Point point)
        {
            var offset = _textBox.GetOffsetFromTopLevelPoint(point);
            return offset < 0 ? null : _document.GetPosition(offset);
        }

        public ITextRange? GetVisibleRange()
        {
            var (start, end) = _textBox.GetVisibleTextRange();
            return start < 0 ? null : _document.GetRange(start, end);
        }

        public void ScrollIntoView(ITextRange range)
        {
            var (start, end) = _document.GetOffsets(range);
            _textBox.ScrollTextRangeIntoView(start, end - start);
        }

        public (IReadOnlyDictionary<TextAttribute, object?> Attributes, ITextRange Run) GetTextAttributes(ITextPointer position)
        {
            // Validate the pointer is ours; a TextBox is uniform, so the offset itself is unused.
            _ = _document.GetOffset(position);

            var attributes = new Dictionary<TextAttribute, object?>
            {
                [TextAttribute.FontFamily] = GetFontFamilyName(),
                [TextAttribute.FontSize] = _textBox.FontSize,
                [TextAttribute.FontWeight] = _textBox.FontWeight,
                [TextAttribute.FontStyle] = _textBox.FontStyle,
                [TextAttribute.IsReadOnly] = _textBox.IsReadOnly,
            };

            if ((_textBox.Foreground as ISolidColorBrush)?.Color is { } foreground)
            {
                attributes[TextAttribute.Foreground] = foreground;
            }

            if ((_textBox.Background as ISolidColorBrush)?.Color is { } background)
            {
                attributes[TextAttribute.Background] = background;
            }

            return (attributes, _document.DocumentRange);
        }

        // The font the text is drawn with. FontFamily names what was asked for, which can be the "$Default"
        // placeholder or a font that is not installed.
        private string? GetFontFamilyName()
        {
            var typeface = new Typeface(
                _textBox.FontFamily, _textBox.FontStyle, _textBox.FontWeight, _textBox.FontStretch);

            return FontManager.Current.TryGetGlyphTypeface(typeface, out var glyphTypeface)
                ? glyphTypeface.FamilyName
                : _textBox.FontFamily?.Name;
        }

        private (int Anchor, int Active, int Caret) CurrentSelection()
            => (_textBox.SelectionStart, _textBox.SelectionEnd, _textBox.CaretIndex);

        private void OnSelectionSettled(object? sender, EventArgs e)
        {
            var current = CurrentSelection();
            if (current == _reportedSelection)
            {
                return;
            }

            _reportedSelection = current;
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }

        private void OnTextBoxPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (e.Property == TextBox.PasswordCharProperty || e.Property == TextBox.RevealPasswordProperty)
            {
                OnMaskingChanged();
            }
        }

        private string GetDrawnText() =>
            TextBoxAutomationPeer.GetDisplayedText(_textBox.Text, _textBox.PasswordChar, _textBox.RevealPassword)
            ?? string.Empty;

        // Masking replaces characters one for one, so positions keep their meaning.
        private void OnMaskingChanged()
        {
            var drawn = GetDrawnText();

            if (drawn != _store.Text)
            {
                _store.SetTextSilently(drawn);
                _document.NotifyRedrawn();
            }
        }
    }
}
