using System;
using System.Threading.Tasks;
using Avalonia.Automation.Provider;
using Avalonia.FreeDesktop.AtSpi.DBusXml;
using Avalonia.Media.TextFormatting.Unicode;
using static Avalonia.FreeDesktop.AtSpi.AtSpiConstants;

namespace Avalonia.FreeDesktop.AtSpi.Handlers
{
    /// <summary>
    /// Implements the AT-SPI EditableText interface for writable text content.
    /// </summary>
    /// <remarks>
    /// Edits rewrite the control's value through its <see cref="IValueProvider"/>. Offsets are AT-SPI
    /// characters; when the control exposes a text view they convert through the node's text model.
    /// A control whose value is drawn masked refuses partial edits: the value it reports is the mask, so
    /// rebuilding it would replace the real text. Replacing the whole text needs no offsets and works.
    /// </remarks>
    internal sealed class AtSpiEditableTextHandler(AtSpiNode node) : IOrgA11yAtspiEditableText
    {
        public uint Version => EditableTextVersion;

        public ValueTask<bool> SetTextContentsAsync(string newContents)
        {
            if (node.Peer.GetProvider<IValueProvider>() is not { IsReadOnly: false } provider)
                return ValueTask.FromResult(false);

            provider.SetValue(newContents);
            return ValueTask.FromResult(true);
        }

        public ValueTask<bool> InsertTextAsync(int position, string text, int length)
        {
            if (!TryGetEditable(out var provider, out var current))
                return ValueTask.FromResult(false);

            var index = ToIndex(current, position);

            provider.SetValue(current.Insert(index, TakeUtf8Bytes(text, length)));
            return ValueTask.FromResult(true);
        }

        // AT-SPI gives the length to insert in bytes of the UTF-8 encoding. A character that does not fit
        // completely is left out, and a negative length means the whole text.
        private static string TakeUtf8Bytes(string text, int length)
        {
            if (length < 0)
                return text;

            var index = 0;
            while (index < text.Length)
            {
                // An unpaired surrogate reads as U+FFFD, which is also what it is encoded as.
                var codepoint = Codepoint.ReadAt(text, index, out var count).Value;
                length -= codepoint switch
                {
                    < 0x80 => 1,
                    < 0x800 => 2,
                    < 0x10000 => 3,
                    _ => 4,
                };

                if (length < 0)
                    break;

                index += count;
            }

            return text.Substring(0, index);
        }

        public ValueTask CopyTextAsync(int startPos, int endPos)
        {
            // Clipboard operations not supported via IValueProvider
            return ValueTask.CompletedTask;
        }

        public ValueTask<bool> CutTextAsync(int startPos, int endPos)
        {
            // Clipboard operations not supported via IValueProvider
            return ValueTask.FromResult(false);
        }

        public ValueTask<bool> DeleteTextAsync(int startPos, int endPos)
        {
            if (!TryGetEditable(out var provider, out var current))
                return ValueTask.FromResult(false);

            var start = ToIndex(current, startPos);
            var end = ToIndex(current, endPos);

            if (start >= end)
                return ValueTask.FromResult(false);

            provider.SetValue(current.Remove(start, end - start));
            return ValueTask.FromResult(true);
        }

        public ValueTask<bool> PasteTextAsync(int position)
        {
            // Clipboard operations not supported via IValueProvider
            return ValueTask.FromResult(false);
        }

        private bool TryGetEditable(out IValueProvider provider, out string current)
        {
            current = string.Empty;

            if (node.Peer.GetProvider<IValueProvider>() is not { IsReadOnly: false } valueProvider)
            {
                provider = null!;
                return false;
            }

            provider = valueProvider;

            if (node.TextModel is not { } model)
            {
                current = valueProvider.Value ?? string.Empty;
                return true;
            }

            // The value of a masked control is the mask, so an edit rebuilt from it would replace the real text.
            if (model.Text.IsMasked)
                return false;

            // AT-SPI addresses the text as drawn. When the value differs from it, offsets into one are not
            // offsets into the other.
            current = valueProvider.Value ?? string.Empty;
            return string.Equals(model.PlainText, current, StringComparison.Ordinal);
        }

        private int ToIndex(string current, int offset)
        {
            if (node.TextModel is { } model)
                return Math.Min(model.ToUtf16(offset), current.Length);

            return Math.Clamp(offset, 0, current.Length);
        }
    }
}
