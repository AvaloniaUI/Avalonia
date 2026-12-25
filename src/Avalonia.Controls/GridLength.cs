using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Avalonia.Utilities;

namespace Avalonia.Controls
{
    /// <summary>
    /// Defines the valid units for a <see cref="GridLength"/>.
    /// </summary>
#if !BUILDTASK
    public
#endif
    enum GridUnitType
    {
        /// <summary>
        /// The row or column is auto-sized to fit its content.
        /// </summary>
        Auto = 0,

        /// <summary>
        /// The row or column is sized in device independent pixels.
        /// </summary>
        Pixel = 1,

        /// <summary>
        /// The row or column is sized as a weighted proportion of available space.
        /// </summary>
        Star = 2,
    }

    /// <summary>
    /// Holds the width or height of a <see cref="Grid"/>'s column and row definitions.
    /// </summary>
#if !BUILDTASK
    public
#endif
    struct GridLength : IEquatable<GridLength>
#if !BUILDTASK
        , IParsable<GridLength>
#endif
        , IFormattable
    {
        private readonly GridUnitType _type;

        private readonly double _value;

        /// <summary>
        /// Initializes a new instance of the <see cref="GridLength"/> struct.
        /// </summary>
        /// <param name="value">The size of the GridLength in device independent pixels.</param>
        public GridLength(double value)
            : this(value, GridUnitType.Pixel)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="GridLength"/> struct.
        /// </summary>
        /// <param name="value">The size of the GridLength.</param>
        /// <param name="type">The unit of the GridLength.</param>
        public GridLength(double value, GridUnitType type)
        {
            if (value < 0 || double.IsNaN(value) || double.IsInfinity(value))
            {
                throw new ArgumentException("Invalid value", nameof(value));
            }

            if (type < GridUnitType.Auto || type > GridUnitType.Star)
            {
                throw new ArgumentException("Invalid value", nameof(type));
            }

            _type = type;
            _value = value;
        }

        /// <summary>
        /// Gets an instance of <see cref="GridLength"/> that indicates that a row or column should
        /// auto-size to fit its content.
        /// </summary>
        public static GridLength Auto => new GridLength(0, GridUnitType.Auto);

        /// <summary>
        /// Gets an instance of <see cref="GridLength"/> that indicates that a row or column should
        /// fill its content.
        /// </summary>
        public static GridLength Star => new GridLength(1, GridUnitType.Star);

        /// <summary>
        /// Gets the unit of the <see cref="GridLength"/>.
        /// </summary>
        public GridUnitType GridUnitType => _type;

        /// <summary>
        /// Gets a value that indicates whether the <see cref="GridLength"/> has a <see cref="GridUnitType"/> of Pixel.
        /// </summary>
        public bool IsAbsolute => _type == GridUnitType.Pixel;

        /// <summary>
        /// Gets a value that indicates whether the <see cref="GridLength"/> has a <see cref="GridUnitType"/> of Auto.
        /// </summary>
        public bool IsAuto => _type == GridUnitType.Auto;

        /// <summary>
        /// Gets a value that indicates whether the <see cref="GridLength"/> has a <see cref="GridUnitType"/> of Star.
        /// </summary>
        public bool IsStar => _type == GridUnitType.Star;

        /// <summary>
        /// Gets the length.
        /// </summary>
        public double Value => _value;

        /// <summary>
        /// Compares two GridLength structures for equality.
        /// </summary>
        /// <param name="a">The first GridLength.</param>
        /// <param name="b">The second GridLength.</param>
        /// <returns>True if the structures are equal, otherwise false.</returns>
        public static bool operator ==(GridLength a, GridLength b)
        {
            return (a.IsAuto && b.IsAuto) || (a._value == b._value && a._type == b._type);
        }

        /// <summary>
        /// Compares two GridLength structures for inequality.
        /// </summary>
        /// <param name="gl1">The first GridLength.</param>
        /// <param name="gl2">The first GridLength.</param>
        /// <returns>True if the structures are unequal, otherwise false.</returns>
        public static bool operator !=(GridLength gl1, GridLength gl2)
        {
            return !(gl1 == gl2);
        }

        /// <summary>
        /// Determines whether the <see cref="GridLength"/> is equal to the specified object.
        /// </summary>
        /// <param name="o">The object with which to test equality.</param>
        /// <returns>True if the objects are equal, otherwise false.</returns>
        public override bool Equals(object? o)
        {
            if (o == null)
            {
                return false;
            }

            if (!(o is GridLength))
            {
                return false;
            }

            return this == (GridLength)o;
        }

        /// <summary>
        /// Compares two GridLength structures for equality.
        /// </summary>
        /// <param name="gridLength">The structure with which to test equality.</param>
        /// <returns>True if the structures are equal, otherwise false.</returns>
        public bool Equals(GridLength gridLength)
        {
            return this == gridLength;
        }

        /// <summary>
        /// Gets a hash code for the GridLength.
        /// </summary>
        /// <returns>The hash code.</returns>
        public override int GetHashCode()
        {
            return _value.GetHashCode() ^ _type.GetHashCode();
        }

        /// <summary>
        /// Gets a string representation of the <see cref="GridLength"/>.
        /// </summary>
        /// <returns>The string representation.</returns>
        public override string ToString() => ToString(null, null);

        /// <inheritdoc/>
        /// <summary>
        /// Formats the grid length. Only the "G" format is supported. A null provider means the invariant culture.
        /// </summary>
        public string ToString(string? format, IFormatProvider? formatProvider)
        {
            PrimitiveFormatting.EnsureGeneralFormat(format);

            if (IsAuto)
            {
                return "Auto";
            }

            string s = _value.ToString(formatProvider ?? CultureInfo.InvariantCulture);
            return IsStar ? s + "*" : s;
        }

        /// <summary>
        /// Parses a string to return a <see cref="GridLength"/>.
        /// </summary>
        /// <param name="s">The string.</param>
        /// <returns>The <see cref="GridLength"/>.</returns>
        public static GridLength Parse(string s) => Parse(s, null);

        /// <inheritdoc/>
        /// <summary>
        /// Parses a <see cref="GridLength"/>. A null provider means the invariant culture.
        /// </summary>
        public static GridLength Parse(string s, IFormatProvider? provider)
        {
            if (s is null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            return TryParse(s, provider, out var result) ? result : throw new FormatException($"Invalid GridLength: '{s}'.");
        }

        /// <inheritdoc/>
        /// <summary>
        /// Tries to parse a <see cref="GridLength"/>. A null provider means the invariant culture.
        /// </summary>
        public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out GridLength result)
        {
            result = default;

            if (s is null)
            {
                return false;
            }

            if (s.Equals("Auto", StringComparison.OrdinalIgnoreCase))
            {
                result = Auto;
                return true;
            }

            var unit = GridUnitType.Pixel;
            var token = s.AsSpan();

            if (token.Length > 0 && token[token.Length - 1] == '*')
            {
                unit = GridUnitType.Star;
                token = token.Slice(0, token.Length - 1).Trim();

                if (token.IsEmpty)
                {
                    result = Star;
                    return true;
                }
            }

            if (!token.TryParseDouble(NumberStyles.Float | NumberStyles.AllowThousands, provider ?? CultureInfo.InvariantCulture, out var value) ||
                value < 0 || double.IsNaN(value) || double.IsInfinity(value))
            {
                return false;
            }

            result = new GridLength(value, unit);
            return true;
        }

        /// <summary>
        /// Parses a string to return a collection of <see cref="GridLength"/>s.
        /// </summary>
        /// <param name="s">The string.</param>
        /// <returns>The <see cref="GridLength"/>.</returns>
        public static IEnumerable<GridLength> ParseLengths(string s)
        {
            var result = new List<GridLength>();

            using (var tokenizer = new SpanStringTokenizer(s, CultureInfo.InvariantCulture))
            {
                while (tokenizer.TryReadString(out var item))
                {
                    result.Add(Parse(item));
                }
            }

            return result;
        }
    }
}
