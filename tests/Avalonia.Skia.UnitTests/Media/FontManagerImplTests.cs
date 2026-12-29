#nullable enable

using System;
using System.Collections.Generic;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.UnitTests;
using Avalonia.NSkia;
using Xunit;
using static Avalonia.Media.Fonts.Tables.OS2Table;

namespace Avalonia.Skia.UnitTests.Media
{
    public class FontManagerImplTests
    {
        private const FontSelectionFlags Regular = FontSelectionFlags.REGULAR;

        [Fact]
        public void Should_Report_A_Platform_Bold_For_A_Static_Regular_Face_Reported_Bold()
        {
            Assert.Equal(FontSimulations.Bold, FontManagerImpl.GetPlatformSimulations(700, SkFontStyle.Slant.Upright,
                400, Regular, isVariable: false, hasSlantAxis: false));
        }

        [Fact]
        public void Should_Report_A_Platform_Oblique_For_A_Static_Upright_Face_Reported_Slanted()
        {
            Assert.Equal(FontSimulations.Oblique, FontManagerImpl.GetPlatformSimulations(400,
                SkFontStyle.Slant.Oblique, 400, Regular, isVariable: false, hasSlantAxis: false));
        }

        [Theory]
        [InlineData(700, 700, (int)FontSelectionFlags.BOLD)]
        [InlineData(700, 7, (int)FontSelectionFlags.REGULAR)]
        [InlineData(600, 600, (int)FontSelectionFlags.REGULAR)]
        public void Should_Not_Report_A_Platform_Bold_For_A_Static_Face_Designed_Bold(int reportedWeight,
            int weightClass, int fsSelection)
        {
            Assert.Equal(FontSimulations.None, FontManagerImpl.GetPlatformSimulations(reportedWeight,
                SkFontStyle.Slant.Upright, weightClass, (FontSelectionFlags)fsSelection, isVariable: false, hasSlantAxis: false));
        }

        [Theory]
        [InlineData((int)SkFontStyle.Slant.Italic, (int)FontSelectionFlags.ITALIC)]
        [InlineData((int)SkFontStyle.Slant.Oblique, (int)FontSelectionFlags.OBLIQUE)]
        public void Should_Not_Report_A_Platform_Oblique_For_A_Static_Face_Designed_Slanted(int slant,
            int fsSelection)
        {
            Assert.Equal(FontSimulations.None, FontManagerImpl.GetPlatformSimulations(400, (SkFontStyle.Slant)slant, 400, (FontSelectionFlags)fsSelection,
                isVariable: false, hasSlantAxis: false));
        }

        [Theory]
        [InlineData(600)]
        [InlineData(700)]
        [InlineData(900)]
        public void Should_Not_Report_A_Platform_Bold_For_A_Variable_Face_Instance(int reportedWeight)
        {
            // The OS/2 table of a variable font describes its default instance only.
            Assert.Equal(FontSimulations.None, FontManagerImpl.GetPlatformSimulations(reportedWeight,
                SkFontStyle.Slant.Upright, 400, Regular, isVariable: true, hasSlantAxis: false));
        }

        [Fact]
        public void Should_Report_A_Platform_Oblique_For_A_Variable_Face_Without_A_Slant_Axis()
        {
            Assert.Equal(FontSimulations.Oblique, FontManagerImpl.GetPlatformSimulations(700,
                SkFontStyle.Slant.Oblique, 400, Regular, isVariable: true, hasSlantAxis: false));
        }

        [Theory]
        [InlineData((int)SkFontStyle.Slant.Italic)]
        [InlineData((int)SkFontStyle.Slant.Oblique)]
        public void Should_Not_Report_A_Platform_Oblique_For_A_Variable_Face_With_A_Slant_Axis(
            int slant)
        {
            Assert.Equal(FontSimulations.None, FontManagerImpl.GetPlatformSimulations(400, (SkFontStyle.Slant)slant, 400, Regular,
                isVariable: true, hasSlantAxis: true));
        }

        [Theory]
        [InlineData(FontSimulations.Bold, (int)SkFontStyle.Weight.Normal)]
        [InlineData(FontSimulations.Oblique, (int)SkFontStyle.Weight.Bold)]
        [InlineData(FontSimulations.Bold | FontSimulations.Oblique, (int)SkFontStyle.Weight.Normal)]
        public void Should_Request_The_Designed_Face_Of_A_Typeface_The_Platform_Simulated(
            FontSimulations platformSimulations, int expectedWeight)
        {
            using (UnitTestApplication.Start(TestServices.MockPlatformRenderInterface))
            {
                using var matched = LoadTypeface(ArefBoldUri);

                Assert.True(FontManagerImpl.TryGetDesignedFaceStyle(matched, platformSimulations,
                    out var designedStyle));

                // A weight the platform did not simulate is the face's own and is requested again.
                Assert.Equal(expectedWeight, designedStyle.GetWeight());
                Assert.Equal(SkFontStyle.Slant.Upright, designedStyle.GetSlant());
                Assert.Equal(matched.FontStyle.GetWidth(), designedStyle.GetWidth());
            }
        }

        [Fact]
        public void Should_Not_Request_Another_Face_For_A_Typeface_The_Platform_Did_Not_Simulate()
        {
            using (UnitTestApplication.Start(TestServices.MockPlatformRenderInterface))
            {
                using var matched = LoadTypeface(ArefBoldUri);

                Assert.False(FontManagerImpl.TryGetDesignedFaceStyle(matched, FontSimulations.None, out _));
            }
        }

