using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Avalonia.Utilities;

namespace Avalonia.Media
{
    /// <summary>
    /// The <see cref="UnicodeRange"/> descripes a set of Unicode characters.
    /// </summary>
    public readonly record struct UnicodeRange : IParsable<UnicodeRange>, IFormattable
    {
        public readonly static UnicodeRange Default = Parse("0-10FFFD");

        private readonly UnicodeRangeSegment _single;
        private readonly IReadOnlyList<UnicodeRangeSegment>? _segments = null;

        public UnicodeRange(int start, int end)
        {
            _single = new UnicodeRangeSegment(start, end);
        }

        public UnicodeRange(UnicodeRangeSegment single)
        {
            _single = single;
        }

        public UnicodeRange(IReadOnlyList<UnicodeRangeSegment> segments)
        {
            if(segments is null || segments.Count == 0)
            {
                throw new ArgumentException(nameof(segments));
            }

            _single = segments[0];
            _segments = segments;
        }

        internal UnicodeRangeSegment Single => _single;

        internal IReadOnlyList<UnicodeRangeSegment>? Segments => _segments;

        /// <summary>
        /// Determines if given value is inside the range.
        /// </summary>
        /// <param name="value">The value to verify.</param>
        /// <returns>
        /// <c>true</c> If given value is inside the range, <c>false</c> otherwise.
        /// </returns>
        public bool IsInRange(int value)
        {
            if(_segments is null)
            {
                return _single.IsInRange(value);
            }

            foreach(var segment in _segments)
            {
                if (segment.IsInRange(value))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Parses a <see cref="UnicodeRange"/>.
        /// </summary>
        /// <param name="s">The string to parse.</param>
        /// <returns>The parsed <see cref="UnicodeRange"/>.</returns>
        /// <exception cref="FormatException"></exception>
        public static UnicodeRange Parse(string s) => Parse(s, null);

        /// <inheritdoc/>
        /// <summary>
        /// Parses a <see cref="UnicodeRange"/>. The provider is ignored.
        /// </summary>
        public static UnicodeRange Parse(string s, IFormatProvider? provider)
        {
            if (s is null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            return TryParse(s, provider, out var result) ? result : throw new FormatException("Could not parse specified Unicode range.");
        }

        /// <inheritdoc/>
        /// <summary>
        /// Tries to parse a <see cref="UnicodeRange"/>. The provider is ignored.
        /// </summary>
        public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out UnicodeRange result)
        {
            result = default;

            if (string.IsNullOrEmpty(s))
            {
                return false;
            }

            var parts = s.Split(',');

            if (parts.Length == 1)
            {
                if (!UnicodeRangeSegment.TryParse(parts[0], null, out var single))
                {
                    return false;
                }

                result = new UnicodeRange(single);
                return true;
            }

            var segments = new UnicodeRangeSegment[parts.Length];

            for (int i = 0; i < parts.Length; i++)
            {
                if (!UnicodeRangeSegment.TryParse(parts[i].Trim(), null, out segments[i]))
                {
                    return false;
                }
            }

            result = new UnicodeRange(segments);
            return true;
        }

        /// <inheritdoc/>
        /// <summary>
        /// Returns the string representation of the range, e.g. <c>U+0-FF, U+20AC</c>.
        /// </summary>
        public override string ToString() => _segments is null ? _single.ToString() : string.Join(", ", _segments.Select(x => x.ToString()));

        /// <inheritdoc/>
        /// <summary>
        /// Formats the range. Only the "G" format is supported. The provider is ignored.
        /// </summary>
        public string ToString(string? format, IFormatProvider? formatProvider)
        {
            PrimitiveFormatting.EnsureGeneralFormat(format);
            return ToString();
        }
    }

    public readonly record struct UnicodeRangeSegment : IParsable<UnicodeRangeSegment>, IFormattable
    {
        private static readonly Regex s_regex = new Regex(@"^(?:[uU]\+)?(?:([0-9a-fA-F](?:[0-9a-fA-F?]{1,5})?))$", RegexOptions.Compiled);

        public UnicodeRangeSegment(int start, int end)
        {
            Start = start;
            End = end;
        }

        /// <summary>
        /// Get the start of the segment.
        /// </summary>
        public int Start { get; }

        /// <summary>
        /// Get the end of the segment.
        /// </summary>
        public int End { get; }

        /// <summary>
        /// Determines if given value is inside the range segment.
        /// </summary>
        /// <param name="value">The value to verify.</param>
        /// <returns>
        /// <c>true</c> If given value is inside the range segment, <c>false</c> otherwise.
        /// </returns>
        public bool IsInRange(int value)
        {
            return Start <= value && value <= End;
        }

        /// <summary>
        /// Parses a <see cref="UnicodeRangeSegment"/>.
        /// </summary>
        /// <param name="s">The string to parse.</param>
        /// <returns>The parsed <see cref="UnicodeRangeSegment"/>.</returns>
        /// <exception cref="FormatException"></exception>
        public static UnicodeRangeSegment Parse(string s) => Parse(s, null);

        /// <inheritdoc/>
        /// <summary>
        /// Parses a <see cref="UnicodeRangeSegment"/>. The provider is ignored.
        /// </summary>
        public static UnicodeRangeSegment Parse(string s, IFormatProvider? provider)
        {
            if (s is null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            return TryParse(s, provider, out var result) ? result : throw new FormatException("Could not parse specified Unicode range segment.");
        }

        /// <inheritdoc/>
        /// <summary>
        /// Tries to parse a <see cref="UnicodeRangeSegment"/>. The provider is ignored.
        /// </summary>
        public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out UnicodeRangeSegment result)
        {
            result = default;

            if (string.IsNullOrEmpty(s))
            {
                return false;
            }

            var parts = s.Split('-');

            int start, end;

            switch (parts.Length)
            {
                case 1:
                    {
                        //e.g. U+20, U+3F U+30??
                        var single = s_regex.Match(parts[0]);

                        if (!single.Success)
                        {
                            return false;
                        }

                        var value = single.Groups[1].Value;

                        if (!value.Contains('?'))
                        {
                            start = ParseHex(value);
                            end = start;
                        }
                        else
                        {
                            start = ParseHex(value.Replace('?', '0'));
                            end = ParseHex(value.Replace('?', 'F'));
                        }
                        break;
                    }
                case 2:
                    {
                        var first = s_regex.Match(parts[0]);
                        var second = s_regex.Match(parts[1]);

                        // The regex accepts wildcards, but they are only valid without an explicit end.
                        if (!first.Success || !second.Success || s.Contains('?'))
                        {
                            return false;
                        }

                        start = ParseHex(first.Groups[1].Value);
                        end = ParseHex(second.Groups[1].Value);
                        break;
                    }
                default:
                    return false;
            }

            result = new UnicodeRangeSegment(start, end);
            return true;

            static int ParseHex(string value) => int.Parse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }

        /// <inheritdoc/>
        /// <summary>
        /// Returns the string representation of the segment, e.g. <c>U+0-10FFFD</c>.
        /// </summary>
        public override string ToString() => Start == End ?
            string.Create(CultureInfo.InvariantCulture, $"U+{Start:X}") :
            string.Create(CultureInfo.InvariantCulture, $"U+{Start:X}-{End:X}");

        /// <inheritdoc/>
        /// <summary>
        /// Formats the segment. Only the "G" format is supported. The provider is ignored.
        /// </summary>
        public string ToString(string? format, IFormatProvider? formatProvider)
        {
            PrimitiveFormatting.EnsureGeneralFormat(format);
            return ToString();
        }
    }
}
