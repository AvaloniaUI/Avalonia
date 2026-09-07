using System.Linq;
using System.Threading.Tasks;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls.Presenters;
using Avalonia.FreeDesktop.AtSpi;
using Avalonia.FreeDesktop.AtSpi.Handlers;
using Avalonia.Harfbuzz;
using Avalonia.Headless;
using Avalonia.Input.TextInput;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Platform;
using Avalonia.UnitTests;
using Avalonia.VisualTree;
using Moq;
using Xunit;

namespace Avalonia.Controls.UnitTests.Automation
{
    public class AtSpiTextHandlerTests : ScopedTestBase
    {
        private const uint Char = 0;
        private const uint WordStart = 1;
        private const uint WordEnd = 2;
        private const uint LineStart = 5;
        private const uint LineEnd = 6;
        private const uint GranularityWord = 1;
        private const uint GranularityLine = 3;
        private const uint ScreenCoordinates = 0;

        [Fact]
        public async Task Offsets_Count_Code_Points()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);
            await using var server = new AtSpiServer();
            var (textBox, node, handler) = Create("a\U0001F600b", server);

            Assert.Equal(3, handler.CharacterCount);
            Assert.Equal("\U0001F600", await handler.GetTextAsync(1, 2));
            Assert.Equal(0x1F600, await handler.GetCharacterAtOffsetAsync(1));
            Assert.Equal('b', await handler.GetCharacterAtOffsetAsync(2));
            Assert.Equal(-1, await handler.GetCharacterAtOffsetAsync(3));

            // The caret after the emoji is three code units into the text but two characters.
            textBox.CaretIndex = 3;
            Assert.Equal(2, handler.CaretOffset);

