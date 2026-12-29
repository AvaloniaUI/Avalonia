using System.Collections.Generic;
using Avalonia.Input.TextInput;
using Avalonia.Metadata;

namespace Avalonia.Automation.Provider
{
    /// <summary>
    /// The text view that accessibility clients (UIA TextPattern, AT-SPI) read.
    /// </summary>
    /// <remarks>
    /// Its <see cref="ITextView.Document"/> holds the text as drawn. A control that withholds content, such as
    /// a masked password, exposes a document of the masked text here, so no client can reach the hidden text
    /// or tell its words apart.
    /// </remarks>
    [Unstable]
    public interface IAccessibleText : ITextView
    {
        /// <summary>
        /// Whether the document stands in for text the control withholds, such as a masked password. Its
        /// content is then no basis for an edit, because writing it back would replace the real text.
        /// </summary>
        bool IsMasked { get; }

        /// <summary>
        /// The formatting attributes in effect at <paramref name="position"/>, together with the run
        /// over which they are uniform (the whole document for a control with uniform formatting). An
        /// absent key means the control does not expose that attribute; present values are boxed per
        /// the <see cref="TextAttribute"/> vocabulary.
        /// </summary>
        (IReadOnlyDictionary<TextAttribute, object?> Attributes, ITextRange Run) GetTextAttributes(ITextPointer position);
    }
}
