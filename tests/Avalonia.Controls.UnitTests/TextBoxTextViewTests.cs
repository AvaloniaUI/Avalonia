using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls.Presenters;
using Avalonia.Harfbuzz;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Platform;
using Avalonia.UnitTests;
using Avalonia.VisualTree;
using Moq;
using Xunit;

namespace Avalonia.Controls.UnitTests
{
    public class TextBoxTextViewTests : ScopedTestBase
    {
        [Fact]
        public void Linear_Scope_Covers_The_Whole_Text()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var nav = CreateNavigation("Hello world");
            var scope = nav.Document.GetLinearScope(nav.Document.DocumentStart);

            Assert.Equal(11, scope.Length);
            Assert.Equal(0, scope.GetOffset(nav.Document.DocumentStart));
            Assert.Equal(11, scope.GetOffset(nav.Document.DocumentEnd));
            Assert.Equal(0, scope.GetOffset(scope.Range.Start));
            Assert.Equal(11, scope.GetOffset(scope.Range.End));

            // Every position of a TextBox resolves to the same scope.
            Assert.Same(scope, nav.Document.GetLinearScope(nav.Document.DocumentEnd));
        }

        [Fact]
        public void Linear_Scope_Resolves_Offsets_And_Reads_Text()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var nav = CreateNavigation("Hello world");
            var scope = nav.Document.GetLinearScope(nav.Document.DocumentStart);

            var range = scope.GetRange(6, 5);

