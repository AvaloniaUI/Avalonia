using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
#if !BUILDTASK
using Avalonia.Animation.Animators;
#endif
using Avalonia.Utilities;

namespace Avalonia
{
    /// <summary>
    /// Defines the reference point units of an <see cref="RelativePoint"/> or 
    /// <see cref="RelativeRect"/>.
    /// </summary>
#if !BUILDTASK
    public
#endif
    enum RelativeUnit
    {
        /// <summary>
        /// The point is expressed as a fraction of the containing element's size.
        /// </summary>
        Relative,

        /// <summary>
        /// The point is absolute (i.e. in pixels).
        /// </summary>
        Absolute,
    }

    /// <summary>
    /// Defines a point that may be defined relative to a containing element.
    /// </summary>
#if !BUILDTASK
    public
#endif
    readonly struct RelativePoint : IEquatable<RelativePoint>
#if !BUILDTASK
        , IParsable<RelativePoint>
#endif
        , IFormattable
    {
        /// <summary>
        /// A point at the top left of the containing element.
        /// </summary>
        public static readonly RelativePoint TopLeft = new RelativePoint(0, 0, RelativeUnit.Relative);

        /// <summary>
        /// A point at the center of the containing element.
        /// </summary>
        public static readonly RelativePoint Center = new RelativePoint(0.5, 0.5, RelativeUnit.Relative);

        /// <summary>
        /// A point at the bottom right of the containing element.
        /// </summary>
        public static readonly RelativePoint BottomRight = new RelativePoint(1, 1, RelativeUnit.Relative);

        private readonly Point _point;

        private readonly RelativeUnit _unit;

        /// <summary>
        /// Initializes a new instance of the <see cref="RelativePoint"/> struct.
        /// </summary>
        /// <param name="x">The X point.</param>
        /// <param name="y">The Y point</param>
        /// <param name="unit">The unit.</param>
        public RelativePoint(double x, double y, RelativeUnit unit)
            : this(new Point(x, y), unit)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="RelativePoint"/> struct.
        /// </summary>
        /// <param name="point">The point.</param>
        /// <param name="unit">The unit.</param>
        public RelativePoint(Point point, RelativeUnit unit)
        {
            _point = point;
            _unit = unit;
        }

        /// <summary>
        /// Gets the point.
        /// </summary>
        public Point Point => _point;

        /// <summary>
        /// Gets the unit.
        /// </summary>
        public RelativeUnit Unit => _unit;

        /// <summary>
        /// Checks for equality between two <see cref="RelativePoint"/>s.
        /// </summary>
        /// <param name="left">The first point.</param>
        /// <param name="right">The second point.</param>
        /// <returns>True if the points are equal; otherwise false.</returns>
        public static bool operator ==(RelativePoint left, RelativePoint right)
        {
            return left.Equals(right);
        }

        /// <summary>
        /// Checks for inequality between two <see cref="RelativePoint"/>s.
        /// </summary>
        /// <param name="left">The first point.</param>
        /// <param name="right">The second point.</param>
        /// <returns>True if the points are unequal; otherwise false.</returns>
        public static bool operator !=(RelativePoint left, RelativePoint right)
        {
            return !left.Equals(right);
        }

        /// <summary>
        /// Checks if the <see cref="RelativePoint"/> equals another object.
        /// </summary>
        /// <param name="obj">The other object.</param>
        /// <returns>True if the objects are equal, otherwise false.</returns>
        public override bool Equals(object? obj) => obj is RelativePoint other && Equals(other);

        /// <summary>
        /// Checks if the <see cref="RelativePoint"/> equals another point.
        /// </summary>
        /// <param name="p">The other point.</param>
        /// <returns>True if the objects are equal, otherwise false.</returns>
        public bool Equals(RelativePoint p)
        {
            return Unit == p.Unit && Point == p.Point;
        }

        /// <summary>
        /// Gets a hashcode for a <see cref="RelativePoint"/>.
        /// </summary>
        /// <returns>A hash code.</returns>
        public override int GetHashCode()
        {
            unchecked
            {
                return (_point.GetHashCode() * 397) ^ (int)_unit;
            }
        }

        /// <summary>
        /// Converts a <see cref="RelativePoint"/> into pixels.
        /// </summary>
        /// <param name="size">The size of the visual.</param>
        /// <returns>The origin point in pixels.</returns>
        public Point ToPixels(Size size)
        {
            return _unit == RelativeUnit.Absolute ?
                _point :
                new Point(_point.X * size.Width, _point.Y * size.Height);
        }
        
#if !BUILDTASK
        /// <summary>
        /// Converts a <see cref="RelativePoint"/> into pixels.
        /// </summary>
        /// <param name="rect">The bounding box of the rendering primitive.</param>
        /// <returns>The origin point in pixels.</returns>
        public Point ToPixels(Rect rect)
        {
            return _unit == RelativeUnit.Absolute
                ? _point
                : new Point(rect.X + _point.X * rect.Width, rect.Y + _point.Y * rect.Height);
        }
#endif
        /// <summary>
        /// Parses a <see cref="RelativePoint"/> string.
        /// </summary>
        /// <param name="s">The string.</param>
        /// <returns>The parsed <see cref="RelativePoint"/>.</returns>
        public static RelativePoint Parse(string s) => Parse(s, null);

        /// <inheritdoc/>
        /// <summary>
        /// Parses a <see cref="RelativePoint"/>. A null provider means the invariant culture.
        /// </summary>
        public static RelativePoint Parse(string s, IFormatProvider? provider)
        {
            if (s is null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            return TryParse(s, provider, out var result) ? result : throw new FormatException("Invalid RelativePoint. If one coordinate is relative, all must be.");
        }

        /// <inheritdoc/>
        /// <summary>
        /// Tries to parse a <see cref="RelativePoint"/>. A null provider means the invariant culture.
        /// </summary>
        public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out RelativePoint result)
        {
            result = default;

            if (s is null)
            {
                return false;
            }

            provider ??= CultureInfo.InvariantCulture;
            var tokenizer = new SpanStringTokenizer(s, provider);

            if (!tokenizer.TryReadNext(out var x) ||
                !tokenizer.TryReadNext(out var y) ||
                !tokenizer.IsCompleted)
            {
                return false;
            }

            var isRelative = x[x.Length - 1] == '%';

            if (!TryParseCoordinate(x, isRelative, provider, out var xValue) ||
                !TryParseCoordinate(y, isRelative, provider, out var yValue))
            {
                return false;
            }

            result = new RelativePoint(xValue, yValue, isRelative ? RelativeUnit.Relative : RelativeUnit.Absolute);
            return true;
        }

        internal static bool TryParseCoordinate(ReadOnlySpan<char> token, bool isRelative, IFormatProvider provider, out double value)
        {
            if (isRelative)
            {
                if (token[token.Length - 1] != '%')
                {
                    value = 0;
                    return false;
                }

                token = token.Slice(0, token.Length - 1);
            }

            if (!token.TryParseDouble(NumberStyles.Float, provider, out value))
            {
                return false;
            }

            if (isRelative)
            {
                value *= 0.01;
            }

            return true;
        }

        /// <summary>
        /// Returns a String representing this RelativePoint instance.
        /// </summary>
        /// <returns>The string representation.</returns>
        public override string ToString() => ToString(null, null);

        /// <inheritdoc/>
        /// <summary>
        /// Formats the point. Only the "G" format is supported. A null provider means the invariant culture.
        /// </summary>
        public string ToString(string? format, IFormatProvider? formatProvider)
        {
            PrimitiveFormatting.EnsureGeneralFormat(format);
            formatProvider ??= CultureInfo.InvariantCulture;

            return _unit == RelativeUnit.Absolute ?
                _point.ToString(null, formatProvider) :
                string.Format(
                    formatProvider,
                    "{0}%{2} {1}%",
                    _point.X * 100, _point.Y * 100,
                    SpanStringTokenizer.GetSeparatorFromFormatProvider(formatProvider));
        }
    }
}
