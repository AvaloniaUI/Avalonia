using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Avalonia.Media.Fonts.Tables.Cmap
{
    /// <summary>
    /// Provides a read-only mapping from Unicode code points to glyph identifiers for a font's character map (cmap)
    /// table.
    /// </summary>
    /// <remarks>This struct enables efficient lookup of glyph IDs corresponding to Unicode code points,
    /// supporting both Format 4 (BMP) and Format 12 (Unicode full repertoire) cmap subtables. 
    /// </remarks>
#pragma warning disable CA1815 // Override equals not needed for readonly struct
    public readonly struct CharacterToGlyphMap
#pragma warning restore CA1815 // Override equals not needed for readonly struct
    {
        private readonly CmapFormat4Table? _format4;
        private readonly CmapFormat12Or13Table? _format12Or13;

        // Fonts with only a Windows Symbol (3,0) subtable, such as Symbol and Wingdings, encode their
        // glyphs at U+F000..U+F0FF, while text written against them uses the single-byte code points.
        // A code point up to U+00FF the subtable does not map directly resolves at U+F000 + code point.
        // HarfBuzz applies the same rule, so glyph lookups and shaping agree on what the font covers.
        private readonly bool _isSymbol;

        private const int SymbolPageBase = 0xF000;
        private const int LastSymbolAlias = 0xFF;

        internal CmapFormat Format { get; }

        /// <summary>
        /// Initializes a new instance of the CharacterToGlyphMap class using the specified Format 4 cmap table.
        /// </summary>
        /// <param name="table">The Format 4 cmap table that provides character-to-glyph mapping data. Cannot be null.</param>
        /// <param name="isSymbol">Whether the table is a Windows Symbol (3,0) subtable, whose code points up to U+00FF
        /// resolve at U+F000 plus the code point when it does not map them directly.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal CharacterToGlyphMap(CmapFormat4Table table, bool isSymbol = false)
        {
            Format = CmapFormat.Format4;
            _format4 = table;
            _format12Or13 = null;
            _isSymbol = isSymbol;
        }

        /// <summary>
        /// Initializes a new instance of the CharacterToGlyphMap class using the specified Format 12 character-to-glyph
        /// mapping table.
        /// </summary>
        /// <param name="table">The Format 12 or 13 cmap table that defines the mapping from Unicode code points to glyph indices. Cannot be null.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal CharacterToGlyphMap(CmapFormat12Or13Table table)
        {
            Format = table.Format;
            _format12Or13 = table;
            _format4 = null;
            _isSymbol = false;
        }

        /// <summary>
        /// Gets the glyph index associated with the specified Unicode code point.
        /// </summary>
        /// <param name="codePoint">The Unicode code point for which to retrieve the glyph index.</param>
        /// <returns>The glyph index corresponding to the specified code point.</returns>
        public ushort this[int codePoint]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => GetGlyph(codePoint);
        }

        /// <summary>
        /// Retrieves the glyph index that corresponds to the specified Unicode code point.
        /// </summary>
        /// <param name="codePoint">The Unicode code point for which to obtain the glyph index.</param>
        /// <returns>The glyph index associated with the specified code point. Returns 0 if the code point is not mapped to any
        /// glyph.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ushort GetGlyph(int codePoint)
        {
            var glyphId = Format switch
            {
                CmapFormat.Format4 => _format4!.GetGlyph(codePoint),
                CmapFormat.Format12 or CmapFormat.Format13 => _format12Or13!.GetGlyph(codePoint),
                _ => (ushort)0
            };

            if (glyphId == 0 && _isSymbol)
            {
                TryGetSymbolAliasGlyph(codePoint, out glyphId);
            }

            return glyphId;
        }

        /// <summary>
        /// Determines whether the character map contains a glyph for the specified Unicode code point.
        /// </summary>
        /// <param name="codePoint">The Unicode code point to check for the presence of a corresponding glyph.</param>
        /// <returns>true if a glyph exists for the specified code point; otherwise, false.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool ContainsGlyph(int codePoint)
        {
            var contains = Format switch
            {
                CmapFormat.Format4 => _format4!.ContainsGlyph(codePoint),
                CmapFormat.Format12 or CmapFormat.Format13 => _format12Or13!.ContainsGlyph(codePoint),
                _ => false
            };

            return contains || _isSymbol && TryGetSymbolAliasGlyph(codePoint, out _);
        }

        /// <summary>
        /// Determines whether the code point has a glyph only because a Windows Symbol subtable encodes one at
        /// U+F000 plus the code point.
        /// </summary>
        /// <remarks>Such a glyph is a pictograph and not the character itself: 'B' is a hand in Wingdings. It is
        /// what text set in that font asks for, but it makes the font unsuitable as a substitute for another one.</remarks>
        internal bool IsSymbolAlias(int codePoint)
            => _isSymbol && !_format4!.ContainsGlyph(codePoint) && TryGetSymbolAliasGlyph(codePoint, out _);

        /// <summary>
        /// Determines whether the font covers the code point, optionally leaving out symbol aliases.
        /// </summary>
        /// <param name="codePoint">The Unicode code point to check.</param>
        /// <param name="allowSymbolAlias">Whether a glyph found through <see cref="IsSymbolAlias"/> counts. Only a font
        /// the text asks for may use one.</param>
        internal bool ContainsGlyph(int codePoint, bool allowSymbolAlias)
            => TryGetGlyph(codePoint, out _) && (allowSymbolAlias || !IsSymbolAlias(codePoint));

        /// <summary>
        /// Maps a sequence of Unicode code points to their corresponding glyph IDs using the current character mapping
        /// format.
        /// </summary>
        /// <remarks>If the current character mapping format is not supported, all entries in <paramref
        /// name="glyphIds"/> are set to zero. The mapping is performed in place, and the method does not allocate
        /// additional memory.</remarks>
        /// <param name="codePoints">A read-only span of Unicode code points to be mapped to glyph IDs.</param>
        /// <param name="glyphIds">A span in which the resulting glyph IDs are written. Must be at least as long as <paramref
        /// name="codePoints"/>.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void GetGlyphs(ReadOnlySpan<int> codePoints, Span<ushort> glyphIds)
        {
            switch (Format)
            {
                case CmapFormat.Format4:
                    _format4!.GetGlyphs(codePoints, glyphIds);

                    if (_isSymbol)
                    {
                        ResolveSymbolAliases(codePoints, glyphIds);
                    }

                    return;
                case CmapFormat.Format12:
                case CmapFormat.Format13:
                    _format12Or13!.GetGlyphs(codePoints, glyphIds);
                    return;
                default:
                    glyphIds.Clear();
                    return;
            }
        }

        /// <summary>
        /// Attempts to retrieve the glyph identifier corresponding to the specified Unicode code point.
        /// </summary>
        /// <param name="codePoint">The Unicode code point for which to obtain the glyph identifier.</param>
        /// <param name="glyphId">When this method returns, contains the glyph identifier associated with the specified code point, if found;
        /// otherwise, zero. This parameter is passed uninitialized.</param>
        /// <returns>true if a glyph identifier was found for the specified code point; otherwise, false.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)] 
        public bool TryGetGlyph(int codePoint, out ushort glyphId) 
        { 
            switch (Format)
            { 
                case CmapFormat.Format4:
                    return _format4!.TryGetGlyph(codePoint, out glyphId)
                        || _isSymbol && TryGetSymbolAliasGlyph(codePoint, out glyphId);
                case CmapFormat.Format12 or CmapFormat.Format13: return _format12Or13!.TryGetGlyph(codePoint, out glyphId);
                default: glyphId = 0; return false; 
            } 
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private bool TryGetSymbolAliasGlyph(int codePoint, out ushort glyphId)
        {
            if ((uint)codePoint > LastSymbolAlias)
            {
                glyphId = 0;

                return false;
            }

            return _format4!.TryGetGlyph(SymbolPageBase + codePoint, out glyphId);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void ResolveSymbolAliases(ReadOnlySpan<int> codePoints, Span<ushort> glyphIds)
        {
            for (var i = 0; i < codePoints.Length; i++)
            {
                if (glyphIds[i] == 0 && TryGetSymbolAliasGlyph(codePoints[i], out var glyphId))
                {
                    glyphIds[i] = glyphId;
                }
            }
        }

        /// <summary>
        /// Returns an enumerator that iterates through all code point ranges mapped by this instance.
        /// </summary>
        /// <returns>A <see cref="CodepointRangeEnumerator"/> that can be used to enumerate the mapped code point ranges.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)] 
        public CodepointRangeEnumerator GetMappedRanges() 
        { 
            return new CodepointRangeEnumerator(Format, _format4, _format12Or13);
        }

        /// <summary>
        /// Exposes the character-to-glyph map as an <see cref="IReadOnlyDictionary{TKey, TValue}"/>.
        /// </summary>
        /// <remarks>This method returns a lightweight wrapper that provides dictionary-like access to the glyph mappings.
        /// The wrapper does not allocate memory for storing all mappings; instead, it dynamically computes keys and values
        /// from the underlying cmap table using the mapped code point ranges and the GetGlyph method.</remarks>
        /// <returns>An <see cref="IReadOnlyDictionary{TKey, TValue}"/> view of this character-to-glyph map.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IReadOnlyDictionary<int, ushort> AsReadOnlyDictionary()
        {
            return new CharacterToGlyphMapDictionary(this);
        }
    }
}