        [Theory]
        [InlineData(FontStyle.Normal)]
        [InlineData(FontStyle.Italic)]
        public void Should_Keep_The_Designed_Bold_Face_Of_A_Colour_Font_Family(FontStyle style)
        {
            using (UnitTestApplication.Start(TestServices.MockPlatformRenderInterface))
            {
                var bold = LoadTypeface(ArefBoldUri);

                using var typeface = FontManagerImpl.CreatePlatformTypeface(bold, style, FontWeight.Bold,
                    FontStretch.Normal);

                Assert.Same(bold, typeface.SKTypeface);
                Assert.Equal(FontWeight.Bold, typeface.Weight);
                Assert.Equal(FontSimulations.None, typeface.FontSimulations & FontSimulations.Bold);
            }
        }

        [Theory]
        [InlineData(FontStyle.Normal, 700, FontSimulations.Bold)]
        [InlineData(FontStyle.Italic, 400, FontSimulations.Oblique)]
        [InlineData(FontStyle.Italic, 700, FontSimulations.Bold | FontSimulations.Oblique)]
        public void Should_Simulate_A_Colour_Font_Face_Matched_To_A_Bold_Or_Slanted_Request(FontStyle style,
            int weight, FontSimulations expectedSimulations)
        {
            using (UnitTestApplication.Start(TestServices.MockPlatformRenderInterface))
            {
                var regular = LoadTypeface(ArefRegularUri);

                using var typeface = FontManagerImpl.CreatePlatformTypeface(regular, style, (FontWeight)weight,
                    FontStretch.Normal);

                Assert.Same(regular, typeface.SKTypeface);
                Assert.Equal(expectedSimulations, typeface.FontSimulations);
                Assert.Equal((FontWeight)weight, typeface.Weight);
                Assert.Equal(style, typeface.Style);
            }
        }

        [Theory]
        [InlineData(FontSimulations.Bold)]
        [InlineData(FontSimulations.Oblique)]
        [InlineData(FontSimulations.Bold | FontSimulations.Oblique)]
        public void Should_Simulate_A_Colour_Font_Face_Created_From_A_Stream(FontSimulations simulations)
        {
            using (UnitTestApplication.Start(TestServices.MockPlatformRenderInterface))
            {
                var assetLoader = AvaloniaLocator.Current.GetRequiredService<IAssetLoader>();

                using var stream = assetLoader.Open(new Uri(ArefRegularUri, UriKind.Absolute));

                Assert.True(new FontManagerImpl().TryCreateGlyphTypeface(stream, simulations, out var typeface));

                using (typeface)
                {
                    Assert.Equal(simulations, typeface.FontSimulations);
                }
            }
        }

        [LinuxFact("Only FreeType loads a Type 1 font from a stream.")]
        public void Should_Wrap_A_Face_Without_A_Table_Directory()
        {
            using (UnitTestApplication.Start(TestServices.MockPlatformRenderInterface))
            {
                var type1 = LoadTypeface(Type1Uri);

                Assert.Equal(0, type1.CountTables());
                Assert.False(SkiaTypeface.IsColorFont(type1));

                using var typeface = FontManagerImpl.CreatePlatformTypeface(type1, FontStyle.Italic,
                    FontWeight.Bold, FontStretch.Normal);

                Assert.Equal(FontSimulations.None, typeface.PlatformSimulations);
                Assert.Equal(FontSimulations.Bold | FontSimulations.Oblique, typeface.FontSimulations);
            }
        }

        [LinuxFact("Only FreeType loads a Type 1 font from a stream.")]
        public void Should_Not_Create_A_Glyph_Typeface_For_A_Face_Without_A_Table_Directory()
        {
            using (UnitTestApplication.Start(TestServices.MockPlatformRenderInterface))
            {
                var type1 = LoadTypeface(Type1Uri);

                using var typeface = FontManagerImpl.CreatePlatformTypeface(type1, FontStyle.Normal,
                    FontWeight.Normal, FontStretch.Normal);

                // A system font collection skips the face when no glyph typeface can read its cmap.
                Assert.Null(GlyphTypeface.TryCreate(typeface));
            }
        }

        private const string Type1Uri =
            "resm:Avalonia.Skia.UnitTests.Fonts.AvaloniaType1Test.pfa?assembly=Avalonia.Skia.UnitTests";

        private const string ArefRegularUri =
            "resm:Avalonia.Skia.UnitTests.Fonts.ArefRuqaaInk-Regular.Subset.ttf?assembly=Avalonia.Skia.UnitTests";

        private const string ArefBoldUri =
            "resm:Avalonia.Skia.UnitTests.Fonts.ArefRuqaaInk-Bold.Subset.ttf?assembly=Avalonia.Skia.UnitTests";

        private const string EmojiUri =
            "resm:Avalonia.Skia.UnitTests.Assets.TwitterColorEmoji-SVGinOT.ttf?assembly=Avalonia.Skia.UnitTests";

        private const string NotoMonoUri =
            "resm:Avalonia.Skia.UnitTests.Assets.NotoMono-Regular.ttf?assembly=Avalonia.Skia.UnitTests";

        private static SkTypeface LoadTypeface(string uri)
        {
            var assetLoader = AvaloniaLocator.Current.GetRequiredService<IAssetLoader>();

            using var stream = assetLoader.Open(new Uri(uri, UriKind.Absolute));
            using var data = SkDataHelper.FromStream(stream);

            return SkFontMgr.Default.MakeFromData(data) ??
                   throw new InvalidOperationException($"Could not load the test font {uri}.");
        }
    }
}
