using System;
using System.Linq;
using Avalonia.Base.UnitTests.Media.Fonts;
using Avalonia.Base.UnitTests.Media.Fonts.Tables;
using Avalonia.Harfbuzz;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Platform;
using Avalonia.UnitTests;
using Xunit;

namespace Avalonia.Base.UnitTests.Media.TextFormatting;

public class HarfBuzzTextShaperTests
{
    private static readonly string s_InterFontUri =
        "resm:Avalonia.Base.UnitTests.Assets.Inter-Regular.ttf?assembly=Avalonia.Base.UnitTests";

    private readonly HarfBuzzTextShaper _shaper;
    
    private TestServices Services => TestServices.MockThreadingInterface.With(
        textShaperImpl: _shaper);

    public HarfBuzzTextShaperTests()
    {
        _shaper = new HarfBuzzTextShaper();
    }

    [Fact]
    public void ShapeText_WithValidInput_ReturnsShapedBuffer()
    {
        using (UnitTestApplication.Start(Services))
        {
            var text = "Hello World".AsMemory();
            var options = CreateTextShaperOptions();
            
            var result = _shaper.ShapeText(text, options);
            
            Assert.NotNull(result);
            Assert.Equal(text.Length, result.Length);
        }
    }

    [Fact]
    public void ShapeText_WithEmptyString_ReturnsEmptyShapedBuffer()
    {
        using (UnitTestApplication.Start(Services))
        {
            var text = "".AsMemory();
            var options = CreateTextShaperOptions();
            
            var result = _shaper.ShapeText(text, options);
            
            Assert.NotNull(result);
            Assert.Equal(0, result.Length);
        }
    }

    [Fact]
    public void ShapeText_WithTabCharacter_ReplacesWithSpace()
    {
        using (UnitTestApplication.Start(Services))
        {
            var text = "Hello\tWorld".AsMemory();
            var options = CreateTextShaperOptions();
            
            var result = _shaper.ShapeText(text, options);
            
            Assert.NotNull(result);
            Assert.True(result.Length == 11);
        }
    }

    [Fact]
    public void ShapeText_WithTabCharacter_In_Symbol_Font_Uses_Symbol_Space_Glyph()
    {
        using (UnitTestApplication.Start(Services))
        {
            var glyphTypeface = SymbolCmapTests.CreateSymbolTypeface();
            var map = glyphTypeface.CharacterToGlyphMap;

            var result = _shaper.ShapeText("\tA".AsMemory(), new TextShaperOptions(glyphTypeface, 16));

            Assert.Equal(3, result.Length);
            Assert.NotEqual(0, map[0xF020]);
            Assert.Equal(map[0xF020], result[1].GlyphIndex);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public void ShapeText_WithTabCharacter_In_Font_Without_Space_Uses_Invisible_Glyph(double incrementalTabWidth)
    {
        using (UnitTestApplication.Start(Services))
        {
            var glyphTypeface = SymbolCmapTests.CreateSymbolTypeface(0xF030, 0xF0FF);

            Assert.False(glyphTypeface.CharacterToGlyphMap.ContainsGlyph(' '));
            Assert.True(glyphTypeface.TryGetHorizontalGlyphAdvance(0, out var missingGlyphAdvance));

            var options = new TextShaperOptions(glyphTypeface, 16, incrementalTabWidth: incrementalTabWidth);
            var result = _shaper.ShapeText("\uF0B7\tA".AsMemory(), options);

            var expectedAdvance = incrementalTabWidth > 0 ?
                incrementalTabWidth :
                4 * missingGlyphAdvance * 16.0 / glyphTypeface.Metrics.DesignEmHeight;

            Assert.Equal(3, result.Length);
            Assert.Equal(0xFFFF, result[1].GlyphIndex);
            Assert.Equal(1, result[1].GlyphCluster);
            Assert.Equal(expectedAdvance, result[1].GlyphAdvance, 3);
        }
    }

    [Fact]
    public void ShapeText_WithCRLF_MergesBreakPair()
    {
        using (UnitTestApplication.Start(Services))
        {
            var text = "Line1\r\nLine2".AsMemory();
            var options = CreateTextShaperOptions();
            
            var result = _shaper.ShapeText(text, options);
            
            Assert.NotNull(result);
            Assert.NotEqual(0.0, result[5].GlyphAdvance);
        }
    }
    
    [Fact]
    public void ShapeText_EndWithCRLF_MergesBreakPair()
    {
        using (UnitTestApplication.Start(Services))
        {
            var text = "Line1\r\n".AsMemory();
            var options = CreateTextShaperOptions();
            
            var result = _shaper.ShapeText(text, options);
            
            Assert.NotNull(result);
            Assert.Equal(0.0, result[5].GlyphAdvance);
        }
    }

    [Fact]
    public void ShapeText_WithSlicedMemory_ClusterValuesAreSliceRelative()
    {
        using (UnitTestApplication.Start(Services))
        {
            var fullString = new string('A', 1000) + "Hello" + new string('B', 1000);
            var sliced = fullString.AsMemory().Slice(1000, 5);

            var options = CreateTextShaperOptions();

            var result = _shaper.ShapeText(sliced, options);

            Assert.NotNull(result);
            Assert.Equal(5, result.Length);

            for (var i = 0; i < result.Length; i++)
            {
                Assert.True(result[i].GlyphCluster >= 0 && result[i].GlyphCluster < 5,
                    $"Glyph cluster at index {i} was {result[i].GlyphCluster}, expected a value in [0, 5).");
            }
        }
    }

    private TextShaperOptions CreateTextShaperOptions(
        sbyte bidiLevel = 0,
        double letterSpacing = 0,
        double fontSize = 16)
    {
        var assetLoader = new StandardAssetLoader();

        using var stream = assetLoader.Open(new Uri(s_InterFontUri));

        var typeface = new GlyphTypeface(new CustomPlatformTypeface(stream));

        return new TextShaperOptions(
            typeface,
            fontSize,
            bidiLevel,
            letterSpacing: letterSpacing);
    }
}
