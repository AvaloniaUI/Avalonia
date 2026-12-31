#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using Avalonia.Media;
using Avalonia.Media.Fonts;
using Avalonia.Platform;
using Avalonia.UnitTests;
using SkiaSharp;
using Xunit;

namespace Avalonia.Skia.UnitTests.Media
{
    /// <summary>
    /// A face the platform reaches through character fallback, but not by the family name the face
    /// reports, is used for fallback and never answers a request for that name.
    /// </summary>
    /// <remarks>
    /// Android lists each language face of its CJK font collection as a fallback family with a
    /// generated name, so a request for the family a face reports in its name table finds nothing,
    /// while character fallback answers with that very face.
    /// </remarks>
    public class FallbackFaceFamilyNameTests
    {
        // The family the CJK test font reports in its name table.
        private const string CjkFamily = "Noto Sans JP";

        // The name the platform lists the CJK test font under, in the form Android generates.
        private const string CjkPlatformFamily = "8a##fallback";

        private const string DefaultFamily = "Inter";

        // U+4E2D, covered only by the CJK test font.
        private const int CjkCodepoint = 0x4E2D;

        // The weight the CJK test font declares in its OS/2 table.
        private const FontWeight CjkFileWeight = FontWeight.Thin;

        [Theory]
        [InlineData(CjkFamily)]
        [InlineData(null)]
        public void Fallback_Face_Should_Resolve_After_Its_Family_Name_Failed_To_Match(string? requestedFamily)
        {
            using (Start())
            {
                Assert.False(FontManager.Current.SystemFonts.TryGetGlyphTypeface(CjkFamily, FontStyle.Normal,
                    FontWeight.Normal, FontStretch.Normal, out _));

                AssertFallbackResolves(FontWeight.Normal, requestedFamily);
            }
        }

        [Theory]
        [InlineData(false, FontWeight.Normal)]
        [InlineData(true, FontWeight.Normal)]
        [InlineData(false, CjkFileWeight)]
        [InlineData(true, CjkFileWeight)]
        public void Fallback_Face_Should_Not_Answer_A_Request_For_Its_Family_Name(bool requestNameFirst,
            FontWeight weight)
        {
            using (Start())
            {
                var named = new Typeface(new FontFamily($"{CjkFamily}, Missing Family"), FontStyle.Normal, weight);

                if (requestNameFirst)
                {
                    AssertResolvesToDefault(named);
                }

                AssertFallbackResolves(weight, CjkFamily);
                AssertFallbackResolves(weight, null);

                AssertResolvesToDefault(named);
                AssertResolvesToDefault(new Typeface(CjkFamily, FontStyle.Normal, weight));
            }
        }

        [Theory]
        [InlineData(FontWeight.Medium, CjkFileWeight)]
        [InlineData(FontWeight.Light, CjkFileWeight)]
        [InlineData(CjkFileWeight, FontWeight.Medium)]
        public void Fallback_Face_Should_Resolve_At_Every_Weight_In_Any_Order(FontWeight first, FontWeight second)
        {
            using (Start())
            {
                AssertFallbackResolves(first, null);

                // The platform lists the same file at every weight, and its face for the first weight
                // is not its answer for the second one.
                var glyphTypeface = AssertFallbackResolves(second, null);

                Assert.Equal(second, glyphTypeface.PlatformTypeface.Weight);
            }
        }

        [Fact]
        public void Fallback_Should_Ask_The_Platform_Once_Per_Request()
        {
            var platform = new FallbackOnlyFontManagerImpl();

            using (Start(platform))
            {
                for (var i = 0; i < 3; i++)
                {
                    AssertFallbackResolves(FontWeight.Medium, null);
                    AssertFallbackResolves(CjkFileWeight, null);
                }

                Assert.Equal(2, platform.CharacterMatches);
            }
        }

        [Fact]
        public void Cached_Fallback_Face_Should_Serve_Another_Script_Without_The_Platform()
        {
            var platform = new FallbackOnlyFontManagerImpl();

            using (Start(platform))
            {
                AssertFallbackResolves(FontWeight.Normal, null);

                // U+3042, a Hiragana letter, belongs to another script than the ideograph.
                Assert.True(FontManager.Current.TryMatchCharacter(0x3042, FontStyle.Normal, FontWeight.Normal,
                    FontStretch.Normal, null, null, out var typeface));
                Assert.True(FontManager.Current.TryGetGlyphTypeface(typeface, out var glyphTypeface));
                Assert.Equal(CjkFamily, glyphTypeface.FamilyName);
                Assert.Equal(1, platform.CharacterMatches);
            }
        }

