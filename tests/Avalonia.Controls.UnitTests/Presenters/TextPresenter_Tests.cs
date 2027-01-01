using System.Linq;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.UnitTests;
using Xunit;

namespace Avalonia.Controls.UnitTests.Presenters
{
    public class TextPresenter_Tests : ScopedTestBase
    {
        [Fact]
        public void TextPresenter_Can_Contain_Null_With_Password_Char_Set()
        {
            using (UnitTestApplication.Start(TestServices.MockPlatformRenderInterface))
            {
                var target = new TextPresenter
                {
                    PasswordChar = '*'
                };

                Assert.NotNull(target.TextLayout);
            }
        }

        [Fact]
        public void TextPresenter_Can_Contain_Null_WithOut_Password_Char_Set()
        {
            using (UnitTestApplication.Start(TestServices.MockPlatformRenderInterface))
            {

                var target = new TextPresenter();

                Assert.NotNull(target.TextLayout);
            }
        }

        [Fact]
        public void Text_Presenter_Replaces_Formatted_Text_With_Password_Char()
        {
            using (UnitTestApplication.Start(TestServices.MockPlatformRenderInterface))
            {

                var target = new TextPresenter { PasswordChar = '*', Text = "Test" };

                target.Measure(Size.Infinity);

                Assert.NotNull(target.TextLayout);

                var actual = string.Join(null,
                    target.TextLayout.TextLines.SelectMany(x => x.TextRuns).Select(x => x.Text.ToString()));

                Assert.Equal("****", actual);
            }
        }
        
        [Theory]
        [InlineData(FontStretch.Condensed)]
        [InlineData(FontStretch.Expanded)]
        [InlineData(FontStretch.Normal)]
        [InlineData(FontStretch.ExtraCondensed)]
        [InlineData(FontStretch.SemiCondensed)]
        [InlineData(FontStretch.ExtraExpanded)]
        [InlineData(FontStretch.SemiExpanded)]
        [InlineData(FontStretch.UltraCondensed)]
        [InlineData(FontStretch.UltraExpanded)]
        public void TextPresenter_Should_Use_FontStretch_Property(FontStretch fontStretch)
        {
            using (UnitTestApplication.Start(TestServices.MockPlatformRenderInterface))
            {
                var presenter = new TextPresenter { FontStretch = fontStretch, Text = "test" };
                Assert.NotNull(presenter.TextLayout);
                Assert.Equal(1, presenter.TextLayout.TextLines.Count);
                Assert.Equal(1, presenter.TextLayout.TextLines[0].TextRuns.Count);
                Assert.NotNull(presenter.TextLayout.TextLines[0].TextRuns[0].Properties);
                Assert.Equal(fontStretch, presenter.TextLayout.TextLines[0].TextRuns[0].Properties!.Typeface.Stretch);
            }
        }

        [Fact]
        public void TextPresenter_Should_Use_FontVariations_Property()
        {
            using (UnitTestApplication.Start(TestServices.MockPlatformRenderInterface))
            {
                var variations = FontVariationSettings.Parse("wght=650, wdth=85");
                var presenter = new TextPresenter { FontVariations = variations, Text = "test" };

                Assert.NotNull(presenter.TextLayout);
                Assert.NotNull(presenter.TextLayout.TextLines[0].TextRuns[0].Properties);
                Assert.Equal(variations, presenter.TextLayout.TextLines[0].TextRuns[0].Properties!.Typeface.FontVariations);
            }
        }

        [Fact]
        public void Measure_And_Arrange_Should_Use_WidthIncludingTrailingWhitespace_For_Bounds()
        {
            using (UnitTestApplication.Start(TestServices.MockPlatformRenderInterface))
            {
                var presenter = new TextPresenter
                {
                    Text = "fy",
                    FontStyle = FontStyle.Italic,
                    FontSize = 48,
                    UseLayoutRounding = false
                };

                presenter.Measure(Size.Infinity);

                var expectedSize = new Size(presenter.TextLayout.WidthIncludingTrailingWhitespace, presenter.TextLayout.Height);

                Assert.Equal(expectedSize, presenter.DesiredSize);

                presenter.Arrange(new Rect(default, presenter.DesiredSize));

                Assert.Equal(new Rect(default, expectedSize), presenter.Bounds);
            }
        }

