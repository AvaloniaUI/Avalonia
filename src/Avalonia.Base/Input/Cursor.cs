using System;
using System.Diagnostics.CodeAnalysis;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

#nullable enable

namespace Avalonia.Input
{
    public enum StandardCursorType
    {
        Arrow,
        Ibeam,
        Wait,
        Cross,
        UpArrow,
        SizeWestEast,
        SizeNorthSouth,
        SizeAll,
        No,
        Hand,
        AppStarting,
        Help,
        TopSide,
        BottomSide,
        LeftSide,
        RightSide,
        TopLeftCorner,
        TopRightCorner,
        BottomLeftCorner,
        BottomRightCorner,
        DragMove,
        DragCopy,
        DragLink,
        None,
        
        // Not available in GTK directly, see https://www.pixelbeat.org/programming/x_cursors/
        // We might enable them later, preferably, by loading pixmax directly from theme with fallback image
        // SizeNorthWestSouthEast,
        // SizeNorthEastSouthWest,
    }

    public class Cursor : IDisposable, IParsable<Cursor>
    {
        public static readonly Cursor Default = new Cursor(StandardCursorType.Arrow);
        private readonly string _name;

        private Cursor(ICursorImpl platformImpl, string name)
        {
            PlatformImpl = platformImpl;
            _name = name;
        }

        public Cursor(StandardCursorType cursorType)
            : this(GetCursorFactory().GetCursor(cursorType), cursorType.ToString())
        {
        }

        public Cursor(Bitmap cursor, PixelPoint hotSpot)
            : this(GetCursorFactory().CreateCursor(cursor, hotSpot), "BitmapCursor")
        {
        }

        internal ICursorImpl PlatformImpl { get; }

        public void Dispose() => PlatformImpl.Dispose();

        public static Cursor Parse(string s) => Parse(s, null);

        /// <inheritdoc/>
        /// <summary>
        /// Parses a <see cref="Cursor"/>. The provider is ignored.
        /// </summary>
        public static Cursor Parse(string s, IFormatProvider? provider)
        {
            if (s is null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            return TryParse(s, provider, out var result) ? result : throw new FormatException($"Unrecognized cursor type '{s}'.");
        }

        /// <inheritdoc/>
        /// <summary>
        /// Tries to parse a <see cref="Cursor"/>. The provider is ignored.
        /// </summary>
        public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, [MaybeNullWhen(false)] out Cursor result)
        {
            result = Enum.TryParse<StandardCursorType>(s, true, out var type) ? new Cursor(type) : null;
            return result is not null;
        }

        private static ICursorFactory GetCursorFactory()
        {
            return AvaloniaLocator.Current.GetRequiredService<ICursorFactory>();
        }

        public override string ToString()
        {
            return _name;
        }
    }
}
