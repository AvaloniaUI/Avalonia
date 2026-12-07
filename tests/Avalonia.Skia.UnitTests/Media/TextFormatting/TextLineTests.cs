#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.UnitTests;
using Xunit;

namespace Avalonia.Skia.UnitTests.Media.TextFormatting
{
    public class TextLineTests
    {
        private const string s_multiLineText = "012345678\r\r0123456789";

        [Fact]
        public void Should_Get_First_CharacterHit()
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);

                var textSource = new SingleBufferTextSource(s_multiLineText, defaultProperties);

                var formatter = new TextFormatterImpl();

                var currentIndex = 0;

                while (currentIndex < s_multiLineText.Length)
                {
                    var textLine =
                        formatter.FormatLine(textSource, currentIndex, double.PositiveInfinity,
                            new GenericTextParagraphProperties(defaultProperties));

                    Assert.NotNull(textLine);

                    var firstCharacterHit = textLine.GetPreviousCaretCharacterHit(new CharacterHit(int.MinValue));

                    Assert.Equal(textLine.FirstTextSourceIndex, firstCharacterHit.FirstCharacterIndex);

                    currentIndex += textLine.Length;
                }
            }
        }

        [Fact]
        public void Should_Get_Last_CharacterHit()
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);

                var textSource = new SingleBufferTextSource(s_multiLineText, defaultProperties);

                var formatter = new TextFormatterImpl();

                var currentIndex = 0;

                while (currentIndex < s_multiLineText.Length)
                {
                    var textLine =
                        formatter.FormatLine(textSource, currentIndex, double.PositiveInfinity,
                            new GenericTextParagraphProperties(defaultProperties));

                    Assert.NotNull(textLine);

                    var lastCharacterHit = textLine.GetNextCaretCharacterHit(new CharacterHit(int.MaxValue));

                    Assert.Equal(textLine.FirstTextSourceIndex + textLine.Length,
                        lastCharacterHit.FirstCharacterIndex + lastCharacterHit.TrailingLength);

                    currentIndex += textLine.Length;
                }
            }
        }

        [Fact]
        public void Should_Get_Next_Caret_CharacterHit_Bidi()
        {
            const string text = "אבג 1 ABC";

            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);

                var textSource = new SingleBufferTextSource(text, defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var clusters = new List<int>();

                foreach (var textRun in textLine.TextRuns.OrderBy(x => TextTestHelper.GetStartCharIndex(x.Text)))
                {
                    var shapedRun = (ShapedTextRun)textRun;
                    var runOffset = TextTestHelper.GetStartCharIndex(shapedRun.Text);

                    var runClusters = shapedRun.ShapedBuffer.Select(glyph => glyph.GlyphCluster + runOffset);

                    clusters.AddRange(shapedRun.ShapedBuffer.IsLeftToRight ? runClusters : runClusters.Reverse());
                }

                var nextCharacterHit = new CharacterHit(0, clusters[1] - clusters[0]);

                foreach (var cluster in clusters)
                {
                    Assert.Equal(cluster, nextCharacterHit.FirstCharacterIndex);

                    nextCharacterHit = textLine.GetNextCaretCharacterHit(nextCharacterHit);
                }

                var lastCharacterHit = nextCharacterHit;

                nextCharacterHit = textLine.GetNextCaretCharacterHit(lastCharacterHit);

                Assert.Equal(lastCharacterHit.FirstCharacterIndex, nextCharacterHit.FirstCharacterIndex);

                Assert.Equal(lastCharacterHit.TrailingLength, nextCharacterHit.TrailingLength);
            }
        }

        [Fact]
        public void Should_Get_Previous_Caret_CharacterHit_Bidi()
        {
            const string text = "אבג 1 ABC";

            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);

                var textSource = new SingleBufferTextSource(text, defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var clusters = new List<int>();

                foreach (var textRun in textLine.TextRuns.OrderBy(x => TextTestHelper.GetStartCharIndex(x.Text)))
                {
                    var shapedRun = (ShapedTextRun)textRun;
                    var runOffset = TextTestHelper.GetStartCharIndex(shapedRun.Text);

                    var runClusters = shapedRun.ShapedBuffer.Select(glyph => glyph.GlyphCluster + runOffset);

                    clusters.AddRange(shapedRun.ShapedBuffer.IsLeftToRight ? runClusters : runClusters.Reverse());
                }

                clusters.Reverse();

                var nextCharacterHit = new CharacterHit(text.Length - 1);

                foreach (var cluster in clusters)
                {
                    var currentCaretIndex = nextCharacterHit.FirstCharacterIndex + nextCharacterHit.TrailingLength;

                    Assert.Equal(cluster, currentCaretIndex);

                    nextCharacterHit = textLine.GetPreviousCaretCharacterHit(nextCharacterHit);
                }

                var lastCharacterHit = nextCharacterHit;

                nextCharacterHit = textLine.GetPreviousCaretCharacterHit(lastCharacterHit);

                Assert.Equal(lastCharacterHit.FirstCharacterIndex, nextCharacterHit.FirstCharacterIndex);

                Assert.Equal(lastCharacterHit.TrailingLength, nextCharacterHit.TrailingLength);
            }
        }

        [InlineData("𐐷𐐷𐐷𐐷𐐷")]
        [InlineData("01234567🎉\n")]
        [InlineData("𐐷1234")]
        [Theory]
        public void Should_Get_Next_Caret_CharacterHit(string text)
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);

                var textSource = new SingleBufferTextSource(text, defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var clusters = BuildGlyphClusters(textLine);

                var nextCharacterHit = new CharacterHit(0);

                for (var i = 0; i < clusters.Count; i++)
                {
                    var expectedCluster = clusters[i];
                    var actualCluster = nextCharacterHit.FirstCharacterIndex + nextCharacterHit.TrailingLength;

                    Assert.Equal(expectedCluster, actualCluster);

                    nextCharacterHit = textLine.GetNextCaretCharacterHit(nextCharacterHit);
                }

                var lastCharacterHit = nextCharacterHit;

                nextCharacterHit = textLine.GetNextCaretCharacterHit(lastCharacterHit);

                Assert.Equal(lastCharacterHit.FirstCharacterIndex, nextCharacterHit.FirstCharacterIndex);

                Assert.Equal(lastCharacterHit.TrailingLength, nextCharacterHit.TrailingLength);

                nextCharacterHit = new CharacterHit(0, clusters[1] - clusters[0]);

                foreach (var cluster in clusters)
                {
                    Assert.Equal(cluster, nextCharacterHit.FirstCharacterIndex);

                    nextCharacterHit = textLine.GetNextCaretCharacterHit(nextCharacterHit);
                }

                lastCharacterHit = nextCharacterHit;

                nextCharacterHit = textLine.GetNextCaretCharacterHit(lastCharacterHit);

                Assert.Equal(lastCharacterHit.FirstCharacterIndex, nextCharacterHit.FirstCharacterIndex);

                Assert.Equal(lastCharacterHit.TrailingLength, nextCharacterHit.TrailingLength);
            }
        }

        [InlineData("𐐷𐐷𐐷𐐷𐐷")]
        [InlineData("01234567🎉\n")]
        [InlineData("𐐷1234")]
        [Theory]
        public void Should_Get_Previous_Caret_CharacterHit(string text)
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);

                var textSource = new SingleBufferTextSource(text, defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var clusters = textLine.TextRuns
                    .Cast<ShapedTextRun>()
                    .SelectMany(x => x.ShapedBuffer, (run, glyph) => glyph.GlyphCluster + TextTestHelper.GetStartCharIndex(run.Text))
                    .ToArray();

                var previousCharacterHit = new CharacterHit(text.Length);

                for (var i = clusters.Length - 1; i >= 0; i--)
                {
                    previousCharacterHit = textLine.GetPreviousCaretCharacterHit(previousCharacterHit);

                    Assert.Equal(clusters[i],
                        previousCharacterHit.FirstCharacterIndex + previousCharacterHit.TrailingLength);
                }

                var firstCharacterHit = previousCharacterHit;

                previousCharacterHit = textLine.GetPreviousCaretCharacterHit(firstCharacterHit);

                Assert.Equal(firstCharacterHit.FirstCharacterIndex, previousCharacterHit.FirstCharacterIndex);

                Assert.Equal(0, previousCharacterHit.TrailingLength);

                previousCharacterHit = new CharacterHit(clusters[^1], text.Length - clusters[^1]);

                for (var i = clusters.Length - 1; i > 0; i--)
                {
                    previousCharacterHit = textLine.GetPreviousCaretCharacterHit(previousCharacterHit);

                    Assert.Equal(clusters[i],
                        previousCharacterHit.FirstCharacterIndex + previousCharacterHit.TrailingLength);
                }
            }
        }

        [Fact]
        public void Should_Get_Distance_From_CharacterHit()
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);

                var textSource = new SingleBufferTextSource(s_multiLineText, defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var currentDistance = 0.0;

                foreach (var run in textLine.TextRuns)
                {
                    var textRun = (ShapedTextRun)run;

                    var glyphRun = textRun.GlyphRun;

                    for (var i = 0; i < glyphRun.GlyphInfos.Count; i++)
                    {
                        var cluster = glyphRun.GlyphInfos[i].GlyphCluster;

                        var advance = glyphRun.GlyphInfos[i].GlyphAdvance;

                        var distance = textLine.GetDistanceFromCharacterHit(new CharacterHit(cluster));

                        Assert.Equal(currentDistance, distance);

                        currentDistance += advance;
                    }
                }

                var actualDistance = textLine.GetDistanceFromCharacterHit(new CharacterHit(s_multiLineText.Length));

                Assert.Equal(currentDistance, actualDistance);
            }
        }

        [InlineData("ABC012345")] //LeftToRight
        [InlineData("זה כיף סתם לשמוע איך תנצח קרפד עץ טוב בגן")] //RightToLeft
        [Theory]
        public void Should_Get_CharacterHit_From_Distance(string text)
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);

                var textSource = new SingleBufferTextSource(text, defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var isRightToLeft = IsRightToLeft(textLine);
                var rects = BuildRects(textLine);
                var glyphClusters = BuildGlyphClusters(textLine);

                for (var i = 0; i < rects.Count; i++)
                {
                    var cluster = glyphClusters[i];
                    var rect = rects[i];

                    var characterHit = textLine.GetCharacterHitFromDistance(rect.Left);

                    Assert.Equal(isRightToLeft ? cluster + 1 : cluster,
                        characterHit.FirstCharacterIndex + characterHit.TrailingLength);
                }
            }
        }

        public static IEnumerable<object[]> CollapsingData
        {
            get
            {
                yield return CreateData("01234 01234 01234", 120, TextTrimming.PrefixCharacterEllipsis, "01234 01\u20264 01234");
                yield return CreateData("01234 01234", 58, TextTrimming.CharacterEllipsis, "01234 0\u2026");
                yield return CreateData("01234 01234", 58, TextTrimming.WordEllipsis, "01234\u2026");
                yield return CreateData("01234", 9, TextTrimming.CharacterEllipsis, "\u2026");
                yield return CreateData("01234", 2, TextTrimming.CharacterEllipsis, "");

                object[] CreateData(string text, double width, TextTrimming mode, string expected)
                {
                    return new object[]
                    {
                        text, width, mode, expected
                    };
                }
            }
        }

        [MemberData(nameof(CollapsingData))]
        [Theory]
        public void Should_Collapse_Line(string text, double width, TextTrimming trimming, string expected)
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);

                var textSource = new SingleBufferTextSource(text, defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                Assert.False(textLine.HasCollapsed);

                TextCollapsingProperties collapsingProperties = trimming.CreateCollapsingProperties(new TextCollapsingCreateInfo(width, defaultProperties, FlowDirection.LeftToRight));

                var collapsedLine = textLine.Collapse(collapsingProperties);

                Assert.True(collapsedLine.HasCollapsed);

                var trimmedText = collapsedLine.TextRuns.SelectMany(x => x.Text.ToString()).ToArray();

                Assert.Equal(expected.Length, trimmedText.Length);

                for (var i = 0; i < expected.Length; i++)
                {
                    Assert.Equal(expected[i], trimmedText[i]);
                }
            }
        }

        [Fact]
        public void Should_Get_Next_CharacterHit_For_Drawable_Runs()
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);
                var textSource = new DrawableRunTextSource();

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                Assert.Equal(4, textLine.TextRuns.Count);

                var currentHit = textLine.GetNextCaretCharacterHit(new CharacterHit(0));

                Assert.Equal(1, currentHit.FirstCharacterIndex);
                Assert.Equal(0, currentHit.TrailingLength);

                currentHit = textLine.GetNextCaretCharacterHit(currentHit);

                Assert.Equal(2, currentHit.FirstCharacterIndex);
                Assert.Equal(0, currentHit.TrailingLength);

                currentHit = textLine.GetNextCaretCharacterHit(currentHit);

                Assert.Equal(3, currentHit.FirstCharacterIndex);
                Assert.Equal(0, currentHit.TrailingLength);

                currentHit = textLine.GetNextCaretCharacterHit(currentHit);

                Assert.Equal(4, currentHit.FirstCharacterIndex);
                Assert.Equal(0, currentHit.TrailingLength);
            }
        }

        [Fact]
        public void Should_Get_Previous_CharacterHit_For_Drawable_Runs()
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);
                var textSource = new DrawableRunTextSource();

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                Assert.Equal(4, textLine.TextRuns.Count);

                var currentHit = textLine.GetPreviousCaretCharacterHit(new CharacterHit(3, 1));

                Assert.Equal(3, currentHit.FirstCharacterIndex);
                Assert.Equal(0, currentHit.TrailingLength);

                currentHit = textLine.GetPreviousCaretCharacterHit(currentHit);

                Assert.Equal(2, currentHit.FirstCharacterIndex);
                Assert.Equal(0, currentHit.TrailingLength);

                currentHit = textLine.GetPreviousCaretCharacterHit(currentHit);

                Assert.Equal(1, currentHit.FirstCharacterIndex);
                Assert.Equal(0, currentHit.TrailingLength);

                currentHit = textLine.GetPreviousCaretCharacterHit(currentHit);

                Assert.Equal(0, currentHit.FirstCharacterIndex);
                Assert.Equal(0, currentHit.TrailingLength);
            }
        }

        [Fact]
        public void Should_Get_CharacterHit_From_Distance_For_Drawable_Runs()
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);
                var textSource = new DrawableRunTextSource();

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var characterHit = textLine.GetCharacterHitFromDistance(50);

                Assert.Equal(5, characterHit.FirstCharacterIndex);
                Assert.Equal(1, characterHit.TrailingLength);

                characterHit = textLine.GetCharacterHitFromDistance(32);

                Assert.Equal(3, characterHit.FirstCharacterIndex);
                Assert.Equal(0, characterHit.TrailingLength);
            }
        }

        [Fact]
        public void Should_Get_Distance_From_CharacterHit_Drawable_Runs()
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);
                var textSource = new DrawableRunTextSource();

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var distance = textLine.GetDistanceFromCharacterHit(new CharacterHit(1));

                Assert.Equal(14, distance);

                distance = textLine.GetDistanceFromCharacterHit(new CharacterHit(2));

                Assert.True(distance > 14);
            }
        }

        [Fact]
        public void Should_Get_Distance_From_CharacterHit_Mixed_TextBuffer()
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);
                var textSource = new MixedTextBufferTextSource();

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var distance = textLine.GetDistanceFromCharacterHit(new CharacterHit(10));

                Assert.Equal(72.01171875, distance);

                distance = textLine.GetDistanceFromCharacterHit(new CharacterHit(20));

                Assert.Equal(144.0234375, distance);

                distance = textLine.GetDistanceFromCharacterHit(new CharacterHit(30));

                Assert.Equal(216.03515625, distance);

                distance = textLine.GetDistanceFromCharacterHit(new CharacterHit(40));

                Assert.Equal(textLine.WidthIncludingTrailingWhitespace, distance);
            }
        }

        [Fact]
        public void Should_Get_TextBounds_From_Mixed_TextBuffer()
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);
                var textSource = new MixedTextBufferTextSource();

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var textBounds = textLine.GetTextBounds(0, 10);

                Assert.Equal(1, textBounds.Count);

                Assert.Equal(72.01171875, textBounds[0].Rectangle.Width);

                textBounds = textLine.GetTextBounds(0, 20);

                Assert.Equal(1, textBounds.Count);

                Assert.Equal(144.0234375, textBounds.Sum(x => x.Rectangle.Width));

                textBounds = textLine.GetTextBounds(0, 30);

                Assert.Equal(1, textBounds.Count);

                Assert.Equal(216.03515625, textBounds.Sum(x => x.Rectangle.Width));

                textBounds = textLine.GetTextBounds(0, 40);

                Assert.Equal(1, textBounds.Count);

                Assert.Equal(textLine.WidthIncludingTrailingWhitespace, textBounds.Sum(x => x.Rectangle.Width));
            }
        }

        [Fact]
        public void Should_Get_TextBounds_For_LineBreak()
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);
                var textSource = new SingleBufferTextSource(Environment.NewLine, defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var textBounds = textLine.GetTextBounds(0, Environment.NewLine.Length);

                Assert.Equal(1, textBounds.Count);

                Assert.Equal(1, textBounds[0].TextRunBounds.Count);

                Assert.Equal(Environment.NewLine.Length, textBounds[0].TextRunBounds[0].Length);
            }
        }

        [Fact]
        public void Should_GetTextRange()
        {
            var text = "שדגככעיחדגכAישדגשדגחייטYDASYWIWחיחלדשSAטויליHUHIUHUIDWKLאא'ק'קחליק/'וקןגגגלךשף'/קפוכדגכשדגשיח'/קטאגשד";

            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);

                var textSource = new SingleBufferTextSource(text, defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var textRuns = textLine.TextRuns.Cast<ShapedTextRun>().ToList();

                var lineWidth = textLine.WidthIncludingTrailingWhitespace;

                var textBounds = textLine.GetTextBounds(0, text.Length);

                TextBounds? lastBounds = null;

                var runBounds = textBounds.SelectMany(x => x.TextRunBounds).ToList();

                Assert.Equal(textRuns.Count, runBounds.Count);

                for (var i = 0; i < textRuns.Count; i++)
                {
                    var run = textRuns[i];
                    var bounds = runBounds[i];

                    Assert.Equal(TextTestHelper.GetStartCharIndex(run.Text), bounds.TextSourceCharacterIndex);
                    Assert.Equal(run, bounds.TextRun);
                    Assert.Equal(run.Size.Width, bounds.Rectangle.Width, 2);
                }

                for (var i = 0; i < textBounds.Count; i++)
                {
                    var currentBounds = textBounds[i];

                    if (lastBounds != null)
                    {
                        Assert.Equal(lastBounds.Rectangle.Right, currentBounds.Rectangle.Left, 2);
                    }

                    var sumOfRunWidth = currentBounds.TextRunBounds.Sum(x => x.Rectangle.Width);

                    Assert.Equal(sumOfRunWidth, currentBounds.Rectangle.Width, 2);

                    lastBounds = currentBounds;
                }

                var sumOfBoundsWidth = textBounds.Sum(x => x.Rectangle.Width);

                Assert.Equal(lineWidth, sumOfBoundsWidth, 2);
            }
        }

        [Fact]
        public void Should_Get_CharacterHit_For_Distance_With_TextEndOfLine()
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);

                var textSource = new SingleBufferTextSource("Hello World", defaultProperties, true);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, 1000,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var characterHit = textLine.GetCharacterHitFromDistance(1000);

                Assert.Equal(10, characterHit.FirstCharacterIndex);
                Assert.Equal(1, characterHit.TrailingLength);
            }
        }

        [Fact]
        public void Should_GetNextCaretCharacterHit_From_Mixed_TextBuffer()
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);
                var textSource = new MixedTextBufferTextSource();

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var characterHit = textLine.GetNextCaretCharacterHit(new CharacterHit(9, 1));

                Assert.Equal(10, characterHit.FirstCharacterIndex);

                Assert.Equal(1, characterHit.TrailingLength);

                characterHit = textLine.GetNextCaretCharacterHit(characterHit);

                Assert.Equal(11, characterHit.FirstCharacterIndex);

                Assert.Equal(1, characterHit.TrailingLength);

                characterHit = textLine.GetNextCaretCharacterHit(new CharacterHit(19, 1));

                Assert.Equal(20, characterHit.FirstCharacterIndex);

                Assert.Equal(1, characterHit.TrailingLength);

                characterHit = textLine.GetNextCaretCharacterHit(new CharacterHit(10));

                Assert.Equal(11, characterHit.FirstCharacterIndex);

                Assert.Equal(0, characterHit.TrailingLength);

                characterHit = textLine.GetNextCaretCharacterHit(characterHit);

                Assert.Equal(12, characterHit.FirstCharacterIndex);

                Assert.Equal(0, characterHit.TrailingLength);

                characterHit = textLine.GetNextCaretCharacterHit(new CharacterHit(20));

                Assert.Equal(21, characterHit.FirstCharacterIndex);

                Assert.Equal(0, characterHit.TrailingLength);
            }
        }

        [Fact]
        public void Should_GetPreviousCaretCharacterHit_From_Mixed_TextBuffer()
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);
                var textSource = new MixedTextBufferTextSource();

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var characterHit = textLine.GetPreviousCaretCharacterHit(new CharacterHit(20, 1));

                Assert.Equal(20, characterHit.FirstCharacterIndex);

                Assert.Equal(0, characterHit.TrailingLength);

                characterHit = textLine.GetPreviousCaretCharacterHit(new CharacterHit(10, 1));

                Assert.Equal(10, characterHit.FirstCharacterIndex);

                Assert.Equal(0, characterHit.TrailingLength);

                characterHit = textLine.GetPreviousCaretCharacterHit(characterHit);

                Assert.Equal(9, characterHit.FirstCharacterIndex);

                Assert.Equal(0, characterHit.TrailingLength);

                characterHit = textLine.GetPreviousCaretCharacterHit(new CharacterHit(21));

                Assert.Equal(20, characterHit.FirstCharacterIndex);

                Assert.Equal(0, characterHit.TrailingLength);

                characterHit = textLine.GetPreviousCaretCharacterHit(new CharacterHit(11));

                Assert.Equal(10, characterHit.FirstCharacterIndex);

                Assert.Equal(0, characterHit.TrailingLength);

                characterHit = textLine.GetPreviousCaretCharacterHit(characterHit);

                Assert.Equal(9, characterHit.FirstCharacterIndex);

                Assert.Equal(0, characterHit.TrailingLength);
            }
        }

        [Fact]
        public void Should_GetCharacterHitFromDistance_From_Mixed_TextBuffer()
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);
                var textSource = new MixedTextBufferTextSource();

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 20, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var characterHit = textLine.GetCharacterHitFromDistance(double.PositiveInfinity);

                Assert.Equal(40, characterHit.FirstCharacterIndex + characterHit.TrailingLength);
            }
        }

        [Theory]
        [InlineData("abc", 0, 0)]
        [InlineData("abc", 0, 1)]
        [InlineData("abc", 0, 3)]
        [InlineData("a\r\nb\r\n", 0, 2)]
        [InlineData("a\r\nb\r\n", 0, 3)]
        [InlineData("a\r\nb\r\n", 3, 3)]
        [InlineData("a\r\nb\r\n", 3, 6)]
        [InlineData("\r\n", 0, 0)]
        public void Should_GetTextBounds_For_Zero_TextLength(string text, int lineStart, int rangeStart)
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);
                var textSource = new SingleBufferTextSource(text, defaultProperties);
                var formatter = new TextFormatterImpl();

                using var textLine =
                    formatter.FormatLine(textSource, lineStart, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);
                Assert.Equal(lineStart, textLine.FirstTextSourceIndex);

                Assert.Empty(textLine.GetTextBounds(rangeStart, 0));
            }
        }

        [Theory]
        [InlineData("abc", 0, 0, 3)]
        [InlineData("abc", 0, 1, 1)]
        [InlineData("a\r\nb\r\n", 3, 3, 1)]
        public void Should_GetTextBounds_For_Non_Empty_TextLength(
            string text, int lineStart, int rangeStart, int rangeLength)
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);
                var textSource = new SingleBufferTextSource(text, defaultProperties);
                var formatter = new TextFormatterImpl();

                using var textLine =
                    formatter.FormatLine(textSource, lineStart, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var bounds = Assert.Single(textLine.GetTextBounds(rangeStart, rangeLength));
                var start = textLine.GetDistanceFromCharacterHit(new CharacterHit(rangeStart));
                var end = textLine.GetDistanceFromCharacterHit(new CharacterHit(rangeStart + rangeLength));

                Assert.Equal(start, bounds.Rectangle.Left, 3);
                Assert.Equal(end - start, bounds.Rectangle.Width, 3);
                Assert.Equal(0, bounds.Rectangle.Top);
                Assert.Equal(textLine.Height, bounds.Rectangle.Height);
                Assert.Equal(FlowDirection.LeftToRight, bounds.FlowDirection);

                var runBounds = Assert.Single(bounds.TextRunBounds);

                Assert.Equal(rangeStart, runBounds.TextSourceCharacterIndex);
                Assert.Equal(rangeLength, runBounds.Length);
            }
        }

        [Fact]
        public void Should_GetTextBounds_For_Negative_TextLength()
        {
            using (Start())
            {
                var typeface = Typeface.Default;

                var defaultProperties = new GenericTextRunProperties(typeface);
                var textSource = new CustomTextBufferTextSource(new TextCharacters("1234", defaultProperties));
                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var textBounds = textLine.GetTextBounds(0, -1);

                Assert.NotNull(textBounds);

                Assert.NotEmpty(textBounds);

                var firstBounds = textBounds[0];

                Assert.Empty(firstBounds.TextRunBounds);

                Assert.Equal(0, firstBounds.Rectangle.Width);

                Assert.Equal(0, firstBounds.Rectangle.Left);
            }
        }

        [Fact]
        public void Should_GetTextBounds_For_Exceeding_TextLength()
        {
            using (Start())
            {
                var typeface = Typeface.Default;

                var defaultProperties = new GenericTextRunProperties(typeface);
                var textSource = new CustomTextBufferTextSource(new TextCharacters("1234", defaultProperties));
                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var textBounds = textLine.GetTextBounds(10, 1);

                Assert.NotNull(textBounds);

                Assert.NotEmpty(textBounds);

                var firstBounds = textBounds[0];

                Assert.Empty(firstBounds.TextRunBounds);

                Assert.Equal(0, firstBounds.Rectangle.Width);

                Assert.Equal(textLine.WidthIncludingTrailingWhitespace, firstBounds.Rectangle.Right);
            }
        }

        [Fact]
        public void Should_GetTextBounds_For_Mixed_Hidden_Runs_With_Ligature()
        {
            using (Start())
            {
                var typeface = new Typeface(FontFamily.Parse("resm:Avalonia.Skia.UnitTests.Fonts?assembly=Avalonia.Skia.UnitTests#Manrope"));

                var defaultProperties = new GenericTextRunProperties(typeface);
                var textSource = new CustomTextBufferTextSource(
                    new TextHidden(1),
                    new TextCharacters("Authenti", defaultProperties),
                    new TextHidden(1),
                    new TextHidden(1),
                    new TextCharacters("ff", defaultProperties),
                    new TextHidden(1),
                    new TextHidden(1));

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var textBounds = textLine.GetTextBounds(12, 1);

                Assert.NotEmpty(textBounds);

                var firstBounds = textBounds[0];

                Assert.NotNull(firstBounds.TextRunBounds);
                Assert.NotEmpty(firstBounds.TextRunBounds);

                var firstRun = firstBounds.TextRunBounds[0];

                Assert.NotNull(firstRun);

                Assert.Equal(12, firstRun.TextSourceCharacterIndex);
            }
        }

        [Fact]
        public void Should_GetTextBounds_For_Mixed_Hidden_Runs()
        {
            using (Start())
            {
                var typeface = new Typeface(FontFamily.Parse("resm:Avalonia.Skia.UnitTests.Fonts?assembly=Avalonia.Skia.UnitTests#Manrope"));

                var defaultProperties = new GenericTextRunProperties(typeface);
                var textSource = new CustomTextBufferTextSource(
                    new TextHidden(1),
                    new TextCharacters("Authenti", defaultProperties),
                    new TextHidden(1),
                    new TextHidden(1),
                    new TextEndOfParagraph(1));

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var textBounds = textLine.GetTextBounds(8, 1);

                Assert.NotEmpty(textBounds);

                var firstBounds = textBounds[0];

                Assert.NotNull(firstBounds.TextRunBounds);
                Assert.NotEmpty(firstBounds.TextRunBounds);

                var firstRun = firstBounds.TextRunBounds[0];

                Assert.NotNull(firstRun);

                Assert.Equal(8, firstRun.TextSourceCharacterIndex);
            }
        }

        [Win32Fact("Windows font")]
        public void Should_GetTextBounds_Within_Cluster()
        {
            using (Start())
            {
                var typeface = new Typeface("Segoe UI Emoji");

                var defaultProperties = new GenericTextRunProperties(typeface);
                var textSource = new CustomTextBufferTextSource(new TextCharacters("🙈", defaultProperties));
                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var textBounds = textLine.GetTextBounds(0, 1);

                Assert.NotEmpty(textBounds);

                var runBounds = textBounds[0].TextRunBounds[0];

                Assert.Equal(0, runBounds.TextSourceCharacterIndex);

                textBounds = textLine.GetTextBounds(1, 1);

                Assert.NotEmpty(textBounds);

                runBounds = textBounds[0].TextRunBounds[0];

                Assert.Equal(1, runBounds.TextSourceCharacterIndex);

                textBounds = textLine.GetTextBounds(2, 1);

                Assert.NotEmpty(textBounds);

                Assert.NotNull(textBounds[0].TextRunBounds);

                Assert.Empty(textBounds[0].TextRunBounds);
            }
        }

        [Win32Fact("Windows font")]
        public void Should_GetTextBounds_After_Last_Index()
        {
            using (Start())
            {
                var typeface = new Typeface("Segoe UI Emoji");

                var defaultProperties = new GenericTextRunProperties(typeface);
                var textSource = new CustomTextBufferTextSource(new TextCharacters("🙈", defaultProperties));
                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var textBounds = textLine.GetTextBounds(2, 1);

                Assert.NotEmpty(textBounds);

                var firstBounds = textBounds[0];

                Assert.Equal(textLine.Width, firstBounds.Rectangle.Right);

                Assert.NotNull(firstBounds.TextRunBounds);

                Assert.Empty(firstBounds.TextRunBounds);
            }
        }

        [Fact]
        public void Should_Get_Run_Bounds()
        {
            using (Start())
            {
                var typeface = new Typeface(FontFamily.Parse("resm:Avalonia.Skia.UnitTests.Fonts?assembly=Avalonia.Skia.UnitTests#Manrope"));
                var defaultProperties = new GenericTextRunProperties(typeface);
                var textSource = new CustomTextBufferTextSource(
                    new TextCharacters("He", defaultProperties),
                    new TextCharacters("Wo", defaultProperties),
                    new TextCharacters("ff", defaultProperties));

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var textBounds = textLine.GetTextBounds(1, 1);

                Assert.NotEmpty(textBounds);

                textBounds = textLine.GetTextBounds(2, 1);

                Assert.NotEmpty(textBounds);

                textBounds = textLine.GetTextBounds(4, 1);

                Assert.NotEmpty(textBounds);
            }
        }


        [Fact]
        public void Should_Handle_NewLine_In_RTL_Text()
        {
            using (Start())
            {
                var typeface = Typeface.Default;

                var defaultProperties = new GenericTextRunProperties(typeface);

                var textSource = new SingleBufferTextSource("test\r\n", defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(FlowDirection.RightToLeft, TextAlignment.Right,
                        true, true, defaultProperties, TextWrapping.Wrap, 0, 0, 0));

                Assert.NotNull(textLine);

                Assert.NotEqual(textLine.NewLineLength, 0);

            }
        }

        [Theory]
        [InlineData("hello\r\nworld")]
        [InlineData("مرحباً\r\nبالعالم")]
        [InlineData("hello مرحباً\r\nworld بالعالم")]
        [InlineData("مرحباً hello\r\nبالعالم nworld")]
        public void Should_Set_NewLineLength_For_CRLF_In_RTL_Text(string text)
        {
            using (Start())
            {
                var typeface = Typeface.Default;
                var defaultProperties = new GenericTextRunProperties(typeface);
                var textSource = new SingleBufferTextSource(text, defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine =
      formatter.FormatLine(textSource, 0, double.PositiveInfinity,
          new GenericTextParagraphProperties(FlowDirection.RightToLeft, TextAlignment.Right,
          true, true, defaultProperties, TextWrapping.Wrap, 0, 0, 0));

                Assert.NotNull(textLine);
                Assert.NotEqual(0, textLine.NewLineLength);
            }
        }

        [Fact]
        public void Should_Get_TextBounds_With_Trailing_Zero_Advance()
        {
            const string df7Font = "resm:Avalonia.Skia.UnitTests.Fonts?assembly=Avalonia.Skia.UnitTests#DF7segHMI";

            using (Start())
            {
                var typeface = new Typeface(df7Font);
                var defaultProperties = new GenericTextRunProperties(typeface);
                var textSource = new SingleBufferTextSource("3,47-=?:#", defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var textBounds = textLine.GetTextBounds(0, 2);

                Assert.NotEmpty(textBounds);

                var textRunBounds = textBounds.First().TextRunBounds;

                Assert.NotEmpty(textBounds);

                var first = textRunBounds.First();

                Assert.Equal(0, first.TextSourceCharacterIndex);
                Assert.Equal(2, first.Length);
            }
        }

        [Fact]
        public void Should_Get_In_Cluster_Backspace_Hit()
        {
            using (Start())
            {
                var typeface = new Typeface(FontFamily.Parse("resm:Avalonia.Skia.UnitTests.Fonts?assembly=Avalonia.Skia.UnitTests#Manrope"));
                var defaultProperties = new GenericTextRunProperties(typeface);
                var textSource = new SingleBufferTextSource("ff", defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var backspaceHit = textLine.GetBackspaceCaretCharacterHit(new CharacterHit(1, 1));

                Assert.Equal(1, backspaceHit.FirstCharacterIndex);
            }
        }

        private class TextHidden : TextRun
        {
            public TextHidden(int length)
            {
                Length = length;
            }

            public override int Length { get; }
        }

        private class CustomTextBufferTextSource : ITextSource
        {
            private IReadOnlyList<TextRun> _textRuns;

            public CustomTextBufferTextSource(params TextRun[] textRuns)
            {
                _textRuns = textRuns;
            }

            public TextRun? GetTextRun(int textSourceIndex)
            {
                var pos = 0;

                for (var i = 0; i < _textRuns.Count; i++)
                {
                    var currentRun = _textRuns[i];

                    if (pos + currentRun.Length > textSourceIndex)
                    {
                        return currentRun;
                    }

                    pos += currentRun.Length;
                }

                return null;
            }
        }

        private class MixedTextBufferTextSource : ITextSource
        {
            public TextRun? GetTextRun(int textSourceIndex)
            {
                switch (textSourceIndex)
                {
                    case 0:
                        return new TextCharacters("aaaaaaaaaa", new GenericTextRunProperties(Typeface.Default));
                    case 10:
                        return new TextCharacters("bbbbbbbbbb", new GenericTextRunProperties(Typeface.Default));
                    case 20:
                        return new TextCharacters("cccccccccc", new GenericTextRunProperties(Typeface.Default));
                    case 30:
                        return new TextCharacters("dddddddddd", new GenericTextRunProperties(Typeface.Default));
                    default:
                        return null;
                }
            }
        }

        private class DrawableRunTextSource : ITextSource
        {
            private const string Text = "_A_A";

            public TextRun? GetTextRun(int textSourceIndex)
            {
                switch (textSourceIndex)
                {
                    case 0:
                        return new CustomDrawableRun();
                    case 1:
                        return new TextCharacters(Text, new GenericTextRunProperties(Typeface.Default));
                    case 5:
                        return new CustomDrawableRun();
                    case 6:
                        return new TextCharacters(Text, new GenericTextRunProperties(Typeface.Default));
                    default:
                        return null;
                }
            }
        }

        private class CustomDrawableRun : DrawableTextRun
        {
            public override Size Size => new(14, 14);
            public override double Baseline => 14;
            public override void Draw(DrawingContext drawingContext, Point origin)
            {

            }
        }

        private static bool IsRightToLeft(TextLine textLine)
        {
            return textLine.TextRuns.Cast<ShapedTextRun>().Any(x => !x.ShapedBuffer.IsLeftToRight);
        }

        private static List<int> BuildGlyphClusters(TextLine textLine)
        {
            var glyphClusters = new List<int>();

            var shapedTextRuns = textLine.TextRuns.Cast<ShapedTextRun>().ToList();

            var lastCluster = -1;

            foreach (var textRun in shapedTextRuns)
            {
                var runOffset = TextTestHelper.GetStartCharIndex(textRun.Text);
                var shapedBuffer = textRun.ShapedBuffer;

                var currentClusters = shapedBuffer.Select(glyph => glyph.GlyphCluster + runOffset).ToList();

                foreach (var currentCluster in currentClusters)
                {
                    if (lastCluster == currentCluster)
                    {
                        continue;
                    }

                    glyphClusters.Add(currentCluster);

                    lastCluster = currentCluster;
                }
            }

            return glyphClusters;
        }

        private static List<Rect> BuildRects(TextLine textLine)
        {
            var rects = new List<Rect>();
            var height = textLine.Height;

            var currentX = 0d;

            var lastCluster = -1;

            var shapedTextRuns = textLine.TextRuns.Cast<ShapedTextRun>().ToList();

            foreach (var textRun in shapedTextRuns)
            {
                // Glyph clusters are relative to the run's own text, so they only line up across a
                // multi-run line once the run's start is added - same as BuildGlyphClusters.
                var runOffset = TextTestHelper.GetStartCharIndex(textRun.Text);
                var shapedBuffer = textRun.ShapedBuffer;

                for (var index = 0; index < shapedBuffer.Length; index++)
                {
                    var currentCluster = shapedBuffer[index].GlyphCluster + runOffset;

                    var advance = shapedBuffer[index].GlyphAdvance;

                    if (lastCluster != currentCluster)
                    {
                        rects.Add(new Rect(currentX, 0, advance, height));
                    }
                    else
                    {
                        // Another glyph of the cluster that produced the last rect: widen it.
                        var rect = rects[rects.Count - 1];

                        rects[rects.Count - 1] = rect.WithWidth(rect.Width + advance);
                    }

                    currentX += advance;

                    lastCluster = currentCluster;
                }
            }

            return rects;
        }


        [Fact]
        public void Should_Get_TextBounds_Mixed()
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);
                var text = "0123";
                var shaperOption = new TextShaperOptions(Typeface.Default.GlyphTypeface, 10, 0, CultureInfo.CurrentCulture);

                var firstRun = new ShapedTextRun(TextShaper.Current.ShapeText(text, shaperOption), defaultProperties);

                var textRuns = new List<TextRun>
                {
                    new CustomDrawableRun(),
                    firstRun,
                    new CustomDrawableRun(),
                    new ShapedTextRun(TextShaper.Current.ShapeText(text, shaperOption), defaultProperties),
                    new CustomDrawableRun(),
                    new ShapedTextRun(TextShaper.Current.ShapeText(text, shaperOption), defaultProperties)
                };

                var textSource = new FixedRunsTextSource(textRuns);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var textBounds = textLine.GetTextBounds(0, textLine.Length);

                Assert.Equal(1, textBounds.Count);
                Assert.Equal(textLine.WidthIncludingTrailingWhitespace, textBounds.Sum(x => x.Rectangle.Width));

                textBounds = textLine.GetTextBounds(0, 1);

                Assert.Equal(1, textBounds.Count);
                Assert.Equal(14, textBounds[0].Rectangle.Width);

                textBounds = textLine.GetTextBounds(0, firstRun.Length + 1);

                Assert.Equal(1, textBounds.Count);
                Assert.Equal(firstRun.Size.Width + 14, textBounds.Sum(x => x.Rectangle.Width));

                textBounds = textLine.GetTextBounds(1, firstRun.Length);

                Assert.Equal(1, textBounds.Count);
                Assert.Equal(firstRun.Size.Width, textBounds[0].Rectangle.Width);

                textBounds = textLine.GetTextBounds(0, 1 + firstRun.Length);

                Assert.Equal(1, textBounds.Count);
                Assert.Equal(firstRun.Size.Width + 14, textBounds.Sum(x => x.Rectangle.Width));
            }
        }

        [Fact]
        public void Should_Get_TextBounds_BiDi_LeftToRight()
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);
                var text = "אאא AAA";
                var textSource = new SingleBufferTextSource(text, defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, 200,
                        new GenericTextParagraphProperties(FlowDirection.LeftToRight, TextAlignment.Left,
                        true, true, defaultProperties, TextWrapping.NoWrap, 0, 0, 0));

                Assert.NotNull(textLine);

                var textBounds = textLine.GetTextBounds(0, 3);

                var firstRun = Assert.IsType<ShapedTextRun>(textLine.TextRuns[0]);

                Assert.Equal(1, textBounds.Count);
                Assert.Equal(firstRun.Size.Width, textBounds.Sum(x => x.Rectangle.Width));

                textBounds = textLine.GetTextBounds(3, 4);

                var secondRun = Assert.IsType<ShapedTextRun>(textLine.TextRuns[1]);

                Assert.Equal(1, textBounds.Count);
                Assert.Equal(secondRun.Size.Width, textBounds.Sum(x => x.Rectangle.Width));

                textBounds = textLine.GetTextBounds(0, 4);

                Assert.Equal(2, textBounds.Count);

                Assert.Equal(firstRun.Size.Width, textBounds[0].Rectangle.Width);

                Assert.Equal(7.201171875, textBounds[1].Rectangle.Width);

                Assert.Equal(firstRun.Size.Width, textBounds[1].Rectangle.Left);

                textBounds = textLine.GetTextBounds(0, text.Length);

                Assert.Equal(2, textBounds.Count);
                Assert.Equal(textLine.WidthIncludingTrailingWhitespace, textBounds.Sum(x => x.Rectangle.Width));
            }
        }

        [Fact]
        public void Should_Get_TextBounds_BiDi_RightToLeft()
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);
                var text = "אאא AAA";
                var textSource = new SingleBufferTextSource(text, defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, 200,
                        new GenericTextParagraphProperties(FlowDirection.RightToLeft, TextAlignment.Left,
                        true, true, defaultProperties, TextWrapping.NoWrap, 0, 0, 0));

                Assert.NotNull(textLine);

                // Runs come in visual order: the Latin word sits leftmost, then the space, then the
                // Hebrew word. The space belongs to the primary font, so it is a run of its own.
                var latinRun = Assert.IsType<ShapedTextRun>(textLine.TextRuns[0]);
                var spaceRun = Assert.IsType<ShapedTextRun>(textLine.TextRuns[1]);
                var hebrewRun = Assert.IsType<ShapedTextRun>(textLine.TextRuns[2]);

                var hebrewAndSpaceWidth = hebrewRun.Size.Width + spaceRun.Size.Width;

                var textBounds = textLine.GetTextBounds(0, 4);

                Assert.Equal(1, textBounds.Count);
                Assert.Equal(hebrewAndSpaceWidth, textBounds.Sum(x => x.Rectangle.Width));

                textBounds = textLine.GetTextBounds(4, 3);

                Assert.Equal(1, textBounds.Count);

                Assert.Equal(3, textBounds[0].TextRunBounds.Sum(x => x.Length));
                Assert.Equal(latinRun.Size.Width, textBounds.Sum(x => x.Rectangle.Width));

                textBounds = textLine.GetTextBounds(0, 5);

                Assert.Equal(2, textBounds.Count);
                Assert.Equal(5, textBounds.Sum(x => x.TextRunBounds.Sum(x => x.Length)));

                Assert.Equal(hebrewAndSpaceWidth, textBounds[1].Rectangle.Width);
                Assert.Equal(7.201171875, textBounds[0].Rectangle.Width);

                Assert.Equal(textLine.Start + 7.201171875, textBounds[0].Rectangle.Right, 2);
                Assert.Equal(textLine.Start + latinRun.Size.Width, textBounds[1].Rectangle.Left, 2);

                textBounds = textLine.GetTextBounds(0, text.Length);

                Assert.Equal(2, textBounds.Count);
                Assert.Equal(7, textBounds.Sum(x => x.TextRunBounds.Sum(x => x.Length)));
                Assert.Equal(textLine.WidthIncludingTrailingWhitespace, textBounds.Sum(x => x.Rectangle.Width), 2);
            }
        }

        [Theory]
        [InlineData("abc אבג", FlowDirection.LeftToRight)]
        [InlineData("abc אבג", FlowDirection.RightToLeft)]
        [InlineData("אבג", FlowDirection.LeftToRight)]
        [InlineData("אבג", FlowDirection.RightToLeft)]
        [InlineData("אבג abc", FlowDirection.LeftToRight)]
        [InlineData("אבג abc", FlowDirection.RightToLeft)]
        [InlineData("abc", FlowDirection.LeftToRight)]
        [InlineData("abc", FlowDirection.RightToLeft)]
        public void EndOfParagraph_Should_Not_Change_Hit_Testing(string text, FlowDirection flowDirection)
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);
                var paragraphProperties = new GenericTextParagraphProperties(flowDirection, TextAlignment.Left,
                    true, true, defaultProperties, TextWrapping.NoWrap, 0, 0, 0);
                var formatter = new TextFormatterImpl();

                var withEnd = formatter.FormatLine(new SingleBufferTextSource(text, defaultProperties, true), 0,
                    double.PositiveInfinity, paragraphProperties);
                var withoutEnd = formatter.FormatLine(new SingleBufferTextSource(text, defaultProperties), 0,
                    double.PositiveInfinity, paragraphProperties);

                Assert.NotNull(withEnd);
                Assert.NotNull(withoutEnd);

                for (var start = 0; start < text.Length; start++)
                {
                    for (var length = 1; length <= text.Length - start; length++)
                    {
                        var expected = withoutEnd.GetTextBounds(start, length);
                        var actual = withEnd.GetTextBounds(start, length);

                        Assert.Equal(expected.Count, actual.Count);

                        for (var i = 0; i < expected.Count; i++)
                        {
                            Assert.Equal(expected[i].Rectangle.Left, actual[i].Rectangle.Left, 5);
                            Assert.Equal(expected[i].Rectangle.Right, actual[i].Rectangle.Right, 5);
                            Assert.Equal(expected[i].FlowDirection, actual[i].FlowDirection);
                            Assert.Equal(
                                expected[i].TextRunBounds.Select(x => (x.TextSourceCharacterIndex, x.Length)),
                                actual[i].TextRunBounds.Select(x => (x.TextSourceCharacterIndex, x.Length)));
                        }
                    }

                    foreach (var characterHit in new[] { new CharacterHit(start), new CharacterHit(start, 1) })
                    {
                        Assert.Equal(withoutEnd.GetDistanceFromCharacterHit(characterHit),
                            withEnd.GetDistanceFromCharacterHit(characterHit), 5);
                    }
                }

                // The paragraph end covers one more character but adds no width.
                var allBounds = withEnd.GetTextBounds(0, text.Length + 1);

                Assert.Equal(text.Length + 1, allBounds.Sum(x => x.TextRunBounds.Sum(r => r.Length)));
                Assert.Equal(withEnd.Start, allBounds.Min(x => x.Rectangle.Left), 5);
                Assert.Equal(withEnd.Start + withEnd.WidthIncludingTrailingWhitespace,
                    allBounds.Max(x => x.Rectangle.Right), 5);
            }
        }

        [Theory]
        [InlineData("abc", FlowDirection.LeftToRight)]
        [InlineData("abc", FlowDirection.RightToLeft)]
        [InlineData("אבג", FlowDirection.LeftToRight)]
        [InlineData("אבג", FlowDirection.RightToLeft)]
        [InlineData("abc אבג", FlowDirection.LeftToRight)]
        [InlineData("abc אבג", FlowDirection.RightToLeft)]
        [InlineData("אבג abc", FlowDirection.LeftToRight)]
        [InlineData("אבג abc", FlowDirection.RightToLeft)]
        public void EndOfParagraph_Should_Be_Placed_At_The_Paragraph_End(string text, FlowDirection flowDirection)
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);
                var formatter = new TextFormatterImpl();

                var textLine = formatter.FormatLine(new SingleBufferTextSource(text, defaultProperties, true), 0,
                    double.PositiveInfinity, new GenericTextParagraphProperties(flowDirection, TextAlignment.Left,
                        true, true, defaultProperties, TextWrapping.NoWrap, 0, 0, 0));

                Assert.NotNull(textLine);

                var paragraphEnd = flowDirection == FlowDirection.LeftToRight ?
                    textLine.Start + textLine.WidthIncludingTrailingWhitespace :
                    textLine.Start;

                Assert.IsType<TextEndOfParagraph>(textLine.TextLineBreak?.TextEndOfLine);

                Assert.Equal(paragraphEnd, textLine.GetDistanceFromCharacterHit(new CharacterHit(text.Length)), 5);

                var endOfParagraphBounds = Assert.Single(textLine.GetTextBounds(text.Length, 1)
                    .SelectMany(x => x.TextRunBounds)
                    .Where(x => x.TextRun is TextEndOfParagraph));

                Assert.Equal(paragraphEnd, endOfParagraphBounds.Rectangle.Left, 5);
                Assert.Equal(0, endOfParagraphBounds.Rectangle.Width);

                foreach (var distance in new[] { -1, textLine.WidthIncludingTrailingWhitespace + 1 })
                {
                    var characterHit = textLine.GetCharacterHitFromDistance(distance);

                    Assert.True(characterHit.FirstCharacterIndex + characterHit.TrailingLength <= text.Length);
                }
            }
        }

        [Fact]
        public void Should_GetTextBounds_With_EndOfParagraph_RightToLeft()
        {
            var text = "لوحة المفاتيح العربية";

            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);
                var textSource = new SingleBufferTextSource(text, defaultProperties, true);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(FlowDirection.LeftToRight, TextAlignment.Left,
                        true, true, defaultProperties, TextWrapping.NoWrap, 0, 0, 0));

                Assert.NotNull(textLine);

                var textBounds = textLine.GetTextBounds(0, 1);

                Assert.Equal(1, textBounds.Count);

                var firstBounds = textBounds.First();

                Assert.True(firstBounds.TextRunBounds.Count > 0);
            }
        }

        [Fact]
        public void Should_GetTextBounds_With_EndOfParagraph()
        {
            var text = "abc";

            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);
                var textSource = new SingleBufferTextSource(text, defaultProperties, true);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(FlowDirection.LeftToRight, TextAlignment.Left,
                        true, true, defaultProperties, TextWrapping.NoWrap, 0, 0, 0));

                Assert.NotNull(textLine);

                var textBounds = textLine.GetTextBounds(3, 1);

                Assert.Equal(1, textBounds.Count);

                var firstBounds = textBounds.First();

                Assert.True(firstBounds.TextRunBounds.Count > 0);
            }
        }

        [Fact]
        public void Should_GetTextBounds_NotInfiniteLoop()
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);
                var shaperOption = new TextShaperOptions(Typeface.Default.GlyphTypeface, 10, 0, CultureInfo.CurrentCulture);
                var shaperOption2 = new TextShaperOptions(Typeface.Default.GlyphTypeface, 11, 0, CultureInfo.CurrentCulture);

                var textRuns = new List<TextRun>
                {
                    new ShapedTextRun(TextShaper.Current.ShapeText("قرأ ", shaperOption), defaultProperties),
                    new ShapedTextRun(TextShaper.Current.ShapeText("Wikipedia\u2122", shaperOption), defaultProperties),
                    new ShapedTextRun(TextShaper.Current.ShapeText("\u200e ", shaperOption2), defaultProperties),
                    new ShapedTextRun(TextShaper.Current.ShapeText("طوال اليوم", shaperOption), defaultProperties),
                    new ShapedTextRun(TextShaper.Current.ShapeText(".", shaperOption), defaultProperties)
                };

                var textSource = new FixedRunsTextSource(textRuns);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(FlowDirection.LeftToRight, TextAlignment.Left,
                            true, true, defaultProperties, TextWrapping.NoWrap, 0, 0, 0));

                Assert.NotNull(textLine);

                textLine.GetTextBounds(4, 11);
            }
        }

        [Fact]
        public void Should_GetTextBounds_Bidi()
        {
            var text = "אבגדה 12345 ABCDEF אבגדה";

            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);
                var textSource = new SingleBufferTextSource(text, defaultProperties, true);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(FlowDirection.LeftToRight, TextAlignment.Left,
                        true, true, defaultProperties, TextWrapping.NoWrap, 0, 0, 0));

                Assert.NotNull(textLine);

                var bounds = textLine.GetTextBounds(6, 1);

                Assert.Equal(1, bounds.Count);

                Assert.Equal(0, bounds[0].Rectangle.Left);

                bounds = textLine.GetTextBounds(5, 1);

                Assert.Equal(1, bounds.Count);

                // Layout bounds depend on the order in which floating-point glyph
                // advances are summed inside ShapedBuffer; that order changed when
                // the cluster-width cache landed, so this value moved by one ULP
                // (36.005859374999993 → 36.005859375). Both round to the same
                // sub-pixel position; use a tolerant compare to capture intent.
                Assert.Equal(36.005859375, bounds[0].Rectangle.Left, 5);

                bounds = textLine.GetTextBounds(0, 1);

                Assert.Equal(1, bounds.Count);

                // The space between the Hebrew word and the digits is drawn with the primary font
                // rather than the Hebrew fallback, which is 4.08 wider at this size, so everything
                // laid out after it sits that much further right.
                Assert.Equal(75.247031249999992, bounds[0].Rectangle.Right);

                bounds = textLine.GetTextBounds(11, 1);

                Assert.Equal(1, bounds.Count);

                Assert.Equal(75.247031249999992, bounds[0].Rectangle.Left);

                bounds = textLine.GetTextBounds(0, 25);

                Assert.Equal(5, bounds.Count);

                Assert.Equal(textLine.WidthIncludingTrailingWhitespace, bounds.Last().Rectangle.Right);

                // The paragraph end takes the left-to-right paragraph level, so it closes the line as an empty
                // left-to-right span after the trailing Hebrew word instead of joining it.
                var endOfParagraphBounds = bounds.Last();

                Assert.Equal(FlowDirection.LeftToRight, endOfParagraphBounds.FlowDirection);
                Assert.Equal(0, endOfParagraphBounds.Rectangle.Width);
                Assert.IsType<TextEndOfParagraph>(Assert.Single(endOfParagraphBounds.TextRunBounds).TextRun);
            }
        }

        [Fact]
        public void Should_GetTextBounds_Bidi_2()
        {
            var text = "אבג ABC אבג 123";

            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);
                var textSource = new SingleBufferTextSource(text, defaultProperties, true);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(FlowDirection.LeftToRight, TextAlignment.Left,
                        true, true, defaultProperties, TextWrapping.NoWrap, 0, 0, 0));

                Assert.NotNull(textLine);

                var bounds = textLine.GetTextBounds(0, text.Length);

                Assert.Equal(4, bounds.Count);

                var right = bounds.Last().Rectangle.Right;

                Assert.Equal(textLine.WidthIncludingTrailingWhitespace, right);
            }
        }

        [Fact]
        public void Should_GetPreviousCharacterHit_Non_Trailing()
        {
            var text = "123.45.67.•";

            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);
                var textSource = new SingleBufferTextSource(text, defaultProperties, true);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(FlowDirection.LeftToRight, TextAlignment.Left,
                        true, true, defaultProperties, TextWrapping.NoWrap, 0, 0, 0));

                Assert.NotNull(textLine);

                var characterHit = textLine.GetPreviousCaretCharacterHit(new CharacterHit(10, 1));
            }
        }

        [Theory]
        [InlineData("\0", 0.0)]
        [InlineData("\0\0\0", 0.0)]
        [InlineData("\0A\0\0", 7.201171875)]
        [InlineData("\0AA\0AA\0", 28.8046875)]
        public void Should_Ignore_Null_Terminator(string text, double width)
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);
                var textSource = new SingleBufferTextSource(text, defaultProperties, true);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(FlowDirection.LeftToRight, TextAlignment.Left,
                        true, true, defaultProperties, TextWrapping.NoWrap, 0, 0, 0));

                Assert.NotNull(textLine);

                Assert.Equal(width, textLine.Width);
            }
        }

        [Fact]
        public void Should_GetTextBounds_For_Clustered_Zero_Width_Characters()
        {
            const string text = "\r\n";

            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);

                var textSource = new TextFormatterTests.ListTextSource(new TextHidden(1), new TextCharacters(text, defaultProperties));

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(FlowDirection.LeftToRight, TextAlignment.Left,
                        true, true, defaultProperties, TextWrapping.NoWrap, 0, 0, 0));

                Assert.NotNull(textLine);

                var textBounds = textLine.GetTextBounds(2, 1);

                Assert.NotEmpty(textBounds);

                var firstBounds = textBounds[0];

                Assert.NotEmpty(firstBounds.TextRunBounds);

                var firstRunBounds = firstBounds.TextRunBounds[0];

                Assert.Equal(2, firstRunBounds.TextSourceCharacterIndex);

                Assert.Equal(1, firstRunBounds.Length);
            }
        }

        [InlineData("y", -8, -1.304, -5.44)]
        [InlineData("f", -12, -11.824, -4.44)]
        [InlineData("a", 1, -0.232, -20.44)]
        [Win32Theory("Values depend on the Skia platform backend")]
        public void Should_Produce_Overhang(string text, double leading, double trailing, double after)
        {
            const string symbolsFont = "resm:Avalonia.Skia.UnitTests.Assets?assembly=Avalonia.Skia.UnitTests#Source Serif";

            using (Start())
            {
                var typeface = new Typeface(FontFamily.Parse(symbolsFont));

                var defaultProperties = new GenericTextRunProperties(typeface, 64);

                var textSource = new SingleBufferTextSource(text, defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(FlowDirection.LeftToRight, TextAlignment.Left,
                        true, true, defaultProperties, TextWrapping.NoWrap, 0, 0, 0));

                Assert.NotNull(textLine);

                Assert.Equal(leading, textLine.OverhangLeading, 2);
                Assert.Equal(trailing, textLine.OverhangTrailing, 2);
                Assert.Equal(after, textLine.OverhangAfter, 2);
            }
        }

        [Fact]
        public void Should_GetTextBounds_For_Multiple_TextRuns()
        {
            var text = "Test👩🏽‍🚒";

            using (Start())
            {
                var typeface = Typeface.Default;

                var defaultProperties = new GenericTextRunProperties(typeface, 12);

                var textSource = new SingleBufferTextSource(text, defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(FlowDirection.LeftToRight, TextAlignment.Left,
                        true, true, defaultProperties, TextWrapping.NoWrap, 0, 0, 0));

                Assert.NotNull(textLine);

                var result = textLine.GetTextBounds(0, 11);

                Assert.Equal(1, result.Count);

                var firstBounds = result[0];

                Assert.NotEmpty(firstBounds.TextRunBounds);

                Assert.Equal(textLine.WidthIncludingTrailingWhitespace, firstBounds.Rectangle.Width, 2);
            }
        }

        [Fact]
        public void Should_GetTextBounds_Within_Cluster_2()
        {
            var text = "Test👩🏽‍🚒";

            using (Start())
            {
                var typeface = Typeface.Default;

                var defaultProperties = new GenericTextRunProperties(typeface, 12);

                var textSource = new SingleBufferTextSource(text, defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(FlowDirection.LeftToRight, TextAlignment.Left,
                        true, true, defaultProperties, TextWrapping.NoWrap, 0, 0, 0));

                Assert.NotNull(textLine);

                var textPosition = 0;

                while (textPosition < text.Length)
                {
                    var bounds = textLine.GetTextBounds(textPosition, 1);

                    Assert.Equal(1, bounds.Count);

                    var firstBounds = bounds[0];

                    Assert.Equal(1, firstBounds.TextRunBounds.Count);

                    var firstRunBounds = firstBounds.TextRunBounds[0];

                    Assert.Equal(textPosition, firstRunBounds.TextSourceCharacterIndex);

                    var expectedDistance = firstRunBounds.Rectangle.Left;

                    var characterHit = new CharacterHit(textPosition);

                    var distance = textLine.GetDistanceFromCharacterHit(characterHit);

                    Assert.Equal(expectedDistance, distance, 2);

                    var nextCharacterHit = textLine.GetNextCaretCharacterHit(characterHit);

                    var expectedNextPosition = textPosition + firstRunBounds.Length;

                    var nextPosition = nextCharacterHit.FirstCharacterIndex + nextCharacterHit.TrailingLength;

                    Assert.Equal(expectedNextPosition, nextPosition);

                    var previousCharacterHit = textLine.GetPreviousCaretCharacterHit(nextCharacterHit);

                    Assert.Equal(characterHit, previousCharacterHit);

                    textPosition += firstRunBounds.Length;
                }
            }
        }

        [Fact]
        public void Should_Get_TextBounds_With_Mixed_Runs_Within_Cluster()
        {
            using (Start())
            {
                const string manropeFont = "resm:Avalonia.Skia.UnitTests.Fonts?assembly=Avalonia.Skia.UnitTests#Manrope";

                var typeface = new Typeface(manropeFont);

                var defaultProperties = new GenericTextRunProperties(typeface);
                var text = "Fotografin";
                var shaperOption = new TextShaperOptions(typeface.GlyphTypeface);

                var firstRun = new ShapedTextRun(TextShaper.Current.ShapeText(text, shaperOption), defaultProperties);

                var textRuns = new List<TextRun>
                {
                    new CustomDrawableRun(),
                    new CustomDrawableRun(),
                    firstRun,
                    new CustomDrawableRun(),
                };

                var textSource = new FixedRunsTextSource(textRuns);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var textBounds = textLine.GetTextBounds(10, 1);

                Assert.Equal(1, textBounds.Count);

                var firstBounds = textBounds[0];

                Assert.NotEmpty(firstBounds.TextRunBounds);

                var firstRunBounds = firstBounds.TextRunBounds[0];

                Assert.Equal(1, firstRunBounds.Length);
            }
        }

        [Fact]
        public void Should_Get_TextBounds_With_Glue()
        {
            using (Start())
            {
                var typeface = Typeface.Default;

                var defaultProperties = new GenericTextRunProperties(typeface);
                var text = "a\u202C\u202C\u202C\u202Cb";

                var textSource = new SingleBufferTextSource(text, defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var textBounds = textLine.GetTextBounds(1, 1);

                Assert.NotEmpty(textBounds);

                var firstTextBounds = textBounds[0];

                Assert.NotEmpty(firstTextBounds.TextRunBounds);

                var firstRunBounds = firstTextBounds.TextRunBounds[0];

                Assert.Equal(1, firstRunBounds.TextSourceCharacterIndex);
                Assert.Equal(1, firstRunBounds.Length);
            }
        }

        [Fact]
        public void Should_Get_TextBounds_Tamil()
        {
            var text = "எடுத்துக்காட்டு வழி வினவல்";

            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);
                var textSource = new SingleBufferTextSource(text, defaultProperties, true);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(FlowDirection.LeftToRight, TextAlignment.Left,
                        true, true, defaultProperties, TextWrapping.NoWrap, 0, 0, 0));

                Assert.NotNull(textLine);

                Assert.NotEmpty(textLine.TextRuns);

                var firstRun = textLine.TextRuns[0] as ShapedTextRun;

                Assert.NotNull(firstRun);

                var clusterWidth = new List<double>();
                var distances = new List<double>();
                var clusters = new List<int>();
                var lastCluster = -1;
                var currentDistance = 0.0;
                var currentAdvance = 0.0;

                foreach (var glyphInfo in firstRun.ShapedBuffer)
                {
                    if (lastCluster != glyphInfo.GlyphCluster)
                    {
                        clusterWidth.Add(currentAdvance);
                        distances.Add(currentDistance);
                        clusters.Add(glyphInfo.GlyphCluster);

                        currentAdvance = 0;
                    }

                    lastCluster = glyphInfo.GlyphCluster;
                    currentDistance += glyphInfo.GlyphAdvance;
                    currentAdvance += glyphInfo.GlyphAdvance;
                }

                clusterWidth.RemoveAt(0);

                clusterWidth.Add(currentAdvance);

                for (var i = 6; i < clusters.Count; i++)
                {
                    var cluster = clusters[i];
                    var expectedDistance = distances[i];
                    var expectedWidth = clusterWidth[i];

                    var actualDistance = textLine.GetDistanceFromCharacterHit(new CharacterHit(cluster));

                    Assert.Equal(expectedDistance, actualDistance, 2);

                    var characterHit = textLine.GetCharacterHitFromDistance(expectedDistance);

                    var textPosition = characterHit.FirstCharacterIndex + characterHit.TrailingLength;

                    Assert.Equal(cluster, textPosition);

                    var bounds = textLine.GetTextBounds(cluster, 1);

                    Assert.NotNull(bounds);
                    Assert.NotEmpty(bounds);

                    var firstBounds = bounds[0];

                    Assert.NotEmpty(firstBounds.TextRunBounds);

                    var firstRunBounds = firstBounds.TextRunBounds[0];

                    Assert.Equal(cluster, firstRunBounds.TextSourceCharacterIndex);

                    var width = firstRunBounds.Rectangle.Width;

                    Assert.Equal(expectedWidth, width, 2);
                }
            }
        }

        [Fact]
        public void Should_GetTextBounds_Trailing_ZeroWidth()
        {
            var text = "dasdsad\r\n";

            using (Start())
            {
                var typeface = Typeface.Default;

                var defaultProperties = new GenericTextRunProperties(typeface);
                var shaperOption = new TextShaperOptions(typeface.GlyphTypeface);

                var textSource = new SingleBufferTextSource(text, defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var textBounds = textLine.GetTextBounds(7, 3);

                Assert.NotEmpty(textBounds);

                var firstBounds = textBounds[0];

                Assert.NotEmpty(firstBounds.TextRunBounds);

                var firstRunBounds = firstBounds.TextRunBounds[0];

                Assert.Equal(7, firstRunBounds.TextSourceCharacterIndex);

                Assert.Equal(2, firstRunBounds.Length);
            }
        }

        [Fact]
        public void Should_Add_Half_LineGap_To_Baseline()
        {
            using (Start())
            {
                var typeface = new Typeface("resm:Avalonia.Skia.UnitTests.Fonts?assembly=Avalonia.Skia.UnitTests#Inter");
                var defaultProperties = new GenericTextRunProperties(typeface);

                var textSource = new SingleBufferTextSource("F", defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var textMetrics = new TextMetrics(typeface.GlyphTypeface, 12);

                var expectedBaseline = -textMetrics.Ascent + textMetrics.LineGap / 2;

                Assert.Equal(expectedBaseline, textLine.Baseline);
            }
        }

        [Fact]
        public void Should_Clamp_Baseline_When_LineHeight_Is_Smaller_Than_Natural()
        {
            using (Start())
            {
                var typeface = new Typeface("resm:Avalonia.Skia.UnitTests.Fonts?assembly=Avalonia.Skia.UnitTests#Inter");
                var defaultProperties = new GenericTextRunProperties(typeface);

                var textSource = new SingleBufferTextSource("F", defaultProperties);

                var formatter = new TextFormatterImpl();

                var textMetrics = new TextMetrics(typeface.GlyphTypeface, 12);
                var natural = -textMetrics.Ascent + textMetrics.Descent + textMetrics.LineGap;

                var smallerLineHeight = natural - 2;

                // Force a smaller line height than ascent+descent+lineGap
                var paragraphProps = new GenericTextParagraphProperties(defaultProperties, lineHeight: smallerLineHeight);

                var textLine = formatter.FormatLine(textSource, 0, double.PositiveInfinity, paragraphProps);

                Assert.NotNull(textLine);

                // In this case, baseline should equal -Ascent (lineGap ignored)
                var expectedBaseline = -textMetrics.Ascent;

                Assert.Equal(expectedBaseline, textLine.Baseline);
                Assert.Equal(paragraphProps.LineHeight, textLine.Height);
            }
        }

        [Fact]
        public void Should_Distribute_Extra_Space_When_LineHeight_Is_Larger_Than_Natural()
        {
            using (Start())
            {
                var typeface = new Typeface("resm:Avalonia.Skia.UnitTests.Fonts?assembly=Avalonia.Skia.UnitTests#Inter");
                var defaultProperties = new GenericTextRunProperties(typeface);

                var textSource = new SingleBufferTextSource("F", defaultProperties);

                var formatter = new TextFormatterImpl();

                var textMetrics = new TextMetrics(typeface.GlyphTypeface, 12);
                var natural = -textMetrics.Ascent + textMetrics.Descent + textMetrics.LineGap;

                var largerLineHeight = natural + 50;

                var paragraphProps = new GenericTextParagraphProperties(defaultProperties, lineHeight: largerLineHeight);

                var textLine = formatter.FormatLine(textSource, 0, double.PositiveInfinity, paragraphProps);

                Assert.NotNull(textLine);

                // Extra space is distributed evenly above and below
                var extra = largerLineHeight - (textMetrics.Descent - textMetrics.Ascent);
                var expectedBaseline = -textMetrics.Ascent + extra / 2;

                Assert.Equal(expectedBaseline, textLine.Baseline, 5);
                Assert.Equal(largerLineHeight, textLine.Height, 5);
            }
        }

        [Fact]
        public void Backspace_Should_Treat_CRLF_As_A_Unit()
        {
            using (Start())
            {
                var typeface = new Typeface(FontFamily.Parse("resm:Avalonia.Skia.UnitTests.Fonts?assembly=Avalonia.Skia.UnitTests#Manrope"));
                var defaultProperties = new GenericTextRunProperties(typeface);
                var textSource = new SingleBufferTextSource("one\r\n", defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var backspaceHit = textLine.GetBackspaceCaretCharacterHit(new CharacterHit(5));

                Assert.Equal(3, backspaceHit.FirstCharacterIndex);
            }
        }

        [Theory]
        [InlineData("a\U0001F5C2\uFE0F", 1)]
        [InlineData("a\u2601\uFE0F", 1)]
        [InlineData("a1\uFE0F", 1)]
        [InlineData("\u845B\U000E0100", 0)]
        [InlineData("a\U0001F1EF\U0001F1F5", 1)]
        [InlineData("\U0001F1EF\U0001F1F5\U0001F1FA\U0001F1F8", 4)]
        [InlineData("a\U0001F468\u200D\U0001F4BB", 3)]
        [InlineData("a\U0001F441\uFE0F\u200D\U0001F5E8\uFE0F", 4)]
        [InlineData("a\U0001F3F4\U000E0067\U000E0062\U000E0065\U000E006E\U000E0067\U000E007F", 3)]
        public void Backspace_Should_Keep_Variation_Sequences_Flags_And_Joiners_Together(string text, int expectedIndex)
        {
            using (Start())
            {
                var textLine = FormatBackspaceLine(text);

                var backspaceHit = textLine.GetBackspaceCaretCharacterHit(new CharacterHit(text.Length));

                Assert.Equal(expectedIndex, backspaceHit.FirstCharacterIndex);
            }
        }

        [Theory]
        [InlineData("\u0915\u093F\u0903", 2)]
        [InlineData("\u0B95\u0BBE", 1)]
        [InlineData("e\u0301", 1)]
        [InlineData("a\U0001F44D\U0001F3FD", 3)]
        [InlineData("a1\uFE0F\u20E3", 3)]
        [InlineData("a\U0001F1EF\U0001F1F5\U0001F1FA", 5)]
        [InlineData("a\u200D", 1)]
        [InlineData("\u0915\u094D\u200D\u0937", 3)]
        public void Backspace_Should_Remove_Last_Codepoint_Of_Cluster(string text, int expectedIndex)
        {
            using (Start())
            {
                var textLine = FormatBackspaceLine(text);

                var backspaceHit = textLine.GetBackspaceCaretCharacterHit(new CharacterHit(text.Length));

                Assert.Equal(expectedIndex, backspaceHit.FirstCharacterIndex);
            }
        }

        private static TextLine FormatBackspaceLine(string text)
        {
            var typeface = new Typeface(FontFamily.Parse("resm:Avalonia.Skia.UnitTests.Fonts?assembly=Avalonia.Skia.UnitTests#Manrope"));
            var defaultProperties = new GenericTextRunProperties(typeface);
            var textSource = new SingleBufferTextSource(text, defaultProperties);

            var formatter = new TextFormatterImpl();

            var textLine =
                formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                    new GenericTextParagraphProperties(defaultProperties));

            Assert.NotNull(textLine);

            return textLine;
        }

        [Fact]
        public void Should_Collapse_With_TextPathSegmentTrimming_Without_PathSegment()
        {
            var text = "foo";

            using (Start())
            {
                var typeface = Typeface.Default;

                var defaultProperties = new GenericTextRunProperties(typeface);

                var textSource = new SingleBufferTextSource(text, defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var trimming = new TextPathSegmentTrimming("*");

                var collapsingProperties = trimming.CreateCollapsingProperties(new TextCollapsingCreateInfo(15, defaultProperties, FlowDirection.LeftToRight));

                var collapsedLine = textLine.Collapse(collapsingProperties);

                Assert.NotNull(collapsedLine);

                var result = ExtractTextFromRuns(collapsedLine);

                Assert.Equal("*o", result);
            }
        }

        [Fact]
        public void Should_Collapse_With_TextPathSegmentTrimming_NoSpace()
        {
            var text = "foo";

            using (Start())
            {
                var typeface = Typeface.Default;

                var defaultProperties = new GenericTextRunProperties(typeface);

                var textSource = new SingleBufferTextSource(text, defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var trimming = new TextPathSegmentTrimming("*");

                var collapsingProperties = trimming.CreateCollapsingProperties(new TextCollapsingCreateInfo(8, defaultProperties, FlowDirection.LeftToRight));

                var collapsedLine = textLine.Collapse(collapsingProperties);

                Assert.NotNull(collapsedLine);

                var result = ExtractTextFromRuns(collapsedLine);

                Assert.Equal("*", result);
            }
        }

        [Theory]
        [InlineData("somedirectory\\")]
        [InlineData("somedirectory/")]
        public void TruncatePath_PathEndingWithSlash_ReturnsNonEmpty(string path)
        {
            var typeface = Typeface.Default;

            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(typeface);

                var textSource = new SingleBufferTextSource(path, defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var trimming = new TextPathSegmentTrimming("*");

                var collapsingProperties = trimming.CreateCollapsingProperties(new TextCollapsingCreateInfo(50, defaultProperties, FlowDirection.LeftToRight));

                var collapsedLine = textLine.Collapse(collapsingProperties);

                Assert.NotNull(collapsedLine);

                var result = ExtractTextFromRuns(collapsedLine);

                Assert.True(result.Contains("ory"));
            }
        }

        [Theory]
        [InlineData("directory\\file.txt")]
        [InlineData("directory/file.txt")]
        public void Should_Collapse_With_Ellipsis(string path)
        {
            var typeface = Typeface.Default;
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(typeface);

                var textSource = new SingleBufferTextSource(path, defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var trimming = new TextPathSegmentTrimming("*");

                var collapsingProperties = trimming.CreateCollapsingProperties(new TextCollapsingCreateInfo(8, defaultProperties, FlowDirection.LeftToRight));

                var collapsedLine = textLine.Collapse(collapsingProperties);

                Assert.NotNull(collapsedLine);

                var result = ExtractTextFromRuns(collapsedLine);

                Assert.Equal("*", result);
            }
        }


        [Fact]
        public void Should_Trim_Path_At_The_End()
        {
            string text = "verylongdirectory\\file.txt";

            using (Start())
            {
                var typeface = Typeface.Default;

                var defaultProperties = new GenericTextRunProperties(typeface);

                var textSource = new SingleBufferTextSource(text, defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var trimming = new TextPathSegmentTrimming("*");

                var collapsingProperties = trimming.CreateCollapsingProperties(new TextCollapsingCreateInfo(40, defaultProperties, FlowDirection.LeftToRight));

                var collapsedLine = textLine.Collapse(collapsingProperties);

                Assert.NotNull(collapsedLine);

                var result = ExtractTextFromRuns(collapsedLine);

                Assert.Equal("*.txt", result);
            }
        }

        [Fact]
        public void GetCharacterHitFromDistance_Should_Not_Look_Up_Every_Run_It_Passes()
        {
            using (Start())
            {
                AssertIndexedRunLookupsDoNotQuadruple((textLine, runCount) =>
                {
                    var runWidth = textLine.WidthIncludingTrailingWhitespace / runCount;

                    var characterHit = textLine.GetCharacterHitFromDistance(textLine.WidthIncludingTrailingWhitespace - runWidth / 4);

                    Assert.Equal(runCount - 1, characterHit.FirstCharacterIndex);
                    Assert.Equal(1, characterHit.TrailingLength);
                });
            }
        }

        [Fact]
        public void GetDistanceFromCharacterHit_Should_Not_Rescan_Runs_For_Every_Run_It_Passes()
        {
            using (Start())
            {
                AssertIndexedRunLookupsDoNotQuadruple((textLine, runCount) =>
                {
                    var runWidth = textLine.WidthIncludingTrailingWhitespace / runCount;

                    var distance = textLine.GetDistanceFromCharacterHit(new CharacterHit(runCount - 1));

                    Assert.Equal((runCount - 1) * runWidth, distance, 5);
                });
            }
        }

        [Fact]
        public void GetTextBounds_Should_Not_Rescan_Runs_For_Every_Run_It_Passes()
        {
            using (Start())
            {
                AssertIndexedRunLookupsDoNotQuadruple((textLine, runCount) =>
                {
                    var runWidth = textLine.WidthIncludingTrailingWhitespace / runCount;

                    var bounds = Assert.Single(textLine.GetTextBounds(runCount - 2, 1));

                    Assert.Equal((runCount - 2) * runWidth, bounds.Rectangle.Left, 5);
                    Assert.Equal(runWidth, bounds.Rectangle.Width, 5);
                });
            }
        }

        [Fact]
        public void GetTextBounds_Should_Not_Sum_Run_Widths_For_Every_Bounds()
        {
            using (Start())
            {
                var sizeReads = CountSizeReads(250);
                var doubledSizeReads = CountSizeReads(500);

                Assert.InRange(doubledSizeReads, sizeReads, sizeReads * 3);
            }

            static int CountSizeReads(int runCount)
            {
                var runs = Enumerable.Range(0, runCount).Select(_ => new CountingDrawableRun()).ToArray();
                var textLine = FormatRuns(FlowDirection.RightToLeft, runs);
                var runWidth = runs[0].Size.Width;
                var readsBefore = runs.Sum(x => x.SizeReads);

                var bounds = Assert.Single(textLine.GetTextBounds(0, runCount));

                Assert.Equal(runCount * runWidth, bounds.Rectangle.Width);

                for (var i = 0; i < runCount; i++)
                {
                    Assert.Equal(i * runWidth, bounds.TextRunBounds[i].Rectangle.Left);
                    Assert.Equal(runCount - 1 - i, bounds.TextRunBounds[i].TextSourceCharacterIndex);
                }

                return runs.Sum(x => x.SizeReads) - readsBefore;
            }
        }

        [Theory]
        [InlineData(FlowDirection.LeftToRight)]
        [InlineData(FlowDirection.RightToLeft)]
        public void GetTextBounds_Of_Alternating_Directions_Should_Match_The_Bounds_Of_Each_Character(FlowDirection flowDirection)
        {
            using (Start())
            {
                const int runCount = 40;

                var defaultProperties = new GenericTextRunProperties(Typeface.Default);
                var runs = Enumerable.Range(0, runCount)
                    .Select(i => (TextRun)new TextCharacters(i % 2 == 0 ? "a" : "א", defaultProperties))
                    .ToArray();
                var textLine = FormatRuns(flowDirection, runs);

                var runBounds = textLine.GetTextBounds(0, runCount)
                    .SelectMany(x => x.TextRunBounds)
                    .ToDictionary(x => x.TextSourceCharacterIndex);

                Assert.Equal(runCount, runBounds.Count);

                for (var i = 0; i < runCount; i++)
                {
                    var characterBounds = Assert.Single(textLine.GetTextBounds(i, 1));

                    Assert.Equal(characterBounds.Rectangle.Left, runBounds[i].Rectangle.Left, 5);
                    Assert.Equal(characterBounds.Rectangle.Width, runBounds[i].Rectangle.Width, 5);
                }
            }
        }

        private static void AssertIndexedRunLookupsDoNotQuadruple(Action<TextLine, int> hitTest)
        {
            var lookups = CountLookups(250);
            var doubledLookups = CountLookups(500);

            Assert.InRange(doubledLookups, lookups, lookups * 3);

            int CountLookups(int runCount)
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);
                var runs = Enumerable.Range(0, runCount)
                    .Select(_ => (TextRun)new TextCharacters("a", defaultProperties))
                    .ToArray();
                var textLine = FormatRuns(FlowDirection.LeftToRight, runs);
                var indexedTextRuns = new CountingIndexedTextRuns(textLine._indexedTextRuns!);

                textLine._indexedTextRuns = indexedTextRuns;

                hitTest(textLine, runCount);

                return indexedTextRuns.Lookups;
            }
        }

        private static TextLineImpl FormatRuns(FlowDirection flowDirection, IReadOnlyList<TextRun> runs)
        {
            var paragraphProperties = new GenericTextParagraphProperties(flowDirection, TextAlignment.Left, true, false,
                new GenericTextRunProperties(Typeface.Default), TextWrapping.NoWrap, 0, 0, 0);

            var textLine = new TextFormatterImpl().FormatLine(new FixedRunsTextSource(runs), 0, double.PositiveInfinity,
                paragraphProperties);

            Assert.NotNull(textLine);
            Assert.Equal(runs.Count, textLine.TextRuns.Count);

            return (TextLineImpl)textLine;
        }

        public static string ExtractTextFromRuns(TextLine textLine)
        {
            // Only extract text for ShapedTextRun instances.
            return string.Concat(textLine.TextRuns
                .OfType<ShapedTextRun>()
                .Select(r => r.Text.ToString()));
        }

        private class CountingDrawableRun : CustomDrawableRun
        {
            public int SizeReads { get; private set; }

            public override Size Size
            {
                get
                {
                    SizeReads++;

                    return base.Size;
                }
            }
        }

        private class CountingIndexedTextRuns : IReadOnlyList<IndexedTextRun>
        {
            private readonly IReadOnlyList<IndexedTextRun> _indexedTextRuns;

            public CountingIndexedTextRuns(IReadOnlyList<IndexedTextRun> indexedTextRuns)
            {
                _indexedTextRuns = indexedTextRuns;
            }

            public int Lookups { get; private set; }

            public int Count => _indexedTextRuns.Count;

            public IndexedTextRun this[int index]
            {
                get
                {
                    Lookups++;

                    return _indexedTextRuns[index];
                }
            }

            public IEnumerator<IndexedTextRun> GetEnumerator() => _indexedTextRuns.GetEnumerator();

            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }

        private class FixedRunsTextSource : ITextSource
        {
            private readonly IReadOnlyList<TextRun> _textRuns;

            public FixedRunsTextSource(IReadOnlyList<TextRun> textRuns)
            {
                _textRuns = textRuns;
            }

            public TextRun? GetTextRun(int textSourceIndex)
            {
                var currentPosition = 0;

                foreach (var textRun in _textRuns)
                {
                    if (currentPosition == textSourceIndex)
                    {
                        return textRun;
                    }

                    currentPosition += textRun.Length;
                }

                return null;
            }
        }

        private static IDisposable Start()
        {
            var disposable = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface
                .With(renderInterface: new PlatformRenderInterface(null),
                    fontManagerImpl: new CustomFontManagerImpl()));

            return disposable;
        }
    }
}
