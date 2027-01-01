namespace Avalonia.Input
{
    /// <summary>
    /// Platform options for the <see cref="AccessKeyHandler"/>.
    /// </summary>
    internal class AccessKeyHandlerOptions
    {
        /// <summary>
        /// Gets a value indicating whether access keys are ignored while Alt is held, so that Alt+key
        /// can type characters instead. Access keys still work while the main menu is open.
        /// </summary>
        public bool DisableAltAccessKeys { get; init; }
    }
}
