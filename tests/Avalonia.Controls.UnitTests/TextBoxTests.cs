using System;
using System.Collections.Generic;
using System.Linq;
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
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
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

            var presenter = textBox.FindDescendantOfType<TextPresenter>();
            Assert.NotNull(presenter);

            // A CaretBoundsChanged subscriber may synchronously invalidate the text layout
            // (the IME candidate window or a caret-following overlay forcing a layout pass
            // does exactly that). The preedit update must still complete against the layout
            // it computed with instead of dereferencing the reentrantly cleared field. The
            // TextBox composes in its document, so the presenter's preedit overlay is driven
            // directly here.
            presenter.CaretBoundsChanged += (_, _) => presenter.HideCaret();

            presenter.SetCurrentValue(TextPresenter.PreeditTextCursorPositionProperty, 2);
            presenter.SetCurrentValue(TextPresenter.PreeditTextProperty, "かん");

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
        public void InputMethodClient_StructuredTextInput_Can_Read_Document_Range()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "Line1\nLine2", CaretIndex = 0 };
            textBox.ApplyTemplate();

            var structured = GetStructured(textBox);

            Assert.Equal(0, ImeOffset(structured, structured.Document.DocumentStart));
            Assert.Equal(textBox.Text!.Length, ImeOffset(structured, structured.Document.DocumentEnd));
            Assert.Equal(textBox.Text, structured.Document.GetText(structured.Document.DocumentRange));

            var backward = structured.Document.GetLinearScope(structured.Document.DocumentStart).GetPosition(2, LogicalDirection.Backward);
            Assert.Equal(2, ImeOffset(structured, backward));
            Assert.Equal(LogicalDirection.Backward, backward.Gravity);
        }

        [Fact]
        public void InputMethodClient_StructuredTextInput_Composition_Mutates_Text_And_Commits()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "Hello", CaretIndex = 5 };
            textBox.ApplyTemplate();
            var structured = GetStructured(textBox);

            structured.SetCompositionText("!", 1);

            Assert.Equal("Hello!", textBox.Text);
            Assert.NotNull(structured.CompositionRange);
            Assert.Equal((5, 6), ImeSpan(structured, structured.CompositionRange!));

            structured.CommitComposition(null);

            Assert.Null(structured.CompositionRange);
            Assert.Equal("Hello!", textBox.Text);
        }

        [Fact]
        public void InputMethodClient_StructuredTextInput_Commit_With_A_Result_Replaces_The_Composition_Once()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "x", CaretIndex = 1 };
            textBox.ApplyTemplate();
            var structured = GetStructured(textBox);

            structured.SetCompositionText("かな", 2);

            var changes = 0;
            structured.Document.TextChanged += (_, _) => changes++;

            structured.CommitComposition("仮名");

            Assert.Equal("x仮名", textBox.Text);
            Assert.Equal(1, changes);
            Assert.Equal(3, textBox.CaretIndex);
            Assert.Null(structured.CompositionRange);
        }

        [Fact]
        public void InputMethodClient_StructuredTextInput_Commit_Without_A_Composition_Inserts_At_The_Selection()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "abcd", SelectionStart = 1, SelectionEnd = 3 };
            textBox.ApplyTemplate();
            var structured = GetStructured(textBox);

            structured.CommitComposition("X");

            Assert.Equal("aXd", textBox.Text);
            Assert.Equal(2, textBox.CaretIndex);
        }

        [Fact]
        public void InputMethodClient_StructuredTextInput_ReplaceText_Replaces_Selection()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "abcde", SelectionStart = 1, SelectionEnd = 4 };
            textBox.ApplyTemplate();
            var structured = GetStructured(textBox);

            var selection = structured.GetSelection();
            structured.ReplaceText(structured.Document.GetRange(selection.Start, selection.End), "ZZ");

            Assert.Equal("aZZe", textBox.Text);
            Assert.Equal(3, textBox.SelectionStart);
            Assert.Equal(3, textBox.SelectionEnd);
        }

        [Fact]
        public void InputMethodClient_StructuredTextInput_ReplaceText_Raises_TextChanged()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "abc", CaretIndex = 3 };
            textBox.ApplyTemplate();
            var structured = GetStructured(textBox);

            var eventCount = 0;
            structured.Document.TextChanged += (_, _) => eventCount++;

            var end = structured.Document.DocumentEnd;
            structured.ReplaceText(structured.Document.GetRange(end, end), "!");

            Assert.Equal("abc!", textBox.Text);
            Assert.Equal(1, eventCount);
        }

        [Fact]
        public void InputMethodClient_StructuredTextInput_Edits_Follow_The_Input_Rules()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "ab", CaretIndex = 2, MaxLength = 4 };
            textBox.ApplyTemplate();
            var structured = GetStructured(textBox);

            // As with typed text, input stops at a line break when the box does not accept returns.
            structured.SetCompositionText("x\nyz", 4);
            Assert.Equal("abx", textBox.Text);

            // And it is cut to fit MaxLength.
            structured.SetCompositionText("xyz", 3);
            Assert.Equal("abxy", textBox.Text);

            structured.CommitComposition(null);
            textBox.IsReadOnly = true;

            structured.SetCompositionText("q", 1);
            structured.ReplaceText(structured.Document.DocumentRange, "gone");
            structured.CommitComposition("r");

            Assert.Equal("abxy", textBox.Text);
            Assert.Null(structured.CompositionRange);
            Assert.True(structured.IsReadOnly);
        }

        [Fact]
        public void InputMethodClient_StructuredTextInput_Reports_ReadOnly_Changes()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "ab" };
            textBox.ApplyTemplate();
            var structured = GetStructured(textBox);

            var changes = 0;
            structured.IsReadOnlyChanged += (_, _) => changes++;

            Assert.False(structured.IsReadOnly);
            textBox.IsReadOnly = true;

            Assert.True(structured.IsReadOnly);
            Assert.Equal(1, changes);
        }

        [Fact]
        public void InputMethodClient_StructuredTextInput_A_Composition_Undoes_As_One_Step()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "", CaretIndex = 0 };
            textBox.ApplyTemplate();
            var structured = GetStructured(textBox);

            // Text typed earlier stays undoable once a composition has been committed after it.
            textBox.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = "a" });

            structured.SetCompositionText("k", 1);
            structured.SetCompositionText("か", 1);
            structured.SetCompositionText("かn", 2);
            structured.CommitComposition("かん");
            Assert.Equal("aかん", textBox.Text);

            textBox.Undo();
            Assert.Equal("a", textBox.Text);

            textBox.Undo();
            Assert.Equal(string.Empty, textBox.Text);
        }

        [Fact]
        public void InputMethodClient_StructuredTextInput_A_First_Composition_Undoes_As_One_Step()
        {
            using var _ = UnitTestApplication.Start(Services);

            // Setting Text clears the history, so the composition is the first edit to be recorded.
            var textBox = new TextBox { Template = CreateTemplate(), Text = "ab", CaretIndex = 2 };
            textBox.ApplyTemplate();
            var structured = GetStructured(textBox);

            structured.SetCompositionText("k", 1);
            structured.SetCompositionText("か", 1);
            structured.SetCompositionText("かn", 2);
            structured.CommitComposition("かん");
            Assert.Equal("abかん", textBox.Text);

            textBox.Undo();
            Assert.Equal("ab", textBox.Text);

            // A cancelled first composition leaves nothing to undo.
            textBox.Text = "ab";
            textBox.CaretIndex = 1;
            structured.SetCompositionText("か", 1);
            structured.SetCompositionText(null, 0);
            Assert.Equal("ab", textBox.Text);

            textBox.Undo();
            Assert.Equal("ab", textBox.Text);
        }

        [Fact]
        public void InputMethodClient_StructuredTextInput_Commit_Collapses_A_Clause_Selection()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "x", CaretIndex = 1 };
            textBox.ApplyTemplate();
            var structured = GetStructured(textBox);

            // An input method selects the clause it converts, here the last one, so the selection's active
            // end already sits where the commit puts the caret.
            structured.SetCompositionText("漢字を書く", 3);
            var scope = structured.Document.GetLinearScope(structured.Document.DocumentStart);
            structured.SetSelection(new TextSelectionRange(scope.GetPosition(4, LogicalDirection.Forward),
                scope.GetPosition(6, LogicalDirection.Forward)));
            Assert.Equal((4, 6), (textBox.SelectionStart, textBox.SelectionEnd));

            structured.CommitComposition("漢字を書く");

            Assert.Equal("x漢字を書く", textBox.Text);
            Assert.Equal(6, textBox.CaretIndex);
            Assert.Equal((6, 6), (textBox.SelectionStart, textBox.SelectionEnd));
        }

        [Fact]
        public void InputMethodClient_StructuredTextInput_Cancelling_Restores_What_The_Composition_Replaced()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "a word here", CaretIndex = 0 };
            textBox.ApplyTemplate();
            var structured = GetStructured(textBox);

            // Reconversion makes committed text the composition; cancelling must give it back, not delete it.
            structured.CompositionRange = structured.Document.GetLinearScope(structured.Document.DocumentStart).GetRange(2, 4);
            structured.SetCompositionText("ワード", 3);
            Assert.Equal("a ワード here", textBox.Text);

            structured.SetCompositionText(null, 0);

            Assert.Equal("a word here", textBox.Text);
            Assert.Null(structured.CompositionRange);

            // A fresh composition that is cancelled leaves nothing behind.
            textBox.CaretIndex = 0;
            structured.SetCompositionText("x", 1);
            structured.SetCompositionText(null, 0);
            Assert.Equal("a word here", textBox.Text);
        }

        [Fact]
        public void InputMethodClient_StructuredTextInput_The_Composition_Follows_Edits_Before_It()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "ab", CaretIndex = 2 };
            textBox.ApplyTemplate();
            var structured = GetStructured(textBox);

            structured.SetCompositionText("cd", 2);
            Assert.Equal((2, 4), ImeSpan(structured, structured.CompositionRange!));

            // The composition grows with each update and keeps covering exactly its own text.
            structured.SetCompositionText("cde", 3);
            Assert.Equal((2, 5), ImeSpan(structured, structured.CompositionRange!));
            Assert.Equal("cde", structured.Document.GetText(structured.CompositionRange!));
        }

        [Fact]
        public void InputMethodClient_StructuredTextInput_An_Outside_Edit_Ends_The_Composition()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "ab", CaretIndex = 2 };
            textBox.ApplyTemplate();
            var client = GetInputMethodClient(textBox);
            var structured = (IStructuredTextInput)client;

            var resets = 0;
            client.ResetRequested += (_, _) => resets++;

            structured.SetCompositionText("cd", 2);
            textBox.Text = "replaced";

            Assert.Null(structured.CompositionRange);
            Assert.Equal(1, resets);
        }

        [Fact]
        public void InputMethodClient_StructuredTextInput_SetCompositionText_Raises_CompositionChanged()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "text", CaretIndex = 4 };
            textBox.ApplyTemplate();
            var structured = GetStructured(textBox);

            var eventCount = 0;
            structured.CompositionChanged += (_, _) => eventCount++;

            structured.SetCompositionText("!", 1);
            structured.CommitComposition(null);

            Assert.Equal("text!", textBox.Text);
            Assert.Equal(2, eventCount);
            Assert.Null(structured.CompositionRange);
        }

        [Fact]
        public void InputMethodClient_StructuredTextInput_ReplaceText_Raises_One_CaretPositionChanged()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "abc", CaretIndex = 3 };
            textBox.ApplyTemplate();
            var structured = GetStructured(textBox);

            var eventCount = 0;
            structured.SelectionChanged += (_, _) => eventCount++;

            var end = structured.Document.DocumentEnd;
            structured.ReplaceText(structured.Document.GetRange(end, end), "!");

            Assert.Equal("abc!", textBox.Text);
            Assert.Equal(1, eventCount);
        }

        [Fact]
        public void InputMethodClient_StructuredTextInput_Selection_Keeps_Its_Direction()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "abcdef", CaretIndex = 6 };
            textBox.ApplyTemplate();
            var structured = GetStructured(textBox);

            var eventCount = 0;
            structured.SelectionChanged += (_, _) => eventCount++;

            var scope = structured.Document.GetLinearScope(structured.Document.DocumentStart);
            structured.SetSelection(new TextSelectionRange(scope.GetPosition(4, LogicalDirection.Forward), scope.GetPosition(1, LogicalDirection.Forward)));

            Assert.Equal(4, textBox.SelectionStart);
            Assert.Equal(1, textBox.SelectionEnd);
            Assert.Equal(1, textBox.CaretIndex);
            Assert.True(structured.GetSelection().IsReversed);
            Assert.Equal(1, eventCount);
        }

        [Fact]
        public void InputMethodClient_StructuredTextInput_Character_Hit_Covers_A_Whole_Character()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "\U0001F600" };

            var impl = CreateMockTopLevelImpl();
            var topLevel = new TestTopLevel(impl.Object) { Template = CreateTopLevelTemplate() };
            topLevel.Content = textBox;
            topLevel.ApplyTemplate();
            topLevel.LayoutManager.ExecuteInitialLayoutPass();
            textBox.Focus();
            var structured = GetStructured(textBox);

            var rect = structured.GetFirstRectForRange(structured.Document.DocumentRange);
            var hit = structured.GetCharacterRangeAtPoint(new Point(rect.X + 1, rect.Center.Y));

            Assert.NotNull(hit);
            Assert.Equal((0, 2), ImeSpan(structured, hit!));

            // The trailing half still belongs to the character under the point.
            textBox.Text = "ab";
            topLevel.LayoutManager.ExecuteLayoutPass();
            rect = structured.GetFirstRectForRange(structured.Document.GetLinearScope(structured.Document.DocumentStart).GetRange(0, 1));
            hit = structured.GetCharacterRangeAtPoint(new Point(rect.X + rect.Width * 0.75, rect.Center.Y));

            Assert.Equal((0, 1), ImeSpan(structured, hit!));
        }

        [Fact]
        public void Text_Input_During_A_Composition_Replaces_It()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "ab", CaretIndex = 2 };
            textBox.ApplyTemplate();
            var client = GetInputMethodClient(textBox);

            // Some input methods deliver the result as typed text before they clear the preedit.
            client.SetPreeditText("zhong", 5);
            RaiseTextInput(textBox, "中");
            client.SetPreeditText(null, null);

            Assert.Equal("ab中", textBox.Text);
            Assert.Equal(3, textBox.CaretIndex);

            textBox.Undo();
            Assert.Equal("ab", textBox.Text);
        }

        [Fact]
        public void Text_Input_Does_Not_Replace_Committed_Text_Marked_As_The_Composition()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "word", CaretIndex = 4 };
            textBox.ApplyTemplate();
            var structured = GetStructured(textBox);

            structured.CompositionRange = structured.Document.DocumentRange;
            RaiseTextInput(textBox, "s");

            Assert.Equal("words", textBox.Text);
            Assert.Null(structured.CompositionRange);
        }

        [Theory]
        [InlineData(1, 4)]
        [InlineData(4, 1)]
        public void Cancelling_A_Composition_Restores_The_Selection_It_Replaced(int anchor, int active)
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "afoob" };
            textBox.ApplyTemplate();
            textBox.SelectionStart = anchor;
            textBox.SelectionEnd = active;
            var client = GetInputMethodClient(textBox);

            client.SetPreeditText("x", 1);
            client.SetPreeditText(null, null);

            Assert.Equal("afoob", textBox.Text);
            Assert.Equal((anchor, active), (textBox.SelectionStart, textBox.SelectionEnd));

            // A backend that clears the preedit and then types the result replaces the selection.
            client.SetPreeditText("x", 1);
            client.SetPreeditText(null, null);
            RaiseTextInput(textBox, "y");

            Assert.Equal("ayb", textBox.Text);
        }

        [Fact]
        public void The_Surrounding_Text_Leaves_Out_The_Composition()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "afoob" };
            textBox.ApplyTemplate();
            textBox.SelectionStart = 1;
            textBox.SelectionEnd = 4;
            var client = GetInputMethodClient(textBox);

            var textChanges = 0;
            var selectionChanges = 0;
            client.SurroundingTextChanged += (_, _) => textChanges++;
            client.SelectionChanged += (_, _) => selectionChanges++;

            client.SetPreeditText("か", 1);
            client.SetPreeditText("かん", 2);

            Assert.Equal("aかんb", textBox.Text);
            Assert.Equal("afoob", client.SurroundingText);
            Assert.Equal(new TextSelection(1, 4), client.Selection);
            Assert.Equal((0, 0), (textChanges, selectionChanges));

            ((IStructuredTextInput)client).CommitComposition("漢");

            Assert.Equal("a漢b", client.SurroundingText);
            Assert.Equal(new TextSelection(2, 2), client.Selection);
            Assert.Equal((1, 1), (textChanges, selectionChanges));
        }

        [Fact]
        public void Marking_Another_Range_While_Composing_Keeps_The_Composed_Text()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "ab", CaretIndex = 0 };
            textBox.ApplyTemplate();
            var client = GetInputMethodClient(textBox);
            var structured = (IStructuredTextInput)client;

            var textChanges = 0;
            client.SurroundingTextChanged += (_, _) => textChanges++;

            structured.SetCompositionText("xy", 2);
            structured.CompositionRange = structured.Document.GetLinearScope(structured.Document.DocumentStart).GetRange(2, 2);

            Assert.Equal("xyab", client.SurroundingText);
            Assert.Equal(new TextSelection(2, 2), client.Selection);
            Assert.Equal(1, textChanges);

            structured.SetCompositionText("c", 1);
            structured.SetCompositionText(null, 0);

            Assert.Equal("xyab", textBox.Text);
            Assert.Equal((2, 2), (textBox.SelectionStart, textBox.SelectionEnd));
        }

        [Fact]
        public void Selecting_In_The_Surrounding_Text_Skips_The_Composition()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "abcd", CaretIndex = 2 };
            textBox.ApplyTemplate();
            var client = GetInputMethodClient(textBox);

            client.SetPreeditText("xyz", 3);
            client.Selection = new TextSelection(1, 3);

            Assert.Equal("abxyzcd", textBox.Text);
            Assert.Equal((1, 6), (textBox.SelectionStart, textBox.SelectionEnd));
        }

        [Fact]
        public void A_Composition_Tracks_Only_What_The_Control_Kept_Of_It()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new DigitsTextBox { Template = CreateTemplate(), Text = "12", CaretIndex = 0 };
            textBox.ApplyTemplate();
            var client = GetInputMethodClient(textBox);
            var structured = (IStructuredTextInput)client;

            client.SetPreeditText("a", 1);
            Assert.Equal("12", textBox.Text);
            Assert.Equal((0, 0), ImeSpan(structured, structured.CompositionRange!));

            client.SetPreeditText("a3b", 3);
            Assert.Equal("312", textBox.Text);
            Assert.Equal((0, 1), ImeSpan(structured, structured.CompositionRange!));

            client.SetPreeditText(null, null);
            Assert.Equal("12", textBox.Text);
        }

        [Theory]
        [InlineData("abcdefgh", 5)]
        [InlineData("a\nbdefgh", 0)]
        public void Cancelling_A_Composition_Restores_Text_The_Input_Rules_Would_Cut(string text, int maxLength)
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), MaxLength = maxLength, Text = text };
            textBox.ApplyTemplate();
            textBox.SelectionStart = 0;
            textBox.SelectionEnd = 3;
            var client = GetInputMethodClient(textBox);

            client.SetPreeditText("x", 1);
            client.SetPreeditText(null, null);

            Assert.Equal(text, textBox.Text);
        }

        [Fact]
        public void Undo_Keeps_The_Original_Text_When_A_Candidate_Equals_It()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "", CaretIndex = 0 };
            textBox.ApplyTemplate();
            var structured = GetStructured(textBox);

            RaiseTextInput(textBox, "word");

            structured.CompositionRange = structured.Document.DocumentRange;
            structured.SetCompositionText("ワード", 3);
            structured.SetCompositionText("word", 4);
            structured.SetCompositionText("words", 5);
            structured.CommitComposition(null);

            textBox.Undo();
            Assert.Equal("word", textBox.Text);
        }

        [Fact]
        public void Undo_Works_When_The_First_Candidate_Equals_The_Original_Text()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "word", CaretIndex = 4 };
            textBox.ApplyTemplate();
            var structured = GetStructured(textBox);

            structured.CompositionRange = structured.Document.DocumentRange;
            structured.SetCompositionText("word", 4);
            structured.SetCompositionText("words", 5);
            structured.CommitComposition(null);

            textBox.Undo();
            Assert.Equal("word", textBox.Text);
        }

        [Fact]
        public void Changing_The_Composition_Text_Drops_The_Old_Clause_Decorations()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "tail", CaretIndex = 0 };
            textBox.ApplyTemplate();
            var structured = GetStructured(textBox);

            structured.SetCompositionText("abcdef", 6);
            structured.SetInputDecorations(new[]
            {
                new TextInputDecoration(structured.CompositionRange!, TextInputDecorationKind.Converted)
            });

            // Moving the caret alone keeps the clauses.
            structured.SetCompositionText("abcdef", 2);
            Assert.Single(structured.InputDecorations);

            structured.SetCompositionText("ab", 2);
            Assert.Empty(structured.InputDecorations);
        }

        [Fact]
        public void A_Clause_Foreground_Colors_Its_Text()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "ab", CaretIndex = 2 };
            textBox.ApplyTemplate();
            var structured = GetStructured(textBox);
            var presenter = GetPresenter(textBox);

            structured.SetCompositionText("cd", 2);
            structured.SetInputDecorations(new[]
            {
                new TextInputDecoration(structured.CompositionRange!, TextInputDecorationKind.ConvertedTarget,
                    Foreground: Colors.White, Background: Colors.Navy)
            });

            Assert.Equal(("cd", Colors.White), ColoredRun(presenter));

            structured.CommitComposition(null);
            Assert.NotEqual(Colors.White, ColoredRun(presenter).Color);

            static (string Text, Color? Color) ColoredRun(TextPresenter presenter)
            {
                var run = presenter.TextLayout.TextLines[0].TextRuns.OfType<ShapedTextRun>().Last();
                return (run.Text.ToString(), (run.Properties.ForegroundBrush as ISolidColorBrush)?.Color);
            }
        }

        [Theory]
        [InlineData(TextInputDecorationKind.Input, TextInputUnderline.Wavy, true)]
        [InlineData(TextInputDecorationKind.InputError, TextInputUnderline.None, true)]
        [InlineData(TextInputDecorationKind.InputError, TextInputUnderline.Single, false)]
        [InlineData(TextInputDecorationKind.Input, TextInputUnderline.None, false)]
        public void Wavy_And_Error_Clauses_Draw_A_Wavy_Underline(
            TextInputDecorationKind kind, TextInputUnderline underline, bool wavy)
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "", CaretIndex = 0 };
            textBox.ApplyTemplate();
            var structured = GetStructured(textBox);
            var presenter = GetPresenter(textBox);

            structured.SetCompositionText("cd", 2);
            structured.SetInputDecorations(new[]
            {
                new TextInputDecoration(structured.CompositionRange!, kind, Underline: underline)
            });

            var drawing = new DrawingGroup();
            using (var context = drawing.Open())
            {
                presenter.Render(context);
            }

            var underlines = drawing.Children.OfType<GeometryDrawing>().Where(x => x.Pen is not null).ToList();
            Assert.Single(underlines);
            Assert.Equal(wavy, underlines[0].Geometry!.Bounds.Height > 0);
        }

        private static void RaiseTextInput(TextBox textBox, string text)
            => textBox.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = text });

        private static TextPresenter GetPresenter(TextBox textBox)
            => (TextPresenter)textBox.GetTemplateDescendants().OfType<ScrollViewer>().Single().Content!;

        private sealed class DigitsTextBox : TextBox
        {
            protected override Type StyleKeyOverride => typeof(TextBox);

            protected override string? CoerceText(string? value)
                => base.CoerceText(value is null ? null : string.Concat(value.Where(char.IsDigit)));
        }

        [Fact]
        public void SetPreeditText_Composes_In_Document()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "hello", CaretIndex = 5 };
            textBox.ApplyTemplate();

            var client = GetInputMethodClient(textBox);
            var structured = Assert.IsAssignableFrom<IStructuredTextInput>(client);

            client.SetPreeditText("かん", 2);

            Assert.Equal("helloかん", textBox.Text);
            Assert.Equal("かん", structured.Document.GetText(structured.CompositionRange!));
            Assert.Equal((5, 7), ImeSpan(structured, structured.CompositionRange!));
            Assert.Equal(7, textBox.CaretIndex);

            client.SetPreeditText(null, null);

            Assert.Equal("hello", textBox.Text);
            Assert.Null(structured.CompositionRange);
        }

        [Fact]
        public void Composition_Commit_Keeps_Text_And_Clears_The_Region()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "", CaretIndex = 0 };
            textBox.ApplyTemplate();

            var client = GetInputMethodClient(textBox);
            var structured = Assert.IsAssignableFrom<IStructuredTextInput>(client);

            client.SetPreeditText("かん", 2);
            structured.CommitComposition(null);

            Assert.Equal("かん", textBox.Text);
            Assert.Null(structured.CompositionRange);
        }

        [Fact]
        public void Composition_Events_Flow_Text_Then_Composition_Then_Caret()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "hello", CaretIndex = 5 };
            textBox.ApplyTemplate();

            var client = GetInputMethodClient(textBox);
            var structured = Assert.IsAssignableFrom<IStructuredTextInput>(client);

            var events = new List<string>();
            structured.Document.TextChanged += (_, _) => events.Add("text");
            structured.CompositionChanged += (_, _) => events.Add("composition");
            structured.SelectionChanged += (_, _) => events.Add("caret");

            client.SetPreeditText("かん", 2);

            // The document mutates first (so every subsequent reader sees consistent
            // text), then the composition region reports, then the caret, once.
            Assert.Equal(new[] { "text", "composition", "caret" }, events);
        }

        private static IStructuredTextInput GetStructured(TextBox textBox)
            => Assert.IsAssignableFrom<IStructuredTextInput>(GetInputMethodClient(textBox));

        private static int ImeOffset(ITextView nav, ITextPointer position)
            => nav.Document.GetLinearScope(position).GetOffset(position);

        private static (int Start, int End) ImeSpan(ITextView nav, ITextRange range)
            => (ImeOffset(nav, range.Start), ImeOffset(nav, range.End));

        [Fact]
        public void DeliverComposition_Composes_In_The_Document_Of_A_Structured_Client()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "ab", CaretIndex = 2 };
            textBox.ApplyTemplate();

            var client = GetInputMethodClient(textBox);

            // A structured client still reports preedit support, so backends gating on it keep
            // delivering composition text.
            Assert.True(client.SupportsPreedit);

            client.DeliverComposition("かな", 2);
            Assert.Equal("abかな", textBox.Text);
            Assert.NotNull(((IStructuredTextInput)client).CompositionRange);

            client.DeliverComposition(null, null);
            Assert.Equal("ab", textBox.Text);
        }

        [Fact]
        public void CommitComposition_Commits_A_Structured_Client_In_One_Change()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "ab", CaretIndex = 2 };
            textBox.ApplyTemplate();

            var client = GetInputMethodClient(textBox);
            client.DeliverComposition("かな", 2);

            var changes = 0;
            ((IStructuredTextInput)client).Document.TextChanged += (_, _) => changes++;

            Assert.True(client.CommitComposition("仮名"));

            Assert.Equal("ab仮名", textBox.Text);
            Assert.Equal(1, changes);
            Assert.Null(((IStructuredTextInput)client).CompositionRange);
        }

        [Fact]
        public void CommitComposition_Leaves_A_Legacy_Client_To_The_Caller()
        {
            var client = new Mock<TextInputMethodClient>();
            client.SetupGet(c => c.SupportsPreedit).Returns(true);

            // The caller then sends the result as text input, as it did before.
            Assert.False(client.Object.CommitComposition("x"));
            client.Verify(c => c.SetPreeditText(null, null));
        }

        [Theory]
        [InlineData("")]
        [InlineData(null)]
        public void CommitComposition_Without_A_Result_Cancels_The_Composition(string? result)
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "ab", CaretIndex = 2 };
            textBox.ApplyTemplate();

            var client = GetInputMethodClient(textBox);
            client.DeliverComposition("かな", 2);

            Assert.True(client.CommitComposition(result));

            Assert.Equal("ab", textBox.Text);
            Assert.Null(((IStructuredTextInput)client).CompositionRange);
        }

        [Theory]
        [InlineData("仮名", "仮名")]
        [InlineData(null, "かな")]
        public void A_Composition_Result_Can_Be_Rejected_By_A_TextInput_Handler(string? result, string expected)
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox
            {
                Template = CreateTemplate(), Text = "abcd", SelectionStart = 1, SelectionEnd = 3
            };
            textBox.ApplyTemplate();

            var inputs = new List<string?>();
            textBox.AddHandler(InputElement.TextInputEvent, (_, e) =>
            {
                inputs.Add(e.Text);
                e.Handled = true;
            }, RoutingStrategies.Tunnel);

            var structured = GetStructured(textBox);
            structured.SetCompositionText("かな", 2);
            structured.CommitComposition(result);

            Assert.Equal(new[] { expected }, inputs);
            Assert.Equal("abcd", textBox.Text);
            Assert.Equal((1, 3), (textBox.SelectionStart, textBox.SelectionEnd));
            Assert.Null(structured.CompositionRange);
        }

        [Fact]
        public void A_Composition_Result_Is_Raised_As_Text_Input_Once()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "x", CaretIndex = 1 };
            textBox.ApplyTemplate();

            var inputs = new List<string?>();
            textBox.AddHandler(InputElement.TextInputEvent, (_, e) => inputs.Add(e.Text),
                RoutingStrategies.Bubble, handledEventsToo: true);

            var structured = GetStructured(textBox);

            structured.CommitComposition("a");
            structured.SetCompositionText("かな", 1);
            structured.CommitComposition(null);

            Assert.Equal(new[] { "a", "かな" }, inputs);
            Assert.Equal("xaかな", textBox.Text);
            // Ending the composition with its text as it is leaves the caret where it was.
            Assert.Equal(3, textBox.CaretIndex);

            structured.SetCompositionText("k", 1);
            structured.CommitComposition("漢");
            Assert.Equal(new[] { "a", "かな", "漢" }, inputs);
            Assert.Equal("xaか漢な", textBox.Text);

            // Marking committed text and letting go of it types nothing.
            var scope = structured.Document.GetLinearScope(structured.Document.DocumentStart);
            structured.CompositionRange = scope.GetRange(0, 2);
            structured.CommitComposition(null);
            Assert.Equal(3, inputs.Count);

            structured.CompositionRange = scope.GetRange(0, 2);
            structured.CommitComposition("Z");
            Assert.Equal("Zか漢な", textBox.Text);
            Assert.Equal(1, textBox.CaretIndex);
        }

        [Fact]
        public void A_TextInput_Handler_Can_Insert_Something_Else_For_A_Composition_Result()
        {
            using var _ = UnitTestApplication.Start(Services);

            var textBox = new TextBox { Template = CreateTemplate(), Text = "x", CaretIndex = 1 };
            textBox.ApplyTemplate();
            textBox.AddHandler(InputElement.TextInputEvent, (_, e) =>
            {
                textBox.Text = "other";
                e.Handled = true;
            }, RoutingStrategies.Tunnel);

            var structured = GetStructured(textBox);
            structured.SetCompositionText("かな", 2);
            structured.CommitComposition("仮名");

            Assert.Equal("other", textBox.Text);
            Assert.Null(structured.CompositionRange);
        }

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
