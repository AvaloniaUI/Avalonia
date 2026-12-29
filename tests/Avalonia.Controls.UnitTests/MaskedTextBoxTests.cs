using System;
using System.Collections.Generic;
using System.Globalization;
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
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.UnitTests;
using Moq;
using Xunit;

namespace Avalonia.Controls.UnitTests
{
    [InvariantCulture]
    public class MaskedTextBoxTests : ScopedTestBase
    {
        [Fact]
        public void Composing_Leaves_The_Masked_Text_Alone_Until_The_Commit()
        {
            using var _ = Start(Services);

            var target = new MaskedTextBox { Template = CreateTemplate(), Mask = "000", Text = "12" };
            target.ApplyTemplate();
            target.CaretIndex = 0;

            var args = new TextInputMethodClientRequestedEventArgs
            {
                RoutedEvent = InputElement.TextInputMethodClientRequestedEvent
            };
            target.RaiseEvent(args);
            var client = args.Client!;
            var presenter = target.GetTemplateDescendants().OfType<TextPresenter>().Single();

            // The preedit is drawn over the mask, which may reject it, and never edits the text.
            client.SetPreeditText("か", 1);
            Assert.Equal("12_", target.Text);
            Assert.Equal("か", presenter.PreeditText);

            client.SetPreeditText(null, null);
            Assert.Equal("12_", target.Text);
            Assert.True(string.IsNullOrEmpty(presenter.PreeditText));

            // A commit follows the mask like typed text.
            target.CaretIndex = 2;
            client.SetPreeditText("さん", 2);
            ((IStructuredTextInput)client).CommitComposition("x");
            Assert.Equal("12_", target.Text);
            Assert.True(string.IsNullOrEmpty(presenter.PreeditText));

            client.SetPreeditText("さん", 2);
            ((IStructuredTextInput)client).CommitComposition("3");
            Assert.Equal("123", target.Text);
        }

        [Fact]
        public void A_Masked_Composition_Is_Tracked_And_Its_Result_Replaces_The_Range()
        {
            using var _ = Start(Services);

            var target = new MaskedTextBox { Template = CreateTemplate(), Mask = "0000", Text = "123" };
            target.ApplyTemplate();
            target.CaretIndex = 3;

            var args = new TextInputMethodClientRequestedEventArgs
            {
                RoutedEvent = InputElement.TextInputMethodClientRequestedEvent
            };
            target.RaiseEvent(args);
            var client = args.Client!;
            var structured = (IStructuredTextInput)client;
            var scope = structured.Document.GetLinearScope(structured.Document.DocumentStart);
            var resets = 0;
            client.ResetRequested += (_, _) => resets++;

            // Backends read from the range whether a composition is active.
            structured.SetCompositionText("よん", 2);
            Assert.True(structured.CompositionRange is { IsEmpty: true });
            Assert.Equal("123_", client.SurroundingText);

            // The result can arrive as typed text first. That is no outside edit to reset the input method for.
            target.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = "4" });
            client.SetPreeditText(null, null);
            Assert.Equal("1234", target.Text);
            Assert.Null(structured.CompositionRange);
            Assert.Equal(0, resets);

            // Emptying a composition leaves nothing to commit.
            structured.SetCompositionText("よん", 2);
            structured.CommitComposition(string.Empty);
            structured.CommitComposition(null);
            Assert.Equal("1234", target.Text);

            // Marked text is replaced by the result, or stays when there is none.
            structured.CompositionRange = scope.GetRange(0, 2);
            structured.CommitComposition(null);
            Assert.Equal("1234", target.Text);

            structured.CompositionRange = scope.GetRange(0, 2);
            structured.SetCompositionText("9", 1);
            Assert.Equal("1234", target.Text);
            structured.CommitComposition("9");
            Assert.Equal("934_", target.Text);

