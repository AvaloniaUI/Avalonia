using System;
using System.Linq;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Themes.Simple;
using Avalonia.UnitTests;
using Avalonia.VisualTree;
using Xunit;

namespace Avalonia.Controls.UnitTests
{
    /// <summary>
    /// <see cref="TextBox"/> and its <see cref="TextPresenter"/> each hold the text, the caret and
    /// the selection. These tests require both copies to agree when the shipped themes connect them.
    /// </summary>
    public class TextBoxPresenterSyncTests : ScopedTestBase
    {
        public enum Theme
        {
            Fluent,
            Simple,
        }

        // One cluster of two UTF-16 units between two letters: offsets 0, 1, 3 and 4 are caret stops.
        private const string TextWithEmoji = "a\U0001F600c";

        [Theory]
        [InlineData(Theme.Fluent)]
        [InlineData(Theme.Simple)]
        public void Caret_Set_Inside_A_Surrogate_Pair_Is_The_Same_On_Both(Theme theme)
        {
            using var app = Start(theme);
            var textBox = new TextBox { Text = TextWithEmoji };
            var presenter = Show(textBox);

            textBox.CaretIndex = 2;
            ExecuteLayout(textBox);

            AssertInSync(textBox, presenter);
        }

        [Theory]
        [InlineData(Theme.Fluent)]
        [InlineData(Theme.Simple)]
        public void Caret_Is_The_Same_On_Both_After_The_Text_Shrinks(Theme theme)
        {
            using var app = Start(theme);
            var textBox = new TextBox { Text = TextWithEmoji };
            var presenter = Show(textBox);
            textBox.CaretIndex = 3;

            // The new caret, 2, is a valid stop in "ac" but falls inside the pair in the old text.
            textBox.Text = "ac";
            ExecuteLayout(textBox);

            Assert.Equal(2, textBox.CaretIndex);
            AssertInSync(textBox, presenter);
        }

        [Theory]
        [InlineData(Theme.Fluent)]
        [InlineData(Theme.Simple)]
        public void Caret_Is_Drawn_At_The_Caret_Index_After_The_Text_Shrinks(Theme theme)
        {
            using var app = Start(theme);
            var textBox = new TextBox { Text = TextWithEmoji };
            var presenter = Show(textBox);
            textBox.CaretIndex = 3;

            textBox.Text = "ac";
            ExecuteLayout(textBox);

            var expected = presenter.TextLayout.HitTestTextPosition(textBox.CaretIndex);
            Assert.Equal(expected.X, presenter.CursorRectangle.X, 3);
        }

        [Theory]
        [InlineData(Theme.Fluent)]
        [InlineData(Theme.Simple)]
        public void Left_Moves_One_Character_After_The_Text_Shrinks(Theme theme)
        {
            using var app = Start(theme);
            var textBox = new TextBox { Text = TextWithEmoji };
            Show(textBox);
            textBox.CaretIndex = 3;

            textBox.Text = "ac";
            ExecuteLayout(textBox);
            RaiseKey(textBox, Key.Left);

            Assert.Equal(1, textBox.CaretIndex);
        }

        [Theory]
        [InlineData(Theme.Fluent)]
        [InlineData(Theme.Simple)]
        public void Caret_Moved_To_The_End_From_TextChanging_Reaches_The_Presenter(Theme theme)
        {
            using var app = Start(theme);
            var textBox = new TextBox { Text = "abc" };
            var presenter = Show(textBox);
            textBox.TextChanging += (_, _) => textBox.CaretIndex = textBox.Text!.Length;

            textBox.Text = "abcdef";
            ExecuteLayout(textBox);

            Assert.Equal(6, textBox.CaretIndex);
            AssertInSync(textBox, presenter);
        }

        [Theory]
        [InlineData(Theme.Fluent)]
        [InlineData(Theme.Simple)]
        public void Selection_Made_From_TextChanging_Reaches_The_Presenter(Theme theme)
        {
            using var app = Start(theme);
            var textBox = new TextBox { Text = "abc" };
            var presenter = Show(textBox);
            textBox.TextChanging += (_, _) => textBox.SelectAll();

            textBox.Text = "abcdef";
            ExecuteLayout(textBox);

            Assert.Equal(6, textBox.SelectionEnd);
            Assert.Equal(textBox.SelectionStart, presenter.SelectionStart);
            Assert.Equal(textBox.SelectionEnd, presenter.SelectionEnd);
        }

        [Theory]
        [InlineData(Theme.Fluent)]
        [InlineData(Theme.Simple)]
        public void Local_Text_On_The_Presenter_Does_Not_Detach_It(Theme theme)
        {
            using var app = Start(theme);
            var textBox = new TextBox { Text = "abc" };
            var presenter = Show(textBox);

            presenter.Text = "xyz";
            textBox.Text = "hello";

            Assert.Equal(textBox.Text, presenter.Text);
        }

