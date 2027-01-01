#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Avalonia.Media;
using Avalonia.Media.Fonts;
using Avalonia.Media.TextFormatting;
using Avalonia.Platform;
using Avalonia.UnitTests;
using Xunit;

namespace Avalonia.Skia.UnitTests.Media.TextFormatting
{
    /// <summary>
    /// A symbol font resolves 'B' to whatever pictograph it encodes at U+F042. That is right for text set
    /// in the font and wrong for text set in another font that merely lacks the letter.
    /// </summary>
    public class SymbolFontFallbackTests
    {
        private const string TextFontAsset =
            "resm:Avalonia.Skia.UnitTests.Assets.NotoMono-Regular.ttf?assembly=Avalonia.Skia.UnitTests";

        private const string TextFamily = "Noto Mono";

        // Sorts before the text font, so the cache sweep prefers it whenever it counts as covering.
        private const string SymbolFamily = "A Symbols";

        // Like Marlett, maps no space.
        private const string NoSpaceFamily = "B Symbols Without Space";

        // Like an icon font, maps private-use codes only.
        private const string IconFamily = "C Icons";

        [Fact]
        public void Text_An_Icon_Font_Lacks_Does_Not_Fall_Back_To_A_Symbol_Font()
        {
            using (Start())
            {
                Assert.Equal([(IconFamily, "\uE72B"), (TextFamily, " Back 10")], Itemize("\uE72B Back 10", IconFamily));
            }
        }

        [Fact]
        public void Text_After_A_Run_In_A_Symbol_Font_Does_Not_Reuse_It()
        {
            using (Start())
            {
                Assert.Equal([(TextFamily, "Back")], Itemize("Back", IconFamily, previousFamily: SymbolFamily));
            }
        }

        [Fact]
        public void Symbol_Fallback_Run_Ends_Where_The_Text_Starts()
        {
            using (Start())
            {
                // U+F042 itself is a code the symbol font maps, so it is a valid substitute for that one.
                Assert.Equal([(SymbolFamily, "\uF042"), (TextFamily, "Back")], Itemize("\uF042Back", IconFamily));
            }
        }

        [Fact]
        public void Text_Set_In_A_Symbol_Font_Uses_It()
        {
            using (Start())
            {
                Assert.Equal([(SymbolFamily, "Back 10\tB")], Itemize("Back 10\tB", SymbolFamily));
            }
        }

        [Fact]
        public void Symbol_Font_Listed_In_The_Font_Family_Is_Used()
        {
            using (Start())
            {
                var family = $"fonts:SystemFonts#{IconFamily}, fonts:SystemFonts#{SymbolFamily}";

                Assert.Equal([(IconFamily, "\uE72B"), (SymbolFamily, "Back")],
                    Itemize("\uE72BBack", new Typeface(new FontFamily(family)), null));
            }
        }

        [Fact]
        public void Configured_Symbol_Fallback_Only_Serves_The_Codes_It_Maps()
        {
            var options = new FontManagerOptions
            {
                FontFallbacks = [new FontFallback { FontFamily = new FontFamily($"fonts:SystemFonts#{SymbolFamily}") }]
            };

            using (Start(options))
            {
                Assert.Equal([(SymbolFamily, "\uF042"), (TextFamily, "Back")], Itemize("\uF042Back", IconFamily));
            }
        }

        [Fact]
        public void Symbol_Font_Offered_By_The_Platform_Is_Rejected_Without_Blocking_Later_Matches()
        {
            using (Start())
            {
                var collection = new PlatformFallbackCollection(CreateSymbolFont(SymbolFamily, 0xF020));

                Assert.False(collection.TryMatchCharacter('B', FontStyle.Normal, FontWeight.Normal,
                    FontStretch.Normal, null, CultureInfo.InvariantCulture, out _));

                collection.Match = CreateFont(TextFamily, encodingId: 1, 0x20, 0x7E);

                Assert.True(collection.TryMatchCharacter('B', FontStyle.Normal, FontWeight.Normal,
                    FontStretch.Normal, null, CultureInfo.InvariantCulture, out var match));
                Assert.Contains(TextFamily, match.FontFamily.Name);
            }
        }

        [Fact]
        public void Tab_Falls_Back_When_The_Font_Has_No_Space()
        {
            using (Start())
            {
                Assert.Equal([(NoSpaceFamily, "0"), (TextFamily, "\t"), (NoSpaceFamily, "r")],
                    Itemize("0\tr", NoSpaceFamily));
            }
        }