            structured.ReplaceText(structured.Document.GetLinearScope(structured.Document.DocumentStart).GetRange(0, 1), "8");
            Assert.Equal("834_", target.Text);
        }

        [Fact]
        public void Opening_Context_Menu_Does_not_Lose_Selection()
        {
            using (Start(FocusServices))
            {
                var target1 = new MaskedTextBox
                {
                    Template = CreateTemplate(),
                    Text = "1234",
                    ContextMenu = new TestContextMenu()
                };

                var target2 = new MaskedTextBox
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
        public void Opening_Context_Flyout_Does_not_Lose_Selection()
        {
            using (Start(FocusServices))
            {
                var target1 = new MaskedTextBox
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
                TextBox.TextProperty.GetMetadata(typeof(MaskedTextBox)).DefaultBindingMode);
        }

        [Fact]
        public void CaretIndex_Can_Moved_To_Position_After_The_End_Of_Text_With_Arrow_Key()
        {
            using (Start())
            {
                var target = new MaskedTextBox
                {
                    Template = CreateTemplate(),
                    Text = "1234"
                };

                target.ApplyTemplate();
                target.CaretIndex = 3;
                target.Measure(Size.Infinity);

                RaiseKeyEvent(target, Key.Right, 0);

                Assert.Equal(4, target.CaretIndex);
            }
        }

        [Fact]
        public void Press_Ctrl_A_Select_All_Text()
        {
            using (Start())
            {
                var target = new MaskedTextBox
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
            using (Start())
            {
                var target = new MaskedTextBox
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
            using (Start())
            {
                var target = new MaskedTextBox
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
            using (Start())
            {
                MaskedTextBox textBox = new MaskedTextBox
                {
                    Template = CreateTemplate(),
                    Text = "First Second Third Fourth",
                    CaretIndex = 5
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
            using (Start())
            {
                var textBox = new MaskedTextBox
                {
                    Template = CreateTemplate(),
                    Text = "First Second Third Fourth",
                    CaretIndex = 19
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
            using (Start())
            {
                var textBox = new MaskedTextBox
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
            using (Start())
            {
                var target = new MaskedTextBox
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
            using (Start())
            {
                var target = new MaskedTextBox
                {
                    Template = CreateTemplate(),
                    AcceptsReturn = false,
                    Text = "1234"
                };

                RaiseKeyEvent(target, Key.Enter, 0);

                Assert.Equal("1234", target.Text);
            }
        }

        [Fact]
        public void Press_Enter_Add_Default_Newline()
        {
            using (Start())
            {
                var target = new MaskedTextBox
                {
                    Template = CreateTemplate(),
                    AcceptsReturn = true
                };
                
                target.ApplyTemplate();

                RaiseKeyEvent(target, Key.Enter, 0);

                Assert.Equal(Environment.NewLine, target.Text);
            }
        }

        [Theory]
        [InlineData("00/00/0000", "12102000", "12/10/2000")]
        [InlineData("LLLL", "дбs", "____")]
        [InlineData("AA", "Ü1", "__")]
        public void AsciiOnly_Should_Not_Accept_Non_Ascii(string mask, string textEventArg, string expected)
        {
            using (Start())
            {
                var target = new MaskedTextBox
                {
                    Template = CreateTemplate(),
                    Mask = mask,
                    AsciiOnly = true
                };

                RaiseTextEvent(target, textEventArg);

                Assert.Equal(expected, target.Text);
            }
        }

        [Fact]
        public void Programmatically_Set_Text_Should_Not_Be_Removed_On_Key_Press()
        {
            using (Start())
            {
                var target = new MaskedTextBox
                {
                    Template = CreateTemplate(),
                    Mask = "00:00:00.000",
                    Text = "12:34:56.000"
                };

                target.CaretIndex = target.Text.Length;
                RaiseKeyEvent(target, Key.Back, 0);

                Assert.Equal("12:34:56.00_", target.Text);
            }
        }

        [Fact]
        public void Invalid_Programmatically_Set_Text_Should_Be_Rejected()
        {
            using (Start())
            {
                var target = new MaskedTextBox
                {
                    Template = CreateTemplate(),
                    Mask = "00:00:00.000",
                    Text = "12:34:560000"
                };

                Assert.Equal("__:__:__.___", target.Text);
            }
        }

        [Theory]
        [InlineData("00/00/0000", "12102000", "**/**/****")]
        [InlineData("LLLL", "дбs", "***_")]
        [InlineData("AA#00", "S2 33", "**_**")]
        public void PasswordChar_Should_Hide_User_Input(string mask, string textEventArg, string expected)
        {
            using (Start())
            {
                var target = new MaskedTextBox
                {
                    Template = CreateTemplate(),
                    Mask = mask,
                    PasswordChar = '*'
                };

                RaiseTextEvent(target, textEventArg);

                Assert.Equal(expected, target.Text);
            }
        }

        [Theory]
        [InlineData("00/00/0000", "12102000", "12/10/2000")]
        [InlineData("LLLL", "дбs", "дбs_")]
        [InlineData("AA#00", "S2 33", "S2_33")]
        public void Mask_Should_Work_Correctly(string mask, string textEventArg, string expected)
        {
            using (Start())
            {
                var target = new MaskedTextBox
                {
                    Template = CreateTemplate(),
                    Mask = mask
                };

                RaiseTextEvent(target, textEventArg);

                Assert.Equal(expected, target.Text);
            }
        }

        [Fact]
        public void Press_Enter_Add_Custom_Newline()
        {
            using (Start())
            {
                var target = new MaskedTextBox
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
            using (Start())
            {
                var target = new MaskedTextBox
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
            using (Start())
            {
                var target = new MaskedTextBox
                {
                    Template = CreateTemplate(),
                    Text = "0123456789"
                };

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
            using (Start())
            {
                var target = new MaskedTextBox
                {
                    Template = CreateTemplate(),
                    Text = "0123456789"
                };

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
            using (Start())
            {
                var target = new MaskedTextBox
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
            using (Start())
            {
                var target = new MaskedTextBox
                {
                    Template = CreateTemplate(),
                    Text = "0123456789"
                };

                Assert.True(target.SelectedText == "");

                target.SelectionStart = 2;
                target.SelectionEnd = 4;

                Assert.True(target.SelectedText == "23");
            }
        }

        [Fact]
        public void SelectedText_EditsText()
        {
            using (Start())
            {
                var target = new MaskedTextBox
                {
                    Template = CreateTemplate(),
                    Text = "0123"
                };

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
            using (Start())
            {
                var target = new MaskedTextBox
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
            using (Start())
            {
                var target = new MaskedTextBox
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
            using (Start())
            {
                var target = new MaskedTextBox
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
            using (Start(FocusServices))
            {
                var target1 = new MaskedTextBox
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
            using (Start(FocusServices))
            {
                var target1 = new MaskedTextBox
                {
                    Template = CreateTemplate(),
                    Text = "1234"
                };
                var target2 = new MaskedTextBox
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
            using (Start(FocusServices))
            {
                var target1 = new MaskedTextBox
                {
                    Template = CreateTemplate(),
                    Text = "1234"
                };
                var target2 = new MaskedTextBox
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
            using (Start(FocusServices))
            {
                var target1 = new MaskedTextBox
                {
                    Template = CreateTemplate(),
                    Text = "1234",
                    PasswordChar = '*'
                };
                var target2 = new MaskedTextBox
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
            using (Start())
            {
                var source = new Class1 { Bar = "bar" };
                var target = new MaskedTextBox { DataContext = source };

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
            using (Start())
            {
                var target = new MaskedTextBox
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

                target.ApplyTemplate();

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
        [InlineData(typeof(TimeoutException))]
        [InlineData(typeof(OperationCanceledException))]
        [InlineData(typeof(UnauthorizedAccessException))]
        [InlineData(typeof(COMException))]
        public void Paste_Does_Not_Change_Text_When_Clipboard_Fails(Type exceptionType)
        {
            using (Start())
            {
                var clipboardImpl = new ThrowingClipboardImplStub(exceptionType);
                var target = new MaskedTextBox
                {
                    Template = CreateTemplate(),
                    Mask = "00:00",
                    Text = "12:34"
                };

                var topLevel = new TestTopLevel(CreateMockTopLevelImpl(clipboardImpl).Object)
                {
                    Template = CreateTopLevelTemplate(),
                    Content = target
                };

                topLevel.ApplyTemplate();
                topLevel.LayoutManager.ExecuteInitialLayoutPass();
                target.ApplyTemplate();

                var messages = new List<string>();

                using (TestLogSink.Start((_, _, _, messageTemplate, _) => messages.Add(messageTemplate)))
                {
                    using var syncContext = UnitTestSynchronizationContext.Begin();

                    RaiseKeyEvent(target, Key.V, KeyModifiers.Control);

                    Assert.Null(Record.Exception(syncContext.ExecutePostedCallbacks));
                }

                Assert.Equal(1, clipboardImpl.TryGetDataCount);
                Assert.Equal("12:34", target.Text);
                Assert.False(target.CanUndo);
                Assert.Equal(["Failed to read text from clipboard: {Error}"], messages);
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
            using (Start())
            {
                var target = new MaskedTextBox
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

                target.SelectionStart = 1;
                target.SelectionEnd = 3;

                RaiseKeyEvent(target, key, modifiers);
                RaiseKeyEvent(target, Key.Z, KeyModifiers.Control); // undo
                Assert.Equal("0123", target.Text);
            }
        }

        [Fact]
        public void Invalid_Text_Is_Coerced_Without_Raising_Intermediate_Change()
        {
            using (Start())
            {
                var target = new MaskedTextBox
                {
                    Template = CreateTemplate()
                };

                var impl = CreateMockTopLevelImpl();
                var topLevel = new TestTopLevel(impl.Object) {
                    Template = CreateTopLevelTemplate(),
                    Content = target
                };
                topLevel.ApplyTemplate();
                topLevel.LayoutManager.ExecuteInitialLayoutPass();

                var texts = new System.Collections.Generic.List<string>();

                target.PropertyChanged += (_, e) =>
                {
                    if (e.Property == TextBox.TextProperty)
                        texts.Add(e.GetNewValue<string>());
                };

                target.Mask = "000";

                target.Text = "123";
                target.Text = "abc";

                Assert.Equal(["___", "123"], texts);
            }
        }

        [Fact]
        public void Focusing_And_Unfocusing_Does_Not_Create_Undo_Operation()
        {
            using (Start(FocusServices))
            {
                var target = new MaskedTextBox
                {
                    Template = CreateTemplate(),
                    Mask = "000",
                    HidePromptOnLeave = true,
                    Text = "123"
                };

                var other = new MaskedTextBox { Template = CreateTemplate() };

                var sp = new StackPanel();
                sp.Children.Add(target);
                sp.Children.Add(other);

                target.ApplyTemplate();
                other.ApplyTemplate();

                var root = new TestRoot() { Child = sp };

                target.Focus();
                other.Focus();

                Assert.False(target.CanUndo);
            }
        }

        [Fact]
        public void Masked_Edit_Remains_Undoable()
        {
            using (Start(FocusServices))
            {
                var target = new MaskedTextBox
                {
                    Template = CreateTemplate(),
                    Mask = "000",
                    Text = "123"
                };

                target.ApplyTemplate();

                var root = new TestRoot() { Child = target };

                target.Focus();
                target.CaretIndex = 3;

                RaiseKeyEvent(target, Key.Back, KeyModifiers.None);

                Assert.Equal("12_", target.Text);
                Assert.True(target.CanUndo);

                target.Undo();

                Assert.Equal("123", target.Text);
            }
        }

        [Fact]
        public void External_Replacement_After_Masked_Edit_Clears_Undo_History()
        {
            using (Start(FocusServices))
            {
                var target = new MaskedTextBox
                {
                    Template = CreateTemplate(),
                    Mask = "000",
                    Text = "123"
                };

                target.ApplyTemplate();

                var root = new TestRoot() { Child = target };

                target.Focus();
                target.CaretIndex = 3;

                RaiseKeyEvent(target, Key.Back, KeyModifiers.None);

                Assert.True(target.CanUndo);

                target.Text = "456";

                Assert.False(target.CanUndo);
                Assert.False(target.CanRedo);
            }
        }

        [Fact]
        public void Clear_And_SelectedText_Replacement_Remain_Undoable()
        {
            using (Start(FocusServices))
            {
                var target = new MaskedTextBox
                {
                    Template = CreateTemplate(),
                    Mask = "000",
                    Text = "123"
                };

                target.ApplyTemplate();

                var root = new TestRoot() { Child = target };

                target.Focus();

                target.Clear();
                Assert.True(target.CanUndo);

                target.Undo();
                target.SelectionStart = 0;
                target.SelectionEnd = 1;
                target.SelectedText = "9";

                Assert.True(target.CanUndo);
            }
        }

        [Fact]
        public void Default_Culture_Uses_Current_Culture_When_Mask_Is_Set()
        {
            using var app = Start();

            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            var target1 = new MaskedTextBox { Mask = "0.0" };

            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            var target2 = new MaskedTextBox { Mask = "0.0" };

            Assert.Equal("fr-FR", target1.MaskProvider?.Culture.Name);
            Assert.Equal("_,_", target1.Text);
            Assert.Equal("en-US", target2.MaskProvider?.Culture.Name);
            Assert.Equal("_._", target2.Text);
        }

        [Fact]
        public void Culture_Defaults_To_Current_Culture_At_Creation()
        {
            using var app = Start();

            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            var target1 = new MaskedTextBox();

            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            var target2 = new MaskedTextBox();

            Assert.Equal("fr-FR", target1.Culture?.Name);
            Assert.Equal("en-US", target2.Culture?.Name);
        }

        [Fact]
        public void Explicit_Culture_Overrides_Current_Culture()
        {
            using var app = Start();

            var target = new MaskedTextBox
            {
                Culture = CultureInfo.GetCultureInfo("fr-FR"),
                Mask = "0.0"
            };

            Assert.Equal("fr-FR", target.MaskProvider?.Culture.Name);
            Assert.Equal("_,_", target.Text);
        }

        private static TestServices FocusServices => TestServices.MockThreadingInterface.With(
            keyboardDevice: () => new KeyboardDevice(),
            keyboardNavigation: () => new KeyboardNavigationHandler(),
            inputManager: new InputManager(),
            renderInterface: new HeadlessPlatformRenderInterface(),
            fontManagerImpl: new HeadlessFontManagerStub(),
            textShaperImpl: new HarfBuzzTextShaper(),
            standardCursorFactory: Mock.Of<ICursorFactory>());

        private static TestServices Services => TestServices.MockThreadingInterface.With(
            renderInterface: new HeadlessPlatformRenderInterface(),
            standardCursorFactory: Mock.Of<ICursorFactory>(),
            textShaperImpl: new HarfBuzzTextShaper(),
            fontManagerImpl: new HeadlessFontManagerStub());

        private static IControlTemplate CreateTemplate()
        {
            return new FuncControlTemplate<MaskedTextBox>((control, scope) =>
                new TextPresenter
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
                }.RegisterInNameScope(scope));
        }

        private static void RaiseKeyEvent(MaskedTextBox textBox, Key key, KeyModifiers inputModifiers)
        {
            textBox.RaiseEvent(new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                KeyModifiers = inputModifiers,
                Key = key
            });
        }

        private void RaiseTextEvent(MaskedTextBox textBox, string text)
        {
            textBox.RaiseEvent(new TextInputEventArgs
            {
                RoutedEvent = InputElement.TextInputEvent,
                Text = text
            });
        }

        private static IDisposable Start(TestServices? services = null)
        {
            return UnitTestApplication.Start((services ?? Services).With(assetLoader: new StandardAssetLoader()));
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

