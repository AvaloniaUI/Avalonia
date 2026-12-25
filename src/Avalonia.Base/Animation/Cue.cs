using System;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Avalonia.Utilities;

namespace Avalonia.Animation
{
    /// <summary>
    /// Determines the time index for a <see cref="KeyFrame"/>. 
    /// </summary>
    [TypeConverter(typeof(CueTypeConverter))]
    public readonly record struct Cue : IEquatable<Cue>, IEquatable<double>, IParsable<Cue>, IFormattable
    {
        /// <summary>
        /// The normalized percent value, ranging from 0.0 to 1.0
        /// </summary>
        public double CueValue { get; }

        /// <summary>
        /// Sets a new <see cref="Cue"/> object.
        /// </summary>
        /// <param name="value"></param>
        public Cue(double value)
        {
            if (value <= 1 && value >= 0)
                CueValue = value;
            else
                throw new ArgumentException($"This cue object's value should be within or equal to 0.0 and 1.0");
        }

        /// <summary>
        /// Parses a string to a <see cref="Cue"/> object. A null culture means the current culture.
        /// </summary>
        public static Cue Parse(string value, CultureInfo? culture) =>
            Parse(value, (IFormatProvider)(culture ?? CultureInfo.CurrentCulture));

        /// <inheritdoc/>
        /// <summary>
        /// Parses a <see cref="Cue"/>. A null provider means the invariant culture.
        /// </summary>
        public static Cue Parse(string s, IFormatProvider? provider)
        {
            if (s is null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            return TryParse(s, provider, out var result) ? result : throw new FormatException($"Invalid Cue string \"{s}\"");
        }

        /// <inheritdoc/>
        /// <summary>
        /// Tries to parse a <see cref="Cue"/>. A null provider means the invariant culture.
        /// </summary>
        public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out Cue result)
        {
            if (double.TryParse(s.AsSpan().TrimEnd('%'), NumberStyles.Float, provider ?? CultureInfo.InvariantCulture, out var percentage) &&
                s is not null &&
                percentage is >= 0 and <= 100)
            {
                result = new Cue(percentage / 100d);
                return true;
            }

            result = default;
            return false;
        }

        /// <inheritdoc/>
        /// <summary>
        /// Returns the string representation of the cue as a percentage.
        /// </summary>
        public override string ToString() => ToString(null, null);

        /// <inheritdoc/>
        /// <summary>
        /// Formats the cue. Only the "G" format is supported. A null provider means the invariant culture.
        /// </summary>
        public string ToString(string? format, IFormatProvider? formatProvider)
        {
            PrimitiveFormatting.EnsureGeneralFormat(format);

            return string.Format(formatProvider ?? CultureInfo.InvariantCulture, "{0}%", CueValue * 100);
        }

        /// <summary>
        /// Checks for equality between a <see cref="Cue"/>
        /// and a <see cref="double"/> value.
        /// </summary>
        /// <param name="other"></param>
        /// <returns></returns>
        public bool Equals(double other)
        {
            return CueValue == other;
        }
    }

    public class CueTypeConverter : TypeConverter
    {
        public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType)
        {
            return sourceType == typeof(string);
        }

        public override object ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
        {
            return Cue.Parse((string)value, culture);
        }
    }
}