            Assert.Equal(6, scope.GetOffset(range.Start));
            Assert.Equal(11, scope.GetOffset(range.End));
            Assert.Equal(LogicalDirection.Forward, range.Start.Gravity);
            Assert.Equal(LogicalDirection.Backward, range.End.Gravity);
            Assert.Equal("world", nav.Document.GetText(range));
            Assert.Equal("world", scope.GetText(6, 5));
        }

        [Fact]
        public void Linear_Scope_Clamps_Offsets()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var nav = CreateNavigation("abc");
            var scope = nav.Document.GetLinearScope(nav.Document.DocumentStart);

            Assert.Equal(3, scope.GetOffset(scope.GetPosition(100, LogicalDirection.Forward)));
            Assert.Equal(0, scope.GetOffset(scope.GetPosition(-100, LogicalDirection.Backward)));
            Assert.Equal("bc", scope.GetText(1, 100));
            Assert.Equal(string.Empty, scope.GetText(5, 2));
        }

        [Fact]
        public void Linear_Scope_Snaps_Out_Of_A_Surrogate_Pair_In_The_Gravity_Direction()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            // U+1F600 is a surrogate pair at [1, 3).
            var nav = CreateNavigation("a\U0001F600b");
            var scope = nav.Document.GetLinearScope(nav.Document.DocumentStart);

            var forward = scope.GetPosition(2, LogicalDirection.Forward);
            var backward = scope.GetPosition(2, LogicalDirection.Backward);

            Assert.Equal(3, scope.GetOffset(forward));
            Assert.Equal(LogicalDirection.Forward, forward.Gravity);
            Assert.Equal(1, scope.GetOffset(backward));
            Assert.Equal(LogicalDirection.Backward, backward.Gravity);
        }

        [Fact]
        public void Pointers_Order_By_Position_And_Ignore_Gravity_For_Equality()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var nav = CreateNavigation("abc");
            var scope = nav.Document.GetLinearScope(nav.Document.DocumentStart);

            var one = scope.GetPosition(1, LogicalDirection.Forward);
            var two = scope.GetPosition(2, LogicalDirection.Forward);
            var flipped = nav.Document.WithGravity(one, LogicalDirection.Backward);

            Assert.True(one.CompareTo(two) < 0);
            Assert.True(two.CompareTo(one) > 0);
            Assert.Equal(LogicalDirection.Backward, flipped.Gravity);
            Assert.True(one.Equals(flipped));
            Assert.Equal(0, one.CompareTo(flipped));
        }

        [Fact]
        public void GetRange_Normalizes()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var nav = CreateNavigation("abc");
            var scope = nav.Document.GetLinearScope(nav.Document.DocumentStart);

            var range = nav.Document.GetRange(
                scope.GetPosition(2, LogicalDirection.Forward),
                scope.GetPosition(1, LogicalDirection.Forward));

            Assert.Equal(1, scope.GetOffset(range.Start));
            Assert.Equal(2, scope.GetOffset(range.End));
            Assert.False(range.IsEmpty);
            Assert.True(nav.Document.GetRange(nav.Document.DocumentStart, nav.Document.DocumentStart).IsEmpty);
        }

        [Fact]
        public void Enclosing_And_Move_By_Word()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var nav = CreateNavigation("foo bar");

            var word = nav.Document.GetRangeEnclosing(At(nav, 1), TextUnit.Word); // inside "foo"
            Assert.Equal((0, 4), Span(nav, word)); // the word owns its trailing space

            // A single word forward from the start lands on the next word's start.
            Assert.Equal(4, Offset(nav, nav.Document.GetPosition(nav.Document.DocumentStart, TextUnit.Word, 1)));

            Assert.Equal((0, 7), Span(nav, nav.Document.GetRangeEnclosing(At(nav, 1), TextUnit.Document)));
        }

        [Fact]
        public void Word_Owns_Trailing_Whitespace()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var nav = CreateNavigation("one  two\tthree");

            // A word unit runs to the start of the following word (UIA "word plus
            // trailing whitespace", AT-SPI GRANULARITY_WORD): spaces and tabs after a
            // word belong to it, and expanding inside the gap resolves to that word.
            Assert.Equal((0, 5), Span(nav, nav.Document.GetRangeEnclosing(At(nav, 1), TextUnit.Word)));
            Assert.Equal((0, 5), Span(nav, nav.Document.GetRangeEnclosing(At(nav, 4), TextUnit.Word)));
            Assert.Equal((5, 9), Span(nav, nav.Document.GetRangeEnclosing(At(nav, 6), TextUnit.Word))); // "two" plus its tab

            // One stop per word when stepping by the unit.
            Assert.Equal(5, Offset(nav, nav.Document.GetPosition(nav.Document.DocumentStart, TextUnit.Word, 1)));
            Assert.Equal(9, Offset(nav, nav.Document.GetPosition(nav.Document.DocumentStart, TextUnit.Word, 2)));
            Assert.Equal(14, Offset(nav, nav.Document.GetPosition(nav.Document.DocumentStart, TextUnit.Word, 3)));
        }

        [Fact]
        public void Word_Never_Attaches_Line_Breaks_Or_Leading_Whitespace()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var nav = CreateNavigation("one \n  two");

            // The space before the break attaches to "one"; the break itself does not.
            Assert.Equal((0, 4), Span(nav, nav.Document.GetRangeEnclosing(At(nav, 3), TextUnit.Word)));
            Assert.Equal((4, 5), Span(nav, nav.Document.GetRangeEnclosing(At(nav, 4), TextUnit.Word)));

            // Whitespace with no word before it on its line stays a gap unit of its own.
            Assert.Equal((5, 7), Span(nav, nav.Document.GetRangeEnclosing(At(nav, 5), TextUnit.Word)));
        }

        [Fact]
        public void Character_Unit_Is_Grapheme_Aware()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var nav = CreateNavigation("áb");

            // "a" followed by combining acute is a single grapheme spanning two code units.
            Assert.Equal((0, 2), Span(nav, nav.Document.GetRangeEnclosing(nav.Document.DocumentStart, TextUnit.Character)));

            var afterTwo = nav.Document.GetPosition(nav.Document.DocumentStart, TextUnit.Character, 2);
            Assert.Equal(3, Offset(nav, afterTwo));
            Assert.Equal(2, Offset(nav, nav.Document.GetPosition(afterTwo, TextUnit.Character, -1)));
        }

        [Fact]
        public void Word_Unit_Uses_Uax29()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var nav = CreateNavigation("don't stop");

            // Unicode word segmentation keeps the contraction together; a segmenter that
            // treated the apostrophe as a separator would split it. The word owns its
            // trailing space.
            Assert.Equal((0, 6), Span(nav, nav.Document.GetRangeEnclosing(At(nav, 2), TextUnit.Word)));

            // Word units: 0 | "don't " 6 | "stop" 10.
            Assert.Equal(6, Offset(nav, nav.Document.GetPosition(nav.Document.DocumentStart, TextUnit.Word, 1)));
            Assert.Equal(0, Offset(nav, nav.Document.GetPosition(At(nav, 5), TextUnit.Word, -1)));
        }

        [Fact]
        public void GetRangeEnclosing_Honors_Gravity_At_Boundary()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var nav = CreateNavigation("foo bar");
            var scope = nav.Document.GetLinearScope(nav.Document.DocumentStart);

            // Offset 4 is the boundary between the "foo " unit [0,4) (the word owns its
            // trailing space) and the "bar" unit [4,7).
            var forward = scope.GetPosition(4, LogicalDirection.Forward);
            var backward = nav.Document.WithGravity(forward, LogicalDirection.Backward);

            Assert.Equal((4, 7), Span(nav, nav.Document.GetRangeEnclosing(forward, TextUnit.Word)));
            Assert.Equal((0, 4), Span(nav, nav.Document.GetRangeEnclosing(backward, TextUnit.Word)));
        }

        [Fact]
        public void TextChanged_Reports_Inserted_Range_And_Bumps_Version()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "Hello" };
            var nav = new TextBoxTextView(textBox);

            TextChange? captured = null;
            nav.Document.TextChanged += (_, c) => captured = c;
            var startVersion = nav.Document.DocumentVersion;

            textBox.Text = "Hello!";

            Assert.NotNull(captured);
            Assert.Equal((5, 6), Span(nav, captured!.Value.Inserted));
            Assert.Equal("!", nav.Document.GetText(captured.Value.Inserted));
            Assert.True(nav.Document.DocumentVersion > startVersion);
        }

        [Fact]
        public void TextChanged_Reports_An_Empty_Range_For_A_Deletion()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "Hello world" };
            var nav = new TextBoxTextView(textBox);

            TextChange? captured = null;
            nav.Document.TextChanged += (_, c) => captured = c;

            textBox.Text = "Hello";

            Assert.NotNull(captured);
            Assert.True(captured!.Value.Inserted.IsEmpty);
            Assert.Equal((5, 5), Span(nav, captured.Value.Inserted));
        }

        [Fact]
        public void Linear_Scope_Reports_The_Replaced_Extent()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "Hello world" };
            var nav = new TextBoxTextView(textBox);
            var scope = nav.Document.GetLinearScope(nav.Document.DocumentStart);

            LinearTextChange? captured = null;
            scope.TextChanged += (_, c) => captured = c;

            textBox.Text = "Hello there";

            Assert.Equal(new LinearTextChange(6, 5, 5), captured);
        }

        [Fact]
        public void GetSelection_Round_Trips_A_Forward_Selection()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "Hello world" };
            var nav = new TextBoxTextView(textBox);

            nav.SetSelection(new TextSelectionRange(At(nav, 6), At(nav, 11)));

            Assert.Equal(6, textBox.SelectionStart);
            Assert.Equal(11, textBox.SelectionEnd);
            Assert.Equal(11, textBox.CaretIndex);

            var selection = nav.GetSelection();
            Assert.False(selection.IsReversed);
            Assert.Equal(6, Offset(nav, selection.Anchor));
            Assert.Equal(11, Offset(nav, selection.Active));
            Assert.Equal("world", nav.Document.GetText(nav.Document.GetRange(selection.Start, selection.End)));
        }

        [Fact]
        public void GetSelection_Keeps_The_Direction_Of_A_Backward_Selection()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "Hello world" };
            var nav = new TextBoxTextView(textBox);

            nav.SetSelection(new TextSelectionRange(At(nav, 11), At(nav, 6)));

            Assert.Equal(11, textBox.SelectionStart);
            Assert.Equal(6, textBox.SelectionEnd);
            Assert.Equal(6, textBox.CaretIndex);

            var selection = nav.GetSelection();
            Assert.True(selection.IsReversed);
            Assert.Equal(6, Offset(nav, selection.Start));
            Assert.Equal(11, Offset(nav, selection.End));
            Assert.Equal(6, Offset(nav, selection.Active));
        }

        [Fact]
        public void GetCaret_Is_An_Empty_Range_At_The_Caret()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "Hello world" };
            var nav = new TextBoxTextView(textBox);

            textBox.CaretIndex = 3;

            var caret = nav.GetCaret();
            Assert.True(caret.IsEmpty);
            Assert.Equal(3, Offset(nav, caret.Start));
        }

        [Fact]
        public void A_Masked_Password_Is_Read_And_Segmented_As_Drawn()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "ab cd", PasswordChar = '*' };
            var nav = new TextBoxTextView(textBox);

            Assert.True(nav.IsMasked);
            Assert.Equal("*****", nav.Document.GetText(nav.Document.DocumentRange));

            // Units come from the mask, so the space in the password does not show as a word boundary.
            var mask = CreateNavigation("*****");
            Assert.Equal(
                Span(mask, mask.Document.GetRangeEnclosing(mask.Document.DocumentStart, TextUnit.Word)),
                Span(nav, nav.Document.GetRangeEnclosing(nav.Document.DocumentStart, TextUnit.Word)));
            Assert.Equal(
                Offset(mask, mask.Document.GetPosition(mask.Document.DocumentStart, TextUnit.Word, 1)),
                Offset(nav, nav.Document.GetPosition(nav.Document.DocumentStart, TextUnit.Word, 1)));
        }

        [Fact]
        public void A_Revealed_Password_Is_Read_And_Segmented_In_Clear()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "ab cd", PasswordChar = '*', RevealPassword = true };
            var nav = new TextBoxTextView(textBox);

            Assert.False(nav.IsMasked);
            Assert.Equal("ab cd", nav.Document.GetText(nav.Document.DocumentRange));
            Assert.Equal((0, 3), Span(nav, nav.Document.GetRangeEnclosing(nav.Document.DocumentStart, TextUnit.Word)));
        }

        [Fact]
        public void A_Held_Pointer_Is_A_Snapshot_That_Does_Not_Follow_Edits()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "world" };
            var nav = new TextBoxTextView(textBox);
            var held = At(nav, 0);

            textBox.Text = "hello world";

            Assert.Equal(0, Offset(nav, held));
        }

        [Fact]
        public void GetRange_Keeps_The_Gravity_Of_Its_Endpoints()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var nav = CreateNavigation("abc");
            var scope = nav.Document.GetLinearScope(nav.Document.DocumentStart);

            var range = nav.Document.GetRange(
                scope.GetPosition(2, LogicalDirection.Backward),
                scope.GetPosition(1, LogicalDirection.Forward));

            Assert.Equal(LogicalDirection.Forward, range.Start.Gravity);
            Assert.Equal(LogicalDirection.Backward, range.End.Gravity);
        }

        [Fact]
        public void Tracked_Range_Shifts_With_An_Insertion_Before_It()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "world" };
            var nav = new TextBoxTextView(textBox);
            using var tracked = nav.Document.TrackRange(Inward(nav, 1, 3));

            textBox.Text = "hello world";

            Assert.Equal((7, 10), Span(nav, tracked));
            Assert.Equal("orl", nav.Document.GetText(tracked));
        }

        [Fact]
        public void Tracked_Range_Ignores_An_Insertion_After_It()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "hello" };
            var nav = new TextBoxTextView(textBox);
            using var tracked = nav.Document.TrackRange(Inward(nav, 0, 2));

            textBox.Text = "hello world";

            Assert.Equal((0, 2), Span(nav, tracked));
        }

        [Fact]
        public void Tracked_Range_Grows_With_An_Insertion_Inside_It()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "ac" };
            var nav = new TextBoxTextView(textBox);
            using var tracked = nav.Document.TrackRange(Inward(nav, 0, 2));

            textBox.Text = "abc";

            Assert.Equal((0, 3), Span(nav, tracked));
        }

        [Fact]
        public void Inward_Gravity_Keeps_Typing_At_The_Edges_Outside_The_Range()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "abc" };
            var nav = new TextBoxTextView(textBox);
            using var tracked = nav.Document.TrackRange(Inward(nav, 1, 1));

            textBox.Text = "aXbc";
            Assert.Equal((2, 3), Span(nav, tracked));

            textBox.Text = "aXbYc";
            Assert.Equal((2, 3), Span(nav, tracked));
        }

        [Fact]
        public void Outward_Gravity_Takes_Typing_At_The_Edges_Into_The_Range()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "abc" };
            var nav = new TextBoxTextView(textBox);
            var scope = nav.Document.GetLinearScope(nav.Document.DocumentStart);
            using var tracked = nav.Document.TrackRange(nav.Document.GetRange(
                scope.GetPosition(1, LogicalDirection.Backward),
                scope.GetPosition(2, LogicalDirection.Forward)));

            textBox.Text = "aXbc";
            Assert.Equal((1, 3), Span(nav, tracked));

            textBox.Text = "aXbYc";
            Assert.Equal((1, 4), Span(nav, tracked));
        }

        [Fact]
        public void Tracked_Range_Collapses_When_Its_Content_Is_Removed()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "hello world" };
            var nav = new TextBoxTextView(textBox);
            using var tracked = nav.Document.TrackRange(Inward(nav, 7, 3));

            textBox.Text = "hello d";

            Assert.True(tracked.IsEmpty);
            Assert.Equal((6, 6), Span(nav, tracked));
        }

        [Fact]
        public void Tracked_Range_Covers_The_Replacement_Of_Its_Content()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "a bc d" };
            var nav = new TextBoxTextView(textBox);
            using var tracked = nav.Document.TrackRange(Inward(nav, 2, 2));

            textBox.Text = "a xyz d";

            Assert.Equal("xyz", nav.Document.GetText(tracked));
        }

        [Fact]
        public void An_Empty_Tracked_Range_Never_Inverts()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "ab" };
            var nav = new TextBoxTextView(textBox);

            // A forward start and a backward end at one point would cross on an insertion there.
            using var tracked = nav.Document.TrackRange(Inward(nav, 1, 0));

            textBox.Text = "aXb";

            Assert.True(tracked.IsEmpty);
            Assert.True(tracked.Start.CompareTo(tracked.End) <= 0);
            Assert.Equal((2, 2), Span(nav, tracked));
        }

        [Fact]
        public void Tracked_Range_Is_Current_When_TextChanged_Is_Raised()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "world" };
            var nav = new TextBoxTextView(textBox);
            using var tracked = nav.Document.TrackRange(Inward(nav, 0, 5));

            string? seen = null;
            nav.Document.TextChanged += (_, _) => seen = nav.Document.GetText(tracked);

            textBox.Text = "hello world";

            Assert.Equal("world", seen);
        }

        [Fact]
        public void A_Disposed_Tracked_Range_Stops_Moving()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "world" };
            var nav = new TextBoxTextView(textBox);
            var tracked = nav.Document.TrackRange(Inward(nav, 0, 5));

            tracked.Dispose();
            tracked.Dispose();
            textBox.Text = "hello world";

            Assert.Equal((0, 5), Span(nav, tracked));
        }

        [Fact]
        public void A_Dropped_Tracked_Range_Is_Collected_And_Stops_Being_Tracked()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "world" };
            var nav = new TextBoxTextView(textBox);

            var dropped = TrackAndDrop(nav);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            Assert.False(dropped.TryGetTarget(out var alive));

            textBox.Text = "hello world";

            Assert.Equal(0, ((PlainTextDocument)nav.Document).TrackedRangeCount);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference<ITrackedTextRange> TrackAndDrop(TextBoxTextView nav)
            => new(nav.Document.TrackRange(nav.Document.DocumentRange));

        [Fact]
        public void Moving_The_Caret_Raises_One_SelectionChanged_With_The_Final_State()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "Hello world", CaretIndex = 2 };
            var nav = new TextBoxTextView(textBox);
            var seen = RecordSelections(nav);

            // CaretIndex moves SelectionStart and SelectionEnd one after the other; the state in between
            // (a selection from 2 to 5) never existed for the user.
            textBox.CaretIndex = 5;

            Assert.Equal(new[] { (5, 5, 5) }, seen);
        }

        [Fact]
        public void Setting_A_Selection_Raises_One_SelectionChanged_With_The_Final_State()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "Hello world" };
            var nav = new TextBoxTextView(textBox);
            var seen = RecordSelections(nav);

            nav.SetSelection(new TextSelectionRange(At(nav, 11), At(nav, 6)));

            Assert.Equal(new[] { (11, 6, 6) }, seen);
        }

        [Fact]
        public void SelectAll_Raises_One_SelectionChanged()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "Hello world", CaretIndex = 3 };
            var nav = new TextBoxTextView(textBox);
            var seen = RecordSelections(nav);

            textBox.SelectAll();

            Assert.Single(seen);
            Assert.Equal((0, 11), (seen[0].Anchor, seen[0].Active));
        }

        [Fact]
        public void Setting_The_Same_Selection_Raises_No_SelectionChanged()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "Hello world" };
            var nav = new TextBoxTextView(textBox);
            nav.SetSelection(new TextSelectionRange(At(nav, 2), At(nav, 4)));
            var seen = RecordSelections(nav);

            nav.SetSelection(new TextSelectionRange(At(nav, 2), At(nav, 4)));

            Assert.Empty(seen);
        }

        [Fact]
        public void TextChanged_When_Masked_Follows_Document_Edits()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "Hello" };
            var nav = new TextBoxTextView(textBox);

            TextChange? captured = null;
            nav.Document.TextChanged += (_, c) => captured = c;

            textBox.Text = "Hello!";

            Assert.NotNull(captured);
            Assert.Equal((5, 6), Span(nav, captured!.Value.Inserted));
        }

        [Fact]
        public void Revealing_And_Masking_A_Password_Raises_TextChanged_When_Masked_For_The_Whole_Text()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "secret", PasswordChar = '*' };
            var nav = new TextBoxTextView(textBox);

            var changes = new List<(int Start, int End, string Text)>();
            nav.Document.TextChanged += (_, c) =>
                changes.Add((Offset(nav, c.Inserted.Start), Offset(nav, c.Inserted.End), nav.Document.GetText(c.Inserted)));

            textBox.RevealPassword = true;
            textBox.RevealPassword = false;
            textBox.PasswordChar = '#';

            Assert.Equal(new[] { (0, 6, "secret"), (0, 6, "******"), (0, 6, "######") }, changes);
        }

        [Fact]
        public void Masking_Changes_That_Draw_The_Same_Text_Raise_No_TextChanged_When_Masked()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "visible" };
            var nav = new TextBoxTextView(textBox);
            var count = 0;
            nav.Document.TextChanged += (_, _) => count++;

            // Without a password character the text is drawn in clear either way.
            textBox.RevealPassword = true;

            var empty = new TextBox { PasswordChar = '*' };
            var emptyNav = new TextBoxTextView(empty);
            emptyNav.Document.TextChanged += (_, _) => count++;
            empty.RevealPassword = true;

            Assert.Equal(0, count);
        }

        [Fact]
        public void The_TextBox_Scope_Stays_Valid_Across_Edits()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "one\ntwo" };
            var nav = new TextBoxTextView(textBox);
            var scope = nav.Document.GetLinearScope(nav.Document.DocumentStart);
            var invalidated = false;
            scope.Invalidated += (_, _) => invalidated = true;

            textBox.Text = "onetwo";
            textBox.Text = string.Empty;

            Assert.True(scope.IsValid);
            Assert.False(invalidated);
        }

        [Fact]
        public void Rejects_Foreign_Pointer()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var navA = CreateNavigation("aaa");
            var navB = CreateNavigation("bbb");

            Assert.Throws<ArgumentException>(() => navA.Document.GetRange(navA.Document.DocumentStart, navB.Document.DocumentStart));
            Assert.Throws<ArgumentException>(() => navA.Document.GetLinearScope(navB.Document.DocumentStart));
            Assert.Throws<ArgumentException>(
                () => navA.Document.GetLinearScope(navA.Document.DocumentStart).GetOffset(navB.Document.DocumentStart));
            Assert.Throws<ArgumentException>(() => navA.Document.DocumentStart.CompareTo(navB.Document.DocumentStart));
            Assert.Throws<ArgumentException>(() => navA.Document.TrackRange(navB.Document.DocumentRange));
            Assert.False(navA.Document.DocumentStart.Equals(navB.Document.DocumentStart));
        }

        [Fact]
        public void Rejects_Foreign_Pointer_In_Mutation()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var a = new TextBox { Text = "aaa" };
            var navA = new TextBoxTextView(a);
            var navB = CreateNavigation("bbb");

            // The mutation path enforces the same provenance rule as the navigation reads.
            Assert.Throws<ArgumentException>(
                () => navA.SetSelection(new TextSelectionRange(navB.Document.DocumentStart, navB.Document.DocumentEnd)));
            Assert.Equal(0, a.SelectionStart);
            Assert.Equal(0, a.SelectionEnd);
        }

        [Fact]
        public void Moving_By_Line_Takes_One_Step_Per_Line()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var nav = CreateNavigation("ab\ncd\r\nef");

            Assert.Equal(new[] { 3, 7, 9 }, Steps(nav, nav.Document.DocumentStart, TextUnit.Line, 1));
            Assert.Equal(new[] { 7, 3, 0 }, Steps(nav, nav.Document.DocumentEnd, TextUnit.Line, -1));
            Assert.Equal(new[] { 3, 7, 9 }, Steps(nav, nav.Document.DocumentStart, TextUnit.Paragraph, 1));
            Assert.Equal(7, Offset(nav, nav.MoveByLine(nav.Document.DocumentStart, 2)));
        }

        [Fact]
        public void Moving_By_Sentence_Takes_One_Step_Per_Sentence()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var nav = CreateNavigation("Aa. Bb.");

            Assert.Equal(new[] { 3, 7 }, Steps(nav, nav.Document.DocumentStart, TextUnit.Sentence, 1));
            Assert.Equal(new[] { 3, 0 }, Steps(nav, nav.Document.DocumentEnd, TextUnit.Sentence, -1));
        }

        [Fact]
        public void The_Empty_Line_After_A_Trailing_Break_Is_A_Line_Of_Its_Own()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var nav = CreateNavigation("ab\n");

            Assert.Equal((3, 3), Span(nav, nav.GetLine(At(nav, 3))));
            Assert.Equal((0, 2), Span(nav, nav.GetLine(At(nav, 0))));
        }

        [Fact]
        public void The_Enclosing_Character_Covers_The_Whole_Cluster()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var accent = CreateNavigation("xe\u0301b");
            Assert.Equal((1, 3), Span(accent, accent.Document.GetRangeEnclosing(At(accent, 2), TextUnit.Character)));

            // Man, zero width joiner, woman: one cluster of five code units.
            var emoji = CreateNavigation("\U0001F468\u200D\U0001F469");
            Assert.Equal((0, 5), Span(emoji, emoji.Document.GetRangeEnclosing(At(emoji, 2), TextUnit.Character)));
        }

        [Fact]
        public void Extreme_Lengths_And_Counts_Are_Clamped()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var nav = CreateNavigation("hello");
            var scope = nav.Document.GetLinearScope(nav.Document.DocumentStart);

            Assert.Equal("ello", scope.GetText(1, int.MaxValue));
            Assert.Equal((1, 5), Span(nav, scope.GetRange(1, int.MaxValue)));
            Assert.Equal(0, Offset(nav, nav.Document.GetPosition(nav.Document.DocumentEnd, TextUnit.Character, int.MinValue)));
            Assert.Equal(5, Offset(nav, nav.Document.GetPosition(nav.Document.DocumentStart, TextUnit.Character, int.MaxValue)));
        }

        [Fact]
        public void An_Empty_Scope_Range_Inside_A_Surrogate_Pair_Stays_Empty()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var nav = CreateNavigation("a\U0001F600b");

            var range = nav.Document.GetLinearScope(nav.Document.DocumentStart).GetRange(2, 0);

            Assert.True(range.IsEmpty);
            Assert.Equal(string.Empty, nav.Document.GetText(range));
        }

        [Fact]
        public void Pointers_Compare_Consistently_After_The_Text_Shrinks()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "hello world" };
            var nav = new TextBoxTextView(textBox);
            var held = At(nav, 11);

            textBox.Text = "hello";
            var end = At(nav, 5);

            Assert.Equal(0, held.CompareTo(held));
            Assert.Equal(-Math.Sign(end.CompareTo(held)), Math.Sign(held.CompareTo(end)));
            Assert.Equal(held.Equals(end), held.CompareTo(end) == 0);
        }

        [Fact]
        public void A_Change_Never_Splits_A_Surrogate_Pair()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "a\U0001F600b" };
            var nav = new TextBoxTextView(textBox);
            var inserted = new List<string>();
            nav.Document.TextChanged += (_, c) => inserted.Add(nav.Document.GetText(c.Inserted));

            // The first pair of emoji shares its high surrogate, the second its low surrogate.
            textBox.Text = "a\U0001F601b";
            textBox.Text = "a\U0001FA01b";

            Assert.Equal(new[] { "\U0001F601", "\U0001FA01" }, inserted);
        }

        [Fact]
        public void SetSelection_Moves_The_Caret_To_The_Active_End_When_It_Is_Already_There()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "hello world", CaretIndex = 2 };
            textBox.SelectionEnd = 6;
            var nav = new TextBoxTextView(textBox);
            Assert.Equal(2, textBox.CaretIndex);

            nav.SetSelection(new TextSelectionRange(At(nav, 6), At(nav, 2)));

            Assert.Equal((6, 2, 2), (textBox.SelectionStart, textBox.SelectionEnd, textBox.CaretIndex));
        }

        [Fact]
        public void A_Text_Change_Is_Reported_Before_The_Selection_It_Moves()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "hello world", CaretIndex = 11 };
            var nav = new TextBoxTextView(textBox);
            using var tracked = nav.Document.TrackRange(Inward(nav, 6, 5));
            var seen = new List<string>();
            nav.Document.TextChanged += (_, _) => seen.Add("text " + nav.Document.GetText(tracked));
            nav.SelectionChanged += (_, _) => seen.Add("selection " + nav.Document.GetText(tracked));

            textBox.Text = "world";

            Assert.Equal(new[] { "text world", "selection world" }, seen);
        }

        [Fact]
        public void An_Edit_Made_While_TextChanging_Is_Raised_Is_Reported_In_Order()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "abc" };
            textBox.TextChanging += (_, _) => textBox.Text = textBox.Text!.Replace("1", "");
            var nav = new TextBoxTextView(textBox);
            var scope = nav.Document.GetLinearScope(nav.Document.DocumentStart);
            using var tracked = nav.Document.TrackRange(Inward(nav, 2, 1));
            var changes = new List<LinearTextChange>();
            scope.TextChanged += (_, c) => changes.Add(c);

            textBox.Text = "XX1abc";

            Assert.Equal("XXabc", textBox.Text);
            Assert.Equal("c", nav.Document.GetText(tracked));
            Assert.Equal(new[] { new LinearTextChange(0, 0, 3), new LinearTextChange(2, 1, 0) }, changes);
        }

        [Fact]
        public void Dropped_Tracked_Ranges_Do_Not_Pile_Up_Without_Edits()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var nav = new TextBoxTextView(new TextBox { Text = "world" });

            for (var i = 0; i < 10; i++)
            {
                for (var j = 0; j < 100; j++)
                {
                    TrackAndDrop(nav);
                }

                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            }

            Assert.True(((PlainTextDocument)nav.Document).TrackedRangeCount < 500, $"{((PlainTextDocument)nav.Document).TrackedRangeCount} ranges are still tracked.");
        }

        [Fact]
        public void Sentence_Bounds_Keep_Crlf_Together()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var nav = CreateNavigation("ab\r\ncd");

            Assert.Equal((0, 4), Span(nav, nav.Document.GetRangeEnclosing(At(nav, 0), TextUnit.Sentence)));
            Assert.Equal((4, 6), Span(nav, nav.Document.GetRangeEnclosing(At(nav, 4), TextUnit.Sentence)));
        }

        [Fact]
        public void Typing_Text_That_Repeats_What_Follows_Shifts_A_Tracked_Range()
        {
            using var _ = UnitTestApplication.Start(LayoutServices);

            var textBox = CreateLaidOutTextBox("ab ab");
            var nav = new TextBoxTextView(textBox);
            using var tracked = nav.Document.TrackRange(Inward(nav, 0, 2));

            textBox.CaretIndex = 0;
            Type(textBox, "ab ");

            Assert.Equal("ab ab ab", textBox.Text);
            Assert.Equal((3, 5), Span(nav, tracked));
        }

        [Fact]
        public void Typing_Over_A_Backward_Selection_Raises_One_SelectionChanged()
        {
            using var _ = UnitTestApplication.Start(LayoutServices);

            var textBox = CreateLaidOutTextBox("hello world");
            var nav = new TextBoxTextView(textBox);
            nav.SetSelection(new TextSelectionRange(At(nav, 8), At(nav, 2)));
            var seen = RecordSelections(nav);

            Type(textBox, "abc");

            Assert.Equal("heabcrld", textBox.Text);
            Assert.Equal(new[] { (5, 5, 5) }, seen);
        }

        [Fact]
        public void Undo_Raises_One_SelectionChanged()
        {
            using var _ = UnitTestApplication.Start(LayoutServices);

            var textBox = CreateLaidOutTextBox("hello");
            textBox.CaretIndex = 1;
            Type(textBox, "XYZ");
            textBox.CaretIndex = 8;
            var nav = new TextBoxTextView(textBox);
            var seen = RecordSelections(nav);

            textBox.Undo();

            Assert.Equal("hello", textBox.Text);
            Assert.Equal(new[] { (1, 1, 1) }, seen);
        }

        [Fact]
        public void Typing_Into_A_Masked_Password_Does_Not_Reveal_Repeated_Characters()
        {
            using var _ = UnitTestApplication.Start(LayoutServices);

            foreach (var typed in new[] { "b", "z" })
            {
                var textBox = CreateLaidOutTextBox("abbbc");
                textBox.PasswordChar = '*';
                textBox.CaretIndex = 1;
                var nav = new TextBoxTextView(textBox);
                var changes = new List<(int, int)>();
                nav.Document.TextChanged += (_, c) => changes.Add(Span(nav, c.Inserted));

                Type(textBox, typed);

                Assert.Equal(new[] { (1, 2) }, changes);
            }
        }

        [Fact]
        public void Replacing_A_Masked_Password_Does_Not_Reveal_What_It_Shares_With_The_Old_One()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockThreadingInterface);

            var textBox = new TextBox { Text = "secret", PasswordChar = '*' };
            var nav = new TextBoxTextView(textBox);
            var changes = new List<(int, int)>();
            nav.Document.TextChanged += (_, c) => changes.Add(Span(nav, c.Inserted));

            textBox.Text = "secure";
            textBox.Text = "secured!";

            Assert.Equal(new[] { (6, 8) }, changes);
        }

        [Fact]
        public void The_Visible_Range_Is_Limited_To_The_Viewport()
        {
            using var _ = UnitTestApplication.Start(LayoutServices);

            var text = string.Join("\n", Enumerable.Range(0, 100).Select(i => "line" + i.ToString("00")));
            var textBox = CreateLaidOutTextBox(text, height: 60);
            var nav = new TextBoxTextView(textBox);

            var (start, end) = Span(nav, nav.GetVisibleRange()!);
            Assert.Equal(0, start);
            Assert.InRange(end, 6, 60);

            nav.ScrollIntoView(Inward(nav, text.Length - 6, 6));
            ((ILayoutRoot)textBox.GetVisualParent()!).LayoutManager.ExecuteLayoutPass();

            (start, end) = Span(nav, nav.GetVisibleRange()!);
            Assert.InRange(start, text.Length - 60, text.Length - 6);
            Assert.Equal(text.Length, end);
        }

        [Fact]
        public void The_Visible_Range_Includes_The_First_Line_Of_Right_To_Left_Text()
        {
            using var _ = UnitTestApplication.Start(LayoutServices);

            var textBox = CreateLaidOutTextBox("\u05D0\u05D1\u05D2\u05D3\n\u05D4\u05D5\u05D6\u05D7\nabc");
            var nav = new TextBoxTextView(textBox);

            Assert.Equal((0, 13), Span(nav, nav.GetVisibleRange()!));
        }

        [Fact]
        public void Line_Is_The_Wrapped_Line_And_Paragraph_The_Logical_One()
        {
            using var _ = UnitTestApplication.Start(LayoutServices);

            var textBox = CreateLaidOutTextBox("aaaa bbbb cccc\ndddd", width: 60, wrapping: TextWrapping.Wrap);
            var nav = new TextBoxTextView(textBox);
            var lines = GetPresenter(textBox).TextLayout.TextLines;
            Assert.True(lines.Count > 2);
            var second = lines[1].FirstTextSourceIndex;

            Assert.Equal((0, second), Span(nav, nav.GetLine(nav.Document.DocumentStart)));
            Assert.Equal((0, 14), Span(nav, nav.Document.GetRangeEnclosing(nav.Document.DocumentStart, TextUnit.Paragraph)));

            var starts = lines.Skip(1).Select(x => x.FirstTextSourceIndex).ToArray();
            Assert.Equal(starts.Append(19), Steps(nav, nav.Document.DocumentStart, TextUnit.Line, 1));
            Assert.Equal(starts.Reverse().Append(0), Steps(nav, nav.Document.DocumentEnd, TextUnit.Line, -1));

            // At the wrap the caret can belong to either line, and gravity decides.
            var wrap = At(nav, second);
            Assert.Equal(second, Offset(nav, nav.GetLine(wrap).Start));
            Assert.Equal((0, second),
                Span(nav, nav.GetLine(nav.Document.WithGravity(wrap, LogicalDirection.Backward))));
        }

        [Fact]
        public void The_Laid_Out_Empty_Last_Line_Is_A_Line_Of_Its_Own()
        {
            using var _ = UnitTestApplication.Start(LayoutServices);

            var nav = new TextBoxTextView(CreateLaidOutTextBox("ab\n"));

            Assert.Equal((3, 3), Span(nav, nav.GetLine(At(nav, 3))));
            Assert.Equal((0, 2), Span(nav, nav.GetLine(At(nav, 1))));
            Assert.Equal(new[] { 3 }, Steps(nav, nav.Document.DocumentStart, TextUnit.Line, 1));
        }

        [Fact]
        public void Geometry_Refers_To_Document_Text_While_Composing()
        {
            using var _ = UnitTestApplication.Start(LayoutServices);

            var textBox = CreateLaidOutTextBox("abcdef");
            textBox.CaretIndex = 2;
            var nav = new TextBoxTextView(textBox);
            var before = Assert.Single(nav.GetBoundingRectangles(Inward(nav, 0, 1)));

            GetPresenter(textBox).SetCurrentValue(TextPresenter.PreeditTextProperty, "PREEDIT");

            var preedit = GetPresenter(textBox).TextLayout.HitTestTextRange(2, 7).Single();
            Assert.Equal(before, Assert.Single(nav.GetBoundingRectangles(Inward(nav, 0, 1))));

            var after = Assert.Single(nav.GetBoundingRectangles(Inward(nav, 2, 1)));
            Assert.True(after.Left >= before.Left + preedit.Right - 0.01);

            // A range around the composition covers the document text on both sides, without the preedit.
            Assert.Equal(2, nav.GetBoundingRectangles(Inward(nav, 1, 2)).Length);

            Assert.Equal(3, Offset(nav, nav.GetPositionFromPoint(new Point(after.Right - 0.1, after.Center.Y))!));
            Assert.Equal(2, Offset(nav, nav.GetPositionFromPoint(new Point(after.Left - 10, after.Center.Y))!));
            Assert.Equal((0, 6), Span(nav, nav.GetVisibleRange()!));
        }

        [Fact]
        public void Geometry_Is_Current_When_A_Text_Change_Is_Reported()
        {
            using var _ = UnitTestApplication.Start(LayoutServices);

            var textBox = CreateLaidOutTextBox("ab");
            var nav = new TextBoxTextView(textBox);
            var count = -1;
            nav.Document.TextChanged += (_, c) => count = nav.GetBoundingRectangles(c.Inserted).Length;

            textBox.Text = "abcd";

            Assert.Equal(1, count);
        }

        [Fact]
        public void Moving_An_Empty_Range_Keeps_It_Empty()
        {
            var nav = CreateNavigation("abc");
            var caret = new AutomationTextRange(nav, nav.Document.DocumentEnd, nav.Document.DocumentEnd);

            Assert.Equal(0, caret.Move(TextUnit.Character, 1));
            Assert.Equal((3, 3), Span(nav, caret));

            Assert.Equal(-1, caret.Move(TextUnit.Character, -1));
            Assert.Equal((2, 2), Span(nav, caret));

            Assert.Equal(-2, caret.Move(TextUnit.Character, -5));
            Assert.Equal((0, 0), Span(nav, caret));
        }

        [Theory]
        [InlineData(int.MinValue, 0)]
        [InlineData(int.MaxValue, 5)]
        public void Ranges_Move_As_Far_As_Possible_For_Extreme_Counts(int count, int expected)
        {
            var nav = CreateNavigation("ab cd");
            var expectedMoved = count < 0 ? -2 : 3;

            var endpoint = new AutomationTextRange(nav, At(nav, 2), At(nav, 2));
            Assert.Equal(expectedMoved, endpoint.MoveEndpointByUnit(TextRangeEndpoint.Start, TextUnit.Character, count));
            Assert.Equal((Math.Min(expected, 5), count < 0 ? 2 : 5), Span(nav, endpoint));

            var range = new AutomationTextRange(nav, At(nav, 2), At(nav, 3));
            Assert.Equal(count < 0 ? -2 : 2, range.Move(TextUnit.Character, count));
            Assert.Equal(count < 0 ? (0, 1) : (4, 5), Span(nav, range));
        }

        [Fact]
        public void Large_Moves_Do_Not_Rescan_The_Text_For_Every_Unit()
        {
            const int lineCount = 1000;
            var text = string.Concat(Enumerable.Repeat("aaaa bbbb cccc dddd eeee ffff gggg hhhh iiii jjj\n", lineCount));
            var nav = CreateNavigation(text);
            var stopwatch = Stopwatch.StartNew();

            var range = new AutomationTextRange(nav, nav.Document.DocumentEnd, nav.Document.DocumentEnd);
            Assert.Equal(-text.Length, range.MoveEndpointByUnit(TextRangeEndpoint.Start, TextUnit.Character, -text.Length));
            Assert.Equal((0, text.Length), Span(nav, range));

            range = new AutomationTextRange(nav, nav.Document.DocumentStart, At(nav, 1));
            Assert.Equal(text.Length - 1, range.Move(TextUnit.Character, text.Length));
            Assert.Equal(1 - text.Length, range.Move(TextUnit.Character, -text.Length));

            Assert.Equal(lineCount, range.Move(TextUnit.Paragraph, int.MaxValue));
            Assert.Equal(lineCount, -new AutomationTextRange(nav, nav.Document.DocumentEnd, nav.Document.DocumentEnd)
                .MoveEndpointByUnit(TextRangeEndpoint.Start, TextUnit.Paragraph, int.MinValue));

            range = new AutomationTextRange(nav, nav.Document.DocumentStart, At(nav, 1));
            Assert.Equal(lineCount * 10 - 1, range.Move(TextUnit.Word, int.MaxValue));

            const int wordCount = 10000;
            nav = CreateNavigation(string.Concat(Enumerable.Repeat("aaaa ", wordCount)));
            range = new AutomationTextRange(nav, nav.Document.DocumentStart, At(nav, 1));
            Assert.Equal(wordCount - 1, range.Move(TextUnit.Word, int.MaxValue));
            Assert.Equal(1 - wordCount, range.Move(TextUnit.Word, int.MinValue));

            // Takes about two seconds in a debug build; scanning from the start for every unit takes minutes.
            Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(40), $"Took {stopwatch.Elapsed}.");
        }

        [Theory]
        [InlineData(TextUnit.Line)]
        [InlineData(TextUnit.Paragraph)]
        public void Line_Ranges_Include_Their_Line_Break(TextUnit unit)
        {
            using var _ = UnitTestApplication.Start(LayoutServices);
            var nav = new TextBoxTextView(CreateLaidOutTextBox("abc\r\n\ndef\n"));

            var range = new AutomationTextRange(nav, At(nav, 1), At(nav, 1));
            range.ExpandToEnclosingUnit(unit);
            Assert.Equal((0, 5), Span(nav, range));

            var twoLines = range.Clone();
            Assert.Equal(1, twoLines.MoveEndpointByUnit(TextRangeEndpoint.End, unit, 1));
            Assert.Equal("abc\r\n\n", twoLines.GetText(-1));

            // Every line is visited once, including the blank one and the empty last one.
            Assert.Equal(1, range.Move(unit, 1));
            Assert.Equal((5, 6), Span(nav, range));
            Assert.Equal(1, range.Move(unit, 1));
            Assert.Equal((6, 10), Span(nav, range));
            Assert.Equal(-2, range.Move(unit, -2));
            Assert.Equal((0, 5), Span(nav, range));
            Assert.Equal(3, range.Move(unit, 9));
            Assert.Equal((10, 10), Span(nav, range));
        }

        [Fact]
        public void Range_Rectangles_Cover_Only_Visible_Text()
        {
            using var _ = UnitTestApplication.Start(LayoutServices);

            var text = string.Join("\n", Enumerable.Range(0, 100).Select(i => "line" + i.ToString("00")));
            var textBox = CreateLaidOutTextBox(text, height: 60);
            var nav = new TextBoxTextView(textBox);

            Assert.NotEmpty(new AutomationTextRange(nav, At(nav, 0), At(nav, 6)).GetBoundingRectangles());
            Assert.Empty(new AutomationTextRange(nav, At(nav, text.Length - 6), nav.Document.DocumentEnd).GetBoundingRectangles());

            var viewport = new Rect(0, 0, 200, 60);
            var all = new AutomationTextRange(nav, nav.Document.DocumentStart, nav.Document.DocumentEnd).GetBoundingRectangles();
            Assert.InRange(all.Length, 1, 10);
            Assert.All(all, x => Assert.Equal(x, x.Intersect(viewport)));
        }

        [Fact]
        public void A_Held_Caret_Range_Stays_Empty_When_Text_Is_Typed_At_It()
        {
            var textBox = new TextBox { Text = "ab", CaretIndex = 2 };
            var peer = (ITextProvider2)ControlAutomationPeer.CreatePeerForElement(textBox);
            var caret = peer.GetCaretRange(out var _)!;
            var selection = peer.GetSelection()[0];

            Type(textBox, "c");

            Assert.Equal(string.Empty, caret.GetText(-1));
            Assert.Equal(string.Empty, selection.GetText(-1));
            Assert.True(peer.GetCaretRange(out var _)!.CompareEndpoints(
                TextRangeEndpoint.Start, caret, TextRangeEndpoint.Start) > 0);
        }

        [Fact]
        public void The_Document_Range_Of_An_Empty_Text_Grows_With_The_Text()
        {
            var textBox = new TextBox();
            var document = ((ITextProvider)ControlAutomationPeer.CreatePeerForElement(textBox)).DocumentRange;
            var clone = document.Clone();

            Type(textBox, "abc");

            Assert.Equal("abc", document.GetText(-1));
            Assert.Equal("abc", clone.GetText(-1));
        }

        [Theory]
        [InlineData("$Default")]
        [InlineData("Missing Font, $Default")]
        public void The_Font_Attribute_Names_The_Font_That_Is_Drawn(string family)
        {
            using var _ = UnitTestApplication.Start(LayoutServices);
            var nav = new TextBoxTextView(new TextBox { Text = "abc", FontFamily = new FontFamily(family) });

            Assert.Equal("Inter", new AutomationTextRange(nav, nav.Document.DocumentStart, nav.Document.DocumentEnd)
                .GetAttributeValue(TextAttribute.FontFamily, out var _));
        }

        [Theory]
        [InlineData(0, 3, TextAttribute.FontSize, 10d, false)]
        [InlineData(0, 6, TextAttribute.FontSize, null, true)]
        [InlineData(0, 6, TextAttribute.IsReadOnly, false, false)]
        [InlineData(0, 6, TextAttribute.StyleId, null, true)]
        [InlineData(0, 3, TextAttribute.StyleId, null, false)]
        [InlineData(0, 6, TextAttribute.Background, null, false)]
        public void An_Attribute_Is_Mixed_Only_When_It_Varies_Across_The_Range(
            int start, int end, TextAttribute attribute, object? expected, bool expectedMixed)
        {
            // The runs differ in font size and style, and agree on being editable.
            var nav = WithTwoRuns(new TextBoxTextView(new TextBox { Text = "abcdef" }), 3,
                new() { [TextAttribute.FontSize] = 10d, [TextAttribute.IsReadOnly] = false },
                new()
                {
                    [TextAttribute.FontSize] = 20d,
                    [TextAttribute.IsReadOnly] = false,
                    [TextAttribute.StyleId] = TextStyleId.Heading1
                });

            var value = new AutomationTextRange(nav, At(nav, start), At(nav, end))
                .GetAttributeValue(attribute, out var isMixed);

            Assert.Equal(expected, value);
            Assert.Equal(expectedMixed, isMixed);

            static ITextPointer At(IAccessibleText nav, int offset)
                => nav.Document.GetPosition(nav.Document.DocumentStart, TextUnit.Character, offset);
        }

        private static IAccessibleText WithTwoRuns(IAccessibleText nav, int boundary,
            Dictionary<TextAttribute, object?> first, Dictionary<TextAttribute, object?> second)
        {
            var middle = nav.Document.GetPosition(nav.Document.DocumentStart, TextUnit.Character, boundary);
            var text = new Mock<IAccessibleText>();
            text.Setup(x => x.Document.DocumentStart).Returns(nav.Document.DocumentStart);
            text.Setup(x => x.Document.DocumentEnd).Returns(nav.Document.DocumentEnd);
            text.Setup(x => x.Document.TrackRange(It.IsAny<ITextRange>())).Returns<ITextRange>(nav.Document.TrackRange);
            text.Setup(x => x.Document.GetRange(It.IsAny<ITextPointer>(), It.IsAny<ITextPointer>()))
                .Returns<ITextPointer, ITextPointer>(nav.Document.GetRange);
            text.Setup(x => x.Document.WithGravity(It.IsAny<ITextPointer>(), It.IsAny<LogicalDirection>()))
                .Returns<ITextPointer, LogicalDirection>(nav.Document.WithGravity);
            text.Setup(x => x.Document.GetPosition(It.IsAny<ITextPointer>(), It.IsAny<TextUnit>(), It.IsAny<int>()))
                .Returns<ITextPointer, TextUnit, int>(nav.Document.GetPosition);
            text.Setup(x => x.GetTextAttributes(It.IsAny<ITextPointer>()))
                .Returns<ITextPointer>(position => position.CompareTo(middle) < 0
                    ? (first, nav.Document.GetRange(nav.Document.DocumentStart, middle))
                    : (second, nav.Document.GetRange(middle, nav.Document.DocumentEnd)));
            return text.Object;
        }

        private static (int Start, int End) Span(IAccessibleText nav, ITextRangeProvider range)
        {
            // The text before an endpoint is as long as its offset.
            var before = new AutomationTextRange(nav, nav.Document.DocumentStart, nav.Document.DocumentStart);
            before.MoveEndpointByRange(TextRangeEndpoint.End, range, TextRangeEndpoint.Start);
            var start = before.GetText(-1).Length;
            before.MoveEndpointByRange(TextRangeEndpoint.End, range, TextRangeEndpoint.End);
            return (start, before.GetText(-1).Length);
        }

        private static TestServices LayoutServices => TestServices.MockThreadingInterface.With(
            standardCursorFactory: Mock.Of<ICursorFactory>(),
            renderInterface: new HeadlessPlatformRenderInterface(),
            textShaperImpl: new HarfBuzzTextShaper(),
            fontManagerImpl: new TestFontManager(),
            assetLoader: new StandardAssetLoader());

        private static TextBox CreateLaidOutTextBox(
            string text,
            double width = 200,
            double height = 200,
            TextWrapping wrapping = TextWrapping.NoWrap)
        {
            var textBox = new TextBox
            {
                Template = TextBoxTests.CreateTemplate(),
                AcceptsReturn = true,
                TextWrapping = wrapping,
                Width = width,
                Height = height,
                Text = text
            };
            var root = new TestRoot { Width = width, Height = height, Child = textBox };
            root.LayoutManager.ExecuteInitialLayoutPass();
            GetPresenter(textBox).TextWrapping = wrapping;
            root.LayoutManager.ExecuteLayoutPass();
            return textBox;
        }

        private static TextPresenter GetPresenter(TextBox textBox)
            => textBox.GetVisualDescendants().OfType<TextPresenter>().Single();

        private static void Type(TextBox textBox, string text)
            => textBox.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = text });

        private static int[] Steps(ITextView nav, ITextPointer position, TextUnit unit, int direction)
        {
            var steps = new List<int>();

            while (true)
            {
                var next = unit == TextUnit.Line
                    ? nav.MoveByLine(position, direction)
                    : nav.Document.GetPosition(position, unit, direction);
                if (next.Equals(position))
                {
                    return steps.ToArray();
                }

                steps.Add(Offset(nav, next));
                position = next;
            }
        }

        private static IAccessibleText CreateNavigation(string text)
            => new TextBoxTextView(new TextBox { Text = text });

        private static ITextPointer At(ITextView nav, int offset)
            => nav.Document.GetLinearScope(nav.Document.DocumentStart).GetPosition(offset, LogicalDirection.Forward);

        private static int Offset(ITextView nav, ITextPointer position)
            => nav.Document.GetLinearScope(position).GetOffset(position);

        private static List<(int Anchor, int Active, int Caret)> RecordSelections(IAccessibleText nav)
        {
            var seen = new List<(int Anchor, int Active, int Caret)>();
            nav.SelectionChanged += (_, _) =>
            {
                var selection = nav.GetSelection();
                seen.Add((Offset(nav, selection.Anchor), Offset(nav, selection.Active), Offset(nav, nav.GetCaret().Start)));
            };
            return seen;
        }

        private static ITextRange Inward(ITextView nav, int start, int length)
            => nav.Document.GetLinearScope(nav.Document.DocumentStart).GetRange(start, length);

        private static (int Start, int End) Span(ITextView nav, ITextRange range)
            => (Offset(nav, range.Start), Offset(nav, range.End));
    }
}
