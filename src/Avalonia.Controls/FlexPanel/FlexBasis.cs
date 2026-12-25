using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Avalonia.Utilities;

namespace Avalonia.Controls
{
    /// <summary>
    /// Specifies the initial size of a flex item.
    /// </summary>
    public readonly partial struct FlexBasis : IEquatable<FlexBasis>, IParsable<FlexBasis>, IFormattable
    {
        /// <summary>
        /// Gets the value of the <see cref="FlexBasis"/>. The meaning of this value depends on the <see cref="FlexBasisKind"/>
        /// </summary>
        public double Value { get; }

        /// <summary>
        /// Gets the <see cref="FlexBasisKind"/>. This determines how the value affects the size of the flex item
        /// </summary>
        public FlexBasisKind Kind { get; }

        /// <summary>
        /// Initializes an instance of <see cref="FlexBasis"/> and sets the value and <see cref="FlexBasisKind"/>
        /// </summary>
        /// <param name="value">The value of the <see cref="FlexBasis"/></param>
        /// <param name="kind">The <see cref="FlexBasisKind">. This determines how the value affects the size of the flex item</see>/></param>
        /// <exception cref="ArgumentException"></exception>
        public FlexBasis(double value, FlexBasisKind kind)
        {
            if (value < 0 || double.IsNaN(value) || double.IsInfinity(value))
                throw new ArgumentException($"Invalid basis value: {value}", nameof(value));
            if (kind < FlexBasisKind.Auto || kind > FlexBasisKind.Relative)
                throw new ArgumentException($"Invalid basis kind: {kind}", nameof(kind));
            Value = value;
            Kind = kind;
        }

        /// <summary>
        /// Initializes an instance of <see cref="FlexBasis"/> and sets the absolute value
        /// </summary>
        /// <param name="value">The absolute value of the <see cref="FlexBasis"/></param>
        /// <exception cref="ArgumentException"></exception>
        public FlexBasis(double value) : this(value, FlexBasisKind.Absolute) { }

        /// <summary>
        /// Gets a <see cref="FlexBasis"/> instance that represents the "auto" value, which means the size of the flex item is determined by its content or other factors.
        /// </summary>
        public static FlexBasis Auto => new(0.0, FlexBasisKind.Auto);

        /// <summary>
        /// Gets a value indicating whether the <see cref="FlexBasis"/> is set to "auto".
        /// </summary>
        public bool IsAuto => Kind == FlexBasisKind.Auto;

        /// <summary>
        /// Gets a value indicating whether the <see cref="FlexBasis"/> is set to an absolute value.
        /// </summary>
        public bool IsAbsolute => Kind == FlexBasisKind.Absolute;

        /// <summary>
        /// Gets a value indicating whether the <see cref="FlexBasis"/> is set to a relative value.
        /// </summary>
        public bool IsRelative => Kind == FlexBasisKind.Relative;

        [SuppressMessage("ReSharper", "CompareOfFloatsByEqualityOperator")]
        public bool Equals(FlexBasis other) =>
            (IsAuto && other.IsAuto) || (Value == other.Value && Kind == other.Kind);

        public override bool Equals(object? obj) =>
            obj is FlexBasis other && Equals(other);

        public override int GetHashCode() =>
            (Value, Kind).GetHashCode();

        public static bool operator ==(FlexBasis left, FlexBasis right) =>
            left.Equals(right);

        public static bool operator !=(FlexBasis left, FlexBasis right) =>
            !left.Equals(right);

        public override string ToString() => ToString(null, null);

        /// <inheritdoc/>
        /// <summary>
        /// Formats the flex basis. Only the "G" format is supported. A null provider means the invariant culture.
        /// </summary>
        public string ToString(string? format, IFormatProvider? formatProvider)
        {
            PrimitiveFormatting.EnsureGeneralFormat(format);
            formatProvider ??= CultureInfo.InvariantCulture;

            return Kind switch
            {
                FlexBasisKind.Auto => "Auto",
                FlexBasisKind.Absolute => Value.ToString("G17", formatProvider),
                FlexBasisKind.Relative => (Value * 100).ToString("G17", formatProvider) + "%",
                _ => throw new InvalidOperationException(),
            };
        }

        /// <summary>
        /// Converts a string flex-basis value to a <see cref="FlexBasis"/> instance.
        /// </summary>
        /// <param name="str">The value to parse.</param>
        /// <returns></returns>
        public static FlexBasis Parse(string str) =>
            TryParse(str, null, out var result) ? result : throw new ArgumentException(GetParseErrorMessage(str), nameof(str));

        /// <inheritdoc/>
        /// <summary>
        /// Parses a <see cref="FlexBasis"/>. A null provider means the invariant culture.
        /// </summary>
        public static FlexBasis Parse(string s, IFormatProvider? provider)
        {
            if (s is null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            return TryParse(s, provider, out var result) ? result : throw new FormatException(GetParseErrorMessage(s));
        }

        /// <inheritdoc/>
        /// <summary>
        /// Tries to parse a <see cref="FlexBasis"/>. A null provider means the invariant culture.
        /// </summary>
        public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out FlexBasis result)
        {
            result = default;

            if (s is null)
            {
                return false;
            }

            if (string.Equals(s, "AUTO", StringComparison.OrdinalIgnoreCase))
            {
                result = Auto;
                return true;
            }

            provider ??= CultureInfo.InvariantCulture;
            var span = s.AsSpan().Trim();

            if (span.EndsWith("%") && double.TryParse(span[..^1], NumberStyles.AllowDecimalPoint, provider, out var percentage))
            {
                if (!double.IsFinite(percentage))
                {
                    return false;
                }

                result = new FlexBasis(percentage / 100, FlexBasisKind.Relative);
                return true;
            }

            if (double.TryParse(span, NumberStyles.Float, provider, out var value) && value >= 0 && double.IsFinite(value))
            {
                result = new FlexBasis(value, FlexBasisKind.Absolute);
                return true;
            }

            return false;
        }

        private static string GetParseErrorMessage(string? s) =>
            $"Value '{s}' is not a valid flex-basis value. Valid values are 'auto', a number (e.g., '100'), or a percentage (e.g., '50%').";
    }
}