        [Fact]
        public void Tab_Stays_In_A_Font_That_Has_A_Space()
        {
            using (Start())
            {
                Assert.Equal([(TextFamily, "a\tb")], Itemize("a\tb", TextFamily));
            }
        }

        private static List<(string Family, string Text)> Itemize(string text, string family,
            string? previousFamily = null)
            => Itemize(text, new Typeface($"fonts:SystemFonts#{family}"),
                previousFamily is null ? null : new Typeface($"fonts:SystemFonts#{previousFamily}"));

        private static List<(string Family, string Text)> Itemize(string text, Typeface typeface, Typeface? previous)
        {
            var results = FormattingObjectPool.Instance.TextRunLists.Rent();

            try
            {
                TextRunProperties? previousProperties =
                    previous is null ? null : new GenericTextRunProperties(previous.Value);

                new TextCharacters(text, new GenericTextRunProperties(typeface)).GetShapeableCharacters(
                    text.AsMemory(), 0, FontManager.Current, ref previousProperties, results);

                var runs = new List<(string, string)>();

                foreach (var run in results)
                {
                    var runFamily = run.Properties!.CachedGlyphTypeface.FamilyName;

                    // A space forms a run of its own when the fallback search is repeated for the word
                    // after it, which says nothing about the font that was chosen.
                    if (runs.Count > 0 && runs[^1].Item1 == runFamily)
                    {
                        runs[^1] = (runFamily, runs[^1].Item2 + run.Text);
                    }
                    else
                    {
                        runs.Add((runFamily, run.Text.ToString()));
                    }
                }

                return runs;
            }
            finally
            {
                FormattingObjectPool.RentedList<TextRun>? toReturn = results;
                FormattingObjectPool.Instance.TextRunLists.Return(ref toReturn);
            }
        }

        private static GlyphTypeface CreateSymbolFont(string family, int firstCode)
            => CreateFont(family, encodingId: 0, firstCode, 0xF0FF);

        private static GlyphTypeface CreateFont(string family, ushort encodingId, int firstCode, int lastCode)
        {
            var glyphTypeface = SyntheticFont.FromAsset(TextFontAsset)
                .ReplaceCmapWithRange(encodingId, firstCode, lastCode, firstGlyph: 3)
                .ReplaceFamilyName(family)
                .CreateGlyphTypeface();

            Assert.Equal(family, glyphTypeface.FamilyName);

            return glyphTypeface;
        }

        private static IDisposable Start(FontManagerOptions? options = null)
        {
            var disposable = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface
                .With(renderInterface: new PlatformRenderInterface()));

            var fontManagerImpl = new CustomFontManagerImpl();

            AvaloniaLocator.CurrentMutable.Bind<IFontManagerImpl>().ToConstant(fontManagerImpl);

            if (options is not null)
            {
                AvaloniaLocator.CurrentMutable.Bind<FontManagerOptions>().ToConstant(options);
            }

            var fontManager = new FontManager(fontManagerImpl);

            AvaloniaLocator.CurrentMutable.Bind<FontManager>().ToConstant(fontManager);

            fontManager.AddFontCollection(new CuratedSystemFontCollection());

            return disposable;
        }

        private sealed class CuratedSystemFontCollection : FontCollectionBase
        {
            public CuratedSystemFontCollection()
            {
                TryAddFontSource(new Uri(TextFontAsset));
                TryAddGlyphTypeface(CreateSymbolFont(SymbolFamily, 0xF020));
                TryAddGlyphTypeface(CreateSymbolFont(NoSpaceFamily, 0xF030));
                TryAddGlyphTypeface(CreateFont(IconFamily, encodingId: 1, 0xE700, 0xE7FF));
            }

            public override Uri Key => FontManager.SystemFontsKey;
        }

        private sealed class PlatformFallbackCollection(GlyphTypeface match) : FontCollectionBase
        {
            public GlyphTypeface Match { get; set; } = match;

            public override Uri Key { get; } = new("fonts:platform", UriKind.Absolute);

            protected override bool TryMatchCharacterFromPlatform(int codepoint, FontCollectionKey key,
                string? familyName, CultureInfo? culture, [NotNullWhen(true)] out GlyphTypeface? glyphTypeface)
            {
                glyphTypeface = Match;

                return true;
            }
        }
    }
}
