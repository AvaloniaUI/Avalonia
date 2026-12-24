#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Media.TextFormatting.Unicode;
using Avalonia.Platform;
using Avalonia.UnitTests;
using Avalonia.Utilities;
using Xunit;

namespace Avalonia.Skia.UnitTests.Media.TextFormatting
{
    public class TextFormatterTests
    {
        [Fact]
        public void Should_Format_TextRuns_With_Default_Style()
        {
            using (Start())
            {
                const string text = "0123456789";

                var defaultProperties =
                    new GenericTextRunProperties(Typeface.Default, 12, foregroundBrush: Brushes.Black);

                var textSource = new SingleBufferTextSource(text, defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine = formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                    new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                Assert.Single(textLine.TextRuns);

                var textRun = textLine.TextRuns[0];

                Assert.NotNull(textRun.Properties);

                Assert.Equal(defaultProperties.Typeface, textRun.Properties.Typeface);

                Assert.Equal(defaultProperties.ForegroundBrush, textRun.Properties.ForegroundBrush);

                Assert.Equal(text.Length, textRun.Length);
            }
        }

        [Fact]
        public void Should_Format_TextRuns_With_Multiple_Buffers()
        {
            using (Start())
            {
                var defaultProperties =
                    new GenericTextRunProperties(Typeface.Default, 12, foregroundBrush: Brushes.Black);

                var textSource = new MultiBufferTextSource(defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine = formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                    new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                Assert.Equal(5, textLine.TextRuns.Count);

                Assert.Equal(50, textLine.Length);
            }
        }

        private class TextSourceWithDummyRuns : ITextSource
        {
            private readonly TextRunProperties _properties;
            private readonly List<ValueSpan<TextRun>> _textRuns;

            public TextSourceWithDummyRuns(TextRunProperties properties)
            {
                _properties = properties;

                _textRuns = new List<ValueSpan<TextRun>>
                {
                    new ValueSpan<TextRun>(0, 5, new TextCharacters("Hello", _properties)),
                    new ValueSpan<TextRun>(5, 1, new DummyRun()),
                    new ValueSpan<TextRun>(6, 1, new DummyRun()),
                    new ValueSpan<TextRun>(7, 6, new TextCharacters(" World", _properties))
                };
            }

            public TextRun GetTextRun(int textSourceIndex)
            {
                foreach (var run in _textRuns)
                {
                    if (textSourceIndex < run.Start + run.Length)
                    {
                        return run.Value;
                    }
                }

                return new TextEndOfParagraph();
            }

            private class DummyRun : TextRun
            {
                public DummyRun()
                {
                    Length = DefaultTextSourceLength;
                }

                public override int Length { get; }
            }
        }

        [Fact]
        public void Should_Format_TextLine_With_Non_Text_TextRuns()
        {
            using (Start())
            {
                var defaultProperties =
                    new GenericTextRunProperties(Typeface.Default, 12, foregroundBrush: Brushes.Black);

                var textSource = new TextSourceWithDummyRuns(defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine = formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                    new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                Assert.Equal(5, textLine.TextRuns.Count);

                Assert.Equal(14, textLine.Length);
            }
        }

        [Fact]
        public void Should_Format_TextLine_With_Non_Text_TextRuns_RightToLeft()
        {
            using (Start())
            {
                var defaultProperties =
                    new GenericTextRunProperties(Typeface.Default, 12, foregroundBrush: Brushes.Black);

                var textSource = new TextSourceWithDummyRuns(defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine = formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                    new GenericTextParagraphProperties(FlowDirection.RightToLeft, TextAlignment.Left, true, true, defaultProperties, TextWrapping.NoWrap, 0, 0, 0));

                Assert.NotNull(textLine);

                Assert.Equal(5, textLine.TextRuns.Count);

                Assert.Equal(14, textLine.Length);

                // The paragraph end takes the paragraph level, so it is visually first in a right-to-left line.
                var first = textLine.TextRuns[0] as TextEndOfParagraph;

                var second = textLine.TextRuns[1] as ShapedTextRun;

                Assert.NotNull(first);

                Assert.NotNull(second);

                Assert.Equal("Hello".AsMemory(), second.Text);
            }
        }

        [Theory]
        [InlineData("אב Hello.", ".")]
        [InlineData("אב 'Hello'", "'")]
        [InlineData("אב Hello ", " ")]
        public void Should_Place_Trailing_Neutrals_At_The_End_Of_A_RightToLeft_Line(string text, string neutral)
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);
                var textLine = FormatRightToLeft(new SimpleTextSource(text, defaultProperties), defaultProperties);

                Assert.IsType<TextEndOfParagraph>(textLine.TextRuns[0]);
                Assert.Equal(neutral, textLine.TextRuns[1].Text.ToString());
                Assert.Equal("Hello", textLine.TextRuns[2].Text.ToString());
            }
        }

        [Theory]
        [InlineData("אבג", 1)]
        [InlineData("Hello", 2)]
        public void Should_Keep_Bidi_Level_Of_Text_After_Run_Without_Text(string text, int expectedLevel)
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);
                var textSource = new ListTextSource(
                    new CustomDrawableRun(new Size(30, 10), 10), new TextCharacters(text, defaultProperties));

                var textLine = FormatRightToLeft(textSource, defaultProperties);

                var textRun = Assert.Single(textLine.TextRuns.OfType<ShapedTextRun>());

                Assert.Equal(text, textRun.Text.ToString());
                Assert.Equal(expectedLevel, textRun.BidiLevel);