        [Theory]
        [InlineData(Theme.Fluent)]
        [InlineData(Theme.Simple)]
        public void Reading_The_Surrounding_Text_Does_Not_Move_The_Caret(Theme theme)
        {
            using var app = Start(theme);
            var textBox = new TextBox { AcceptsReturn = true, Text = "one\ntwo\nthree" };
            Show(textBox);
            var client = GetInputMethodClient(textBox);

            RaiseKey(textBox, Key.Down, KeyModifiers.Shift);
            Assert.Equal(4, textBox.SelectionEnd);

            // Input method backends read this whenever the text or the selection changes.
            _ = client.SurroundingText;

            RaiseKey(textBox, Key.Down, KeyModifiers.Shift);

            Assert.Equal(0, textBox.SelectionStart);
            Assert.Equal(8, textBox.SelectionEnd);
        }

        [Fact]
        public void Two_Way_Caret_Binding_Settles_After_The_Text_Shrinks()
        {
            using var app = Start(Theme.Fluent);
            var textBox = new TextBox
            {
                Template = CreateTemplateWithTwoWayCaret(),
                Text = TextWithEmoji
            };
            var presenter = Show(textBox);
            textBox.CaretIndex = 3;

            // Fail before the recursion exhausts the stack, which would end the test process.
            var changes = 0;
            presenter.PropertyChanged += (_, e) =>
            {
                if (e.Property == TextPresenter.CaretIndexProperty && ++changes > 20)
                {
                    throw new InvalidOperationException("The caret does not settle.");
                }
            };

            textBox.Text = "ac";

            AssertInSync(textBox, presenter);
        }

        [Fact]
        public void Two_Way_Caret_Binding_Keeps_A_Caret_Moved_From_TextChanging()
        {
            using var app = Start(Theme.Fluent);
            var textBox = new TextBox { Template = CreateTemplateWithTwoWayCaret(), Text = "abc" };
            var presenter = Show(textBox);
            textBox.TextChanging += (_, _) => textBox.CaretIndex = textBox.Text!.Length;

            textBox.Text = "abcdef";

            Assert.Equal(6, textBox.CaretIndex);
            AssertInSync(textBox, presenter);
        }

        [Fact]
        public void Caret_Rectangle_Is_Current_Before_The_Next_Layout_Pass()
        {
            using var app = Start(Theme.Fluent);
            var textBox = new TextBox { Text = "iiii" };
            var presenter = Show(textBox);
            textBox.CaretIndex = 2;

            // The caret index stays the same, the text to its left becomes wider.
            textBox.Text = "WWWW";
            var beforeLayout = presenter.CursorRectangle;
            ExecuteLayout(textBox);

            Assert.Equal(presenter.TextLayout.HitTestTextPosition(2).X, beforeLayout.X, 3);
        }

        private static IDisposable Start(Theme theme) => UnitTestApplication.Start(
            TestServices.StyledWindow.With(
                theme: () => theme == Theme.Fluent ? new FluentTheme() : (IStyle)new SimpleTheme()));

        private static TextPresenter Show(TextBox textBox)
        {
            var window = new Window { Content = textBox };
            window.Show();
            ExecuteLayout(textBox);

            return textBox.GetVisualDescendants().OfType<TextPresenter>().Single();
        }

        private static void ExecuteLayout(TextBox textBox) => textBox.UpdateLayout();

        private static void AssertInSync(TextBox textBox, TextPresenter presenter)
        {
            Assert.Equal(
                (textBox.Text, textBox.CaretIndex, textBox.SelectionStart, textBox.SelectionEnd),
                (presenter.Text, presenter.CaretIndex, presenter.SelectionStart, presenter.SelectionEnd));
        }

        private static void RaiseKey(TextBox textBox, Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            textBox.RaiseEvent(new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = key,
                KeyModifiers = modifiers
            });
        }

        private static TextInputMethodClient GetInputMethodClient(TextBox textBox)
        {
            var e = new TextInputMethodClientRequestedEventArgs
            {
                RoutedEvent = InputElement.TextInputMethodClientRequestedEvent
            };
            textBox.RaiseEvent(e);

            Assert.NotNull(e.Client);
            return e.Client;
        }

        private static FuncControlTemplate<TextBox> CreateTemplateWithTwoWayCaret() => new((_, scope) =>
            new TextPresenter
            {
                Name = "PART_TextPresenter",
                [!TextPresenter.TextProperty] = new TemplateBinding(TextBox.TextProperty) { Mode = BindingMode.TwoWay },
                [!TextPresenter.CaretIndexProperty] = new TemplateBinding(TextBox.CaretIndexProperty) { Mode = BindingMode.TwoWay },
                [!TextPresenter.SelectionStartProperty] = new TemplateBinding(TextBox.SelectionStartProperty),
                [!TextPresenter.SelectionEndProperty] = new TemplateBinding(TextBox.SelectionEndProperty),
            }.RegisterInNameScope(scope));
    }
}
