using System;
using Avalonia.Metadata;

namespace Avalonia.Input.TextInput
{
    /// <summary>
    /// The storage behind a <see cref="PlainTextDocument"/>, a flat run of <see cref="char"/> code units. Implement
    /// it to put a document over an existing store, such as a gap buffer, a piece table or a rope.
    /// </summary>
    /// <remarks>Content that is not text, such as an embedded object, occupies one U+FFFC.</remarks>
    [Unstable]
    public interface ITextStore
    {
        /// <summary>The number of code units.</summary>
        int Length { get; }

        /// <summary>
        /// The <paramref name="length"/> code units at <paramref name="start"/>. The range is always valid.
        /// </summary>
        string GetText(int start, int length);

        /// <summary>Raised after a contiguous change is applied.</summary>
        event EventHandler<LinearTextChange>? Changed;
    }
}