                // The drawable run comes first, so it is at the right
                Assert.IsType<CustomDrawableRun>(textLine.TextRuns[^1]);
            }
        }

        [Fact]
        public void Should_Detect_Alignment_From_Text_After_Run_Without_Text()
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);
                var textSource = new ListTextSource(
                    new CustomDrawableRun(new Size(30, 10), 10), new TextCharacters("אבג", defaultProperties));

                var textLine = new TextFormatterImpl().FormatLine(textSource, 0, 500,
                    new GenericTextParagraphProperties(FlowDirection.LeftToRight, TextAlignment.DetectFromContent, true,
                        true, defaultProperties, TextWrapping.NoWrap, 0, 0, 0));

                Assert.NotNull(textLine);
                Assert.Equal(500 - textLine.WidthIncludingTrailingWhitespace, textLine.Start, 2);
            }
        }

        private static TextLine FormatRightToLeft(ITextSource textSource, TextRunProperties defaultProperties)
        {
            var textLine = new TextFormatterImpl().FormatLine(textSource, 0, double.PositiveInfinity,
                new GenericTextParagraphProperties(FlowDirection.RightToLeft, TextAlignment.Left, true, true,
                    defaultProperties, TextWrapping.NoWrap, 0, 0, 0));

            Assert.NotNull(textLine);

            return textLine;
        }

        [Fact]
        public void Should_Reset_Bidi_Levels_Of_Trailing_Whitespaces_After_TextWrapping()
        {
            using (Start())
            {
                const string text = "aaa bbb";

                var defaultProperties = new GenericTextRunProperties(Typeface.Default);

                var paragraphProperties = new GenericTextParagraphProperties(FlowDirection.RightToLeft, TextAlignment.Right, true,
                                                                             true, defaultProperties, TextWrapping.Wrap, 0, 0, 0);

                var textSource = new SimpleTextSource(text, defaultProperties);

                var formatter = new TextFormatterImpl();

                var firstLine = formatter.FormatLine(textSource, 0, 50, paragraphProperties);

                Assert.NotNull(firstLine);

                Assert.Equal(2, firstLine.TextRuns.Count);

                var first = firstLine.TextRuns[0] as ShapedTextRun;

                var second = firstLine.TextRuns[1] as ShapedTextRun;

                Assert.NotNull(first);

                Assert.NotNull(second);

                Assert.Equal(" ", first.Text.ToString());

                Assert.Equal("aaa", second.Text.ToString());

                Assert.Equal(1, first.BidiLevel);

                Assert.Equal(2, second.BidiLevel);
            }
        }


        [Fact]
        public void Should_Reset_Bidi_Levels_Of_Trailing_Whitespaces_After_TextWrapping_2()
        {
            using (Start())
            {
                const string text = "אאא בבב";

                var defaultProperties = new GenericTextRunProperties(Typeface.Default);

                var paragraphProperties = new GenericTextParagraphProperties(FlowDirection.LeftToRight, TextAlignment.Left, true,
                                                                             true, defaultProperties, TextWrapping.Wrap, 0, 0, 0);

                var textSource = new SimpleTextSource(text, defaultProperties);

                var formatter = new TextFormatterImpl();

                var firstLine = formatter.FormatLine(textSource, 0, 40, paragraphProperties);

                Assert.NotNull(firstLine);

                Assert.Equal(2, firstLine.TextRuns.Count);

                var first = firstLine.TextRuns[0] as ShapedTextRun;

                var second = firstLine.TextRuns[1] as ShapedTextRun;

                Assert.NotNull(first);

                Assert.NotNull(second);

                Assert.Equal("אאא", first.Text.ToString());

                Assert.Equal(" ", second.Text.ToString());

                Assert.Equal(1, first.BidiLevel);

                Assert.Equal(0, second.BidiLevel);
            }
        }

        [Theory]
        [InlineData("\u202Eabc\u202C", 1)] // RLO ... PDF
        [InlineData("\u202Babc\u202C", 2)] // RLE ... PDF
        [InlineData("\u2067abc\u2069", 2)] // RLI ... PDI
        public void Should_Resolve_Explicit_Formatting_After_Another_Paragraph(string text, int expectedLevel)
        {
            using (Start())
            {
                var defaultProperties =
                    new GenericTextRunProperties(Typeface.Default, 12, foregroundBrush: Brushes.Black);

                var paragraphProperties = new GenericTextParagraphProperties(defaultProperties);

                var formatter = new TextFormatterImpl();

                formatter.FormatLine(new SingleBufferTextSource("abc", defaultProperties), 0,
                    double.PositiveInfinity, paragraphProperties);

                var textLine = formatter.FormatLine(new SingleBufferTextSource(text, defaultProperties), 0,
                    double.PositiveInfinity, paragraphProperties);

                Assert.NotNull(textLine);

                var textRun = textLine.TextRuns.OfType<ShapedTextRun>()
                    .Single(x => x.Text.Span.IndexOf('a') >= 0);

                Assert.Equal(expectedLevel, textRun.BidiLevel);
            }
        }

        [Fact]
        public void Should_Format_TextRuns_With_TextRunStyles()
        {
            using (Start())
            {
                const string text = "0123456789";

                var defaultProperties =
                    new GenericTextRunProperties(Typeface.Default, 12, foregroundBrush: Brushes.Black);

                var GenericTextRunPropertiesRuns = new[]
                {
                    new ValueSpan<TextRunProperties>(0, 3, defaultProperties),
                    new ValueSpan<TextRunProperties>(3, 3,
                        new GenericTextRunProperties(Typeface.Default, 13, foregroundBrush: Brushes.Black)),
                    new ValueSpan<TextRunProperties>(6, 3,
                        new GenericTextRunProperties(Typeface.Default, 14, foregroundBrush: Brushes.Black)),
                    new ValueSpan<TextRunProperties>(9, 1, defaultProperties)
                };

                var textSource = new FormattedTextSource(text, defaultProperties, GenericTextRunPropertiesRuns);

                var formatter = new TextFormatterImpl();

                var textLine = formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                    new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                Assert.Equal(text.Length, textLine.Length);

                for (var i = 0; i < GenericTextRunPropertiesRuns.Length; i++)
                {
                    var GenericTextRunPropertiesRun = GenericTextRunPropertiesRuns[i];

                    var textRun = textLine.TextRuns[i];

                    Assert.Equal(GenericTextRunPropertiesRun.Length, textRun.Length);
                }
            }
        }

        [Theory]
        [InlineData("0123", 1)]
        [InlineData("\r\n", 1)]
        [InlineData("👍b", 2)]
        [InlineData("a👍b", 3)]
        [InlineData("a👍子b", 4)]
        public void Should_Produce_Unique_Runs(string text, int numberOfRuns)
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

                Assert.Equal(numberOfRuns, textLine.TextRuns.Count);
            }
        }

        [Fact]
        public void Should_Not_Absorb_Whitespace_Into_A_Fallback_Run()
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);

                const string text = "👍 👍 👍 👍";

                var textSource = new SingleBufferTextSource(text, defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                // Four emoji in a fallback font, separated by three spaces the primary font covers:
                // the spaces keep the primary's metrics instead of the emoji font's, so they form
                // runs of their own.
                Assert.Equal(7, textLine.TextRuns.Count);

                for (var i = 0; i < textLine.TextRuns.Count; i++)
                {
                    var isSpace = i % 2 == 1;

                    Assert.Equal(isSpace ? 1 : 2, textLine.TextRuns[i].Length);
                    Assert.Equal(isSpace, defaultProperties.Typeface == textLine.TextRuns[i].Properties!.Typeface);
                }
            }
        }

        [Fact]
        public void Should_Split_Run_On_Script()
        {
            using (Start())
            {
                const string text = "ABCDالدولي";

                var defaultProperties = new GenericTextRunProperties(Typeface.Default);

                var textSource = new SingleBufferTextSource(text, defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var firstRun = textLine.TextRuns[0];

                Assert.Equal(4, firstRun.Length);
            }
        }

        [InlineData("𐐷𐐷𐐷𐐷𐐷", 10, 1)]
        [InlineData("01234 56789 01234 56789", 6, 4)]
        [Theory]
        public void Should_Wrap_With_Overflow(string text, int expectedCharactersPerLine, int expectedNumberOfLines)
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);

                var paragraphProperties = new GenericTextParagraphProperties(defaultProperties, textWrapping: TextWrapping.WrapWithOverflow);

                var textSource = new SingleBufferTextSource("ABCDEFHFFHFJHKHFK", defaultProperties, true);

                var formatter = new TextFormatterImpl();

                formatter.FormatLine(textSource, 0, 33, paragraphProperties);

                textSource = new SingleBufferTextSource(text, defaultProperties);

                var numberOfLines = 0;

                var currentPosition = 0;

                while (currentPosition < text.Length)
                {
                    var textLine =
                        formatter.FormatLine(textSource, currentPosition, 1, paragraphProperties);

                    Assert.NotNull(textLine);

                    if (text.Length - currentPosition > expectedCharactersPerLine)
                    {
                        Assert.Equal(expectedCharactersPerLine, textLine.Length);
                    }

                    currentPosition += textLine.Length;

                    numberOfLines++;
                }

                Assert.Equal(expectedNumberOfLines, numberOfLines);
            }
        }

        // The expectations concatenate the run texts in visual run order, so where the spaces sit
        // in the string depends on how the line is cut into runs. Each space is a run of its own
        // now (the primary font owns it, not the Hebrew fallback), which regroups the same
        // characters - the right-to-left rows below show the same content, differently split.
        [Theory]
        [InlineData("one שתיים three ארבע", "one שתיים thr…", FlowDirection.LeftToRight, false)]
        [InlineData("one שתיים three ארבע", "…thr שתיים one", FlowDirection.RightToLeft, false)]
        [InlineData("one שתיים three ארבע", "one שתיים…", FlowDirection.LeftToRight, true)]
        [InlineData("one שתיים three ארבע", "… שתיים one", FlowDirection.RightToLeft, true)]
        public void TextTrimming_Should_Trim_Correctly(string text, string trimmed, FlowDirection direction, bool wordEllipsis)
        {
            const double Width = 160.0;
            const double EmSize = 20.0;

            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default, EmSize);

                var paragraphProperties = new GenericTextParagraphProperties(direction, TextAlignment.Start, true,
                                                                             true, defaultProperties, TextWrapping.NoWrap, 0, 0, 0);

                var textSource = new SimpleTextSource(text, defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine = formatter.FormatLine(textSource, 0, double.PositiveInfinity, paragraphProperties);

                Assert.NotNull(textLine);

                var textTrimming = wordEllipsis ? TextTrimming.WordEllipsis : TextTrimming.CharacterEllipsis;

                var collapsingProperties = textTrimming.CreateCollapsingProperties(new TextCollapsingCreateInfo(Width, defaultProperties, direction));

                var collapsedLine = textLine.Collapse(collapsingProperties);

                Assert.NotNull(collapsedLine);

                var trimmedResult = string.Concat(collapsedLine.TextRuns.Select(x => x.Text));

                Assert.Equal(trimmed, trimmedResult);
            }
        }

        [InlineData("Whether to turn off HTTPS. This option only applies if Individual, " +
                    "IndividualB2C, SingleOrg, or MultiOrg aren't used for &#8209;&#8209;auth."
            , "Noto Sans", 40)]
        [InlineData("01234 56789 01234 56789", "Noto Mono", 7)]
        [Theory]
        public void Should_Wrap(string text, string familyName, int numberOfCharactersPerLine)
        {
            using (Start())
            {
                var lineBreaker = new LineBreakEnumerator(text);

                var expected = new List<int>();

                while (lineBreaker.MoveNext(out var lineBreak))
                {
                    expected.Add(lineBreak.PositionWrap - 1);
                }

                var typeface = new Typeface("resm:Avalonia.Skia.UnitTests.Assets?assembly=Avalonia.Skia.UnitTests#" +
                                            familyName);

                var defaultProperties = new GenericTextRunProperties(Typeface.Default);

                var textSource = new SingleBufferTextSource(text, defaultProperties);

                var formatter = new TextFormatterImpl();

                var glyph = typeface.GlyphTypeface.CharacterToGlyphMap['a'];

                typeface.GlyphTypeface.TryGetHorizontalGlyphAdvance(glyph, out var advance);

                var scale = 12.0 / typeface.GlyphTypeface.Metrics.DesignEmHeight;

                var paragraphWidth = advance * scale * numberOfCharactersPerLine;

                var currentPosition = 0;

                while (currentPosition < text.Length)
                {
                    var textLine =
                        formatter.FormatLine(textSource, currentPosition, paragraphWidth,
                            new GenericTextParagraphProperties(defaultProperties, textWrapping: TextWrapping.Wrap));

                    Assert.NotNull(textLine);

                    var end = textLine.FirstTextSourceIndex + textLine.Length - 1;

                    Assert.True(expected.Contains(end));

                    var index = expected.IndexOf(end);

                    for (var i = 0; i <= index; i++)
                    {
                        expected.RemoveAt(0);
                    }

                    currentPosition += textLine.Length;
                }
            }
        }

        [Fact]
        public void Should_Produce_Fixed_Height_Lines()
        {
            using (Start())
            {
                const string text = "012345";

                var defaultProperties = new GenericTextRunProperties(Typeface.Default);

                var textSource = new SingleBufferTextSource(text, defaultProperties);

                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, double.PositiveInfinity,
                        new GenericTextParagraphProperties(defaultProperties, lineHeight: 50));

                Assert.NotNull(textLine);

                Assert.Equal(50, textLine.Height);
            }
        }

        [Fact]
        public void Should_Not_Produce_TextLine_Wider_Than_ParagraphWidth()
        {
            using (Start())
            {
                const string text =
                    "Multiline TextBlock with TextWrapping.\r\rLorem ipsum dolor sit amet, consectetur adipiscing elit. " +
                    "Vivamus magna. Cras in mi at felis aliquet congue. Ut a est eget ligula molestie gravida. Curabitur massa. " +
                    "Donec eleifend, libero at sagittis mollis, tellus est malesuada tellus, at luctus turpis elit sit amet quam. " +
                    "Vivamus pretium ornare est.";

                var defaultProperties = new GenericTextRunProperties(Typeface.Default);

                var paragraphProperties = new GenericTextParagraphProperties(defaultProperties, textWrapping: TextWrapping.Wrap);

                var textSource = new SingleBufferTextSource(text, defaultProperties);

                var formatter = new TextFormatterImpl();

                var textSourceIndex = 0;

                while (textSourceIndex < text.Length)
                {
                    var textLine =
                        formatter.FormatLine(textSource, textSourceIndex, 200, paragraphProperties);

                    Assert.NotNull(textLine);

                    Assert.True(textLine.Width <= 200);

                    textSourceIndex += textLine.Length;
                }
            }
        }

        [Fact]
        public void Wrap_Should_Not_Produce_Empty_Lines()
        {
            using (Start())
            {
                const string text = "012345";

                var defaultProperties = new GenericTextRunProperties(Typeface.Default);
                var paragraphProperties = new GenericTextParagraphProperties(defaultProperties, textWrapping: TextWrapping.Wrap);
                var textSource = new SingleBufferTextSource(text, defaultProperties);
                var formatter = new TextFormatterImpl();

                var textSourceIndex = 0;

                while (textSourceIndex < text.Length)
                {
                    var textLine =
                        formatter.FormatLine(textSource, textSourceIndex, 3, paragraphProperties);

                    Assert.NotNull(textLine);

                    Assert.NotEqual(0, textLine.Length);

                    textSourceIndex += textLine.Length;
                }

                Assert.Equal(text.Length, textSourceIndex);
            }
        }

        [InlineData("Lorem ipsum dolor sit amet, consectetur adipisicing elit, sed do eiusmod tempor",
            new[] { "Lorem ipsum ", "dolor sit amet, ", "consectetur ", "adipisicing ", "elit, sed do ", "eiusmod tempor" })]

        [Theory]
        public void Should_Produce_Wrapped_And_Trimmed_Lines(string text, string[] expectedLines)
        {
            using (Start())
            {
                var typeface = Typeface.Default;

                var defaultProperties = new GenericTextRunProperties(typeface, 32, foregroundBrush: Brushes.Black);

                var styleSpans = new[]
                {
                    new ValueSpan<TextRunProperties>(0, 5,
                        new GenericTextRunProperties(typeface, 48)),
                    new ValueSpan<TextRunProperties>(6, 11,
                        new GenericTextRunProperties(new Typeface(FontFamily.Default, weight: FontWeight.Bold), 32)),
                    new ValueSpan<TextRunProperties>(28, 28,
                        new GenericTextRunProperties(new Typeface(FontFamily.Default, FontStyle.Italic),32))
                };

                var textSource = new FormattedTextSource(text, defaultProperties, styleSpans);

                var formatter = new TextFormatterImpl();

                var currentPosition = 0;

                var currentHeight = 0d;

                var currentLineIndex = 0;

                while (currentPosition < text.Length && currentLineIndex < expectedLines.Length)
                {
                    var textLine =
                        formatter.FormatLine(textSource, currentPosition, 300,
                            new GenericTextParagraphProperties(defaultProperties, textWrapping: TextWrapping.WrapWithOverflow));

                    Assert.NotNull(textLine);

                    currentPosition += textLine.Length;

                    if (textLine.Width > 300 || currentHeight + textLine.Height > 240)
                    {
                        textLine = textLine.Collapse(new TextTrailingWordEllipsis(TextTrimming.DefaultEllipsisChar, 300, defaultProperties, FlowDirection.LeftToRight));
                    }

                    currentHeight += textLine.Height;

                    var currentText = text.Substring(textLine.FirstTextSourceIndex, textLine.Length);

                    Assert.Equal(expectedLines[currentLineIndex], currentText);

                    currentLineIndex++;
                }

                Assert.Equal(expectedLines.Length, currentLineIndex);
            }
        }

        [InlineData("0123456789", TextAlignment.Left, FlowDirection.LeftToRight)]
        [InlineData("0123456789", TextAlignment.Center, FlowDirection.LeftToRight)]
        [InlineData("0123456789", TextAlignment.Right, FlowDirection.LeftToRight)]

        [InlineData("0123456789", TextAlignment.Left, FlowDirection.RightToLeft)]
        [InlineData("0123456789", TextAlignment.Center, FlowDirection.RightToLeft)]
        [InlineData("0123456789", TextAlignment.Right, FlowDirection.RightToLeft)]

        [InlineData("שנבגק", TextAlignment.Left, FlowDirection.RightToLeft)]
        [InlineData("שנבגק", TextAlignment.Center, FlowDirection.RightToLeft)]
        [InlineData("שנבגק", TextAlignment.Right, FlowDirection.RightToLeft)]

        [Theory]
        public void Should_Align_TextLine(string text, TextAlignment textAlignment, FlowDirection flowDirection)
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);

                var paragraphProperties = new GenericTextParagraphProperties(flowDirection, textAlignment, true, true,
                    defaultProperties, TextWrapping.NoWrap, 0, 0, 0);

                var textSource = new SingleBufferTextSource(text, defaultProperties);
                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, 100, paragraphProperties);

                Assert.NotNull(textLine);

                var expectedOffset = 0d;

                switch (textAlignment)
                {
                    case TextAlignment.Center:
                        expectedOffset = 50 - textLine.Width / 2;
                        break;
                    case TextAlignment.Right:
                        expectedOffset = 100 - textLine.WidthIncludingTrailingWhitespace;
                        break;
                }

                Assert.Equal(expectedOffset, textLine.Start);
            }
        }

        [Fact]
        public void Should_Wrap_Syriac()
        {
            using (Start())
            {
                const string text =
                    "܀ ܁ ܂ ܃ ܄ ܅ ܆ ܇ ܈ ܉ ܊ ܋ ܌ ܍ ܏ ܐ ܑ ܒ ܓ ܔ ܕ ܖ ܗ ܘ ܙ ܚ ܛ ܜ ܝ ܞ ܟ ܠ ܡ ܢ ܣ ܤ ܥ ܦ ܧ ܨ ܩ ܪ ܫ ܬ ܰ ܱ ܲ ܳ ܴ ܵ ܶ ܷ ܸ ܹ ܺ ܻ ܼ ܽ ܾ ܿ ݀ ݁ ݂ ݃ ݄ ݅ ݆ ݇ ݈ ݉ ݊";
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);

                var paragraphProperties =
                    new GenericTextParagraphProperties(defaultProperties, textWrapping: TextWrapping.Wrap);

                var textSource = new SingleBufferTextSource(text, defaultProperties);
                var formatter = new TextFormatterImpl();

                var textPosition = 87;
                TextLineBreak? lastBreak = null;

                while (textPosition < text.Length)
                {
                    var textLine =
                        formatter.FormatLine(textSource, textPosition, 50, paragraphProperties, lastBreak);

                    Assert.NotNull(textLine);

                    Assert.Equal(textLine.Length, textLine.TextRuns.Sum(x => x.Length));

                    textPosition += textLine.Length;

                    lastBreak = textLine.TextLineBreak;
                }
            }
        }

        [Fact]
        public void Should_FormatLine_With_Emergency_Breaks()
        {
            using (Start())
            {
                var defaultProperties = new GenericTextRunProperties(Typeface.Default);
                var paragraphProperties = new GenericTextParagraphProperties(defaultProperties, textWrapping: TextWrapping.Wrap);

                var textSource = new SingleBufferTextSource("0123456789_0123456789_0123456789_0123456789", defaultProperties);
                var formatter = new TextFormatterImpl();

                var textLine =
                    formatter.FormatLine(textSource, 0, 33, paragraphProperties);

                Assert.NotNull(textLine);

                var remainingRunsLineBreak = Assert.IsType<WrappingTextLineBreak>(textLine.TextLineBreak);
                var remainingRuns = remainingRunsLineBreak.AcquireRemainingRuns();
                Assert.NotNull(remainingRuns);
                Assert.NotEmpty(remainingRuns);
            }
        }

        [InlineData("פעילות הבינאום, W3C!")]
        [InlineData("abcABC")]
        [InlineData("זה כיף סתם לשמוע איך תנצח קרפד עץ טוב בגן")]
        [InlineData("טטטט abcDEF טטטט")]
        [Theory]
        public void Should_Not_Alter_TextRuns_After_TextStyles_Were_Applied(string text)
        {
            using (Start())
            {
                var formatter = new TextFormatterImpl();

                var defaultProperties = new GenericTextRunProperties(Typeface.Default);

                var paragraphProperties =
                    new GenericTextParagraphProperties(defaultProperties, textWrapping: TextWrapping.NoWrap);

                var foreground = new SolidColorBrush(Colors.Red).ToImmutable();

                var expectedTextLine = formatter.FormatLine(new SingleBufferTextSource(text, defaultProperties),
                    0, double.PositiveInfinity, paragraphProperties);

                Assert.NotNull(expectedTextLine);

                var expectedRuns = expectedTextLine.TextRuns.Cast<ShapedTextRun>().ToList();

                var expectedGlyphs = expectedRuns
                    .SelectMany(run => run.GlyphRun.GlyphInfos, (_, glyph) => glyph.GlyphIndex)
                    .ToList();

                for (var i = 0; i < text.Length; i++)
                {
                    for (var j = 1; i + j < text.Length; j++)
                    {
                        var spans = new[]
                        {
                            new ValueSpan<TextRunProperties>(i, j,
                                new GenericTextRunProperties(Typeface.Default, 12, foregroundBrush: foreground))
                        };

                        var textSource = new FormattedTextSource(text, defaultProperties, spans);

                        var textLine =
                            formatter.FormatLine(textSource, 0, double.PositiveInfinity, paragraphProperties);

                        Assert.NotNull(textLine);

                        var shapedRuns = textLine.TextRuns.Cast<ShapedTextRun>().ToList();

                        var actualGlyphs = shapedRuns
                            .SelectMany(x => x.GlyphRun.GlyphInfos, (_, glyph) => glyph.GlyphIndex)
                            .ToList();

                        Assert.Equal(expectedGlyphs, actualGlyphs);
                    }
                }
            }
        }

        [Fact]
        public void Should_FormatLine_With_DrawableRuns()
        {
            var defaultRunProperties = new GenericTextRunProperties(Typeface.Default, foregroundBrush: Brushes.Black);
            var paragraphProperties = new GenericTextParagraphProperties(defaultRunProperties);
            var textSource = new CustomTextSource("Hello World ->");

            using (Start())
            {
                var textLine =
                    TextFormatter.Current.FormatLine(textSource, 0, double.PositiveInfinity, paragraphProperties);

                Assert.NotNull(textLine);

                Assert.Equal(3, textLine.TextRuns.Count);

                Assert.True(textLine.TextRuns[1] is RectangleRun);
            }
        }

        [Fact]
        public void Should_Format_With_EndOfLineRun()
        {
            using (Start())
            {
                var defaultRunProperties = new GenericTextRunProperties(Typeface.Default);
                var paragraphProperties = new GenericTextParagraphProperties(defaultRunProperties);
                var textSource = new EndOfLineTextSource();

                var textLine =
                    TextFormatter.Current.FormatLine(textSource, 0, double.PositiveInfinity, paragraphProperties);

                Assert.NotNull(textLine);

                Assert.NotNull(textLine.TextLineBreak);

                Assert.Equal(TextRun.DefaultTextSourceLength, textLine.Length);
            }
        }

        [Fact]
        public void Should_Return_Null_For_Empty_TextSource()
        {
            using (Start())
            {
                var defaultRunProperties = new GenericTextRunProperties(Typeface.Default);
                var paragraphProperties = new GenericTextParagraphProperties(defaultRunProperties);
                var textSource = new EmptyTextSource();

                var textLine = TextFormatter.Current.FormatLine(textSource, 0, double.PositiveInfinity, paragraphProperties);

                Assert.Null(textLine);
            }
        }

        [Fact]
        public void Should_Retain_TextEndOfParagraph_With_TextWrapping()
        {
            using (Start())
            {
                var defaultRunProperties = new GenericTextRunProperties(Typeface.Default);
                var paragraphProperties = new GenericTextParagraphProperties(defaultRunProperties, textWrapping: TextWrapping.Wrap);

                var text = "Hello World";

                var textSource = new SimpleTextSource(text, defaultRunProperties);

                var pos = 0;

                TextLineBreak? previousLineBreak = null;
                TextLine? textLine = null;

                while (pos < text.Length)
                {
                    textLine = TextFormatter.Current.FormatLine(textSource, pos, 30, paragraphProperties, previousLineBreak);

                    Assert.NotNull(textLine);

                    pos += textLine.Length;

                    previousLineBreak = textLine.TextLineBreak;
                }

                Assert.NotNull(textLine);
                Assert.NotNull(textLine.TextLineBreak);
                Assert.NotNull(textLine.TextLineBreak.TextEndOfLine);
            }
        }

        [Fact]
        public void Should_HitTestStringWithInvisibleRuns()
        {
            var defaultRunProperties = new GenericTextRunProperties(Typeface.Default, foregroundBrush: Brushes.Black);
            var paragraphProperties = new GenericTextParagraphProperties(defaultRunProperties);
            //var textSource = new ListTextSource(



            using (Start())
            {
                var hello = new TextCharacters("Hello",
                    new GenericTextRunProperties(Typeface.Default, foregroundBrush: Brushes.Black));
                var world = new TextCharacters("world",
                    new GenericTextRunProperties(Typeface.Default, foregroundBrush: Brushes.Red));

                var source = new ListTextSource(new InvisibleRun(1), hello, new InvisibleRun(1), world);

                var textLine =
                    TextFormatter.Current.FormatLine(source, 0, double.PositiveInfinity, paragraphProperties);

                Assert.NotNull(textLine);

                void VerifyHit(int offset)
                {
                    var glyphCenter = textLine.GetTextBounds(offset, 1)[0].Rectangle.Center;
                    var hit = textLine.GetCharacterHitFromDistance(glyphCenter.X);
                    Assert.Equal(offset, hit.FirstCharacterIndex);
                }
                VerifyHit(3);
                VerifyHit(8);
            }
        }

        [Fact]
        public void GetTextBounds_For_TextLine_With_ZeroWidthSpaces_Does_Not_Freeze()
        {
            var defaultRunProperties = new GenericTextRunProperties(Typeface.Default, foregroundBrush: Brushes.Black);
            var paragraphProperties = new GenericTextParagraphProperties(defaultRunProperties);

            using (Start())
            {
                var text = new TextCharacters("\u200B\u200B",
                    new GenericTextRunProperties(Typeface.Default, foregroundBrush: Brushes.Black));

                var source = new ListTextSource(text, new InvisibleRun(1), new TextEndOfParagraph());

                var textLine =
                    TextFormatter.Current.FormatLine(source, 0, double.PositiveInfinity, paragraphProperties);

                Assert.NotNull(textLine);

                var bounds = textLine.GetTextBounds(0, 3);

                Assert.Equal(1, bounds.Count);

                var runBounds = bounds[0].TextRunBounds;

                Assert.Equal(2, runBounds.Count);
            }
        }


        [Theory]
        [InlineData(TextWrapping.NoWrap), InlineData(TextWrapping.Wrap), InlineData(TextWrapping.WrapWithOverflow)]
        public void Line_Formatting_For_Oversized_Embedded_Runs_Does_Not_Produce_Empty_Lines(TextWrapping wrapping)
        {
            var defaultRunProperties = new GenericTextRunProperties(Typeface.Default, foregroundBrush: Brushes.Black);
            var paragraphProperties = new GenericTextParagraphProperties(defaultRunProperties,
                textWrapping: wrapping);

            using (Start())
            {
                var source = new ListTextSource(new RectangleRun(new Rect(0, 0, 200, 10), Brushes.Aqua));
                var textLine = TextFormatter.Current.FormatLine(source, 0, 100, paragraphProperties);
                Assert.NotNull(textLine);
                Assert.Equal(200d, textLine.WidthIncludingTrailingWhitespace);
            }
        }

        [Theory]
        [InlineData(TextWrapping.NoWrap), InlineData(TextWrapping.Wrap), InlineData(TextWrapping.WrapWithOverflow)]
        public void Line_Formatting_For_Oversized_Embedded_Runs_Inside_Normal_Text_Does_Not_Produce_Empty_Lines(
            TextWrapping wrapping)
        {
            var defaultRunProperties = new GenericTextRunProperties(Typeface.Default, foregroundBrush: Brushes.Black);
            var paragraphProperties = new GenericTextParagraphProperties(defaultRunProperties,
                textWrapping: wrapping);

            using (Start())
            {
                var typeface = new Typeface(FontFamily.Parse("resm:Avalonia.Skia.UnitTests.Fonts?assembly=Avalonia.Skia.UnitTests#DejaVu Sans"));

                var text1 = new TextCharacters("Hello",
                    new GenericTextRunProperties(typeface, foregroundBrush: Brushes.Black));
                var text2 = new TextCharacters("world",
                    new GenericTextRunProperties(typeface, foregroundBrush: Brushes.Black));

                var source = new ListTextSource(
                    text1,
                    new RectangleRun(new Rect(0, 0, 200, 10), Brushes.Aqua),
                    new InvisibleRun(1),
                    new TextEndOfLine(),
                    text2,
                    new TextEndOfParagraph(1));

                var lines = new List<TextLine>();
                var dcp = 0;
                for (var c = 0; ; c++)
                {
                    Assert.True(c < 1000, "Infinite loop");
                    var textLine = TextFormatter.Current.FormatLine(source, dcp, 30, paragraphProperties);
                    Assert.NotNull(textLine);
                    lines.Add(textLine);
                    dcp += textLine.Length;

                    if (textLine.TextLineBreak is { } eol && eol.TextEndOfLine is TextEndOfParagraph)
                        break;
                }

                Assert.NotEmpty(lines);
            }
        }

        class IncrementalTabProperties : TextParagraphProperties
        {
            public IncrementalTabProperties(TextRunProperties defaultTextRunProperties)
            {
                DefaultTextRunProperties = defaultTextRunProperties;
            }

            public override FlowDirection FlowDirection => default;
            public override TextAlignment TextAlignment => default;
            public override double LineHeight => default;
            public override bool FirstLineInParagraph => default;
            public override TextRunProperties DefaultTextRunProperties { get; }
            public override TextWrapping TextWrapping => default;
            public override double Indent => default;
            public override double DefaultIncrementalTab => 64;
        }

        [Fact]
        public void Line_With_IncrementalTab_Should_Return_Correct_Backspace_Position()
        {
            using (Start())
            {
                var typeface = new Typeface(FontFamily.Parse("resm:Avalonia.Skia.UnitTests.Fonts?assembly=Avalonia.Skia.UnitTests#DejaVu Sans"));

                var defaultRunProperties = new GenericTextRunProperties(typeface, foregroundBrush: Brushes.Black);
                var paragraphProperties = new IncrementalTabProperties(defaultRunProperties);

                var text = new TextCharacters("ff",
                    new GenericTextRunProperties(typeface, foregroundBrush: Brushes.Black));

                var source = new ListTextSource(text);

                var textLine = TextFormatter.Current.FormatLine(source, 0, double.PositiveInfinity, paragraphProperties);
                Assert.NotNull(textLine);

                var backspaceHit = textLine.GetBackspaceCaretCharacterHit(new CharacterHit(2));
                Assert.Equal(1, backspaceHit.FirstCharacterIndex);
                Assert.Equal(0, backspaceHit.TrailingLength);
            }
        }

        [Fact]
        public void Should_Wrap_Chinese()
        {
            using (Start())
            {
                var defaultRunProperties = new GenericTextRunProperties(Typeface.Default);
                var paragraphProperties = new GenericTextParagraphProperties(defaultRunProperties, textWrapping: TextWrapping.Wrap);

                var text = "一二三四 TEXT 一二三四五六七八九十零";

                var textLine = TextFormatter.Current.FormatLine(new SimpleTextSource(text, defaultRunProperties), 0, 120, paragraphProperties);

                Assert.NotNull(textLine);
                Assert.Equal(3, textLine.TextRuns.Count);
            }
        }

        [Fact]
        public void Should_Wrap_At_Script_Boundary_Between_Runs()
        {
            using (Start())
            {
                var defaultRunProperties = new GenericTextRunProperties(Typeface.Default);
                var paragraphProperties = new GenericTextParagraphProperties(defaultRunProperties, textWrapping: TextWrapping.Wrap);

                // Han and Hiragana shape into separate runs, producing a wrap opportunity at the run boundary.
                const string text = "漢字漢字ひらがな漢字漢字";
                const int fittingLength = 8;

                var textSource = new SingleBufferTextSource(text, defaultRunProperties);

                var unwrapped = TextFormatter.Current.FormatLine(textSource, 0, double.PositiveInfinity, paragraphProperties);

                Assert.NotNull(unwrapped);
                Assert.True(unwrapped.TextRuns.Count > 2);

                var paragraphWidth = unwrapped.GetDistanceFromCharacterHit(new CharacterHit(fittingLength)) + 1;

                var textLine = TextFormatter.Current.FormatLine(textSource, 0, paragraphWidth, paragraphProperties);

                Assert.NotNull(textLine);
                Assert.Equal(fittingLength, textLine.Length);
            }
        }

        [Fact]
        public void Should_Wrap_At_Opportunity_Between_Text_Characters()
        {
            using (Start())
            {
                var defaultRunProperties = new GenericTextRunProperties(Typeface.Default);
                var paragraphProperties = new GenericTextParagraphProperties(defaultRunProperties, textWrapping: TextWrapping.Wrap);

                var textSource = new ListTextSource(
                    new TextCharacters("漢字漢字", defaultRunProperties),
                    new TextCharacters("漢字漢字", defaultRunProperties));

                var unwrapped = TextFormatter.Current.FormatLine(textSource, 0, double.PositiveInfinity, paragraphProperties);

                Assert.NotNull(unwrapped);

                var paragraphWidth = unwrapped.GetDistanceFromCharacterHit(new CharacterHit(4)) + 1;

                var textLine = TextFormatter.Current.FormatLine(textSource, 0, paragraphWidth, paragraphProperties);

                Assert.NotNull(textLine);
                Assert.Equal(4, textLine.Length);
            }
        }

        [Fact]
        public void Should_Not_Wrap_Inside_Word_Split_Across_Text_Characters()
        {
            using (Start())
            {
                var defaultRunProperties = new GenericTextRunProperties(Typeface.Default);
                var paragraphProperties = new GenericTextParagraphProperties(defaultRunProperties, textWrapping: TextWrapping.Wrap);

                var textSource = new ListTextSource(
                    new TextCharacters("foo Hello", defaultRunProperties),
                    new TextCharacters("World bar", defaultRunProperties));

                var unwrapped = TextFormatter.Current.FormatLine(textSource, 0, double.PositiveInfinity, paragraphProperties);

                Assert.NotNull(unwrapped);

                var paragraphWidth = unwrapped.GetDistanceFromCharacterHit(new CharacterHit(12)) + 1;

                var textLine = TextFormatter.Current.FormatLine(textSource, 0, paragraphWidth, paragraphProperties);

                Assert.NotNull(textLine);
                Assert.Equal("foo ".Length, textLine.Length);
            }
        }

        [Theory]
        [InlineData(new[] { "foo ", " bar" }, 3)]
        [InlineData(new[] { "foo 1", ")", "$xyz bar" }, 6)]
        [InlineData(new[] { "c ab", "-", "x yz" }, 5)]
        [InlineData(new[] { "foo 1̃", ")", "$xyz bar" }, 7)]
        [InlineData(new[] { "foo x", "“ ", "abc" }, 7)]
        [InlineData(new[] { "a—", "b" }, 2)]
        [InlineData(new[] { "x 1.", ")$z y" }, 5)]
        [InlineData(new[] { "a— ", " —b c" }, 2)]
        public void Should_Wrap_Text_Split_Across_Text_Characters_Like_Unsplit_Text(string[] parts, int fittingLength)
        {
            using (Start())
            {
                var defaultRunProperties = new GenericTextRunProperties(Typeface.Default);
                var paragraphProperties = new GenericTextParagraphProperties(defaultRunProperties, textWrapping: TextWrapping.Wrap);

                var text = string.Concat(parts);
                var unsplitSource = new SingleBufferTextSource(text, defaultRunProperties);
                var splitSource = new ListTextSource(parts.Select(part => new TextCharacters(part, defaultRunProperties)));

                var unwrapped = TextFormatter.Current.FormatLine(unsplitSource, 0, double.PositiveInfinity, paragraphProperties);

                Assert.NotNull(unwrapped);

                var paragraphWidth = unwrapped.GetDistanceFromCharacterHit(new CharacterHit(fittingLength)) + 1;

                var expected = TextFormatter.Current.FormatLine(unsplitSource, 0, paragraphWidth, paragraphProperties);
                var actual = TextFormatter.Current.FormatLine(splitSource, 0, paragraphWidth, paragraphProperties);

                Assert.NotNull(expected);
                Assert.NotNull(actual);
                Assert.Equal(expected.Length, actual.Length);
            }
        }

        [Fact]
        public void Should_MatchCharacter_For_Spacing_CombiningMark()
        {
            using (Start())
            {
                var text = "𖾇";

                var typeface = new Typeface(new FontFamily(new Uri("resm:Avalonia.Skia.UnitTests.Assets?assembly=Avalonia.Skia.UnitTests"), "Noto Mono"));
                var defaultRunProperties = new GenericTextRunProperties(typeface);
                var paragraphProperties = new GenericTextParagraphProperties(defaultRunProperties, textWrapping: TextWrapping.Wrap);
                var textLine = TextFormatter.Current.FormatLine(new SimpleTextSource(text, defaultRunProperties), 0, 120, paragraphProperties);

                Assert.NotNull(textLine);

                var textRuns = textLine.TextRuns;

                Assert.NotEmpty(textRuns);

                var firstRun = textRuns[0];

                Assert.NotNull(firstRun.Properties);

                Assert.Equal("Noto Sans Miao", firstRun.Properties.Typeface.GlyphTypeface.FamilyName);
            }
        }

        [Fact]
        public void DrawableRun_With_Same_Baseline_And_Size_Should_Not_Alter_LineHeight()
        {
            using (Start())
            {
                var text = "ABC";

                var typeface = new Typeface(new FontFamily(new Uri("resm:Avalonia.Skia.UnitTests.Assets?assembly=Avalonia.Skia.UnitTests"), "Noto Mono"));
                var defaultRunProperties = new GenericTextRunProperties(typeface);
                var paragraphProperties = new GenericTextParagraphProperties(defaultRunProperties, textWrapping: TextWrapping.Wrap);

                var embeddedTextLine = TextFormatter.Current.FormatLine(new SimpleTextSource(text, defaultRunProperties), 0, 120, paragraphProperties);

                Assert.NotNull(embeddedTextLine);

                var expectedHeight = embeddedTextLine.Height;
                var expectedBaseline = embeddedTextLine.Baseline;

                var textSource = new ListTextSource(new TextCharacters("ABC", defaultRunProperties), new EmbeddedTextLineRun(embeddedTextLine));

                var textLine = TextFormatter.Current.FormatLine(textSource, 0, double.PositiveInfinity, paragraphProperties);

                Assert.NotNull(textLine);

                Assert.Equal(expectedHeight, textLine.Height);

                Assert.Equal(expectedBaseline, textLine.Baseline);
            }
        }

        [Fact]
        public void DrawableRun_With_Same_Baseline_And_BiggerHeight_Should_Not_Alter_Baseline()
        {
            using (Start())
            {
                var text = "ABC";

                var typeface = new Typeface(new FontFamily(new Uri("resm:Avalonia.Skia.UnitTests.Assets?assembly=Avalonia.Skia.UnitTests"), "Noto Mono"));
                var defaultRunProperties = new GenericTextRunProperties(typeface);
                var paragraphProperties = new GenericTextParagraphProperties(defaultRunProperties, textWrapping: TextWrapping.Wrap);

                var embeddedTextLine = TextFormatter.Current.FormatLine(new SimpleTextSource(text, defaultRunProperties), 0, 120, paragraphProperties);

                Assert.NotNull(embeddedTextLine);

                var expectedHeight = embeddedTextLine.Height + 10;

                var embeddedSize = new Size(embeddedTextLine.Width, expectedHeight);

                var expectedBaseline = embeddedTextLine.Baseline;

                var textSource = new ListTextSource(new TextCharacters("ABC", defaultRunProperties), new CustomDrawableRun(embeddedSize, expectedBaseline));

                var textLine = TextFormatter.Current.FormatLine(textSource, 0, double.PositiveInfinity, paragraphProperties);

                Assert.NotNull(textLine);

                Assert.Equal(expectedHeight, textLine.Height);

                Assert.Equal(expectedBaseline, textLine.Baseline);
            }
        }

        [Fact]
        public void Runs_Shaped_Together_Should_Dispose_The_Buffer_They_Were_Split_From()
        {
            using (Start())
            {
                var shaper = new RecordingTextShaper(AvaloniaLocator.Current.GetRequiredService<ITextShaperImpl>());

                AvaloniaLocator.CurrentMutable.Bind<TextShaper>().ToConstant(new TextShaper(shaper));

                // Neighbouring slices of one text, same typeface and size, different brushes: shaped
                // as one buffer, then split between the runs.
                var text = "abcdef".AsMemory();
                var defaultProperties = new GenericTextRunProperties(Typeface.Default, foregroundBrush: Brushes.Red);
                var textSource = new ListTextSource(
                    new TextCharacters(text.Slice(0, 2), defaultProperties),
                    new TextCharacters(text.Slice(2, 2), new GenericTextRunProperties(Typeface.Default, foregroundBrush: Brushes.Green)),
                    new TextCharacters(text.Slice(4, 2), new GenericTextRunProperties(Typeface.Default, foregroundBrush: Brushes.Blue)));

                using var textLine = new TextFormatterImpl().FormatLine(textSource, 0, double.PositiveInfinity,
                    new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var shapedBuffer = Assert.Single(shaper.ShapedBuffers);

                var shapedBuffers = textLine.TextRuns.Select(x => ((ShapedTextRun)x).ShapedBuffer).ToList();

                Assert.Equal(new[] { 2, 2, 2 }, shapedBuffers.Select(x => x.Length));

                // A disposed buffer has given its glyphs back.
                Assert.Equal(0, shapedBuffer.Length);

                // The second half of each split is split again and never reaches the shaper. Only the
                // runs on the line may still reference the shared glyph storage.
                Assert.All(shapedBuffers, x => Assert.Equal(shapedBuffers.Count, x.GlyphStorageRefCount));
            }
        }

        [Fact]
        public void Script_Runs_Of_One_Font_Should_Each_Be_Shaped_With_Their_Own_Script()
        {
            using (Start())
            {
                // Noto Sans Tamil covers Latin too, so the whole line resolves to one typeface. The Tamil
                // vowel sign O is split around its consonant only by the Tamil shaper.
                const string tamil = "கொ";
                var text = "Go " + tamil + " now";

                var typeface = new Typeface("resm:Avalonia.Skia.UnitTests.Assets?assembly=Avalonia.Skia.UnitTests#Noto Sans Tamil");
                var defaultProperties = new GenericTextRunProperties(typeface);

                using var textLine = new TextFormatterImpl().FormatLine(new SingleBufferTextSource(text, defaultProperties),
                    0, double.PositiveInfinity, new GenericTextParagraphProperties(defaultProperties));

                Assert.NotNull(textLine);

                var lineGlyphs = string.Join(",", textLine.TextRuns.OfType<ShapedTextRun>()
                    .SelectMany(x => x.ShapedBuffer)
                    .Select(x => x.GlyphIndex));

                using var tamilBuffer = TextShaper.Current.ShapeText(tamil.AsMemory(),
                    new TextShaperOptions(typeface.GlyphTypeface, defaultProperties.FontRenderingEmSize));

                var tamilGlyphs = string.Join(",", tamilBuffer.Select(x => x.GlyphIndex));

                // Shaped on its own, the Tamil text gets the Tamil shaper. The line must hold the same glyphs.
                Assert.Contains("," + tamilGlyphs + ",", "," + lineGlyphs + ",");
            }
        }

        private class CustomDrawableRun : DrawableTextRun
        {
            public CustomDrawableRun(Size size, double baseLine)
            {
                Size = size;
                Baseline = baseLine;
            }

            public override Size Size { get; }

            public override double Baseline { get; }

            public override void Draw(DrawingContext drawingContext, Point origin)
            {
                // no op
            }
        }

        private class EmbeddedTextLineRun : DrawableTextRun
        {
            private readonly TextLine _textLine;
            public EmbeddedTextLineRun(TextLine textLine)
            {
                _textLine = textLine;
            }
            public override Size Size => new Size(_textLine.Width, _textLine.Height);
            public override double Baseline => _textLine.Baseline;
            public override void Draw(DrawingContext drawingContext, Point origin)
            {
                _textLine.Draw(drawingContext, origin);
            }
        }

        protected readonly record struct SimpleTextSource : ITextSource
        {
            private readonly string _text;
            private readonly TextRunProperties _defaultProperties;

            public SimpleTextSource(string text, TextRunProperties defaultProperties)
            {
                _text = text;
                _defaultProperties = defaultProperties;
            }

            public TextRun? GetTextRun(int textSourceIndex)
            {
                if (textSourceIndex > _text.Length)
                {
                    return new TextEndOfParagraph();
                }

                var runText = _text.AsMemory(textSourceIndex);

                if (runText.IsEmpty)
                {
                    return new TextEndOfParagraph();
                }

                return new TextCharacters(runText, _defaultProperties);
            }
        }

        private class EmptyTextSource : ITextSource
        {
            public TextRun? GetTextRun(int textSourceIndex)
            {
                return null;
            }
        }

        private class EndOfLineTextSource : ITextSource
        {
            public TextRun GetTextRun(int textSourceIndex)
            {
                return new TextEndOfLine();
            }
        }

        private class CustomTextSource : ITextSource
        {
            private readonly string _text;

            public CustomTextSource(string text)
            {
                _text = text;
            }

            public TextRun? GetTextRun(int textSourceIndex)
            {
                if (textSourceIndex >= _text.Length + TextRun.DefaultTextSourceLength + _text.Length)
                {
                    return null;
                }

                if (textSourceIndex == _text.Length)
                {
                    return new RectangleRun(new Rect(0, 0, 50, 50), Brushes.Green);
                }

                return new TextCharacters(_text, new GenericTextRunProperties(Typeface.Default, foregroundBrush: Brushes.Black));
            }
        }

        internal class ListTextSource : ITextSource
        {
            private readonly List<TextRun> _runs;

            public ListTextSource(params TextRun[] runs) : this((IEnumerable<TextRun>)runs)
            {

            }

            public ListTextSource(IEnumerable<TextRun> runs)
            {
                _runs = runs.ToList();
            }

            public TextRun? GetTextRun(int textSourceIndex)
            {
                var off = 0;
                for (var c = 0; c < _runs.Count; c++)
                {
                    var run = _runs[c];
                    if (textSourceIndex >= off && textSourceIndex - off < run.Length)
                    {
                        if (run.Length == 1)
                            return run;
                        var chars = ((TextCharacters)run);
                        return new TextCharacters(chars.Text.Slice(textSourceIndex - off), chars.Properties);
                    }

                    off += run.Length;
                }

                return null;
            }
        }

        private class RectangleRun : DrawableTextRun
        {
            private readonly Rect _rect;
            private readonly IBrush _fill;

            public RectangleRun(Rect rect, IBrush fill)
            {
                _rect = rect;
                _fill = fill;
            }

            public override Size Size => _rect.Size;
            public override double Baseline => 0;
            public override void Draw(DrawingContext drawingContext, Point origin)
            {
                using (drawingContext.PushTransform(Matrix.CreateTranslation(new Vector(origin.X, 0))))
                {
                    drawingContext.FillRectangle(_fill, _rect);
                }
            }
        }

        private class InvisibleRun : TextRun
        {
            public InvisibleRun(int length)
            {
                Length = length;
            }
            public override int Length { get; }
        }

        internal class RecordingTextShaper : ITextShaperImpl
        {
            private readonly ITextShaperImpl _inner;

            public RecordingTextShaper(ITextShaperImpl inner)
            {
                _inner = inner;
            }

            public List<ShapedBuffer> ShapedBuffers { get; } = new();

            public ShapedBuffer ShapeText(ReadOnlyMemory<char> text, TextShaperOptions options)
            {
                var shapedBuffer = _inner.ShapeText(text, options);

                ShapedBuffers.Add(shapedBuffer);

                return shapedBuffer;
            }

            public ITextShaperTypeface CreateTypeface(GlyphTypeface glyphTypeface) => _inner.CreateTypeface(glyphTypeface);
        }

        public static IDisposable Start()
        {
            var disposable = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface
                .With(renderInterface: new PlatformRenderInterface()));

            var customFontManagerImpl = new CustomFontManagerImpl();

            AvaloniaLocator.CurrentMutable
                .Bind<IFontManagerImpl>().ToConstant(customFontManagerImpl);

            var fontManager = new FontManager(customFontManagerImpl);

            AvaloniaLocator.CurrentMutable
                .Bind<FontManager>().ToConstant(fontManager);

            fontManager.AddFontCollection(customFontManagerImpl.SystemFonts);

            return disposable;
        }
    }
}
