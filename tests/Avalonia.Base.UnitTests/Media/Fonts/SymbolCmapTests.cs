using Avalonia.Media;
using Avalonia.UnitTests;
using Xunit;

namespace Avalonia.Base.UnitTests.Media.Fonts
{
    /// <summary>
    /// Fonts such as Symbol and Wingdings carry only a Windows Symbol (3,0) cmap subtable whose
    /// code points live in U+F020..U+F0FF. Text written against them uses the Latin-1 code points
    /// U+0020..U+00FF, which must resolve to the same glyphs.
    /// </summary>
    public class SymbolCmapTests
    {
        internal const int FirstSymbolCode = 0xF020;
        internal const int LastSymbolCode = 0xF0FF;
        internal const int FirstSymbolGlyph = 3;

        [Fact]
        public void Latin1_Code_Point_Resolves_To_The_Symbol_Glyph()
        {
            var map = CreateSymbolTypeface().CharacterToGlyphMap;

            Assert.Equal(FirstSymbolGlyph, map[0xF020]);
            Assert.Equal(map[0xF020], map[' ']);
            Assert.Equal(map[0xF0B7], map[0xB7]);
            Assert.Equal(map[0xF0B7], map.GetGlyph(0xB7));
            Assert.True(map.ContainsGlyph(' '));
            Assert.True(map.TryGetGlyph(0xB7, out var glyph));
            Assert.Equal(map[0xF0B7], glyph);
        }

        [Fact]
        public void Bulk_Lookup_Resolves_Latin1_Code_Points()
        {
            var map = CreateSymbolTypeface().CharacterToGlyphMap;

            var codePoints = new[] { 'A', 0xF041, ' ', 0x2022 };
            var glyphs = new ushort[codePoints.Length];

            map.GetGlyphs(codePoints, glyphs);

            Assert.Equal(map[0xF041], glyphs[0]);
            Assert.Equal(map[0xF041], glyphs[1]);
            Assert.Equal(map[0xF020], glyphs[2]);
            Assert.Equal(0, glyphs[3]);
        }

        [Theory]
        [InlineData(0x09)]   // no glyph at U+F009
        [InlineData(0x1F)]
        [InlineData(0x100)]  // above Latin-1
        [InlineData(0x2022)]
        public void Code_Points_Without_A_Symbol_Glyph_Are_Not_Mapped(int codePoint)
        {
            var map = CreateSymbolTypeface().CharacterToGlyphMap;

            Assert.Equal(0, map[codePoint]);
            Assert.False(map.ContainsGlyph(codePoint));
            Assert.False(map.TryGetGlyph(codePoint, out _));
        }

        [Fact]
        public void Unicode_Subtable_Does_Not_Remap_Into_The_Symbol_Range()
        {
            // A Unicode (3,1) subtable that happens to map U+F041 must not make 'A' resolve to it.
            var font = SyntheticFont.FromAsset(SyntheticFont.Assets.InterRegular)
                .ReplaceCmapWithRange(encodingId: 1, 0xF041, 0xF041, FirstSymbolGlyph);

            var map = font.TryCreateGlyphTypeface()!.CharacterToGlyphMap;

            Assert.Equal(FirstSymbolGlyph, map[0xF041]);
            Assert.Equal(0, map['A']);
            Assert.False(map.ContainsGlyph('A'));
        }

        [Fact]
        public void Symbol_Font_Without_A_Space_Glyph_Keeps_Its_Codes_Aligned()
        {
            // Like Marlett: the lowest code is U+F030, which is the glyph of '0'.
            var map = CreateSymbolTypeface(0xF030, 0xF0FF).CharacterToGlyphMap;

            Assert.Equal(FirstSymbolGlyph, map[0xF030]);
            Assert.Equal(map[0xF030], map['0']);
            Assert.Equal(map[0xF072], map['r']);
            Assert.Equal(0, map[' ']);
            Assert.False(map.ContainsGlyph(' '));
        }

        [Fact]
        public void Symbol_Glyphs_Outside_The_F000_Page_Are_Not_Aliased()
        {
            // HarfBuzz only looks at U+F000..U+F0FF, so resolving another page would promise glyphs that
            // shaping does not produce.
            var map = CreateSymbolTypeface(0xF120, 0xF1FF).CharacterToGlyphMap;

            Assert.Equal(FirstSymbolGlyph, map[0xF120]);
            Assert.Equal(0, map[' ']);
            Assert.False(map.ContainsGlyph('A'));
        }

        [Fact]
        public void Only_Codes_Resolved_Through_The_F000_Page_Are_Symbol_Aliases()
        {
            var map = CreateSymbolTypeface(0xF030, 0xF0FF).CharacterToGlyphMap;

            Assert.True(map.IsSymbolAlias('A'));
            Assert.False(map.IsSymbolAlias(0xF041)); // mapped directly
            Assert.False(map.IsSymbolAlias(' '));    // no glyph at all
            Assert.False(map.IsSymbolAlias(0x2022));
        }

        internal static GlyphTypeface CreateSymbolTypeface() => CreateSymbolTypeface(FirstSymbolCode, LastSymbolCode);

        internal static GlyphTypeface CreateSymbolTypeface(int firstCode, int lastCode)
        {
            var font = SyntheticFont.FromAsset(SyntheticFont.Assets.InterRegular)
                .ReplaceCmapWithRange(encodingId: 0, firstCode, lastCode, FirstSymbolGlyph);

            var typeface = font.TryCreateGlyphTypeface();

            Assert.NotNull(typeface);

            return typeface!;
        }
    }
}
