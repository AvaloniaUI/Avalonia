using System;
using System.Collections.Generic;
using Avalonia.Metadata;

namespace Avalonia.Input.TextInput
{
    /// <summary>
    /// The text view an input method edits. A client that implements it composes in its own document: the
    /// composition is text in the document, tracked by <see cref="CompositionRange"/>, not an overlay drawn
    /// beside it.
    /// </summary>
    /// <remarks>
    /// All members are UI-thread-only. A platform API that speaks offsets converts through
    /// <see cref="ITextDocument.GetLinearScope"/>. Text mutation is observed through
    /// <see cref="ITextDocument.TextChanged"/>; <see cref="ITextView.SelectionChanged"/> and
    /// <see cref="CompositionChanged"/> report caret, selection and composition movement, which are not
    /// text changes. The document holds the real text, not the text as drawn.
    /// </remarks>
    [Unstable]
    public interface IStructuredTextInput : ITextView
    {
        /// <summary>The insertion point: where the next typed character goes.</summary>
        ITextPointer CaretPosition { get; }

        /// <summary>
        /// The text the input method is composing, or null when no composition is active. The range
        /// follows edits. Setting it over committed text (reconversion) makes that text the composition,
        /// so the next <see cref="SetCompositionText"/> replaces it; setting null ends the composition and
        /// keeps its text.
        /// </summary>
        ITextRange? CompositionRange { get; set; }

        /// <summary>
        /// Whether the document refuses edits. Mutations of a read-only document change nothing.
        /// </summary>
        bool IsReadOnly { get; }

        /// <summary>
        /// Replaces <paramref name="range"/> with <paramref name="text"/> as committed input and ends any
        /// composition. The text is subject to the same rules as typed text, such as a length limit.
        /// </summary>
        void ReplaceText(ITextRange range, string text);

        /// <summary>
        /// Sets the composition to <paramref name="text"/>, replacing the current composition, or the
        /// selection when none is active. <paramref name="cursorOffset"/> places the caret inside the new
        /// composition, counted in <see cref="char"/> code units from its start. Null cancels the
        /// composition and restores the text it replaced.
        /// </summary>
        /// <remarks>
        /// The updates of one composition, from its first text to its commit, undo as a single step.
        /// </remarks>
        void SetCompositionText(string? text, int cursorOffset);

        /// <summary>
        /// Ends the composition. A non-null <paramref name="text"/> replaces the composition first, so a
        /// result that differs from the last composition text arrives as one change rather than as a
        /// cancellation followed by an insertion; the caret then follows the committed text. Null commits
        /// the composition text as it is and leaves the caret alone.
        /// </summary>
        /// <remarks>
        /// The committed text is text input to the control, which can change or reject it. Rejecting it
        /// cancels the composition.
        /// </remarks>
        void CommitComposition(string? text);

        /// <summary>
        /// The rectangle of the first line of <paramref name="range"/>, or of the caret when it is empty, in
        /// top-level coordinates.
        /// </summary>
        Rect GetFirstRectForRange(ITextRange range);

        /// <summary>The rectangle of a caret at <paramref name="position"/>, in top-level coordinates.</summary>
        Rect GetCaretRect(ITextPointer position);

        /// <summary>
        /// The position nearest <paramref name="point"/> inside <paramref name="withinRange"/>, or null when
        /// the control has no layout.
        /// </summary>
        ITextPointer? GetPositionFromPoint(Point point, ITextRange withinRange);

        /// <summary>
        /// The whole user-perceived character drawn at <paramref name="point"/>, or null when the control has
        /// no layout.
        /// </summary>
        ITextRange? GetCharacterRangeAtPoint(Point point);

        /// <summary>Raised after <see cref="CompositionRange"/> starts, ends or moves to other text.</summary>
        event EventHandler? CompositionChanged;

        /// <summary>Raised after <see cref="IsReadOnly"/> changes.</summary>
        event EventHandler? IsReadOnlyChanged;

        /// <summary>
        /// The transient decorations currently painted over the content (composition clause styling and
        /// reconversion highlights). Empty when none. Never part of the document model, undo, or serialization.
        /// </summary>
        IReadOnlyList<TextInputDecoration> InputDecorations { get; }

        /// <summary>
        /// Replaces the current transient decorations. Cleared when the composition ends. Ranges must
        /// come from the client's document.
        /// </summary>
        void SetInputDecorations(IReadOnlyList<TextInputDecoration> decorations);

        /// <summary>Raised after <see cref="InputDecorations"/> changes.</summary>
        event EventHandler? InputDecorationsChanged;
    }
}
