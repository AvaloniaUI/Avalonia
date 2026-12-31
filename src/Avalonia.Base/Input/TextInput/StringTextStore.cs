using System;
using Avalonia.Media.TextFormatting.Unicode;
using Avalonia.Metadata;

namespace Avalonia.Input.TextInput
{
    /// <summary>
    /// A text store that keeps its text in one string, for controls whose text is a string already.
    /// </summary>
    [Unstable]
    public sealed class StringTextStore : ITextStore
    {
        private string _text;

        /// <summary>Creates a store holding <paramref name="text"/>.</summary>
        public StringTextStore(string? text = null) => _text = text ?? string.Empty;

        /// <inheritdoc/>
        public event EventHandler<LinearTextChange>? Changed;

        /// <summary>The whole text. Setting it reports the part that differs.</summary>
        public string Text
        {
            get => _text;
            set => SetText(value);
        }

        /// <inheritdoc/>
        public int Length => _text.Length;

        /// <inheritdoc/>
        public string GetText(int start, int length) =>
            start == 0 && length == _text.Length ? _text : _text.Substring(start, length);

        /// <summary>
        /// Replaces the whole text and reports the part that differs.
        /// </summary>
        /// <param name="text">The new text.</param>
        /// <param name="editOffset">
        /// Where the edit was made, if known. It tells which of several equal characters was typed or deleted.
        /// </param>
        public void SetText(string? text, int? editOffset = null)
        {
            var oldText = _text;
            _text = text ?? string.Empty;

            var (offset, oldLength, newLength) = TextSegmentation.ComputeChange(oldText, _text, editOffset);

            if (oldLength != 0 || newLength != 0)
            {
                Changed?.Invoke(this, new LinearTextChange(offset, oldLength, newLength));
            }
        }

        /// <summary>
        /// Replaces <paramref name="length"/> code units at <paramref name="start"/> with
        /// <paramref name="text"/>.
        /// </summary>
        public void Replace(int start, int length, string text)
        {
            if ((uint)start > (uint)_text.Length || (uint)length > (uint)(_text.Length - start))
            {
                throw new ArgumentOutOfRangeException(nameof(start));
            }

            if (length == 0 && text.Length == 0)
            {
                return;
            }

            _text = string.Concat(_text.AsSpan(0, start), text, _text.AsSpan(start + length));
            Changed?.Invoke(this, new LinearTextChange(start, length, text.Length));
        }

        // Swaps the characters without reporting an edit.
        internal void SetTextSilently(string text) => _text = text;
    }
}
