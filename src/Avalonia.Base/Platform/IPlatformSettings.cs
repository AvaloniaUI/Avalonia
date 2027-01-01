using System;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Metadata;

namespace Avalonia.Platform
{
    /// <summary>
    /// The <see cref="IPlatformSettings"/> interface represents a contract for accessing platform-specific settings and information.
    /// Some of these settings might be changed by used globally in the OS in runtime.
    /// </summary>
    [NotClientImplementable]
    public interface IPlatformSettings
    {
        /// <summary>
        /// The size of the rectangle around the location of a pointer down that a pointer up
        /// must occur within in order to register a tap gesture, in device-independent pixels.
        /// </summary>
        /// <param name="type">The pointer type.</param>
        Size GetTapSize(PointerType type);

        /// <summary>
        /// The size of the rectangle around the location of a pointer down that a pointer up
        /// must occur within in order to register a double-tap gesture, in device-independent
        /// pixels.
        /// </summary>
        /// <param name="type">The pointer type.</param>
        Size GetDoubleTapSize(PointerType type);

        /// <summary>
        /// Gets the maximum time that may occur between the first and second click of a double-
        /// tap gesture.
        /// </summary>
        TimeSpan GetDoubleTapTime(PointerType type);

        /// <summary>
        /// Holding duration between pointer press and when event is fired.
        /// </summary>
        TimeSpan HoldWaitDuration { get; }

        /// <summary>
        /// Gets the number of lines to scroll when the mouse wheel is rotated by one notch,
        /// as configured in the operating system settings.
        /// </summary>
        /// <value>
        /// The number of lines to scroll per mouse wheel notch. A negative value means that
        /// one wheel notch scrolls by a whole page. Zero disables wheel scrolling.
        /// </value>
        int WheelScrollLines { get; }

        /// <summary>
        /// Gets the number of characters to scroll when the mouse wheel is rotated by one
        /// notch in the horizontal direction, as configured in the operating system settings.
        /// </summary>
        /// <value>
        /// The number of characters to scroll per horizontal mouse wheel notch. A negative
        /// value means that one wheel notch scrolls by a whole page. Zero disables
        /// horizontal wheel scrolling.
        /// </value>
        int WheelScrollCharacters { get; }

        /// <summary>
        /// Get a configuration for platform-specific hotkeys in an Avalonia application.
        /// </summary>
        PlatformHotkeyConfiguration HotkeyConfiguration { get; }

        /// <summary>
        /// Gets the preferred application language as specified in the operating system settings.
        /// </summary>
        /// <value>
        /// BCP 47 language tag. Examples: <c>en</c>, <c>en-US</c> or <c>zh-Hans-CN</c>.
        /// Can be empty if the operating system doesn't report a preferred language.
        /// </value>
        /// <remarks>
        /// Most platforms read this value from the operating system instead of the .NET runtime,
        /// so a language tag can be returned even in globalization-invariant mode.
        /// When that mode is disabled, the tag can be passed to <see cref="System.Globalization.CultureInfo"/>.
        /// </remarks>
        string PreferredApplicationLanguage { get; }

        /// <summary>
        /// Gets current system color values including dark mode and accent colors.
        /// </summary>
        PlatformColorValues GetColorValues();

        /// <summary>
        /// Raises when current system color values are changed. Including changing of a dark mode and accent colors.
        /// </summary>
        event EventHandler<PlatformColorValues>? ColorValuesChanged;

        /// <summary>
        /// Raises when the preferred application language is changed in the operating system settings.
        /// </summary>
        event EventHandler? PreferredApplicationLanguageChanged;
    }
}