        [Fact]
        public void CursorRectangle_Should_Reflect_Caret_Position()
        {
            using (UnitTestApplication.Start(TestServices.MockPlatformRenderInterface))
            {
                var presenter = new TextPresenter
                {
                    Text = "Hello",
                    CaretIndex = 2
                };

                presenter.Measure(Size.Infinity);
                presenter.Arrange(new Rect(default, presenter.DesiredSize));
                presenter.UpdateLayout();

                var cursor = presenter.CursorRectangle;

                Assert.True(cursor.Height > 0);
                Assert.Equal(0, cursor.Width);
                Assert.True(cursor.X > 0);
            }
        }

        [Fact]
        public void HideCaret_Should_Keep_The_Text_Layout()
        {
            using (UnitTestApplication.Start(TestServices.MockPlatformRenderInterface))
            {
                var presenter = new TextPresenter { Text = "hello" };

                presenter.Measure(Size.Infinity);

                var textLayout = presenter.TextLayout;

                presenter.HideCaret();

                // The caret blinks over the text rather than taking part in it, so hiding it
                // repaints; rebuilding the layout would reshape the text for nothing, and would
                // dispose a layout its callers may still be holding.
                Assert.Same(textLayout, presenter.TextLayout);
            }
        }

        [Fact]
        public void Caret_Points_Should_Be_Recalculated_When_Centered_TextLayout_Is_Recreated()
        {
            using (UnitTestApplication.Start(TestServices.MockPlatformRenderInterface))
            {
                var presenter = new TextPresenter
                {
                    Text = "hello",
                    CaretIndex = 5,
                    TextAlignment = TextAlignment.Center,
                    UseLayoutRounding = false
                };

                presenter.Measure(Size.Infinity);

                var initialCaret = presenter.GetCaretPoints();

                // Changing the width during arrange recreates the TextLayout. Center alignment
                // moves the text, so the caret position needs to be recalculated as well.
                presenter.Arrange(new Rect(0, 0, 300, presenter.DesiredSize.Height));

                var arrangedCaret = presenter.GetCaretPoints();

                Assert.True(arrangedCaret.Item1.X > initialCaret.Item1.X);
            }
        }

        [Theory]
        [InlineData(1, 5, 5)]
        [InlineData(5, 1, 1)]
        public void PreeditText_Should_Visually_Replace_Selection_And_Position_Caret(
            int selectionStart, int selectionEnd, int caretIndex)
        {
            using (UnitTestApplication.Start(TestServices.MockPlatformRenderInterface))
            {
                var presenter = new TextPresenter
                {
                    Text = "abcdef",
                    SelectionStart = selectionStart,
                    SelectionEnd = selectionEnd,
                    CaretIndex = caretIndex,
                };

                presenter.Measure(Size.Infinity);
                presenter.Arrange(new Rect(default, presenter.DesiredSize));

                presenter.PreeditText = "XY";
                presenter.PreeditTextCursorPosition = 2;

                presenter.Measure(Size.Infinity);
                presenter.Arrange(new Rect(default, presenter.DesiredSize));

                // "abcdef" with [1..5) replaced by "XY" -> "aXYf" (length 4)
                Assert.Equal(4, presenter.TextLayout.TextLines[0].Length);

                var expectedCaretX = presenter.TextLayout.HitTestTextPosition(1 + 2).Left;
                Assert.Equal(expectedCaretX, presenter.CursorRectangle.X, precision: 2);

                // Canceling preedit restores original text layout without mutating Text
                presenter.PreeditText = null;
                presenter.PreeditTextCursorPosition = null;

                presenter.Measure(Size.Infinity);
                presenter.Arrange(new Rect(default, presenter.DesiredSize));

                Assert.Equal("abcdef", presenter.Text);
                Assert.Equal(6, presenter.TextLayout.TextLines[0].Length);
            }
        }
    }
}
