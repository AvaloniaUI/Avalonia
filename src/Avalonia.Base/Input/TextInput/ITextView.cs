using System;
using Avalonia.Metadata;

namespace Avalonia.Input.TextInput
{
    /// <summary>
    /// One presentation of an <see cref="ITextDocument"/>: what depends on the control that shows the text
    /// rather than on the text. Several views can show the same document.
    /// </summary>
    /// <remarks>
    /// Positions passed in must come from <see cref="Document"/>. Geometry is in top-level coordinates.
    /// All members are UI-thread only.
    /// </remarks>
    [Unstable]
    public interface ITextView
    {
        /// <summary>The document this view shows.</summary>
        ITextDocument Document { get; }

        /// <summary>
        /// The current selection with its direction: extending the selection moves the active end. A
        /// collapsed selection sits at the caret. The caret of a non-empty selection is usually at the
        /// active end, but a control can leave it elsewhere, for example when it selects all of its text
        /// without moving the caret; <see cref="GetCaret"/> tells where it is.
        /// </summary>
        TextSelectionRange GetSelection();

        /// <summary>
        /// Sets the selection. The anchor stays fixed and the active end becomes the caret.
        /// </summary>
        void SetSelection(TextSelectionRange selection);

        /// <summary>
        /// The current point of action. Empty for an insertion caret; non-empty when the caret covers
        /// text, as an overtype caret or an active composition does.
        /// </summary>
        ITextRange GetCaret();

        /// <summary>
        /// Raised once the selection or the caret has moved and settled: once per action, never for an
        /// intermediate state the control passes through while it updates, and not at all when the
        /// action leaves both where they were.
        /// </summary>
        event EventHandler? SelectionChanged;

        /// <summary>
        /// The content of the line as laid out that holds <paramref name="position"/>, without the line
        /// break. Where a line wraps, backward gravity selects the line that ends there. Without a layout
        /// this is the document's own <see cref="TextUnit.Line"/>.
        /// </summary>
        ITextRange GetLine(ITextPointer position);

        /// <summary>
        /// The position <paramref name="count"/> starts of laid out lines from <paramref name="origin"/>,
        /// with the clamping and gravity of <see cref="ITextDocument.GetPosition"/>.
        /// </summary>
        ITextPointer MoveByLine(ITextPointer origin, int count);

        /// <summary>The rectangles covering <paramref name="range"/>, one per line.</summary>
        Rect[] GetBoundingRectangles(ITextRange range);

        /// <summary>
        /// The position nearest <paramref name="point"/>, or null when the control has no layout.
        /// </summary>
        ITextPointer? GetPositionFromPoint(Point point);

        /// <summary>
        /// The text currently visible in the control's viewport, or null when it has no layout or is
        /// scrolled out of view.
        /// </summary>
        ITextRange? GetVisibleRange();

        /// <summary>Scrolls the control so <paramref name="range"/> is visible, if it supports scrolling.</summary>
        void ScrollIntoView(ITextRange range);
    }
}
