using System;
using System.Collections.Generic;
using System.Reactive.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Harfbuzz;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Input.TextInput;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.UnitTests;
using Avalonia.VisualTree;
using Moq;
using Xunit;

namespace Avalonia.Controls.UnitTests
{
    public class TextBoxTests : ScopedTestBase
    {
        [Fact]
        public void Opening_Context_Menu_Does_not_Lose_Selection()
        {
            using (UnitTestApplication.Start(FocusServices))
            {
                var target1 = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "1234",
                    ContextMenu = new TestContextMenu()
                };

                var target2 = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "5678"
                };

                var sp = new StackPanel();
                sp.Children.Add(target1);
                sp.Children.Add(target2);

                target1.ApplyTemplate();
                target2.ApplyTemplate();

                var root = new TestRoot() { Child = sp };

                target1.SelectionStart = 0;
                target1.SelectionEnd = 3;

                target1.Focus();
                Assert.False(target2.IsFocused);
                Assert.True(target1.IsFocused);

                target2.Focus();

                Assert.Equal("123", target1.SelectedText);
            }
        }

        [Fact]
        public void TextBox_Should_Lose_Focus_When_Disabled()
        {
            using (UnitTestApplication.Start(FocusServices))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate()
                };

                target.ApplyTemplate();

                var root = new TestRoot() { Child = target };

                target.Focus();
                Assert.True(target.IsFocused);
                target.IsEnabled = false;
                Assert.False(target.IsFocused);
                Assert.False(target.IsEnabled);
            }
        }

        [Fact]
        public void Opening_Context_Flyout_Does_not_Lose_Selection()
        {
            using (UnitTestApplication.Start(FocusServices))
            {
                var target1 = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "1234",
                    ContextFlyout = new MenuFlyout
                    {
                        Items =
                        {
                            new MenuItem { Header = "Item 1" },
                            new MenuItem {Header = "Item 2" },
                            new MenuItem {Header = "Item 3" }
                        }
                    }
                };


                target1.ApplyTemplate();

                var root = new TestRoot() { Child = target1 };

                target1.SelectionStart = 0;
                target1.SelectionEnd = 3;

                target1.Focus();
                Assert.True(target1.IsFocused);

                target1.ContextFlyout.ShowAt(target1);

                Assert.Equal("123", target1.SelectedText);
            }
        }

        [Fact]
        public void DefaultBindingMode_Should_Be_TwoWay()
        {
            Assert.Equal(
                BindingMode.TwoWay,
                TextBox.TextProperty.GetMetadata(typeof(TextBox)).DefaultBindingMode);
        }

        [Fact]
        public void TextBox_Ignore_Word_Move_In_Password_Field()
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    PasswordChar = '*',
                    Text = "passw0rd"
                };

                target.ApplyTemplate();
                target.Measure(Size.Infinity);
                target.CaretIndex = 8;
                RaiseKeyEvent(target, Key.Left, KeyModifiers.Control);

                Assert.Equal(7, target.CaretIndex);
            }
        }

        [Fact]
        public void CaretIndex_Can_Moved_To_Position_After_The_End_Of_Text_With_Arrow_Key()
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "1234"
                };

                target.ApplyTemplate();

                target.Measure(Size.Infinity);

                target.CaretIndex = 3;
                RaiseKeyEvent(target, Key.Right, 0);

                Assert.Equal(4, target.CaretIndex);
            }
        }

        [Fact]
        public void Control_Backspace_Should_Set_Caret_Position_To_The_Start_Of_The_Deletion()
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "First Second Third",
                    SelectionStart = 13,
                    SelectionEnd = 13
                };

                target.CaretIndex = 10;
                target.ApplyTemplate();

                // (First Second |Third)
                RaiseKeyEvent(target, Key.Back, KeyModifiers.Control);
                // (First |Third)

                Assert.Equal(6, target.CaretIndex);
            }
        }

        [Fact]
        public void Control_Backspace_Should_Remove_The_Double_Whitespace_If_Caret_Index_Was_At_The_End_Of_A_Word()
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "First Second Third",
                    SelectionStart = 12,
                    SelectionEnd = 12
                };

                target.ApplyTemplate();

                // (First Second| Third)
                RaiseKeyEvent(target, Key.Back, KeyModifiers.Control);
                // (First| Third)

                Assert.Equal("First Third", target.Text);
            }
        }

        [Fact]
        public void Control_Backspace_Undo_Should_Return_Caret_Position()
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "First Second Third",
                    SelectionStart = 9,
                    SelectionEnd = 9
                };

                target.ApplyTemplate();

                // (First Second| Third)
                RaiseKeyEvent(target, Key.Back, KeyModifiers.Control);
                // (First| Third)

                target.Undo();
                // (First Second| Third)

                Assert.Equal(9, target.CaretIndex);
            }
        }

        [Fact]
        public void Press_Ctrl_A_Select_All_Text()
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "1234"
                };

                target.ApplyTemplate();

                RaiseKeyEvent(target, Key.A, KeyModifiers.Control);

                Assert.Equal(0, target.SelectionStart);
                Assert.Equal(4, target.SelectionEnd);
            }
        }

        [Fact]
        public void Press_Ctrl_A_Select_All_Null_Text()
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate()
                };

                RaiseKeyEvent(target, Key.A, KeyModifiers.Control);

                Assert.Equal(0, target.SelectionStart);
                Assert.Equal(0, target.SelectionEnd);
            }
        }

        [Fact]
        public void Press_Ctrl_Z_Will_Not_Modify_Text()
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "1234"
                };

                RaiseKeyEvent(target, Key.Z, KeyModifiers.Control);

                Assert.Equal("1234", target.Text);
            }
        }

        [Fact]
        public void Control_Backspace_Should_Remove_The_Word_Before_The_Caret_If_There_Is_No_Selection()
        {
            using (UnitTestApplication.Start(Services))
            {
                TextBox textBox = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "First Second Third Fourth",
                    SelectionStart = 5,
                    SelectionEnd = 5
                };

                textBox.ApplyTemplate();

                // (First| Second Third Fourth)
                RaiseKeyEvent(textBox, Key.Back, KeyModifiers.Control);
                Assert.Equal(" Second Third Fourth", textBox.Text);

                // ( Second |Third Fourth)
                textBox.CaretIndex = 8;
                RaiseKeyEvent(textBox, Key.Back, KeyModifiers.Control);
                Assert.Equal(" Third Fourth", textBox.Text);

                // ( Thi|rd Fourth)
                textBox.CaretIndex = 4;
                RaiseKeyEvent(textBox, Key.Back, KeyModifiers.Control);
                Assert.Equal(" rd Fourth", textBox.Text);

                // ( rd F[ou]rth)
                textBox.SelectionStart = 5;
                textBox.SelectionEnd = 7;

                RaiseKeyEvent(textBox, Key.Back, KeyModifiers.Control);
                Assert.Equal(" rd Frth", textBox.Text);

                // ( |rd Frth)
                textBox.CaretIndex = 1;
                RaiseKeyEvent(textBox, Key.Back, KeyModifiers.Control);
                Assert.Equal("rd Frth", textBox.Text);
            }
        }

        [Fact]
        public void Control_Delete_Should_Remove_The_Word_After_The_Caret_If_There_Is_No_Selection()
        {
            using (UnitTestApplication.Start(Services))
            {
                TextBox textBox = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "First Second Third Fourth",
                    CaretIndex = 19,
                };

                textBox.ApplyTemplate();

                // (First Second Third |Fourth)
                RaiseKeyEvent(textBox, Key.Delete, KeyModifiers.Control);
                Assert.Equal("First Second Third ", textBox.Text);

                // (First Second |Third )
                textBox.CaretIndex = 13;
                RaiseKeyEvent(textBox, Key.Delete, KeyModifiers.Control);
                Assert.Equal("First Second ", textBox.Text);

                // (First Sec|ond )
                textBox.CaretIndex = 9;
                RaiseKeyEvent(textBox, Key.Delete, KeyModifiers.Control);
                Assert.Equal("First Sec", textBox.Text);

                // (Fi[rs]t Sec )
                textBox.SelectionStart = 2;
                textBox.SelectionEnd = 4;

                RaiseKeyEvent(textBox, Key.Delete, KeyModifiers.Control);
                Assert.Equal("Fit Sec", textBox.Text);

                // (Fit Sec| )
                textBox.Text += " ";
                textBox.CaretIndex = 7;
                RaiseKeyEvent(textBox, Key.Delete, KeyModifiers.Control);
                Assert.Equal("Fit Sec", textBox.Text);
            }
        }

        [Fact]
        public void Setting_SelectionStart_To_SelectionEnd_Sets_CaretPosition_To_SelectionStart()
        {
            using (UnitTestApplication.Start(Services))
            {
                var textBox = new TextBox
                {
                    Text = "0123456789"
                };

                textBox.SelectionStart = 2;
                textBox.SelectionEnd = 2;

                Assert.Equal(2, textBox.CaretIndex);
            }
        }

        [Fact]
        public void Setting_Text_Updates_CaretPosition()
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Text = "Initial Text",
                    CaretIndex = 11
                };

                var invoked = false;

                target.GetObservable(TextBox.TextProperty).Skip(1).Subscribe(_ =>
                {
                    // Caret index should be set before Text changed notification, as we don't want
                    // to notify with an invalid CaretIndex.
                    Assert.Equal(7, target.CaretIndex);
                    invoked = true;
                });

                target.Text = "Changed";

                Assert.True(invoked);
            }
        }

        [Fact]
        public void Press_Enter_Does_Not_Accept_Return()
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    AcceptsReturn = false,
                    Text = "1234"
                };

                target.ApplyTemplate();

                RaiseKeyEvent(target, Key.Enter, 0);

                Assert.Equal("1234", target.Text);
            }
        }

        [Fact]
        public void Press_Enter_Add_Default_Newline()
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    AcceptsReturn = true
                };

                target.ApplyTemplate();

                RaiseKeyEvent(target, Key.Enter, 0);

                Assert.Equal(Environment.NewLine, target.Text);
            }
        }

        [Fact]
        public void Press_Enter_Add_Custom_Newline()
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    AcceptsReturn = true,
                    NewLine = "Test"
                };

                target.ApplyTemplate();

                RaiseKeyEvent(target, Key.Enter, 0);

                Assert.Equal("Test", target.Text);
            }
        }

        [Theory]
        [InlineData(new object[] { false, TextWrapping.NoWrap, ScrollBarVisibility.Hidden })]
        [InlineData(new object[] { false, TextWrapping.Wrap, ScrollBarVisibility.Disabled })]
        [InlineData(new object[] { true, TextWrapping.NoWrap, ScrollBarVisibility.Auto })]
        [InlineData(new object[] { true, TextWrapping.Wrap, ScrollBarVisibility.Disabled })]
        public void Has_Correct_Horizontal_ScrollBar_Visibility(
            bool acceptsReturn,
            TextWrapping wrapping,
            ScrollBarVisibility expected)
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    AcceptsReturn = acceptsReturn,
                    TextWrapping = wrapping,
                };

                Assert.Equal(expected, ScrollViewer.GetHorizontalScrollBarVisibility(target));
            }
        }

        [Fact]
        public void SelectionEnd_Doesnt_Cause_Exception()
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "0123456789"
                };

                target.ApplyTemplate();

                target.SelectionStart = 0;
                target.SelectionEnd = 9;

                target.Text = "123";

                RaiseTextEvent(target, "456");

                Assert.True(true);
            }
        }

        [Fact]
        public void SelectionStart_Doesnt_Cause_Exception()
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "0123456789"
                };

                target.ApplyTemplate();

                target.SelectionStart = 8;
                target.SelectionEnd = 9;

                target.Text = "123";

                RaiseTextEvent(target, "456");

                Assert.True(true);
            }
        }

        [Fact]
        public void SelectionStartEnd_Are_Valid_AterTextChange()
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "0123456789"
                };

                target.SelectionStart = 8;
                target.SelectionEnd = 9;

                target.Text = "123";

                Assert.True(target.SelectionStart <= "123".Length);
                Assert.True(target.SelectionEnd <= "123".Length);
            }
        }

        [Fact]
        public void SelectedText_Changes_OnSelectionChange()
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "0123456789"
                };

                target.ApplyTemplate();

                Assert.True(target.SelectedText == "");

                target.SelectionStart = 2;
                target.SelectionEnd = 4;

                Assert.True(target.SelectedText == "23");
            }
        }

        [Fact]
        public void SelectedText_EditsText()
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "0123"
                };

                target.ApplyTemplate();

                target.SelectedText = "AA";
                Assert.True(target.Text == "AA0123");

                target.SelectionStart = 1;
                target.SelectionEnd = 3;
                target.SelectedText = "BB";

                Assert.True(target.Text == "ABB123");
            }
        }

        [Fact]
        public void SelectedText_CanClearText()
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "0123"
                };
                target.SelectionStart = 1;
                target.SelectionEnd = 3;
                target.SelectedText = "";

                Assert.True(target.Text == "03");
            }
        }

        [Fact]
        public void SelectedText_NullClearsText()
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "0123"
                };
                target.SelectionStart = 1;
                target.SelectionEnd = 3;
                target.SelectedText = null;

                Assert.True(target.Text == "03");
            }
        }

        [Fact]
        public void CoerceCaretIndex_Doesnt_Cause_Exception_with_malformed_line_ending()
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "0123456789\r"
                };
                target.CaretIndex = 11;

                Assert.True(true);
            }
        }

        [Theory]
        [InlineData(Key.Up)]
        [InlineData(Key.Down)]
        [InlineData(Key.Home)]
        [InlineData(Key.End)]
        public void Textbox_doesnt_crash_when_Receives_input_and_template_not_applied(Key key)
        {
            using (UnitTestApplication.Start(FocusServices))
            {
                var target1 = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "1234",
                };

                var root = new TestRoot { Child = target1 };

                target1.Focus();
                Assert.True(target1.IsFocused);

                RaiseKeyEvent(target1, key, KeyModifiers.None);
            }
        }

        [Fact]
        public void TextBox_GotFocus_And_LostFocus_Work_Properly()
        {
            using (UnitTestApplication.Start(FocusServices))
            {
                var target1 = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "1234"
                };
                var target2 = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "5678"
                };
                var sp = new StackPanel();
                sp.Children.Add(target1);
                sp.Children.Add(target2);

                target1.ApplyTemplate();
                target2.ApplyTemplate();

                var root = new TestRoot { Child = sp };

                var gfcount = 0;
                var lfcount = 0;

                target1.GotFocus += (s, e) => gfcount++;
                target2.LostFocus += (s, e) => lfcount++;

                target2.Focus();
                Assert.False(target1.IsFocused);
                Assert.True(target2.IsFocused);

                target1.Focus();
                Assert.False(target2.IsFocused);
                Assert.True(target1.IsFocused);

                Assert.Equal(1, gfcount);
                Assert.Equal(1, lfcount);
            }
        }

        [Fact]
        public void TextBox_CaretIndex_Persists_When_Focus_Lost()
        {
            using (UnitTestApplication.Start(FocusServices.With(assetLoader: new StandardAssetLoader())))
            {
                var target1 = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "1234"
                };
                var target2 = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "5678"
                };
                var sp = new StackPanel();
                sp.Children.Add(target1);
                sp.Children.Add(target2);

                target1.ApplyTemplate();
                target2.ApplyTemplate();

                var root = new TestRoot { Child = sp };

                target2.Focus();
                target2.CaretIndex = 2;
                Assert.False(target1.IsFocused);
                Assert.True(target2.IsFocused);

                target1.Focus();

                Assert.Equal(2, target2.CaretIndex);
            }
        }

        [Fact]
        public void TextBox_Reveal_Password_Reset_When_Lost_Focus()
        {
            using (UnitTestApplication.Start(FocusServices))
            {
                var target1 = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "1234",
                    PasswordChar = '*'
                };
                var target2 = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "5678"
                };
                var sp = new StackPanel();
                sp.Children.Add(target1);
                sp.Children.Add(target2);

                target1.ApplyTemplate();
                target2.ApplyTemplate();

                var root = new TestRoot { Child = sp };

                target1.Focus();
                target1.RevealPassword = true;

                target2.Focus();

                Assert.False(target1.RevealPassword);
            }
        }

        [Fact]
        public void Setting_Bound_Text_To_Null_Works()
        {
            using (UnitTestApplication.Start(Services))
            {
                var source = new Class1 { Bar = "bar" };
                var target = new TextBox { Template = CreateTemplate(), DataContext = source };

                target.ApplyTemplate();

                target.Bind(TextBox.TextProperty, new Binding("Bar"));

                Assert.Equal("bar", target.Text);
                source.Bar = null;
                Assert.Null(target.Text);
            }
        }

        [Theory]
        [InlineData("abc", "d", 3, 0, 0, false, "abc")]
        [InlineData("abc", "dd", 4, 3, 3, false, "abcd")]
        [InlineData("abc", "ddd", 3, 0, 2, true, "ddc")]
        [InlineData("abc", "dddd", 4, 1, 3, true, "addd")]
        [InlineData("abc", "ddddd", 5, 3, 3, true, "abcdd")]
        public async Task MaxLength_Works_Properly(
            string initalText,
            string textInput,
            int maxLength,
            int selectionStart,
            int selectionEnd,
            bool fromClipboard,
            string expected)
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = initalText,
                    MaxLength = maxLength,
                    SelectionStart = selectionStart,
                    SelectionEnd = selectionEnd
                };

                var impl = CreateMockTopLevelImpl();
                var topLevel = new TestTopLevel(impl.Object)
                {
                    Template = CreateTopLevelTemplate()
                };
                topLevel.Content = target;
                topLevel.ApplyTemplate();
                topLevel.LayoutManager.ExecuteInitialLayoutPass();

                target.Measure(Size.Infinity);

                if (fromClipboard)
                {
                    await topLevel.Clipboard!.SetTextAsync(textInput);

                    RaiseKeyEvent(target, Key.V, KeyModifiers.Control);
                    await topLevel.Clipboard!.ClearAsync();
                }
                else
                {
                    RaiseTextEvent(target, textInput);
                }

                Assert.Equal(expected, target.Text);
            }
        }

        [Theory]
        [InlineData(Key.X, KeyModifiers.Control)]
        [InlineData(Key.Back, KeyModifiers.None)]
        [InlineData(Key.Delete, KeyModifiers.None)]
        [InlineData(Key.Tab, KeyModifiers.None)]
        [InlineData(Key.Enter, KeyModifiers.None)]
        public void Keys_Allow_Undo(Key key, KeyModifiers modifiers)
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "0123",
                    AcceptsReturn = true,
                    AcceptsTab = true
                };

                var impl = CreateMockTopLevelImpl();
                var topLevel = new TestTopLevel(impl.Object)
                {
                    Template = CreateTopLevelTemplate()
                };
                topLevel.Content = target;
                topLevel.ApplyTemplate();
                topLevel.LayoutManager.ExecuteInitialLayoutPass();

                target.ApplyTemplate();
                target.SelectionStart = 1;
                target.SelectionEnd = 3;

                RaiseKeyEvent(target, key, modifiers);
                RaiseKeyEvent(target, Key.Z, KeyModifiers.Control); // undo
                Assert.True(target.Text == "0123");
            }
        }

        [Fact]
        public void Setting_SelectedText_Should_Fire_Single_Text_Changed_Notification()
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "0123",
                    AcceptsReturn = true,
                    AcceptsTab = true,
                    SelectionStart = 1,
                    SelectionEnd = 3,
                };

                var values = new List<string?>();
                target.GetObservable(TextBox.TextProperty).Subscribe(x => values.Add(x));

                target.SelectedText = "A";

                Assert.Equal(new[] { "0123", "0A3" }, values);
            }
        }

        [Fact]
        public void Entering_Text_With_SelectedText_Should_Fire_Single_Text_Changed_Notification()
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "0123",
                    AcceptsReturn = true,
                    AcceptsTab = true,
                    SelectionStart = 1,
                    SelectionEnd = 3,
                };

                var values = new List<string?>();
                target.GetObservable(TextBox.TextProperty).Subscribe(x => values.Add(x));

                RaiseTextEvent(target, "A");

                Assert.Equal(new[] { "0123", "0A3" }, values);
            }
        }

        [Fact]
        public void Insert_Multiline_Text_Should_Accept_Extra_Lines_When_AcceptsReturn_Is_True()
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    AcceptsReturn = true
                };

                RaiseTextEvent(target, $"123 {Environment.NewLine}456");

                Assert.Equal($"123 {Environment.NewLine}456", target.Text);
            }
        }

        [Fact]
        public void Insert_Multiline_Text_Should_Discard_Extra_Lines_When_AcceptsReturn_Is_False()
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    AcceptsReturn = false
                };

                RaiseTextEvent(target, $"123 {"\r"}456");

                Assert.Equal("123 ", target.Text);

                target.Text = "";

                RaiseTextEvent(target, $"123 {"\r\n"}456");

                Assert.Equal("123 ", target.Text);
            }
        }

        [Fact]
        public async Task Should_Fullfill_MaxLines_Contraint()
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "ABC",
                    MaxLines = 1,
                    AcceptsReturn = true
                };

                var impl = CreateMockTopLevelImpl();
                var topLevel = new TestTopLevel(impl.Object)
                {
                    Template = CreateTopLevelTemplate()
                };
                topLevel.Content = target;
                topLevel.ApplyTemplate();
                topLevel.LayoutManager.ExecuteInitialLayoutPass();

                target.ApplyTemplate();
                target.Measure(Size.Infinity);

                var initialHeight = target.DesiredSize.Height;

                await topLevel.Clipboard!.SetTextAsync(Environment.NewLine);

                RaiseKeyEvent(target, Key.V, KeyModifiers.Control);
                await topLevel.Clipboard!.ClearAsync();

                RaiseTextEvent(target, Environment.NewLine);

                target.InvalidateMeasure();
                target.Measure(Size.Infinity);

                Assert.Equal(initialHeight, target.DesiredSize.Height);
            }
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void MaxLines_Sets_ScrollViewer_MaxHeight(int maxLines)
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    MaxLines = maxLines,

                    // Define explicit whole number line height for predictable calculations
                    LineHeight = 20
                };

                var impl = CreateMockTopLevelImpl();
                var topLevel = new TestTopLevel(impl.Object)
                {
                    Template = CreateTopLevelTemplate(),
                    Content = target
                };
                topLevel.ApplyTemplate();
                topLevel.LayoutManager.ExecuteInitialLayoutPass();

                var textPresenter = target.FindDescendantOfType<TextPresenter>();
                Assert.NotNull(textPresenter);
                Assert.Equal("PART_TextPresenter", textPresenter.Name);
                Assert.Equal(new Thickness(0), textPresenter.Margin); // Test assumes no margin on TextPresenter

                var scrollViewer = target.FindDescendantOfType<ScrollViewer>();
                Assert.NotNull(scrollViewer);
                Assert.Equal("PART_ScrollViewer", scrollViewer.Name);
                Assert.Equal(maxLines * target.LineHeight, scrollViewer.MaxHeight);
            }
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void MaxLines_Sets_ScrollViewer_MaxHeight_With_TextPresenter_Margin(int maxLines)
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    MaxLines = maxLines,

                    // Define explicit whole number line height for predictable calculations
                    LineHeight = 20
                };

                var impl = CreateMockTopLevelImpl();
                var topLevel = new TestTopLevel(impl.Object)
                {
                    Template = CreateTopLevelTemplate(),
                    Content = target
                };
                topLevel.ApplyTemplate();
                topLevel.LayoutManager.ExecuteInitialLayoutPass();

                var textPresenter = target.FindDescendantOfType<TextPresenter>();
                Assert.NotNull(textPresenter);
                Assert.Equal("PART_TextPresenter", textPresenter.Name);
                var textPresenterMargin = new Thickness(horizontal: 0, vertical: 3);
                textPresenter.Margin = textPresenterMargin;

                target.InvalidateMeasure();
                target.Measure(Size.Infinity);

                var scrollViewer = target.FindDescendantOfType<ScrollViewer>();
                Assert.NotNull(scrollViewer);
                Assert.Equal("PART_ScrollViewer", scrollViewer.Name);
                Assert.Equal((maxLines * target.LineHeight) + textPresenterMargin.Top + textPresenterMargin.Bottom, scrollViewer.MaxHeight);
            }
        }

        [Fact]
        public void Should_Fullfill_MinLines_Contraint()
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "ABC \n DEF \n GHI",
                    MinLines = 3,
                    AcceptsReturn = true
                };

                var impl = CreateMockTopLevelImpl();
                var topLevel = new TestTopLevel(impl.Object)
                {
                    Template = CreateTopLevelTemplate()
                };
                topLevel.Content = target;
                topLevel.ApplyTemplate();
                topLevel.LayoutManager.ExecuteInitialLayoutPass();

                target.ApplyTemplate();
                target.Measure(Size.Infinity);

                var initialHeight = target.DesiredSize.Height;

                target.Text = "";

                target.InvalidateMeasure();
                target.Measure(Size.Infinity);

                Assert.Equal(initialHeight, target.DesiredSize.Height);
            }
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void MinLines_Sets_ScrollViewer_MinHeight(int minLines)
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    MinLines = minLines,

                    // Define explicit whole number line height for predictable calculations
                    LineHeight = 20
                };

                var impl = CreateMockTopLevelImpl();
                var topLevel = new TestTopLevel(impl.Object)
                {
                    Template = CreateTopLevelTemplate(),
                    Content = target
                };
                topLevel.ApplyTemplate();
                topLevel.LayoutManager.ExecuteInitialLayoutPass();

                var textPresenter = target.FindDescendantOfType<TextPresenter>();
                Assert.NotNull(textPresenter);
                Assert.Equal("PART_TextPresenter", textPresenter.Name);
                Assert.Equal(new Thickness(0), textPresenter.Margin); // Test assumes no margin on TextPresenter

                var scrollViewer = target.FindDescendantOfType<ScrollViewer>();
                Assert.NotNull(scrollViewer);
                Assert.Equal("PART_ScrollViewer", scrollViewer.Name);
                Assert.Equal(minLines * target.LineHeight, scrollViewer.MinHeight);
            }
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void MinLines_Sets_ScrollViewer_MinHeight_With_TextPresenter_Margin(int minLines)
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    MinLines = minLines,

                    // Define explicit whole number line height for predictable calculations
                    LineHeight = 20
                };

                var impl = CreateMockTopLevelImpl();
                var topLevel = new TestTopLevel(impl.Object)
                {
                    Template = CreateTopLevelTemplate(),
                    Content = target
                };
                topLevel.ApplyTemplate();
                topLevel.LayoutManager.ExecuteInitialLayoutPass();

                var textPresenter = target.FindDescendantOfType<TextPresenter>();
                Assert.NotNull(textPresenter);
                Assert.Equal("PART_TextPresenter", textPresenter.Name);
                var textPresenterMargin = new Thickness(horizontal: 0, vertical: 3);
                textPresenter.Margin = textPresenterMargin;

                target.InvalidateMeasure();
                target.Measure(Size.Infinity);

                var scrollViewer = target.FindDescendantOfType<ScrollViewer>();
                Assert.NotNull(scrollViewer);
                Assert.Equal("PART_ScrollViewer", scrollViewer.Name);
                Assert.Equal((minLines * target.LineHeight) + textPresenterMargin.Top + textPresenterMargin.Bottom, scrollViewer.MinHeight);
            }
        }

        [Theory]
        [InlineData(null, 1)]
        [InlineData("", 1)]
        [InlineData("Hello", 1)]
        [InlineData("Hello\r\nWorld", 2)]
        public void LineCount_Is_Correct(string? text, int lineCount)
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = text,
                    AcceptsReturn = true
                };

                var impl = CreateMockTopLevelImpl();
                var topLevel = new TestTopLevel(impl.Object)
                {
                    Template = CreateTopLevelTemplate()
                };
                topLevel.Content = target;
                topLevel.ApplyTemplate();
                topLevel.LayoutManager.ExecuteInitialLayoutPass();

                target.ApplyTemplate();
                target.Measure(Size.Infinity);

                Assert.Equal(lineCount, target.GetLineCount());
            }
        }

        [Fact]
        public void Unmeasured_TextBox_Has_Negative_LineCount()
        {
            var b = new TextBox();
            Assert.Equal(-1, b.GetLineCount());
        }

        [Fact]
        public void LineCount_Is_Correct_After_Text_Change()
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "Hello",
                    AcceptsReturn = true
                };

                var impl = CreateMockTopLevelImpl();
                var topLevel = new TestTopLevel(impl.Object)
                {
                    Template = CreateTopLevelTemplate()
                };
                topLevel.Content = target;
                topLevel.ApplyTemplate();
                topLevel.LayoutManager.ExecuteInitialLayoutPass();

                target.ApplyTemplate();
                target.Measure(Size.Infinity);

                Assert.Equal(1, target.GetLineCount());

                target.Text = "Hello\r\nWorld";

                Assert.Equal(2, target.GetLineCount());
            }
        }

        [Fact]
        public void Visible_LineCount_DoesNot_Affect_LineCount()
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "Hello\r\nWorld\r\nHello\r\nAvalonia",
                    AcceptsReturn = true,
                    MaxLines = 2,
                };

                var impl = CreateMockTopLevelImpl();
                var topLevel = new TestTopLevel(impl.Object)
                {
                    Template = CreateTopLevelTemplate()
                };
                topLevel.Content = target;
                topLevel.ApplyTemplate();
                topLevel.LayoutManager.ExecuteInitialLayoutPass();

                target.ApplyTemplate();
                target.Measure(Size.Infinity);

                Assert.Equal(4, target.GetLineCount());
            }
        }

        [Fact]
        public void CanUndo_CanRedo_Is_False_When_Initialized()
        {
            using (UnitTestApplication.Start(Services))
            {
                var tb = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "New Text"
                };

                tb.Measure(Size.Infinity);

                Assert.False(tb.CanUndo);
                Assert.False(tb.CanRedo);
            }
        }

        [Fact]
        public void CanUndo_CanRedo_and_Programmatic_Undo_Redo_Works()
        {
            using (UnitTestApplication.Start(Services))
            {
                var tb = new TextBox
                {
                    Template = CreateTemplate(),
                };

                tb.Measure(Size.Infinity);

                // See GH #6024 for a bit more insight on when Undo/Redo snapshots are taken:
                // - Every 'Space', but only when space is handled in OnKeyDown - Spaces in TextInput event won't work
                // - Every 7 chars in a long word
                RaiseTextEvent(tb, "ABC");
                RaiseKeyEvent(tb, Key.Space, KeyModifiers.None);
                RaiseTextEvent(tb, "DEF");
                RaiseKeyEvent(tb, Key.Space, KeyModifiers.None);
                RaiseTextEvent(tb, "123");

                // NOTE: the spaces won't actually add spaces b/c they're sent only as key events and not Text events
                //       so our final text is without spaces
                Assert.Equal("ABCDEF123", tb.Text);

                Assert.True(tb.CanUndo);

                tb.Undo();

                // Undo will take us back one step
                Assert.Equal("ABCDEF", tb.Text);

                Assert.True(tb.CanRedo);

                tb.Redo();

                // Redo should restore us
                Assert.Equal("ABCDEF123", tb.Text);
            }
        }

        [Fact]
        public void Binding_Source_Change_Clears_Undo_History()
        {
            using (UnitTestApplication.Start(Services))
            {
                var source = new Class1 { Bar = "initial" };
                var textBox = new TextBox
                {
                    Template = CreateTemplate(),
                    DataContext = source,
                };

                textBox.Bind(TextBox.TextProperty, new Binding(nameof(Class1.Bar))
                {
                    Mode = BindingMode.TwoWay,
                });
                textBox.Measure(Size.Infinity);
                textBox.CaretIndex = textBox.Text!.Length;

                RaiseTextEvent(textBox, " edit");
                RaiseKeyEvent(textBox, Key.Space, KeyModifiers.None);
                RaiseTextEvent(textBox, " more");

                Assert.Equal("initial edit more", source.Bar);
                Assert.True(textBox.CanUndo);

                source.Bar = "replacement";

                Assert.Equal("replacement", textBox.Text);
                Assert.False(textBox.CanUndo);
                Assert.False(textBox.CanRedo);
            }
        }

        [Fact]
        public void TwoWay_Binding_Source_Echo_Does_Not_Clear_Undo_History()
        {
            using (UnitTestApplication.Start(Services))
            {
                var source = new Class1 { Bar = "initial" };
                var textBox = new TextBox
                {
                    Template = CreateTemplate(),
                    DataContext = source,
                };

                textBox.Bind(TextBox.TextProperty, new Binding(nameof(Class1.Bar))
                {
                    Mode = BindingMode.TwoWay,
                });
                textBox.Measure(Size.Infinity);
                textBox.CaretIndex = textBox.Text!.Length;

                RaiseTextEvent(textBox, " edit");
                RaiseKeyEvent(textBox, Key.Space, KeyModifiers.None);
                RaiseTextEvent(textBox, " more");

                Assert.Equal("initial edit more", source.Bar);
                Assert.True(textBox.CanUndo);

                textBox.Undo();

                Assert.Equal("initial edit", textBox.Text);
                Assert.Equal("initial edit", source.Bar);
            }
        }

        [Fact]
        public void Delayed_TwoWay_Binding_Source_Echo_Should_Not_Clear_Undo_History()
        {
            using (UnitTestApplication.Start(Services))
            {
                var source = new Class1 { Bar = "initial" };
                var textBox = new TextBox
                {
                    Template = CreateTemplate(),
                    DataContext = source,
                };

                textBox.Bind(TextBox.TextProperty, new Binding(nameof(Class1.Bar))
                {
                    Mode = BindingMode.TwoWay,
                    Delay = 300,
                });
                textBox.Measure(Size.Infinity);
                textBox.CaretIndex = textBox.Text!.Length;

                RaiseTextEvent(textBox, " edit");
                RaiseKeyEvent(textBox, Key.Space, KeyModifiers.None);
                RaiseTextEvent(textBox, " more");

                Assert.Equal("initial", source.Bar);
                Assert.True(textBox.CanUndo);

                var timer = Assert.Single(Dispatcher.SnapshotTimersForUnitTests());
                timer.ForceFire();

                Assert.Equal("initial edit more", source.Bar);
                Assert.True(textBox.CanUndo);

                textBox.Undo();

                Assert.Equal("initial edit", textBox.Text);
            }
        }

        [Fact]
        public void Setting_UndoLimit_Clears_Undo_Redo()
        {
            using (UnitTestApplication.Start(Services))
            {
                var tb = new TextBox
                {
                    Template = CreateTemplate(),
                };

                tb.Measure(Size.Infinity);

                // This is all the same as the above test (CanUndo_CanRedo_and_Programmatic_Undo_Redo_Works)
                // We do this to get the undo/redo stacks in a state where both are active
                RaiseTextEvent(tb, "ABC");
                RaiseKeyEvent(tb, Key.Space, KeyModifiers.None);
                RaiseTextEvent(tb, "DEF");
                RaiseKeyEvent(tb, Key.Space, KeyModifiers.None);
                RaiseTextEvent(tb, "123");

                Assert.Equal("ABCDEF123", tb.Text);
                Assert.True(tb.CanUndo);
                tb.Undo();
                // Undo will take us back one step
                Assert.Equal("ABCDEF", tb.Text);
                Assert.True(tb.CanRedo);
                tb.Redo();
                // Redo should restore us
                Assert.Equal("ABCDEF123", tb.Text);

                // Change the undo limit, this should clear both stacks setting CanUndo and CanRedo to false
                tb.UndoLimit = 1;

                Assert.False(tb.CanUndo);
                Assert.False(tb.CanRedo);
            }
        }

        [Fact]
        public void Setting_IsUndoEnabled_To_False_Clears_Undo_Redo()
        {
            using (UnitTestApplication.Start(Services))
            {
                var tb = new TextBox
                {
                    Template = CreateTemplate(),
                };

                tb.Measure(Size.Infinity);

                // This is all the same as the above test (CanUndo_CanRedo_and_Programmatic_Undo_Redo_Works)
                // We do this to get the undo/redo stacks in a state where both are active
                RaiseTextEvent(tb, "ABC");
                RaiseKeyEvent(tb, Key.Space, KeyModifiers.None);
                RaiseTextEvent(tb, "DEF");
                RaiseKeyEvent(tb, Key.Space, KeyModifiers.None);
                RaiseTextEvent(tb, "123");

                Assert.Equal("ABCDEF123", tb.Text);
                Assert.True(tb.CanUndo);
                tb.Undo();
                // Undo will take us back one step
                Assert.Equal("ABCDEF", tb.Text);
                Assert.True(tb.CanRedo);
                tb.Redo();
                // Redo should restore us
                Assert.Equal("ABCDEF123", tb.Text);

                // Disable Undo/Redo, this should clear both stacks setting CanUndo and CanRedo to false
                tb.IsUndoEnabled = false;

                Assert.False(tb.CanUndo);
                Assert.False(tb.CanRedo);
            }
        }

        [Fact]
        public void Empty_TextBox_Initializes_Clipboard_Command_States()
        {
            using (UnitTestApplication.Start(Services))
            {
                var tb = new TextBox();

                Assert.False(tb.CanCopy);
                Assert.False(tb.CanCut);
                Assert.True(tb.CanPaste);
            }
        }

        public static TheoryData<Type> ExpectedClipboardExceptions =>
        [
            typeof(TimeoutException),
            typeof(OperationCanceledException),
            typeof(UnauthorizedAccessException),
            typeof(COMException)
        ];

        [Theory]
        [MemberData(nameof(ExpectedClipboardExceptions))]
        public void Cut_Does_Not_Delete_Selection_When_Clipboard_Fails(Type exceptionType)
        {
            using var app = UnitTestApplication.Start(Services);

            var clipboardImpl = new ThrowingClipboardImplStub(exceptionType);
            var target = CreateTextBoxInTopLevel(clipboardImpl);
            var messages = new List<string>();

            using (TestLogSink.Start((_, _, _, messageTemplate, _) => messages.Add(messageTemplate)))
            {
                var unhandled = RunAndCaptureUnhandledException(target.Cut);

                Assert.Null(unhandled);
            }

            Assert.Equal(1, clipboardImpl.SetDataCount);
            Assert.Equal("abcd", target.Text);
            Assert.Equal(1, target.SelectionStart);
            Assert.Equal(3, target.SelectionEnd);
            Assert.Equal(["Failed to write text to clipboard: {Error}"], messages);
        }

        [Fact]
        public void Cut_Deletes_Selection_When_Clipboard_Succeeds()
        {
            using var app = UnitTestApplication.Start(Services);

            var target = CreateTextBoxInTopLevel(clipboardImpl: null);

            var unhandled = RunAndCaptureUnhandledException(target.Cut);

            Assert.Null(unhandled);
            Assert.Equal("ad", target.Text);
        }

        [Theory]
        [MemberData(nameof(ExpectedClipboardExceptions))]
        public void Copy_Does_Not_Throw_When_Clipboard_Fails(Type exceptionType)
        {
            using var app = UnitTestApplication.Start(Services);

            var clipboardImpl = new ThrowingClipboardImplStub(exceptionType);
            var target = CreateTextBoxInTopLevel(clipboardImpl);
            var messages = new List<string>();

            using (TestLogSink.Start((_, _, _, messageTemplate, _) => messages.Add(messageTemplate)))
            {
                var unhandled = RunAndCaptureUnhandledException(target.Copy);

                Assert.Null(unhandled);
            }

            Assert.Equal(1, clipboardImpl.SetDataCount);
            Assert.Equal("abcd", target.Text);
            Assert.Equal(["Failed to write text to clipboard: {Error}"], messages);
        }

        [Theory]
        [MemberData(nameof(ExpectedClipboardExceptions))]
        public void Paste_Does_Not_Change_Text_When_Clipboard_Fails(Type exceptionType)
        {
            using var app = UnitTestApplication.Start(Services);

            var clipboardImpl = new ThrowingClipboardImplStub(exceptionType);
            var target = CreateTextBoxInTopLevel(clipboardImpl);
            var messages = new List<string>();

            using (TestLogSink.Start((_, _, _, messageTemplate, _) => messages.Add(messageTemplate)))
            {
                var unhandled = RunAndCaptureUnhandledException(target.Paste);

                Assert.Null(unhandled);
            }

            Assert.Equal(1, clipboardImpl.TryGetDataCount);
            Assert.Equal("abcd", target.Text);
            Assert.False(target.CanUndo);
            Assert.Equal(["Failed to read text from clipboard: {Error}"], messages);
        }

        [Fact]
        public void Clipboard_Operations_Do_Not_Swallow_Unexpected_Exceptions()
        {
            using var app = UnitTestApplication.Start(Services);

            var target = CreateTextBoxInTopLevel(new ThrowingClipboardImplStub(typeof(InvalidOperationException)));

            Assert.IsType<InvalidOperationException>(RunAndCaptureUnhandledException(target.Cut));
            Assert.IsType<InvalidOperationException>(RunAndCaptureUnhandledException(target.Copy));
            Assert.IsType<InvalidOperationException>(RunAndCaptureUnhandledException(target.Paste));
        }

        [Fact]
        public void Command_States_Update_When_ReadOnly_And_PasswordChar_Change()
        {
            using (UnitTestApplication.Start(Services))
            {
                var tb = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "1234",
                    SelectionStart = 1,
                    SelectionEnd = 3,
                };

                tb.Measure(Size.Infinity);

                Assert.True(tb.CanCopy);
                Assert.True(tb.CanCut);
                Assert.True(tb.CanPaste);

                tb.IsReadOnly = true;

                Assert.True(tb.CanCopy);
                Assert.False(tb.CanCut);
                Assert.False(tb.CanPaste);

                tb.PasswordChar = '*';

                Assert.False(tb.CanCopy);
                Assert.False(tb.CanCut);
                Assert.False(tb.CanPaste);

                tb.IsReadOnly = false;

                Assert.False(tb.CanCopy);
                Assert.False(tb.CanCut);
                Assert.True(tb.CanPaste);

                tb.PasswordChar = default;

                Assert.True(tb.CanCopy);
                Assert.True(tb.CanCut);
                Assert.True(tb.CanPaste);
            }
        }

        [Fact]
        public void Command_States_Update_When_RevealPassword_Changes()
        {
            using (UnitTestApplication.Start(Services))
            {
                var tb = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "1234",
                    PasswordChar = '*',
                    SelectionStart = 1,
                    SelectionEnd = 3,
                };

                tb.Measure(Size.Infinity);

                Assert.False(tb.CanCopy);
                Assert.False(tb.CanCut);
                Assert.True(tb.CanPaste);

                tb.RevealPassword = true;

                Assert.True(tb.CanCopy);
                Assert.True(tb.CanCut);
                Assert.True(tb.CanPaste);

                tb.RevealPassword = false;

                Assert.False(tb.CanCopy);
                Assert.False(tb.CanCut);
                Assert.True(tb.CanPaste);
            }
        }

        [Fact]
        public void ReadOnly_Editing_Hotkeys_Do_Not_Modify_Text_Or_Undo_State()
        {
            using (UnitTestApplication.Start(Services))
            {
                var tb = new TextBox
                {
                    Template = CreateTemplate(),
                    AcceptsReturn = true,
                    AcceptsTab = true,
                };

                tb.Measure(Size.Infinity);

                RaiseTextEvent(tb, "ABC");
                RaiseKeyEvent(tb, Key.Space, KeyModifiers.None);
                RaiseTextEvent(tb, "DEF");

                Assert.Equal("ABCDEF", tb.Text);

                tb.Undo();

                Assert.Equal("ABC", tb.Text);
                Assert.True(tb.CanUndo);
                Assert.True(tb.CanRedo);

                tb.IsReadOnly = true;
                tb.CaretIndex = tb.Text!.Length;
                tb.SelectionStart = 0;
                tb.SelectionEnd = tb.Text.Length;

                var originalText = tb.Text;
                var originalCaretIndex = tb.CaretIndex;
                var originalSelectionStart = tb.SelectionStart;
                var originalSelectionEnd = tb.SelectionEnd;
                var originalCanUndo = tb.CanUndo;
                var originalCanRedo = tb.CanRedo;

                var cutRaised = 0;
                var pasteRaised = 0;
                tb.CuttingToClipboard += (_, _) => cutRaised++;
                tb.PastingFromClipboard += (_, _) => pasteRaised++;

                AssertReadOnlyHotkeyLeavesStateUntouched(tb, Application.Current!.PlatformSettings!.HotkeyConfiguration.Cut, handled: true);
                AssertReadOnlyHotkeyLeavesStateUntouched(tb, Application.Current.PlatformSettings.HotkeyConfiguration.Paste, handled: true);
                AssertReadOnlyHotkeyLeavesStateUntouched(tb, Application.Current.PlatformSettings.HotkeyConfiguration.Undo, handled: true);
                AssertReadOnlyHotkeyLeavesStateUntouched(tb, Application.Current.PlatformSettings.HotkeyConfiguration.Redo, handled: true);
                AssertReadOnlyHotkeyLeavesStateUntouched(tb, Key.Back, KeyModifiers.None, handled: true);
                AssertReadOnlyHotkeyLeavesStateUntouched(tb, Key.Back, KeyModifiers.Control, handled: true);
                AssertReadOnlyHotkeyLeavesStateUntouched(tb, Key.Delete, KeyModifiers.None, handled: true);
                AssertReadOnlyHotkeyLeavesStateUntouched(tb, Key.Delete, KeyModifiers.Control, handled: true);
                AssertReadOnlyHotkeyLeavesStateUntouched(tb, Key.Enter, KeyModifiers.None, handled: true);
                AssertReadOnlyHotkeyLeavesStateUntouched(tb, Key.Tab, KeyModifiers.None, handled: true);
                AssertReadOnlyHotkeyLeavesStateUntouched(tb, Key.Space, KeyModifiers.None, handled: false);

                Assert.Equal(originalText, tb.Text);
                Assert.Equal(originalCaretIndex, tb.CaretIndex);
                Assert.Equal(originalSelectionStart, tb.SelectionStart);
                Assert.Equal(originalSelectionEnd, tb.SelectionEnd);
                Assert.Equal(originalCanUndo, tb.CanUndo);
                Assert.Equal(originalCanRedo, tb.CanRedo);
                Assert.Equal(0, cutRaised);
                Assert.Equal(0, pasteRaised);
            }
        }

        [Fact]
        public void UndoLimit_Count_Is_Respected()
        {
            using (UnitTestApplication.Start(Services))
            {
                var tb = new TextBox
                {
                    Template = CreateTemplate(),
                    UndoLimit = 3 // Something small for this test
                };

                tb.Measure(Size.Infinity);

                // Push 3 undoable actions, we should only be able to recover 2
                RaiseTextEvent(tb, "ABC");
                RaiseKeyEvent(tb, Key.Space, KeyModifiers.None);
                RaiseTextEvent(tb, "DEF");
                RaiseKeyEvent(tb, Key.Space, KeyModifiers.None);
                RaiseTextEvent(tb, "123");

                Assert.Equal("ABCDEF123", tb.Text);

                // Undo will take us back one step
                tb.Undo();
                Assert.Equal("ABCDEF", tb.Text);

                // Undo again
                tb.Undo();
                Assert.Equal("ABC", tb.Text);

                // We now should not be able to undo again
                Assert.False(tb.CanUndo);
            }
        }

        [Fact]
        public void Should_Move_Caret_To_EndOfLine()
        {
            using (UnitTestApplication.Start(Services))
            {
                var tb = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "AB\nAB"
                };

                tb.Measure(Size.Infinity);

                RaiseKeyEvent(tb, Key.End, KeyModifiers.Shift);

                Assert.Equal(2, tb.CaretIndex);
            }
        }

        [Theory]
        [InlineData(2, 4)]
        [InlineData(0, 4)]
        [InlineData(2, 6)]
        [InlineData(0, 6)]
        [InlineData(3, 4)]
        public void When_Selection_From_Left_To_Right_Pressing_Right_Should_Remove_Selection_Moving_Caret_To_End_Of_Previous_Selection(int selectionStart, int selectionEnd)
        {
            using (UnitTestApplication.Start(Services))
            {
                var tb = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "ABCDEF"
                };

                tb.Measure(Size.Infinity);
                tb.CaretIndex = selectionStart;
                tb.SelectionStart = selectionStart;
                tb.SelectionEnd = selectionEnd;

                RaiseKeyEvent(tb, Key.Right, KeyModifiers.None);

                Assert.Equal(selectionEnd, tb.SelectionStart);
                Assert.Equal(selectionEnd, tb.SelectionEnd);
                Assert.Equal(selectionEnd, tb.CaretIndex);
            }
        }

        [Theory]
        [InlineData(2, 4)]
        [InlineData(0, 4)]
        [InlineData(2, 6)]
        [InlineData(0, 6)]
        [InlineData(3, 4)]
        public void When_Selection_From_Left_To_Right_Pressing_Left_Should_Remove_Selection_Moving_Caret_To_Start_Of_Previous_Selection(int selectionStart, int selectionEnd)
        {
            using (UnitTestApplication.Start(Services))
            {
                var tb = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "ABCDEF"
                };

                tb.Measure(Size.Infinity);
                tb.CaretIndex = selectionStart;
                tb.SelectionStart = selectionStart;
                tb.SelectionEnd = selectionEnd;

                RaiseKeyEvent(tb, Key.Left, KeyModifiers.None);

                Assert.Equal(selectionStart, tb.SelectionStart);
                Assert.Equal(selectionStart, tb.SelectionEnd);
                Assert.Equal(selectionStart, tb.CaretIndex);
            }
        }

        [Theory]
        [InlineData(4, 2)]
        [InlineData(4, 0)]
        [InlineData(6, 2)]
        [InlineData(6, 0)]
        [InlineData(4, 3)]
        public void When_Selection_From_Right_To_Left_Pressing_Right_Should_Remove_Selection_Moving_Caret_To_Start_Of_Previous_Selection(int selectionStart, int selectionEnd)
        {
            using (UnitTestApplication.Start(Services))
            {
                var tb = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "ABCDEF"
                };

                tb.Measure(Size.Infinity);
                tb.CaretIndex = selectionStart;
                tb.SelectionStart = selectionStart;
                tb.SelectionEnd = selectionEnd;

                RaiseKeyEvent(tb, Key.Right, KeyModifiers.None);

                Assert.Equal(selectionStart, tb.SelectionStart);
                Assert.Equal(selectionStart, tb.SelectionEnd);
                Assert.Equal(selectionStart, tb.CaretIndex);
            }
        }

        [Theory]
        [InlineData(4, 2)]
        [InlineData(4, 0)]
        [InlineData(6, 2)]
        [InlineData(6, 0)]
        [InlineData(4, 3)]
        public void When_Selection_From_Right_To_Left_Pressing_Left_Should_Remove_Selection_Moving_Caret_To_End_Of_Previous_Selection(int selectionStart, int selectionEnd)
        {
            using (UnitTestApplication.Start(Services))
            {
                var tb = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "ABCDEF"
                };

                tb.Measure(Size.Infinity);
                tb.CaretIndex = selectionStart;
                tb.SelectionStart = selectionStart;
                tb.SelectionEnd = selectionEnd;

                RaiseKeyEvent(tb, Key.Left, KeyModifiers.None);

                Assert.Equal(selectionEnd, tb.SelectionStart);
                Assert.Equal(selectionEnd, tb.SelectionEnd);
                Assert.Equal(selectionEnd, tb.CaretIndex);
            }
        }

        [Theory]
        [InlineData(0)]
        [InlineData(2)]
        [InlineData(4)]
        [InlineData(6)]
        public void When_Select_All_From_Position_Left_Should_Remove_Selection_Moving_Caret_To_Start(int caretIndex)
        {
            using (UnitTestApplication.Start(Services))
            {
                var tb = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "ABCDEF"
                };

                tb.Measure(Size.Infinity);
                tb.CaretIndex = caretIndex;

                RaiseKeyEvent(tb, Key.A, KeyModifiers.Control);
                RaiseKeyEvent(tb, Key.Left, KeyModifiers.None);

                Assert.Equal(0, tb.SelectionStart);
                Assert.Equal(0, tb.SelectionEnd);
                Assert.Equal(0, tb.CaretIndex);
            }
        }

        [Theory]
        [InlineData(0)]
        [InlineData(2)]
        [InlineData(4)]
        [InlineData(6)]
        public void When_Select_All_From_Position_Right_Should_Remove_Selection_Moving_Caret_To_End(int caretIndex)
        {
            using (UnitTestApplication.Start(Services))
            {
                var tb = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "ABCDEF"
                };

                tb.Measure(Size.Infinity);
                tb.CaretIndex = caretIndex;

                RaiseKeyEvent(tb, Key.A, KeyModifiers.Control);
                RaiseKeyEvent(tb, Key.Right, KeyModifiers.None);

                Assert.Equal(tb.Text.Length, tb.SelectionStart);
                Assert.Equal(tb.Text.Length, tb.SelectionEnd);
                Assert.Equal(tb.Text.Length, tb.CaretIndex);
            }
        }

        [Theory]
        [InlineData(2, 4)]
        [InlineData(0, 4)]
        [InlineData(2, 6)]
        [InlineData(0, 6)]
        [InlineData(3, 4)]
        public void When_Selection_From_Left_To_Right_Pressing_Up_Should_Remove_Selection_Moving_Caret_To_Start_Of_Previous_Selection(int selectionStart, int selectionEnd)
        {
            using (UnitTestApplication.Start(Services))
            {
                var tb = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "ABCDEF"
                };

                tb.Measure(Size.Infinity);
                tb.CaretIndex = selectionStart;
                tb.SelectionStart = selectionStart;
                tb.SelectionEnd = selectionEnd;

                RaiseKeyEvent(tb, Key.Up, KeyModifiers.None);

                Assert.Equal(selectionStart, tb.SelectionStart);
                Assert.Equal(selectionStart, tb.SelectionEnd);
                Assert.Equal(selectionStart, tb.CaretIndex);
            }
        }

        [Theory]
        [InlineData(4, 2)]
        [InlineData(4, 0)]
        [InlineData(6, 2)]
        [InlineData(6, 0)]
        [InlineData(4, 3)]
        public void When_Selection_From_Right_To_Left_Pressing_Up_Should_Remove_Selection_Moving_Caret_To_End_Of_Previous_Selection(int selectionStart, int selectionEnd)
        {
            using (UnitTestApplication.Start(Services))
            {
                var tb = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "ABCDEF"
                };

                tb.Measure(Size.Infinity);
                tb.CaretIndex = selectionStart;
                tb.SelectionStart = selectionStart;
                tb.SelectionEnd = selectionEnd;

                RaiseKeyEvent(tb, Key.Up, KeyModifiers.None);

                Assert.Equal(selectionEnd, tb.SelectionStart);
                Assert.Equal(selectionEnd, tb.SelectionEnd);
                Assert.Equal(selectionEnd, tb.CaretIndex);
            }
        }

        [Theory]
        [InlineData(0)]
        [InlineData(2)]
        [InlineData(4)]
        [InlineData(6)]
        public void When_Select_All_From_Position_Up_Should_Remove_Selection_Moving_Caret_To_Start(int caretIndex)
        {
            using (UnitTestApplication.Start(Services))
            {
                var tb = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "ABCDEF"
                };

                tb.Measure(Size.Infinity);
                tb.CaretIndex = caretIndex;

                RaiseKeyEvent(tb, Key.A, KeyModifiers.Control);
                RaiseKeyEvent(tb, Key.Up, KeyModifiers.None);

                Assert.Equal(0, tb.SelectionStart);
                Assert.Equal(0, tb.SelectionEnd);
                Assert.Equal(0, tb.CaretIndex);
            }
        }

        [Theory]
        [InlineData(2, 4)]
        [InlineData(0, 4)]
        [InlineData(2, 6)]
        [InlineData(0, 6)]
        [InlineData(3, 4)]
        public void When_Selection_From_Left_To_Right_Pressing_Down_Should_Remove_Selection_Moving_Caret_To_End_Of_Previous_Selection(int selectionStart, int selectionEnd)
        {
            using (UnitTestApplication.Start(Services))
            {
                var tb = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "ABCDEF"
                };

                tb.Measure(Size.Infinity);
                tb.CaretIndex = selectionStart;
                tb.SelectionStart = selectionStart;
                tb.SelectionEnd = selectionEnd;

                RaiseKeyEvent(tb, Key.Down, KeyModifiers.None);

                Assert.Equal(selectionEnd, tb.SelectionStart);
                Assert.Equal(selectionEnd, tb.SelectionEnd);
                Assert.Equal(selectionEnd, tb.CaretIndex);
            }
        }

        [Theory]
        [InlineData(4, 2)]
        [InlineData(4, 0)]
        [InlineData(6, 2)]
        [InlineData(6, 0)]
        [InlineData(4, 3)]
        public void When_Selection_From_Right_To_Left_Pressing_Down_Should_Remove_Selection_Moving_Caret_To_Start_Of_Previous_Selection(int selectionStart, int selectionEnd)
        {
            using (UnitTestApplication.Start(Services))
            {
                var tb = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "ABCDEF"
                };

                tb.Measure(Size.Infinity);
                tb.CaretIndex = selectionStart;
                tb.SelectionStart = selectionStart;
                tb.SelectionEnd = selectionEnd;

                RaiseKeyEvent(tb, Key.Down, KeyModifiers.None);

                Assert.Equal(selectionStart, tb.SelectionStart);
                Assert.Equal(selectionStart, tb.SelectionEnd);
                Assert.Equal(selectionStart, tb.CaretIndex);
            }
        }

        [Theory]
        [InlineData(0)]
        [InlineData(2)]
        [InlineData(4)]
        [InlineData(6)]
        public void When_Select_All_From_Position_Down_Should_Remove_Selection_Moving_Caret_To_End(int caretIndex)
        {
            using (UnitTestApplication.Start(Services))
            {
                var tb = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "ABCDEF"
                };

                tb.Measure(Size.Infinity);
                tb.CaretIndex = caretIndex;

                RaiseKeyEvent(tb, Key.A, KeyModifiers.Control);
                RaiseKeyEvent(tb, Key.Down, KeyModifiers.None);

                Assert.Equal(tb.Text.Length, tb.SelectionStart);
                Assert.Equal(tb.Text.Length, tb.SelectionEnd);
                Assert.Equal(tb.Text.Length, tb.CaretIndex);
            }
        }

        [Theory]
        [InlineData(0)]
        [InlineData(4)]
        [InlineData(8)]
        public void When_Selecting_Multiline_Selection_Should_Be_Extended_With_Up_Arrow_Key_Till_Start_Of_Text(int caretOffsetFromEnd)
        {
            using (UnitTestApplication.Start(Services))
            {
                var tb = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = """
                           AAAAAA
                           BBBB
                           CCCCCCCC
                           """,
                    AcceptsReturn = true
                };
                tb.ApplyTemplate();
                tb.Measure(Size.Infinity);
                tb.CaretIndex = tb.Text.Length - caretOffsetFromEnd;

                RaiseKeyEvent(tb, Key.Up, KeyModifiers.Shift);
                RaiseKeyEvent(tb, Key.Up, KeyModifiers.Shift);
                RaiseKeyEvent(tb, Key.Up, KeyModifiers.Shift);
                RaiseKeyEvent(tb, Key.Up, KeyModifiers.Shift);

                Assert.Equal(0, tb.SelectionEnd);
            }
        }

        [Theory]
        [InlineData(0)]
        [InlineData(3)]
        [InlineData(6)]
        public void When_Selecting_Multiline_Selection_Should_Be_Extended_With_Down_Arrow_Key_Till_End_Of_Text(int caretOffsetFromStart)
        {
            using (UnitTestApplication.Start(Services))
            {
                var tb = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = """
                           AAAAAA
                           BBBB
                           CCCCCCCC
                           """,
                    AcceptsReturn = true
                };
                tb.ApplyTemplate();
                tb.Measure(Size.Infinity);
                tb.CaretIndex = caretOffsetFromStart;

                RaiseKeyEvent(tb, Key.Down, KeyModifiers.Shift);
                RaiseKeyEvent(tb, Key.Down, KeyModifiers.Shift);
                RaiseKeyEvent(tb, Key.Down, KeyModifiers.Shift);
                RaiseKeyEvent(tb, Key.Down, KeyModifiers.Shift);

                Assert.Equal(tb.Text.Length, tb.SelectionEnd);
            }
        }

        [Fact]
        public void TextBox_In_AdornerLayer_Will_Not_Cause_Collection_Modified_In_VisualLayerManager_Measure()
        {
            using (UnitTestApplication.Start(Services))
            {
                var button = new Button();
                var root = new TestRoot()
                {
                    Child = new VisualLayerManager()
                    {
                        Child = button
                    }
                };
                var adorner = new TextBox { Template = CreateTemplate(), Text = "a" };

                var adornerLayer = AdornerLayer.GetAdornerLayer(button);
                Assert.NotNull(adornerLayer);
                adornerLayer.Children.Add(adorner);
                AdornerLayer.SetAdornedElement(adorner, button);

                root.Measure(Size.Infinity);
            }
        }

        [Fact]
        public void TextBox_In_AdornerLayer_Will_Not_Cause_Collection_Modified_In_VisualLayerManager_Arrange()
        {
            using (UnitTestApplication.Start(Services))
            {
                var button = new Button();
                var visualLayerManager = new VisualLayerManager() { Child = button };
                var root = new TestRoot()
                {
                    Child = visualLayerManager
                };
                var adorner = new TextBox { Template = CreateTemplate(), Text = "a" };
                var adornerLayer = AdornerLayer.GetAdornerLayer(button);
                Assert.NotNull(adornerLayer);

                root.Measure(new Size(10, 10));

                adornerLayer.Children.Add(adorner);
                AdornerLayer.SetAdornedElement(adorner, button);

                root.Arrange(new Rect(0, 0, 10, 10));
            }
        }

        [Theory]
        [InlineData("A\nBB\nCCC\nDDDD", 0, 0)]
        [InlineData("A\nBB\nCCC\nDDDD", 1, 2)]
        [InlineData("A\nBB\nCCC\nDDDD", 2, 5)]
        [InlineData("A\nBB\nCCC\nDDDD", 3, 9)]
        [InlineData("واحد\nاثنين\nثلاثة\nأربعة", 0, 0)]
        [InlineData("واحد\nاثنين\nثلاثة\nأربعة", 1, 5)]
        [InlineData("واحد\nاثنين\nثلاثة\nأربعة", 2, 11)]
        [InlineData("واحد\nاثنين\nثلاثة\nأربعة", 3, 17)]
        public void Should_Scroll_Caret_To_Line(string text, int targetLineIndex, int expectedCaretIndex)
        {
            using (UnitTestApplication.Start(Services))
            {
                var tb = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = text
                };
                tb.ApplyTemplate();
                tb.ScrollToLine(targetLineIndex);
                Assert.Equal(expectedCaretIndex, tb.CaretIndex);
            }
        }

        [Fact]
        public void Should_Throw_ArgumentOutOfRange()
        {
            using (UnitTestApplication.Start(Services))
            {
                var tb = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = string.Empty
                };
                tb.ApplyTemplate();

                Assert.Throws<ArgumentOutOfRangeException>(() => tb.ScrollToLine(-1));
                Assert.Throws<ArgumentOutOfRangeException>(() => tb.ScrollToLine(1));
            }
        }

        [Fact]
        public void InputMethodClient_SurroundingText_Returns_Empty_For_Empty_Line()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox
            {
                Template = CreateTemplate(),
                Text = "",
                CaretIndex = 0
            };
            textBox.ApplyTemplate();

            var eventArgs = new TextInputMethodClientRequestedEventArgs
            {
                RoutedEvent = InputElement.TextInputMethodClientRequestedEvent
            };
            textBox.RaiseEvent(eventArgs);

            var client = eventArgs.Client;
            Assert.NotNull(client);
            Assert.Equal(string.Empty, client.SurroundingText);
        }

        [Fact]
        public void InputMethodClient_SurroundingText_Uses_Full_Document_For_Multiline_Text()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox
            {
                Template = CreateTemplate(),
                Text = "one\ntwo",
                CaretIndex = 5
            };
            textBox.ApplyTemplate();

            var client = GetInputMethodClient(textBox);

            Assert.Equal("one\ntwo", client.SurroundingText);
            Assert.Equal(new TextSelection(5, 5), client.Selection);
        }

        [Fact]
        public void Preedit_Survives_Reentrant_Layout_Invalidation_From_CaretBoundsChanged()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox
            {
                Template = CreateTemplate(),
                Text = "hello",
                CaretIndex = 5
            };

            var impl = CreateMockTopLevelImpl();
            var topLevel = new TestTopLevel(impl.Object)
            {
                Template = CreateTopLevelTemplate(),
                Content = textBox
            };
            topLevel.ApplyTemplate();
            topLevel.LayoutManager.ExecuteInitialLayoutPass();

            var client = GetInputMethodClient(textBox);
            var presenter = textBox.FindDescendantOfType<TextPresenter>();
            Assert.NotNull(presenter);

            // A CaretBoundsChanged subscriber may synchronously invalidate the text layout
            // (the IME candidate window or a caret-following overlay forcing a layout pass
            // does exactly that). The preedit update must still complete against the layout
            // it computed with instead of dereferencing the reentrantly cleared field.
            presenter.CaretBoundsChanged += (_, _) => presenter.HideCaret();

            client.SetPreeditText("かん", 2);

            Assert.Equal("かん", presenter.PreeditText);
        }

        [Fact]
        public void InputMethodClient_Selection_Setter_Uses_Document_Offsets_For_Multiline_Text()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox
            {
                Template = CreateTemplate(),
                Text = "one\ntwo",
                CaretIndex = 5
            };
            textBox.ApplyTemplate();

            var client = GetInputMethodClient(textBox);
            client.Selection = new TextSelection(0, 3);

            Assert.Equal(0, textBox.SelectionStart);
            Assert.Equal(3, textBox.SelectionEnd);
            Assert.Equal("one", textBox.SelectedText);
        }

        [Fact]
        public void Backspace_Should_Delete_Last_Character_In_Line_And_Keep_Caret_On_Same_Line()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox
            {
                Template = CreateTemplate(),
                Text = "a\nb",
                CaretIndex = 3
            };
            textBox.ApplyTemplate();

            var topLevel = new TestTopLevel(CreateMockTopLevelImpl().Object)
            {
                Template = CreateTopLevelTemplate(),
                Content = textBox
            };
            topLevel.ApplyTemplate();
            topLevel.LayoutManager.ExecuteInitialLayoutPass();

            var textPresenter = textBox.FindDescendantOfType<TextPresenter>();
            Assert.NotNull(textPresenter);

            var oldCaretY = textPresenter.CursorRectangle.Top;
            Assert.NotEqual(0, oldCaretY);

            RaiseKeyEvent(textBox, Key.Back, KeyModifiers.None);

            Assert.Equal("a\n", textBox.Text);
            Assert.Equal(2, textBox.CaretIndex);
            Assert.Equal(2, textPresenter.CaretIndex);

            var caretY = textPresenter.CursorRectangle.Top;
            Assert.Equal(oldCaretY, caretY);
        }

        [Fact]
        public void Losing_Focus_Should_Not_Reset_Selection()
        {
            using (UnitTestApplication.Start(FocusServices))
            {
                var target1 = new TextBox
                {
                    Template = CreateTemplate(),
                    Text = "1234",
                    ClearSelectionOnLostFocus = false
                };

                target1.ApplyTemplate();

                var target2 = new TextBox
                {
                    Template = CreateTemplate(),
                };

                target2.ApplyTemplate();

                var sp = new StackPanel();
                sp.Children.Add(target1);
                sp.Children.Add(target2);

                var root = new TestRoot() { Child = sp };

                target1.SelectionStart = 0;
                target1.SelectionEnd = 4;

                target1.Focus();

                Assert.True(target1.IsFocused);

                Assert.Equal("1234", target1.SelectedText);

                target2.Focus();

                Assert.Equal("1234", target1.SelectedText);
            }
        }

        [Fact]
        public void Backspace_Should_Delete_CRLFNewline_Character_At_Once()
        {
            using var _ = UnitTestApplication.Start(Services);
            var target = new TextBox
            {
                Template = CreateTemplate(),
                Text = $"First\r\nSecond",
                CaretIndex = 7
            };
            target.ApplyTemplate();

            // (First\r\nSecond)
            RaiseKeyEvent(target, Key.Back, KeyModifiers.None);
            // (FirstSecond)

            Assert.Equal("FirstSecond", target.Text);
        }

        [Theory]
        [InlineData("a\U0001F5C2\uFE0F", "a")]
        [InlineData("a\U0001F1EF\U0001F1F5", "a")]
        [InlineData("a\U0001F468\u200D\U0001F4BB", "a\U0001F468")]
        [InlineData("a\U0001F3F4\U000E0067\U000E0062\U000E0065\U000E006E\U000E0067\U000E007F", "a\U0001F3F4")]
        [InlineData("\u0915\u093F\u0903", "\u0915\u093F")]
        [InlineData("e\u0301", "e")]
        [InlineData("\u0915\u094D\u200D\u0937", "\u0915\u094D\u200D")]
        [InlineData("a\n\uFE0F", "a\n")]
        [InlineData("a\U0001F44D\U0001F3FD", "a\U0001F44D")]
        public void Backspace_Should_Delete_Last_Codepoint_With_Its_Variation_Selector_Flag_Pair_Or_Joiner(
            string text, string expected)
        {
            using var _ = UnitTestApplication.Start(Services);
            var target = new TextBox
            {
                Template = CreateTemplate(),
                Text = text,
                CaretIndex = text.Length
            };
            target.ApplyTemplate();

            RaiseKeyEvent(target, Key.Back, KeyModifiers.None);

            Assert.Equal(expected, target.Text);
            Assert.Equal(expected.Length, target.CaretIndex);
        }

        [Fact]
        public void PlaceholderForeground_Can_Be_Set()
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    PlaceholderText = "Enter text",
                    PlaceholderForeground = Brushes.Red
                };

                target.ApplyTemplate();

                Assert.Equal(Brushes.Red, target.PlaceholderForeground);
            }
        }

        [Fact]
        public void PlaceholderForeground_Defaults_To_Null()
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    PlaceholderText = "Enter text"
                };

                target.ApplyTemplate();

                Assert.Null(target.PlaceholderForeground);
            }
        }

        [Fact]
        public void PlaceholderForeground_Can_Be_Set_To_Null()
        {
            using (UnitTestApplication.Start(Services))
            {
                var target = new TextBox
                {
                    Template = CreateTemplate(),
                    PlaceholderText = "Enter text",
                    PlaceholderForeground = Brushes.Blue
                };

                target.ApplyTemplate();

                target.PlaceholderForeground = null;

                Assert.Null(target.PlaceholderForeground);
            }
        }

        [Fact]
        public async Task Pointer_Selection_Is_Published_To_Primary_Selection()
        {
            using (UnitTestApplication.Start(CreatePrimarySelectionServices()))
            {
                var target = new TextBox { Text = "0123" };
                var window = new Window { Content = target };
                window.Show();

                var mouse = new MouseTestHelper();
                mouse.Down(target, MouseButton.Left, new Point(5, 300));
                mouse.Move(target, new Point(700, 300));
                mouse.Up(target, MouseButton.Left, new Point(700, 300));

                Assert.Equal("0123", target.SelectedText);
                Assert.Equal("0123", await window.TryGetClipboard(ClipboardType.PrimarySelection)!.TryGetTextAsync());
            }
        }

        [Fact]
        public async Task Pointer_Selection_Is_Not_Published_To_Primary_Selection_For_Password_Box()
        {
            using (UnitTestApplication.Start(CreatePrimarySelectionServices()))
            {
                var target = new TextBox { Text = "0123", PasswordChar = '*' };
                var window = new Window { Content = target };
                window.Show();

                var mouse = new MouseTestHelper();
                mouse.Down(target, MouseButton.Left, new Point(5, 300));
                mouse.Move(target, new Point(700, 300));
                mouse.Up(target, MouseButton.Left, new Point(700, 300));

                Assert.Null(await window.TryGetClipboard(ClipboardType.PrimarySelection)!.TryGetTextAsync());
            }
        }

        [Fact]
        public async Task Middle_Click_Pastes_Primary_Selection_At_Click_Position()
        {
            using (UnitTestApplication.Start(CreatePrimarySelectionServices()))
            {
                var target = new TextBox { Text = "0123" };
                var window = new Window { Content = target };
                window.Show();

                await window.TryGetClipboard(ClipboardType.PrimarySelection)!.SetTextAsync("abc");

                PastingFromClipboardEventArgs? pastingArgs = null;
                target.PastingFromClipboard += (_, e) => pastingArgs = Assert.IsType<PastingFromClipboardEventArgs>(e);

                var mouse = new MouseTestHelper();
                mouse.Down(target, MouseButton.Middle, new Point(700, 300));
                mouse.Up(target, MouseButton.Middle, new Point(700, 300));

                Assert.Equal("0123abc", target.Text);
                Assert.NotNull(pastingArgs);
                Assert.Same(window.TryGetClipboard(ClipboardType.PrimarySelection), pastingArgs.Clipboard);

                // The pasted-over selection was not changed by the gesture, so it must not be published.
                Assert.Equal("abc", await window.TryGetClipboard(ClipboardType.PrimarySelection)!.TryGetTextAsync());
            }
        }

        [Fact]
        public async Task Middle_Click_Does_Not_Paste_When_ReadOnly()
        {
            using (UnitTestApplication.Start(CreatePrimarySelectionServices()))
            {
                var target = new TextBox { Text = "0123", IsReadOnly = true };
                var window = new Window { Content = target };
                window.Show();

                await window.TryGetClipboard(ClipboardType.PrimarySelection)!.SetTextAsync("abc");

                var mouse = new MouseTestHelper();
                mouse.Down(target, MouseButton.Middle, new Point(700, 300));
                mouse.Up(target, MouseButton.Middle, new Point(700, 300));

                Assert.Equal("0123", target.Text);
            }
        }

        [Fact]
        public void Middle_Click_Does_Nothing_Without_Primary_Selection()
        {
            using (UnitTestApplication.Start(TestServices.StyledWindow))
            {
                var target = new TextBox { Text = "0123" };
                var window = new Window { Content = target };
                window.Show();

                Assert.Null(window.TryGetClipboard(ClipboardType.PrimarySelection));

                var mouse = new MouseTestHelper();
                mouse.Down(target, MouseButton.Middle, new Point(700, 300));
                mouse.Up(target, MouseButton.Middle, new Point(700, 300));

                Assert.Equal("0123", target.Text);
            }
        }

        [Fact]
        public void Changing_Visibility_Hides_Text_Selection_Handles()
        {
            using (UnitTestApplication.Start(TestServices.FocusableWindow))
            {
                var target = new TextBox { Text = "0123" };
                InputMethod.SetIsInputMethodEnabled(target, true);
                var window = new Window { Content = target };
                window.Show();

                var textPresenter = target.FindDescendantOfType<TextPresenter>();
                var touch = new TouchTestHelper();
                touch.Tap(target, new Point(700, 300));
                touch.Tap(target, new Point(700, 300));

                target.Focus();
                var canvas = textPresenter?.TextSelectionHandleCanvas;

                Assert.True(canvas?.ShowHandles);

                target.IsVisible = false;

                Assert.False(canvas?.ShowHandles);
            }
        }

        [Fact]
        public void Paste_Raises_Event_When_No_Clipboard_Is_Available()
        {
            using (UnitTestApplication.Start(TestServices.StyledWindow))
            {
                var target = new TextBox { Text = "0123" };
                var window = new Window { Content = target };
                window.Show();

                Assert.Null(window.Clipboard);

                PastingFromClipboardEventArgs? pastingArgs = null;
                target.PastingFromClipboard += (_, e) =>
                {
                    pastingArgs = Assert.IsType<PastingFromClipboardEventArgs>(e);
                    e.Handled = true;
                };

                target.Paste();

                Assert.NotNull(pastingArgs);
                Assert.Null(pastingArgs.Clipboard);
            }
        }

        internal static TestServices CreatePrimarySelectionServices()
        {
            var windowImpl = MockWindowingPlatform.CreateWindowMock();
            windowImpl.Setup(x => x.TryGetFeature(It.Is<Type>(t => t == typeof(IPlatformClipboardManagerImpl))))
                .Returns(new PlatformClipboardManager(
                    new Clipboard(new HeadlessClipboardImplStub()),
                    new Clipboard(new HeadlessClipboardImplStub())));

            return TestServices.StyledWindow.With(
                windowingPlatform: new MockWindowingPlatform(() => windowImpl.Object));
        }

        [Fact]
        public void AutomationTextRange_Over_A_Text_View_Expands_Moves_And_Reads()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "foo bar", CaretIndex = 0 };
            textBox.ApplyTemplate();
            var nav = GetNavigation(textBox);

            var doc = new Avalonia.Automation.AutomationTextRange(nav, nav.Document.DocumentStart, nav.Document.DocumentEnd);
            Assert.Equal("foo bar", doc.GetText(-1));

            // A degenerate range inside "foo" expands to the enclosing word, which owns
            // its trailing space.
            var inFoo = At(nav, 1);
            var word = new Avalonia.Automation.AutomationTextRange(nav, inFoo, inFoo);
            word.ExpandToEnclosingUnit(TextUnit.Word);
            Assert.Equal("foo ", word.GetText(-1));

            // Clone is independent; moving the clone's end back one character does not affect the original.
            var clone = (Avalonia.Automation.AutomationTextRange)word.Clone();
            clone.MoveEndpointByUnit(Avalonia.Automation.Provider.TextRangeEndpoint.End, TextUnit.Character, -1);
            Assert.Equal("foo", clone.GetText(-1));
            Assert.Equal("foo ", word.GetText(-1));

            Assert.True(word.CompareEndpoints(
                Avalonia.Automation.Provider.TextRangeEndpoint.End,
                clone,
                Avalonia.Automation.Provider.TextRangeEndpoint.End) > 0);
        }

        [Fact]
        public void AutomationTextRange_GetText_Caps_The_Read()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "Hello world" };
            textBox.ApplyTemplate();
            var nav = GetNavigation(textBox);

            var doc = new Avalonia.Automation.AutomationTextRange(nav, nav.Document.DocumentStart, nav.Document.DocumentEnd);

            Assert.Equal("Hello", doc.GetText(5));
            Assert.Equal(string.Empty, doc.GetText(0));
            Assert.Equal("Hello world", doc.GetText(100));
        }

        [Fact]
        public void AutomationTextRange_FindText_Searches_The_Range()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "foo bar baz", CaretIndex = 0 };
            textBox.ApplyTemplate();
            var nav = GetNavigation(textBox);

            Avalonia.Automation.AutomationTextRange Doc() => new(nav, nav.Document.DocumentStart, nav.Document.DocumentEnd);

            Assert.Equal("bar", Doc().FindText("bar", false, false)!.GetText(-1));
            Assert.Null(Doc().FindText("BAR", false, false));                     // case-sensitive miss
            Assert.Equal("bar", Doc().FindText("BAR", false, true)!.GetText(-1)); // ignore case
            Assert.Null(Doc().FindText("qux", false, false));

            // Forward finds the first "ba" (in "bar"); backward finds the last (in "baz").
            var forward = Doc().FindText("ba", false, false)!;
            var backward = Doc().FindText("ba", true, false)!;
            Assert.True(forward.CompareEndpoints(
                Avalonia.Automation.Provider.TextRangeEndpoint.Start, backward,
                Avalonia.Automation.Provider.TextRangeEndpoint.Start) < 0);

            // A search inside a sub-range finds only matches that lie entirely inside it: "bar" starts
            // at 4, before this range.
            var tail = new Avalonia.Automation.AutomationTextRange(nav, At(nav, 5), nav.Document.DocumentEnd);
            Assert.Null(tail.FindText("bar", false, false));
            Assert.Equal("baz", tail.FindText("baz", false, false)!.GetText(-1));
        }

        [Fact]
        public void AutomationTextRange_Reads_And_Searches_A_Masked_Password_As_Drawn()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "secret", PasswordChar = '*' };
            textBox.ApplyTemplate();

            var textProvider = Assert.IsAssignableFrom<Avalonia.Automation.Provider.ITextProvider>(
                Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(textBox));

            Assert.Equal("******", textProvider.DocumentRange.GetText(-1));

            // Searching cannot confirm guesses about the password one prefix at a time.
            Assert.Null(textProvider.DocumentRange.FindText("s", false, false));
            Assert.Null(textProvider.DocumentRange.FindText("secret", false, true));
        }

        [Fact]
        public void AutomationTextRange_Keeps_Covering_Its_Content_Across_Edits()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "foo bar" };
            textBox.ApplyTemplate();
            var nav = GetNavigation(textBox);

            var bar = new Avalonia.Automation.AutomationTextRange(nav, At(nav, 4), At(nav, 7));
            var doc = new Avalonia.Automation.AutomationTextRange(nav, nav.Document.DocumentStart, nav.Document.DocumentEnd);

            textBox.Text = "say foo bar";
            Assert.Equal("bar", bar.GetText(-1));

            // Text typed at the edges of a range joins it, so the document range stays the document.
            textBox.Text = "say foo bar!";
            Assert.Equal("say foo bar!", doc.GetText(-1));
        }

        [Fact]
        public void AutomationTextRange_Move_Advances_By_Whole_Units()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "foo bar baz", CaretIndex = 0 };
            textBox.ApplyTemplate();
            var nav = GetNavigation(textBox);

            var word = new Avalonia.Automation.AutomationTextRange(nav, nav.Document.DocumentStart, nav.Document.DocumentStart);
            word.ExpandToEnclosingUnit(TextUnit.Word);
            Assert.Equal("foo ", word.GetText(-1));

            // Forward moves a whole word unit at a time; the whitespace travels with it.
            Assert.Equal(1, word.Move(TextUnit.Word, 1));
            Assert.Equal("bar ", word.GetText(-1));
            Assert.Equal(1, word.Move(TextUnit.Word, 1));
            Assert.Equal("baz", word.GetText(-1));

            // No more words forward.
            Assert.Equal(0, word.Move(TextUnit.Word, 1));
            Assert.Equal("baz", word.GetText(-1));

            // Backward two words returns to the first.
            Assert.Equal(-2, word.Move(TextUnit.Word, -2));
            Assert.Equal("foo ", word.GetText(-1));

            // Character units tile.
            var ch = new Avalonia.Automation.AutomationTextRange(nav, nav.Document.DocumentStart, nav.Document.DocumentStart);
            ch.ExpandToEnclosingUnit(TextUnit.Character);
            Assert.Equal("f", ch.GetText(-1));
            Assert.Equal(2, ch.Move(TextUnit.Character, 2));
            Assert.Equal("o", ch.GetText(-1));
        }

        [Fact]
        public void AutomationTextRange_Rejects_A_Range_From_Another_Provider()
        {
            using var _ = UnitTestApplication.Start(Services);

            var a = GetNavigation(new TextBox { Text = "aaa" });
            var b = GetNavigation(new TextBox { Text = "bbb" });

            var rangeA = new Avalonia.Automation.AutomationTextRange(a, a.Document.DocumentStart, a.Document.DocumentEnd);
            var rangeB = new Avalonia.Automation.AutomationTextRange(b, b.Document.DocumentStart, b.Document.DocumentEnd);

            Assert.False(rangeA.Compare(rangeB));
            Assert.Throws<ArgumentException>(() => rangeA.CompareEndpoints(
                Avalonia.Automation.Provider.TextRangeEndpoint.Start, rangeB,
                Avalonia.Automation.Provider.TextRangeEndpoint.Start));
            Assert.Throws<ArgumentException>(() => rangeA.MoveEndpointByRange(
                Avalonia.Automation.Provider.TextRangeEndpoint.Start, rangeB,
                Avalonia.Automation.Provider.TextRangeEndpoint.Start));
        }

        [Fact]
        public void TextBoxAutomationPeer_Exposes_Text_Via_ITextProvider()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "foo bar", CaretIndex = 0 };
            textBox.ApplyTemplate();

            var peer = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(textBox);
            var textProvider = Assert.IsAssignableFrom<Avalonia.Automation.Provider.ITextProvider>(peer);

            Assert.Equal("foo bar", textProvider.DocumentRange.GetText(-1));
            Assert.Equal(Avalonia.Automation.Provider.SupportedTextSelection.Single, textProvider.SupportedTextSelection);

            textBox.SelectionStart = 0;
            textBox.SelectionEnd = 3;

            var selection = textProvider.GetSelection();
            Assert.Single(selection);
            Assert.Equal("foo", selection[0].GetText(-1));
        }

        [Fact]
        public void TextBoxAutomationPeer_Raises_TextChanged_Once_Per_Edit()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "abc" };
            textBox.ApplyTemplate();

            var peer = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(textBox);

            var count = 0;
            peer.TextChanged += (_, _) => count++;

            textBox.Text = "abXc";
            Assert.Equal(1, count);

            textBox.Text = "aZXc";
            Assert.Equal(2, count);
        }

        [Fact]
        public void TextBoxAutomationPeer_Raises_TextChanged_When_A_Password_Is_Revealed()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "secret", PasswordChar = '*' };
            textBox.ApplyTemplate();

            var peer = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(textBox);
            var textProvider = (Avalonia.Automation.Provider.ITextProvider)peer;

            var count = 0;
            peer.TextChanged += (_, _) => count++;

            textBox.RevealPassword = true;
            Assert.Equal(1, count);
            Assert.Equal("secret", textProvider.DocumentRange.GetText(-1));

            textBox.RevealPassword = false;
            Assert.Equal(2, count);
            Assert.Equal("******", textProvider.DocumentRange.GetText(-1));
        }

        [Fact]
        public void TextBoxAutomationPeer_Raises_TextSelectionChanged_Once_Per_Action()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "hello", CaretIndex = 0 };
            textBox.ApplyTemplate();

            var peer = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(textBox);
            var textProvider = (Avalonia.Automation.Provider.ITextProvider)peer;

            var seen = new List<string>();
            peer.TextSelectionChanged += (_, _) => seen.Add(textProvider.GetSelection()[0].GetText(-1));

            // A caret move collapses the selection through CaretIndex, SelectionStart and SelectionEnd;
            // only the final state is reported.
            textBox.CaretIndex = 2;
            Assert.Equal(new[] { string.Empty }, seen);

            // A selection an automation client makes is reported once, with its final extent.
            var range = textProvider.DocumentRange;
            range.ExpandToEnclosingUnit(TextUnit.Word);
            range.Select();
            Assert.Equal(new[] { string.Empty, "hello" }, seen);
        }

        [Fact]
        public void TextBoxAutomationPeer_Exposes_The_Caret_Via_TextPattern2()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "hello", CaretIndex = 3 };
            textBox.ApplyTemplate();

            var peer = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(textBox);
            var provider = Assert.IsAssignableFrom<Avalonia.Automation.Provider.ITextProvider2>(peer);

            var caret = provider.GetCaretRange(out var isActive);

            Assert.NotNull(caret);
            Assert.False(isActive); // the box is not focused in this harness
            Assert.Equal(string.Empty, caret!.GetText(-1)); // an insertion caret is an empty range

            // Expanding the caret range to a character lands on the character at the caret index.
            caret.ExpandToEnclosingUnit(TextUnit.Character);
            Assert.Equal("l", caret.GetText(-1));
        }

        [Fact]
        public void TextBoxAutomationPeer_ITextRange_Select_Updates_Selection()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "foo bar", CaretIndex = 0 };
            textBox.ApplyTemplate();

            var textProvider = Assert.IsAssignableFrom<Avalonia.Automation.Provider.ITextProvider>(
                Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(textBox));

            // Expand the document range to the first word unit (which owns its trailing
            // space) and select it through the UIA-shaped range.
            var range = textProvider.DocumentRange;
            range.ExpandToEnclosingUnit(TextUnit.Word);
            range.Select();

            Assert.Equal(0, textBox.SelectionStart);
            Assert.Equal(4, textBox.SelectionEnd);
            Assert.Equal(4, textBox.CaretIndex);
        }

        [Fact]
        public void TextBoxAutomationPeer_IAccessibleText_GetSelection_Round_Trips_The_Control_Selection()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "foo bar", CaretIndex = 0 };
            textBox.ApplyTemplate();

            var peer = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(textBox);
            var accessible = Assert.IsAssignableFrom<Avalonia.Automation.Provider.IAccessibleText>(
                peer.GetProvider<Avalonia.Automation.Provider.IAccessibleText>());

            // A reversed selection keeps its direction; the range view normalizes it.
            textBox.SelectionStart = 7;
            textBox.SelectionEnd = 4;
            var selection = accessible.GetSelection();
            Assert.True(selection.IsReversed);
            Assert.Equal(4, Offset(accessible, selection.Start));
            Assert.Equal(7, Offset(accessible, selection.End));
            Assert.Equal("bar", ((Avalonia.Automation.Provider.ITextProvider)peer).GetSelection()[0].GetText(-1));

            // A collapsed selection (the caret) is empty.
            textBox.SelectionStart = textBox.SelectionEnd = 2;
            Assert.True(accessible.GetSelection().IsEmpty);

            // SetSelection writes back through the control.
            accessible.SetSelection(new TextSelectionRange(At(accessible, 0), At(accessible, 3)));
            Assert.Equal(0, textBox.SelectionStart);
            Assert.Equal(3, textBox.SelectionEnd);
        }

        [Fact]
        public void TextBoxAutomationPeer_IAccessibleText_Reports_Font_Attributes_Over_A_Uniform_Run()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox
            {
                Template = CreateTemplate(),
                Text = "foo bar",
                FontFamily = new FontFamily("avares://Avalonia.Fonts.Inter/Assets#Inter"),
                FontSize = 17,
                FontWeight = FontWeight.Bold,
                FontStyle = FontStyle.Italic,
                Foreground = Brushes.Red,
            };
            textBox.ApplyTemplate();

            var accessible = Assert.IsAssignableFrom<Avalonia.Automation.Provider.IAccessibleText>(
                Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(textBox)
                    .GetProvider<Avalonia.Automation.Provider.IAccessibleText>());

            var (attributes, run) = accessible.GetTextAttributes(accessible.Document.DocumentStart);

            Assert.Equal("Inter", attributes[TextAttribute.FontFamily]);
            Assert.Equal(17d, attributes[TextAttribute.FontSize]);
            Assert.Equal(FontWeight.Bold, attributes[TextAttribute.FontWeight]);
            Assert.Equal(FontStyle.Italic, attributes[TextAttribute.FontStyle]);
            Assert.Equal(Colors.Red, attributes[TextAttribute.Foreground]);
            Assert.Equal(false, attributes[TextAttribute.IsReadOnly]);

            // Uniform formatting: the run spans the whole document.
            Assert.Equal(0, Offset(accessible, run.Start));
            Assert.Equal(7, Offset(accessible, run.End));

            // The UIA-shaped range reports the same value uniformly over any sub-range.
            var word = new Avalonia.Automation.AutomationTextRange(accessible, accessible.Document.DocumentStart, At(accessible, 3));
            Assert.Equal(FontWeight.Bold, word.GetAttributeValue(TextAttribute.FontWeight, out var _));
            Assert.Equal(Colors.Red, word.GetAttributeValue(TextAttribute.Foreground, out var _));
        }

        [Fact]
        public void TextBoxAutomationPeer_GetPositionFromPoint_Hit_Tests_Back_To_The_Character()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "Hello world" };

            var impl = CreateMockTopLevelImpl();
            var topLevel = new TestTopLevel(impl.Object) { Template = CreateTopLevelTemplate() };
            topLevel.Content = textBox;
            topLevel.ApplyTemplate();
            topLevel.LayoutManager.ExecuteInitialLayoutPass();
            textBox.Measure(Size.Infinity);

            var accessible = Assert.IsAssignableFrom<Avalonia.Automation.Provider.IAccessibleText>(
                Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(textBox)
                    .GetProvider<Avalonia.Automation.Provider.IAccessibleText>());

            // Top-level bounding rect of 'w' (offset 6 in "Hello world").
            var rects = accessible.GetBoundingRectangles(accessible.Document.GetLinearScope(accessible.Document.DocumentStart).GetRange(6, 1));
            Assert.NotEmpty(rects);

            // A point just inside that rect hit-tests back into the same character (the inverse of
            // GetBoundingRectangles round-trips).
            var probe = new Point(rects[0].X + 1, rects[0].Center.Y);
            var hit = accessible.GetPositionFromPoint(probe);

            Assert.NotNull(hit);
            Assert.Equal("w", accessible.Document.GetText(accessible.Document.GetRangeEnclosing(hit!, TextUnit.Character)));
        }

        [Fact]
        public void TextBoxAutomationPeer_GetVisibleRanges_Covers_The_Visible_Text()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "Hello world" };

            var impl = CreateMockTopLevelImpl();
            var topLevel = new TestTopLevel(impl.Object) { Template = CreateTopLevelTemplate() };
            topLevel.Content = textBox;
            topLevel.ApplyTemplate();
            topLevel.LayoutManager.ExecuteInitialLayoutPass();
            textBox.Measure(Size.Infinity);

            var textProvider = Assert.IsAssignableFrom<Avalonia.Automation.Provider.ITextProvider>(
                Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(textBox));

            var visible = textProvider.GetVisibleRanges();
            Assert.Single(visible);
            Assert.Equal("Hello world", visible[0].GetText(-1));
        }

        private static Avalonia.Automation.Provider.IAccessibleText GetNavigation(TextBox textBox)
            => new TextBoxTextView(textBox);

        private static ITextPointer At(ITextView nav, int offset)
            => nav.Document.GetLinearScope(nav.Document.DocumentStart).GetPosition(offset, Avalonia.Media.TextFormatting.LogicalDirection.Forward);

        private static int Offset(ITextView nav, ITextPointer position)
            => nav.Document.GetLinearScope(position).GetOffset(position);

        private static TestServices FocusServices => TestServices.MockThreadingInterface.With(
            keyboardDevice: () => new KeyboardDevice(),
            keyboardNavigation: () => new KeyboardNavigationHandler(),
            inputManager: new InputManager(),
            standardCursorFactory: Mock.Of<ICursorFactory>(),
            textShaperImpl: new HarfBuzzTextShaper(),
            fontManagerImpl: new TestFontManager());

        private static TestServices Services => TestServices.MockThreadingInterface.With(
            standardCursorFactory: Mock.Of<ICursorFactory>(),
            renderInterface: new HeadlessPlatformRenderInterface(),
            textShaperImpl: new HarfBuzzTextShaper(),
            fontManagerImpl: new TestFontManager(),
            assetLoader: new StandardAssetLoader());

        private static TextInputMethodClient GetInputMethodClient(TextBox textBox)
        {
            var eventArgs = new TextInputMethodClientRequestedEventArgs
            {
                RoutedEvent = InputElement.TextInputMethodClientRequestedEvent
            };
            textBox.RaiseEvent(eventArgs);

            Assert.NotNull(eventArgs.Client);
            return eventArgs.Client;
        }

        internal static IControlTemplate CreateTemplate()
        {
            return new FuncControlTemplate<TextBox>((control, scope) =>
            new ScrollViewer
            {
                Name = "PART_ScrollViewer",
                Template = new FuncControlTemplate<ScrollViewer>(ScrollViewerTests.CreateTemplate),
                Content = new TextPresenter
                {
                    Name = "PART_TextPresenter",
                    [!!TextPresenter.TextProperty] = new Binding
                    {
                        Path = nameof(TextPresenter.Text),
                        Mode = BindingMode.TwoWay,
                        Priority = BindingPriority.Template,
                        RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent),
                    },
                    [!!TextPresenter.CaretIndexProperty] = new Binding
                    {
                        Path = nameof(TextPresenter.CaretIndex),
                        Mode = BindingMode.TwoWay,
                        Priority = BindingPriority.Template,
                        RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent),
                    }
                }.RegisterInNameScope(scope)
            }.RegisterInNameScope(scope));
        }

        private static void AssertReadOnlyHotkeyLeavesStateUntouched(
            TextBox textBox,
            IReadOnlyList<KeyGesture> gestures,
            bool handled)
        {
            Assert.NotEmpty(gestures);
            var gesture = gestures[0];
            AssertReadOnlyHotkeyLeavesStateUntouched(textBox, gesture.Key, gesture.KeyModifiers, handled);
        }

        private static void AssertReadOnlyHotkeyLeavesStateUntouched(
            TextBox textBox,
            Key key,
            KeyModifiers inputModifiers,
            bool handled)
        {
            var originalText = textBox.Text;
            var originalCaretIndex = textBox.CaretIndex;
            var originalSelectionStart = textBox.SelectionStart;
            var originalSelectionEnd = textBox.SelectionEnd;
            var originalCanUndo = textBox.CanUndo;
            var originalCanRedo = textBox.CanRedo;

            var args = RaiseKeyEvent(textBox, key, inputModifiers);

            Assert.Equal(handled, args.Handled);
            Assert.Equal(originalText, textBox.Text);
            Assert.Equal(originalCaretIndex, textBox.CaretIndex);
            Assert.Equal(originalSelectionStart, textBox.SelectionStart);
            Assert.Equal(originalSelectionEnd, textBox.SelectionEnd);
            Assert.Equal(originalCanUndo, textBox.CanUndo);
            Assert.Equal(originalCanRedo, textBox.CanRedo);
        }

        private static KeyEventArgs RaiseKeyEvent(TextBox textBox, Key key, KeyModifiers inputModifiers)
        {
            var args = new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                KeyModifiers = inputModifiers,
                Key = key
            };

            textBox.RaiseEvent(args);

            return args;
        }

        private static void RaiseTextEvent(TextBox textBox, string text)
        {
            textBox.RaiseEvent(new TextInputEventArgs
            {
                RoutedEvent = InputElement.TextInputEvent,
                Text = text
            });
        }

        private class Class1 : NotifyingBase
        {
            private int _foo;
            private string? _bar;

            public int Foo
            {
                get { return _foo; }
                set { _foo = value; RaisePropertyChanged(); }
            }

            public string? Bar
            {
                get { return _bar; }
                set { _bar = value; RaisePropertyChanged(); }
            }
        }

        private class TestTopLevel(ITopLevelImpl impl) : TopLevel(impl)
        {
        }

        private static TextBox CreateTextBoxInTopLevel(IClipboardImpl? clipboardImpl)
        {
            var textBox = new TextBox
            {
                Template = CreateTemplate(),
                Text = "abcd",
                SelectionStart = 1,
                SelectionEnd = 3
            };

            var topLevel = new TestTopLevel(CreateMockTopLevelImpl(clipboardImpl).Object)
            {
                Template = CreateTopLevelTemplate(),
                Content = textBox
            };
            topLevel.ApplyTemplate();
            topLevel.LayoutManager.ExecuteInitialLayoutPass();

            textBox.Measure(Size.Infinity);

            return textBox;
        }

        private static Exception? RunAndCaptureUnhandledException(Action action)
        {
            using var syncContext = UnitTestSynchronizationContext.Begin();

            action();

            return Record.Exception(syncContext.ExecutePostedCallbacks);
        }

        private static Mock<ITopLevelImpl> CreateMockTopLevelImpl(IClipboardImpl? clipboardImpl = null)
        {
            var clipboard = new Mock<ITopLevelImpl>();
            clipboard.Setup(x => x.Compositor).Returns(RendererMocks.CreateDummyCompositor());
            clipboard.Setup(r => r.TryGetFeature(typeof(IClipboard)))
                .Returns(new Clipboard(clipboardImpl ?? new HeadlessClipboardImplStub()));
            clipboard.SetupGet(x => x.RenderScaling).Returns(1);
            return clipboard;
        }

        private static FuncControlTemplate<TestTopLevel> CreateTopLevelTemplate()
        {
            return new FuncControlTemplate<TestTopLevel>((x, scope) =>
                new ContentPresenter
                {
                    Name = "PART_ContentPresenter",
                    [!ContentPresenter.ContentProperty] = x[!ContentControl.ContentProperty],
                }.RegisterInNameScope(scope));
        }

        private class TestContextMenu : ContextMenu
        {
            public TestContextMenu()
            {
                IsOpen = true;
            }
        }
    }
}