        private static IDisposable Start(FallbackOnlyFontManagerImpl? platform = null) => UnitTestApplication.Start(
            TestServices.MockPlatformRenderInterface.With(fontManagerImpl: platform ?? new FallbackOnlyFontManagerImpl()));

        private static GlyphTypeface AssertFallbackResolves(FontWeight weight, string? requestedFamily)
        {
            var fontFamily = requestedFamily is null ? null : new FontFamily(requestedFamily);

            Assert.True(FontManager.Current.TryMatchCharacter(CjkCodepoint, FontStyle.Normal, weight,
                FontStretch.Normal, fontFamily, null, out var typeface));
            Assert.Equal(weight, typeface.Weight);

            Assert.True(FontManager.Current.TryGetGlyphTypeface(typeface, out var glyphTypeface));
            Assert.Equal(CjkFamily, glyphTypeface.FamilyName);
            Assert.True(glyphTypeface.CharacterToGlyphMap.ContainsGlyph(CjkCodepoint));

            return glyphTypeface;
        }

        private static void AssertResolvesToDefault(Typeface typeface)
        {
            Assert.True(FontManager.Current.TryGetGlyphTypeface(typeface, out var glyphTypeface));
            Assert.Equal(DefaultFamily, glyphTypeface.FamilyName);
        }

        /// <summary>
        /// Font manager that lists its CJK face under a generated family name at every weight, the way
        /// Android lists the faces of its CJK font collection.
        /// </summary>
        private sealed class FallbackOnlyFontManagerImpl : IFontManagerImpl
        {
            public int CharacterMatches { get; private set; }

            public string GetDefaultFontFamilyName() => DefaultFamily;

            public string[] GetInstalledFontFamilyNames(bool checkForUpdates = false) => [DefaultFamily];

            public bool TryCreateGlyphTypeface(string familyName, FontStyle style, FontWeight weight,
                FontStretch stretch, [NotNullWhen(true)] out IPlatformTypeface? platformTypeface)
            {
                platformTypeface = familyName switch
                {
                    DefaultFamily => Create(DefaultFamily, "Assets.Inter-Regular.ttf", weight),
                    CjkPlatformFamily => Create(CjkPlatformFamily, "Fonts.NotoSansJP-Subset.ttf", weight),
                    _ => null
                };

                return platformTypeface is not null;
            }

            public bool TryMatchCharacter(int codepoint, FontStyle fontStyle, FontWeight fontWeight,
                FontStretch fontStretch, string? familyName, CultureInfo? culture,
                [NotNullWhen(true)] out IPlatformTypeface? platformTypeface)
            {
                CharacterMatches++;

                platformTypeface = Create(CjkPlatformFamily, "Fonts.NotoSansJP-Subset.ttf", fontWeight);

                return true;
            }

            public bool TryCreateGlyphTypeface(Stream stream, FontSimulations fontSimulations,
                [NotNullWhen(true)] out IPlatformTypeface? platformTypeface)
            {
                platformTypeface = null;

                return false;
            }

            public bool TryGetFamilyTypefaces(string familyName,
                [NotNullWhen(true)] out IReadOnlyList<Typeface>? familyTypefaces)
            {
                familyTypefaces = familyName is DefaultFamily or CjkPlatformFamily ? [new Typeface(familyName)] : null;

                return familyTypefaces is not null;
            }

            private static IPlatformTypeface Create(string familyName, string font, FontWeight weight)
            {
                var assetLoader = AvaloniaLocator.Current.GetRequiredService<IAssetLoader>();

                using var stream = assetLoader.Open(
                    new Uri($"resm:Avalonia.Skia.UnitTests.{font}?assembly=Avalonia.Skia.UnitTests"));

                return new ListedTypeface(familyName, weight,
                    new SkiaTypeface(SKTypeface.FromStream(stream), FontSimulations.None));
            }
        }

        /// <summary>A typeface under the family name and weight the platform lists it with.</summary>
        private sealed class ListedTypeface(string familyName, FontWeight weight, IPlatformTypeface inner)
            : IPlatformTypeface
        {
            public string FamilyName => familyName;

            public FontWeight Weight => weight;

            public FontStyle Style => inner.Style;

            public FontStretch Stretch => inner.Stretch;

            public FontSimulations FontSimulations => inner.FontSimulations;

            public bool TryGetTable(OpenTypeTag tag, out ReadOnlyMemory<byte> table) => inner.TryGetTable(tag, out table);

            public bool TryGetStream([NotNullWhen(true)] out Stream? stream) => inner.TryGetStream(out stream);

            public void Dispose() => inner.Dispose();
        }
    }
}
