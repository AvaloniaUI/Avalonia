using System;
using System.Globalization;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Metadata;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Avalonia.Platform
{
    /// <summary>
    /// A default implementation of <see cref="IPlatformSettings"/> for platforms.
    /// </summary>
    [PrivateApi]
    public class DefaultPlatformSettings : IPlatformSettings
    {
        private const int TouchTapSize = 10;
        private const int TouchDoubleTapSize = 50; // Default TouchModeN_DtapDist value on win32
        public virtual Size GetTapSize(PointerType type)
        {
            return type switch
            {
                PointerType.Touch or PointerType.Pen => new(TouchTapSize, TouchTapSize),
                _ => new(4, 4),
            };
        }

        public virtual Size GetDoubleTapSize(PointerType type)
        {
            return type switch
            {
                PointerType.Touch or PointerType.Pen => new(TouchDoubleTapSize, TouchDoubleTapSize),
                _ => new(4, 4),
            };
        }

        public virtual TimeSpan GetDoubleTapTime(PointerType type) => TimeSpan.FromMilliseconds(500);

        public virtual TimeSpan HoldWaitDuration => TimeSpan.FromMilliseconds(300);

        // Matches the default "lines to scroll at a time" / "characters to scroll"
        // values used by Windows (SPI_GETWHEELSCROLLLINES / SPI_GETWHEELSCROLLCHARS).
        public virtual int WheelScrollLines => 3;

        public virtual int WheelScrollCharacters => 3;

        public PlatformHotkeyConfiguration HotkeyConfiguration =>
            AvaloniaLocator.Current.GetRequiredService<PlatformHotkeyConfiguration>();

        public virtual string PreferredApplicationLanguage =>
            CultureInfo.InstalledUICulture.Name;

        public virtual PlatformColorValues GetColorValues()
        {
            return new PlatformColorValues
            {
                ThemeVariant = PlatformThemeVariant.Light
            };
        }

        public virtual event EventHandler<PlatformColorValues>? ColorValuesChanged;
        public virtual event EventHandler? PreferredApplicationLanguageChanged;

        protected void OnColorValuesChanged(PlatformColorValues colorValues)
        {
            Dispatcher.UIThread.Send(
                _ => ColorValuesChanged?.Invoke(this, colorValues));
        }

        protected void OnPreferredApplicationLanguageChanged()
        {
            Dispatcher.UIThread.Send(
                _ => PreferredApplicationLanguageChanged?.Invoke(this, EventArgs.Empty));
        }
    }
}
