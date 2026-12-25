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
    /// Represents the radii of a rectangle's corners.
    /// </summary>
#if !BUILDTASK
    public
#endif
    readonly struct CornerRadius : IEquatable<CornerRadius>
#if !BUILDTASK
        , IParsable<CornerRadius>
#endif
        , IFormattable
    {
        public CornerRadius(double uniformRadius)
        {
            TopLeft = TopRight = BottomLeft = BottomRight = uniformRadius;

        }
        public CornerRadius(double top, double bottom)
        {
            TopLeft = TopRight = top;
            BottomLeft = BottomRight = bottom;
        }
        public CornerRadius(double topLeft, double topRight, double bottomRight, double bottomLeft)
        {
            TopLeft = topLeft;
            TopRight = topRight;
            BottomRight = bottomRight;
            BottomLeft = bottomLeft;
        }

        /// <summary>
        /// Radius of the top left corner.
        /// </summary>
        public double TopLeft { get; }

        /// <summary>
        /// Radius of the top right corner.
        /// </summary>
        public double TopRight { get; }

        /// <summary>
        /// Radius of the bottom right corner.
        /// </summary>
        public double BottomRight { get; }

        /// <summary>
        /// Radius of the bottom left corner.
        /// </summary>
        public double BottomLeft { get; }

        /// <summary>
        /// Gets a value indicating whether all corner radii are equal.
        /// </summary>
        public bool IsUniform => TopLeft.Equals(TopRight) && BottomLeft.Equals(BottomRight) && TopRight.Equals(BottomRight);

        /// <summary>
        /// Returns a boolean indicating whether the corner radius is equal to the other given corner radius.
        /// </summary>
        /// <param name="other">The other corner radius to test equality against.</param>
        /// <returns>True if this corner radius is equal to other; False otherwise.</returns>
        public bool Equals(CornerRadius other)
        {
            // ReSharper disable CompareOfFloatsByEqualityOperator
            return TopLeft == other.TopLeft &&
                   TopRight == other.TopRight &&
                   BottomRight == other.BottomRight &&
                   BottomLeft == other.BottomLeft;
            // ReSharper restore CompareOfFloatsByEqualityOperator
        }

        /// <summary>
        /// Returns a boolean indicating whether the given Object is equal to this corner radius instance.
        /// </summary>
        /// <param name="obj">The Object to compare against.</param>
        /// <returns>True if the Object is equal to this corner radius; False otherwise.</returns>
        public override bool Equals(object? obj) => obj is CornerRadius other && Equals(other);

        public override int GetHashCode()
        {
            return TopLeft.GetHashCode() ^ TopRight.GetHashCode() ^ BottomLeft.GetHashCode() ^ BottomRight.GetHashCode();
        }

        public override string ToString() => ToString(null, null);

        /// <inheritdoc/>
        /// <summary>
        /// Formats the corner radius. Only the "G" format is supported. A null provider means the invariant culture.
        /// </summary>
        public string ToString(string? format, IFormatProvider? formatProvider)
        {
            PrimitiveFormatting.EnsureGeneralFormat(format);
            formatProvider ??= CultureInfo.InvariantCulture;

            var separator = PrimitiveFormatting.GetSeparator(formatProvider);

            return string.Concat(
                TopLeft.ToString(formatProvider), separator,
                TopRight.ToString(formatProvider), separator,
                BottomRight.ToString(formatProvider), separator,
                BottomLeft.ToString(formatProvider));
        }

        public static CornerRadius Parse(string s) => Parse(s, null);

        /// <inheritdoc/>
        /// <summary>
        /// Parses a <see cref="CornerRadius"/>. A null provider means the invariant culture.
        /// </summary>
        public static CornerRadius Parse(string s, IFormatProvider? provider)
        {
            if (s is null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            return TryParse(s, provider, out var result) ? result : throw new FormatException("Invalid CornerRadius.");
        }

        /// <inheritdoc/>
        /// <summary>
        /// Tries to parse a <see cref="CornerRadius"/>. A null provider means the invariant culture.
        /// </summary>
        public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out CornerRadius result)
        {
            result = default;

            if (s is null)
            {
                return false;
            }

            var tokenizer = new SpanStringTokenizer(s, provider ?? CultureInfo.InvariantCulture);

            if (!tokenizer.TryReadNextDouble(out var v0))
            {
                return false;
            }

            if (tokenizer.IsCompleted)
            {
                result = new CornerRadius(v0);
                return true;
            }

            if (!tokenizer.TryReadNextDouble(out var v1))
            {
                return false;
            }

            if (tokenizer.IsCompleted)
            {
                result = new CornerRadius(v0, v1);
                return true;
            }

            if (!tokenizer.TryReadNextDouble(out var v2) ||
                !tokenizer.TryReadNextDouble(out var v3) ||
                !tokenizer.IsCompleted)
            {
                return false;
            }

            result = new CornerRadius(v0, v1, v2, v3);
            return true;
        }

        public static bool operator ==(CornerRadius left, CornerRadius right)
        {
            return left.Equals(right);
        }

        public static bool operator !=(CornerRadius left, CornerRadius right)
        {
            return !(left == right);
        }
    }
}
