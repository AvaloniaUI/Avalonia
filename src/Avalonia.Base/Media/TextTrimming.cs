using System;
using System.Diagnostics.CodeAnalysis;
using Avalonia.Media.TextFormatting;

namespace Avalonia.Media
{
    /// <summary>
    /// Describes how text is trimmed when it overflows.
    /// </summary>
    public abstract class TextTrimming : IParsable<TextTrimming>
    {
        internal const string DefaultEllipsisChar = "\u2026";

        /// <summary>
        /// Text is not trimmed.
        /// </summary>
        public static TextTrimming None { get; } = new TextNoneTrimming();

        /// <summary>
        /// Text is trimmed at a character boundary. An ellipsis (...) is drawn in place of remaining text.
        /// </summary>
        public static TextTrimming CharacterEllipsis { get; } = new TextTrailingTrimming(DefaultEllipsisChar, false);

        /// <summary>
        /// Text is trimmed at a word boundary. An ellipsis (...) is drawn in place of remaining text.
        /// </summary>
        public static TextTrimming WordEllipsis { get; } = new TextTrailingTrimming(DefaultEllipsisChar, true);

        /// <summary>
        /// Text is trimmed after a given prefix length. An ellipsis (...) is drawn in between prefix and suffix and represents remaining text.
        /// </summary>
        public static TextTrimming PrefixCharacterEllipsis { get; } = new TextLeadingPrefixTrimming(DefaultEllipsisChar, 8);

        /// <summary>
        /// Text is trimmed at a character boundary starting from the beginning. An ellipsis (...) is drawn in place of remaining text.
        /// </summary>
        public static TextTrimming LeadingCharacterEllipsis { get; } = new TextLeadingPrefixTrimming(DefaultEllipsisChar, 0);

        /// <summary>
        /// Gets a text trimming strategy that inserts an ellipsis to indicate omitted segments in a path string.
        /// </summary>
        /// <remarks>Use this property to display long file or directory paths in a shortened form, with
        /// an ellipsis representing omitted segments. This is useful for UI scenarios where space is limited and the
        /// full path cannot be shown.</remarks>
        public static TextTrimming PathSegmentEllipsis { get; } = new TextPathSegmentTrimming(DefaultEllipsisChar);

        /// <summary>
        /// Creates properties that will be used for collapsing lines of text.
        /// </summary>
        /// <param name="createInfo">Contextual info about text that will be collapsed.</param>
        public abstract TextCollapsingProperties CreateCollapsingProperties(TextCollapsingCreateInfo createInfo);

        /// <summary>
        /// Parses a text trimming string. Names must match static properties defined in this class.
        /// </summary>
        /// <param name="s">The text trimming string.</param>
        /// <returns>The <see cref="TextTrimming"/>.</returns>
        public static TextTrimming Parse(string s) => Parse(s, null);

        /// <inheritdoc/>
        /// <summary>
        /// Parses a <see cref="TextTrimming"/>. The provider is ignored.
        /// </summary>
        public static TextTrimming Parse(string s, IFormatProvider? provider)
        {
            if (s is null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            return TryParse(s, provider, out var result) ? result : throw new FormatException($"Invalid text trimming string: '{s}'.");
        }

        /// <inheritdoc/>
        /// <summary>
        /// Tries to parse a <see cref="TextTrimming"/>. The provider is ignored.
        /// </summary>
        public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, [MaybeNullWhen(false)] out TextTrimming result)
        {
            bool Matches(string name) => name.Equals(s, StringComparison.OrdinalIgnoreCase);

            result =
                Matches(nameof(None)) ? None :
                Matches(nameof(CharacterEllipsis)) ? CharacterEllipsis :
                Matches(nameof(WordEllipsis)) ? WordEllipsis :
                Matches(nameof(PrefixCharacterEllipsis)) ? PrefixCharacterEllipsis :
                Matches(nameof(PathSegmentEllipsis)) ? PathSegmentEllipsis :
                null;

            return result is not null;
        }
    }
}