            node.Detach();
        }

        [Fact]
        public async Task Line_Boundaries_Read_Whole_Lines()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);
            await using var server = new AtSpiServer();
            var (_, node, handler) = Create("one\ntwo", server);

            Assert.Equal(("one\n", 0, 4), await handler.GetTextAtOffsetAsync(1, LineStart));
            Assert.Equal(("two", 4, 7), await handler.GetTextAtOffsetAsync(5, LineStart));
            Assert.Equal(("\ntwo", 3, 7), await handler.GetTextAtOffsetAsync(5, LineEnd));
            Assert.Equal(("two", 4, 7), await handler.GetStringAtOffsetAsync(5, GranularityLine));

            node.Detach();
        }

        [Fact]
        public async Task Word_Boundaries_Follow_The_Start_And_End_Rules()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);
            await using var server = new AtSpiServer();
            var (_, node, handler) = Create("foo bar", server);

            // WORD_START runs from a word's start to the next word's start; WORD_END from the end of
            // the previous word to the end of this one.
            Assert.Equal(("foo ", 0, 4), await handler.GetTextAtOffsetAsync(1, WordStart));
            Assert.Equal(("foo", 0, 3), await handler.GetTextAtOffsetAsync(1, WordEnd));
            Assert.Equal((" bar", 3, 7), await handler.GetTextAtOffsetAsync(5, WordEnd));

            // The space after "foo" belongs to the following word's end range.
            Assert.Equal((" bar", 3, 7), await handler.GetTextAtOffsetAsync(3, WordEnd));

            Assert.Equal(("foo ", 0, 4), await handler.GetStringAtOffsetAsync(1, GranularityWord));
            Assert.Equal(("bar", 4, 7), await handler.GetTextAfterOffsetAsync(1, WordStart));
            Assert.Equal(("foo ", 0, 4), await handler.GetTextBeforeOffsetAsync(5, WordStart));
            Assert.Equal((string.Empty, 0, 0), await handler.GetTextAfterOffsetAsync(5, WordStart));

            node.Detach();
        }

        [Theory]
        [InlineData("foo bar", WordStart, "bar", 4, 7)]
        [InlineData("foo bar", WordEnd, " bar", 3, 7)]
        [InlineData("foo ", WordEnd, " ", 3, 4)]
        [InlineData("one\ntwo", LineStart, "two", 4, 7)]
        [InlineData("one\ntwo", LineEnd, "\ntwo", 3, 7)]
        [InlineData("one\n", LineStart, "", 4, 4)]
        [InlineData("one\n", LineEnd, "\n", 3, 4)]
        [InlineData("", LineStart, "", 0, 0)]
        [InlineData("foo", Char, "", 0, 0)]
        public async Task The_End_Offset_Reads_The_Last_Unit(string text, uint type, string expected, int start, int end)
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);
            await using var server = new AtSpiServer();
            var (_, node, handler) = Create(text, server);

            Assert.Equal((expected, start, end), await handler.GetTextAtOffsetAsync(handler.CharacterCount, type));

            node.Detach();
        }

        [Theory]
        [InlineData("foo bar", Char, "r", 6, 7)]
        [InlineData("foo bar", WordStart, "foo ", 0, 4)]
        [InlineData("foo bar", WordEnd, "foo", 0, 3)]
        [InlineData("one\ntwo", LineStart, "one\n", 0, 4)]
        [InlineData("one\n", LineStart, "one\n", 0, 4)]
        [InlineData("one\n", LineEnd, "one", 0, 3)]
        public async Task Text_Before_The_End_Offset_Is_The_Unit_Before_The_Last(
            string text, uint type, string expected, int start, int end)
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);
            await using var server = new AtSpiServer();
            var (_, node, handler) = Create(text, server);

            Assert.Equal((expected, start, end), await handler.GetTextBeforeOffsetAsync(handler.CharacterCount, type));

            node.Detach();
        }

        [Fact]
        public async Task The_End_Offset_Reads_The_Last_Line_By_Granularity()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);
            await using var server = new AtSpiServer();
            var (_, node, handler) = Create("one\ntwo", server);

            Assert.Equal(("two", 4, 7), await handler.GetStringAtOffsetAsync(7, GranularityLine));
            Assert.Equal((string.Empty, 0, 0), await handler.GetStringAtOffsetAsync(8, GranularityLine));

            node.Detach();
        }

        [Fact]
        public async Task Line_End_Ranges_Keep_Trailing_Spaces()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);
            await using var server = new AtSpiServer();
            var (_, node, handler) = Create("one  \ntwo", server);

            Assert.Equal(("one  ", 0, 5), await handler.GetTextAtOffsetAsync(1, LineEnd));
            Assert.Equal(("one  ", 0, 5), await handler.GetTextAtOffsetAsync(4, LineEnd));
            Assert.Equal(("\ntwo", 5, 9), await handler.GetTextAtOffsetAsync(5, LineEnd));
            Assert.Equal(("\ntwo", 5, 9), await handler.GetTextAtOffsetAsync(7, LineEnd));

            node.Detach();
        }

        [Fact]
        public async Task Lines_Are_The_Wrapped_Lines_Of_A_Laid_Out_Control()
        {
            using var _ = UnitTestApplication.Start(LayoutServices);
            await using var server = new AtSpiServer();
            var (textBox, node, handler) = Create("aaaa bbbb cccc", server, width: 60, wrapping: TextWrapping.Wrap);
            var second = GetLayout(textBox).TextLines[1].FirstTextSourceIndex;
            var first = textBox.Text!.Substring(0, second);

            Assert.EndsWith(" ", first);
            Assert.Equal((first, 0, second), await handler.GetTextAtOffsetAsync(1, LineStart));
            Assert.Equal((first, 0, second), await handler.GetTextAtOffsetAsync(second - 1, LineEnd));
            Assert.Equal((first, 0, second), await handler.GetTextBeforeOffsetAsync(second, LineStart));

            node.Detach();
        }

        [Fact]
        public async Task A_Lone_Surrogate_Reads_As_The_Replacement_Character()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);
            await using var server = new AtSpiServer();
            var (_, node, handler) = Create("a\uD83Db\uDE00", server);

            Assert.Equal(4, handler.CharacterCount);
            Assert.Equal(0xFFFD, await handler.GetCharacterAtOffsetAsync(1));
            Assert.Equal('b', await handler.GetCharacterAtOffsetAsync(2));
            Assert.Equal(0xFFFD, await handler.GetCharacterAtOffsetAsync(3));

            node.Detach();
        }

        [Fact]
        public async Task Character_Extents_And_Hit_Testing_Agree()
        {
            using var _ = UnitTestApplication.Start(LayoutServices);
            await using var server = new AtSpiServer();
            var (_, node, handler) = Create("abc\ndef", server, width: 200);

            var first = await handler.GetCharacterExtentsAsync(0, ScreenCoordinates);
            Assert.True(first.Width > 0 && first.Height > 0);

            foreach (var offset in new[] { 0, 2, 4, 6 })
            {
                var (x, y, width, height) = await handler.GetCharacterExtentsAsync(offset, ScreenCoordinates);
                Assert.Equal(offset,
                    await handler.GetOffsetAtPointAsync(x + width / 2, y + height / 2, ScreenCoordinates));
            }

            var line = await handler.GetRangeExtentsAsync(0, 3, ScreenCoordinates);
            Assert.Equal(first.Y, line.Y);
            Assert.True(line.Width > first.Width);
            Assert.Equal((0, 0, 0, 0), await handler.GetCharacterExtentsAsync(7, ScreenCoordinates));
            Assert.Equal(-1, await handler.GetOffsetAtPointAsync(190, 190, ScreenCoordinates));

            node.Detach();
        }

        [Theory]
        [InlineData("abc\ndef")]
        [InlineData("\u05D0\u05D1\u05D2\n\u05D3\u05D4\u05D5")]
        public async Task Bounded_Ranges_Cover_Each_Line_In_The_Box(string text)
        {
            using var _ = UnitTestApplication.Start(LayoutServices);
            await using var server = new AtSpiServer();
            var (_, node, handler) = Create(text, server, width: 200);

            var ranges = await handler.GetBoundedRangesAsync(0, 0, 200, 200, ScreenCoordinates, 0, 0);

            Assert.Equal(new[] { (0, 3), (4, 7) }, ranges.Select(x => (x.StartOffset, x.EndOffset)));
            Assert.Equal(text.Split('\n'), ranges.Select(x => x.Contents));

            node.Detach();
        }

        [Theory]
        [InlineData("abcd")]
        [InlineData("\u05D0\u05D1\u05D2\u05D3")]
        public async Task Bounded_Ranges_Leave_Out_Characters_Outside_The_Box(string text)
        {
            using var _ = UnitTestApplication.Start(LayoutServices);
            await using var server = new AtSpiServer();
            var (_, node, handler) = Create(text, server, width: 200);
            var (x, y, width, height) = await handler.GetRangeExtentsAsync(1, 3, ScreenCoordinates);

            var ranges = await handler.GetBoundedRangesAsync(
                x + 2, y + 1, width - 4, height - 2, ScreenCoordinates, 0, 0);

            var range = Assert.Single(ranges);
            Assert.Equal((1, 3, text.Substring(1, 2)), (range.StartOffset, range.EndOffset, range.Contents));

            node.Detach();
        }

        [Fact]
        public async Task Scopes_Are_Joined_By_A_Line_Feed()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);
            await using var server = new AtSpiServer();
            var (textBox, node, _) = Create("\U0001F600ne\ntwo", server);
            var text = WithScopePerLine(Accessible(textBox));
            var model = new AtSpiTextModel(text);
            var handler = new AtSpiAccessibleTextHandler(node, model);

            Assert.Equal(7, handler.CharacterCount);
            Assert.Equal("\U0001F600ne\ntwo", await handler.GetTextAsync(0, -1));

            for (var offset = 0; offset <= 7; offset++)
            {
                Assert.Equal(offset, model.ToOffset(model.ToPosition(offset)));
            }

            Assert.Equal(("two", 4, 7), await handler.GetTextAtOffsetAsync(5, LineStart));
            Assert.Equal(("two", 4, 7), await handler.GetTextAtOffsetAsync(7, LineStart));

            model.Detach();
            node.Detach();
        }

        [Fact]
        public async Task A_Masked_Password_Reads_As_Its_Mask()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);
            await using var server = new AtSpiServer();
            var (_, node, handler) = Create("secret", server, passwordChar: '*');

            Assert.Equal(6, handler.CharacterCount);
            Assert.Equal("******", await handler.GetTextAsync(0, -1));
            Assert.Equal('*', await handler.GetCharacterAtOffsetAsync(0));

            node.Detach();
        }

        [Fact]
        public async Task Selection_Keeps_Its_Direction_And_Collapses_On_Removal()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);
            await using var server = new AtSpiServer();
            var (textBox, node, handler) = Create("Hello world", server);

            Assert.True(await handler.SetSelectionAsync(0, 5, 2));
            Assert.Equal(5, textBox.SelectionStart);
            Assert.Equal(2, textBox.SelectionEnd);
            Assert.Equal(2, handler.CaretOffset);
            Assert.Equal((2, 5), await handler.GetSelectionAsync(0));
            Assert.Equal(1, await handler.GetNSelectionsAsync());

            // Only one selection exists, and it cannot be added to while it is non-empty.
            Assert.False(await handler.SetSelectionAsync(1, 0, 1));
            Assert.False(await handler.AddSelectionAsync(0, 1));

            Assert.True(await handler.RemoveSelectionAsync(0));
            Assert.Equal(0, await handler.GetNSelectionsAsync());
            Assert.Equal(2, handler.CaretOffset);

            Assert.False(await handler.SetSelectionAsync(0, 0, 100));
            Assert.False(await handler.SetCaretOffsetAsync(-1));

            node.Detach();
        }

        [Fact]
        public async Task Attributes_Report_Defaults_Separately_And_Sizes_In_Points()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface.With(
                renderInterface: new HeadlessPlatformRenderInterface(),
                fontManagerImpl: new TestFontManager(),
                assetLoader: new StandardAssetLoader()));
            await using var server = new AtSpiServer();
            var (textBox, node, handler) = Create("foo", server);
            textBox.FontSize = 16;

            var defaults = await handler.GetDefaultAttributesAsync();
            Assert.Equal("12", defaults["size"]);

            // A uniform document differs from its defaults nowhere.
            var (attributes, start, end) = await handler.GetAttributesAsync(1);
            Assert.Empty(attributes);
            Assert.Equal((0, 3), (start, end));

            var (withDefaults, _, _) = await handler.GetAttributeRunAsync(1, includeDefaults: true);
            Assert.Equal("12", withDefaults["size"]);

            node.Detach();
        }

        [Fact]
        public async Task EditableText_Refuses_To_Rebuild_A_Masked_Password()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);
            await using var server = new AtSpiServer();
            var (textBox, node, _) = Create("secret", server, passwordChar: '*');
            var editable = new AtSpiEditableTextHandler(node);

            Assert.False(await editable.InsertTextAsync(0, "x", 1));
            Assert.False(await editable.DeleteTextAsync(0, 1));
            Assert.Equal("secret", textBox.Text);

            node.Detach();
        }

        [Fact]
        public async Task EditableText_Replaces_The_Whole_Text_Of_A_Masked_Password()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);
            await using var server = new AtSpiServer();
            var (textBox, node, _) = Create("secret", server, passwordChar: '*');
            var editable = new AtSpiEditableTextHandler(node);

            Assert.True(await editable.SetTextContentsAsync("new"));
            Assert.Equal("new", textBox.Text);

            textBox.IsReadOnly = true;
            Assert.False(await editable.SetTextContentsAsync("other"));
            Assert.Equal("new", textBox.Text);

            node.Detach();
        }

        [Theory]
        [InlineData("xyz", 2, "xy")]
        [InlineData("xyz", 0, "")]
        [InlineData("xyz", 3, "xyz")]
        [InlineData("xyz", 100, "xyz")]
        [InlineData("xyz", -1, "xyz")]
        [InlineData("\u00E9\u00E9", 2, "\u00E9")]
        [InlineData("\u00E9\u00E9", 3, "\u00E9")]
        [InlineData("\u20ACx", 3, "\u20AC")]
        [InlineData("x\U0001F600y", 4, "x")]
        [InlineData("x\U0001F600y", 5, "x\U0001F600")]
        public async Task EditableText_Inserts_As_Many_Utf8_Bytes_As_Asked(string text, int length, string expected)
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);
            await using var server = new AtSpiServer();
            var (textBox, node, _) = Create("ab", server);

            Assert.True(await new AtSpiEditableTextHandler(node).InsertTextAsync(1, text, length));
            Assert.Equal("a" + expected + "b", textBox.Text);

            node.Detach();
        }

        [Fact]
        public async Task EditableText_Edits_At_Character_Offsets()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);
            await using var server = new AtSpiServer();
            var (textBox, node, _) = Create("a\U0001F600b", server);
            var editable = new AtSpiEditableTextHandler(node);

            // Character 2 is "b", which sits after the two code units of the emoji.
            Assert.True(await editable.InsertTextAsync(2, "X", 1));
            Assert.Equal("a\U0001F600Xb", textBox.Text);

            Assert.True(await editable.DeleteTextAsync(1, 2));
            Assert.Equal("aXb", textBox.Text);

            node.Detach();
        }

        [Fact]
        public void TextModel_Reports_Replacements_In_Characters()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);
            var textBox = new TextBox { Text = "\U0001F600hello" };
            var model = new AtSpiTextModel(Accessible(textBox));
            model.RecordBaseline();

            textBox.Text = "\U0001F600help";

            Assert.Equal((4, "lo", "p"), model.TakeChange());
            Assert.Null(model.TakeChange());
        }

        [Fact]
        public void TextModel_Never_Splits_A_Surrogate_Pair_In_A_Change()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            // The two emoji share their high surrogate, so a code unit diff would start mid-pair.
            var textBox = new TextBox { Text = "a\U0001F600" };
            var model = new AtSpiTextModel(Accessible(textBox));
            model.RecordBaseline();

            textBox.Text = "a\U0001F601";

            Assert.Equal((1, "\U0001F600", "\U0001F601"), model.TakeChange());
        }

        [Fact]
        public void TextModel_Converts_Positions_In_The_Current_Text()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);
            var textBox = new TextBox { Text = "abcde" };
            var text = Accessible(textBox);
            var model = new AtSpiTextModel(text);
            Assert.Equal(5, model.Length);

            textBox.Text = "\U0001F600\U0001F600b";
            model.Invalidate();

            Assert.Equal(3, model.ToOffset(text.Document.DocumentEnd));
        }

        [Fact]
        public void TextModel_Reports_A_Repeated_Insertion_Where_It_Was_Made()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);
            var textBox = new TextBox { Text = "ab ab" };
            var text = Accessible(textBox);
            var model = new AtSpiTextModel(text);
            model.RecordBaseline();
            (int, string, string)? change = null;
            text.Document.TextChanged += (_, e) => change = model.TakeChange(e.Inserted);

            textBox.CaretIndex = 0;
            textBox.RaiseEvent(new Input.TextInputEventArgs
            {
                RoutedEvent = Input.InputElement.TextInputEvent, Text = "ab "
            });

            Assert.Equal("ab ab ab", textBox.Text);
            Assert.Equal((0, "", "ab "), change);
        }

        [Fact]
        public async Task Detaching_The_Node_Releases_Its_Text_Model()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);
            await using var server = new AtSpiServer();
            var (_, node, _) = Create("text", server);

            Assert.NotNull(node.TextModel);
            node.Detach();
            Assert.Null(node.TextModel);
        }

        private static TestServices LayoutServices => TestServices.MockThreadingInterface.With(
            standardCursorFactory: Mock.Of<ICursorFactory>(),
            renderInterface: new HeadlessPlatformRenderInterface(),
            textShaperImpl: new HarfBuzzTextShaper(),
            fontManagerImpl: new TestFontManager(),
            assetLoader: new StandardAssetLoader());

        private static (TextBox TextBox, AtSpiNode Node, AtSpiAccessibleTextHandler Handler) Create(
            string text, AtSpiServer server, char passwordChar = default)
        {
            var textBox = new TextBox { Text = text, PasswordChar = passwordChar };
            return Create(textBox, server);
        }

        // Lays the text box out, which needs LayoutServices.
        private static (TextBox TextBox, AtSpiNode Node, AtSpiAccessibleTextHandler Handler) Create(
            string text, AtSpiServer server, double width, TextWrapping wrapping = TextWrapping.NoWrap)
        {
            var textBox = new TextBox
            {
                Template = TextBoxTests.CreateTemplate(),
                AcceptsReturn = true,
                Width = width,
                Height = 200,
                Text = text
            };
            var root = new TestRoot { Width = width, Height = 200, Child = textBox };
            root.LayoutManager.ExecuteInitialLayoutPass();
            GetPresenter(textBox).TextWrapping = wrapping;
            root.LayoutManager.ExecuteLayoutPass();
            return Create(textBox, server);
        }

        private static (TextBox TextBox, AtSpiNode Node, AtSpiAccessibleTextHandler Handler) Create(
            TextBox textBox, AtSpiServer server)
        {
            var node = server.GetOrCreateNode(ControlAutomationPeer.CreatePeerForElement(textBox));
            node.Attach(null);
            return (textBox, node, new AtSpiAccessibleTextHandler(node, node.TextModel!));
        }

        private static TextPresenter GetPresenter(TextBox textBox)
            => textBox.GetVisualDescendants().OfType<TextPresenter>().Single();

        private static TextLayout GetLayout(TextBox textBox) => GetPresenter(textBox).TextLayout;

        private static IAccessibleText Accessible(TextBox textBox)
            => ControlAutomationPeer.CreatePeerForElement(textBox).GetProvider<IAccessibleText>()!;

        // Presents every line of the text as a block with a linear scope of its own.
        private static IAccessibleText WithScopePerLine(IAccessibleText nav)
        {
            var text = new Mock<IAccessibleText>();
            text.Setup(x => x.Document.DocumentStart).Returns(nav.Document.DocumentStart);
            text.Setup(x => x.Document.GetPosition(It.IsAny<ITextPointer>(), It.IsAny<TextUnit>(), It.IsAny<int>()))
                .Returns<ITextPointer, TextUnit, int>(nav.Document.GetPosition);
            text.Setup(x => x.GetLine(It.IsAny<ITextPointer>())).Returns<ITextPointer>(nav.GetLine);
            text.Setup(x => x.MoveByLine(It.IsAny<ITextPointer>(), It.IsAny<int>()))
                .Returns<ITextPointer, int>(nav.MoveByLine);
            text.Setup(x => x.Document.WithGravity(It.IsAny<ITextPointer>(), It.IsAny<LogicalDirection>()))
                .Returns<ITextPointer, LogicalDirection>(nav.Document.WithGravity);
            text.Setup(x => x.Document.GetRangeEnclosing(It.IsAny<ITextPointer>(), It.IsAny<TextUnit>()))
                .Returns<ITextPointer, TextUnit>(nav.Document.GetRangeEnclosing);
            text.Setup(x => x.Document.GetText(It.IsAny<ITextRange>())).Returns<ITextRange>(nav.Document.GetText);
            text.Setup(x => x.Document.GetLinearScope(It.IsAny<ITextPointer>())).Returns<ITextPointer>(position =>
            {
                var document = nav.Document.GetLinearScope(position);
                var line = nav.Document.GetRangeEnclosing(
                    nav.Document.WithGravity(position, LogicalDirection.Forward), TextUnit.Paragraph);
                var start = document.GetOffset(line.Start);
                var scope = new Mock<ILinearTextScope>();
                scope.Setup(x => x.Range).Returns(line);
                scope.Setup(x => x.GetOffset(It.IsAny<ITextPointer>()))
                    .Returns<ITextPointer>(x => document.GetOffset(x) - start);
                scope.Setup(x => x.GetPosition(It.IsAny<int>(), It.IsAny<LogicalDirection>()))
                    .Returns<int, LogicalDirection>((offset, gravity) => document.GetPosition(start + offset, gravity));
                return scope.Object;
            });
            return text.Object;
        }
    }
}
