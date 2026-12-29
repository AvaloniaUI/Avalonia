using Avalonia.Automation.Provider;

namespace Avalonia.Automation
{
    /// <summary>
    /// Tells which part of the text of an <see cref="IAccessibleText"/> can be seen, for clients that expect
    /// geometry of visible text only.
    /// </summary>
    internal interface IAccessibleTextViewport
    {
        /// <summary>The visible area in top-level coordinates, or null when no text is visible.</summary>
        Rect? GetViewport();
    }
}
