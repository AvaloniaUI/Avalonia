using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Avalonia.Collections;
using Avalonia.Utilities;

namespace Avalonia.Media
{
    /// <summary>
    /// A collection that holds <see cref="TextDecoration"/> objects.
    /// </summary>
    public class TextDecorationCollection : AvaloniaList<TextDecoration>, IParsable<TextDecorationCollection>
    {
        public TextDecorationCollection()
        {
            
        }

        public TextDecorationCollection(IEnumerable<TextDecoration> textDecorations) : base(textDecorations)
        {
            
        }
        
        /// <summary>
        /// Parses a <see cref="TextDecorationCollection"/> string.
        /// </summary>
        /// <param name="s">The string.</param>
        /// <returns>The <see cref="TextDecorationCollection"/>.</returns>
        public static TextDecorationCollection Parse(string s) => Parse(s, null);

        /// <inheritdoc/>
        /// <summary>
        /// Parses a <see cref="TextDecorationCollection"/>. The provider is ignored.
        /// </summary>
        public static TextDecorationCollection Parse(string s, IFormatProvider? provider)
        {
            if (s is null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            return TryParse(s, provider, out var result) ? result : throw new FormatException($"Invalid text decoration string: '{s}'.");
        }

        /// <inheritdoc/>
        /// <summary>
        /// Tries to parse a <see cref="TextDecorationCollection"/>. The provider is ignored.
        /// </summary>
        public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, [MaybeNullWhen(false)] out TextDecorationCollection result)
        {
            result = null;

            if (s is null)
            {
                return false;
            }

            var locations = new List<TextDecorationLocation>();
            var tokenizer = new SpanStringTokenizer(s, ',');

            while (tokenizer.TryReadNext(out var name))
            {
                if (!SpanHelpers.TryParseEnum<TextDecorationLocation>(name, true, out var location) ||
                    locations.Contains(location))
                {
                    return false;
                }

                locations.Add(location);
            }

            if (!tokenizer.IsCompleted)
            {
                return false;
            }

            result = new TextDecorationCollection();

            foreach (var location in locations)
            {
                result.Add(new TextDecoration { Location = location });
            }

            return true;
        }
    }
}
