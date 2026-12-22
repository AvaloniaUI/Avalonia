using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Data;
using Avalonia.UnitTests;
using Xunit;

namespace Avalonia.Controls.UnitTests.Primitives
{
    public partial class SelectingItemsControlTests
    {
        [Theory]
        [InlineData(SelectionMode.Multiple, true)]
        [InlineData(SelectionMode.Multiple | SelectionMode.AlwaysSelected, false)]
        public void SelectionChanged_During_DataContext_Change_Adds_Item_To_Bound_Selection(
            SelectionMode mode, bool hasInitialSelection)
        {
            using var application = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);
            var previous = new SelectionViewModel
            {
                Items = { "foo" },
                SelectedItems = { "foo" },
            };
            var next = new SelectionViewModel { Items = { "bar", "baz" } };
            if (hasInitialSelection)
            {
                next.SelectedItems.Add("bar");
            }

            var target = new ListBox
            {
                SelectionMode = mode,
                [!ListBox.ItemsSourceProperty] = new Binding("Items"),
                [!ListBox.SelectedItemsProperty] = new Binding("SelectedItems"),
                DataContext = previous,
            };

            Prepare(target);
            var handled = false;
            target.SelectionChanged += (_, _) =>
            {
                if (!handled)
                {
                    handled = true;
                    target.Selection.Select(1);
                }
            };

            target.DataContext = next;

            Assert.True(handled);
            Assert.Equal(new[] { "bar", "baz" }, target.Selection.SelectedItems);
            Assert.Equal(new[] { "bar", "baz" }, next.SelectedItems);
            Assert.Equal(new[] { "foo" }, previous.SelectedItems);
        }

        [Theory]
        [InlineData(nameof(ListBox.SelectedIndex))]
        [InlineData(nameof(ListBox.SelectedItem))]
        [InlineData(nameof(ListBox.SelectedValue))]
        public void Reset_During_DataContext_Change_Removes_Every_Added_Item(string propertyName)
        {
            using var application = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);
            var previous = new SelectionViewModel { Items = { "foo" } };
            var next = new SelectionViewModel
            {
                Items = { "bar", "baz" },
                SelectedItems = { "bar" },
            };
            var target = new ListBox
            {
                SelectionMode = SelectionMode.Multiple,
                [!ListBox.ItemsSourceProperty] = new Binding("Items"),
                [!ListBox.SelectedItemsProperty] = new Binding("SelectedItems"),
                DataContext = previous,
            };

            Prepare(target);
            var changes = new List<SelectionChangedEventArgs>();
            target.SelectionChanged += (_, e) => changes.Add(e);
            target.PropertyChanged += (_, e) =>
            {
                if (e.Property.Name == propertyName && target.SelectedIndex == 0)
                    next.Items.Clear();
            };

            target.DataContext = next;

            Assert.Empty(next.Items);
            Assert.Empty(target.Selection.SelectedItems);
            Assert.Empty(next.SelectedItems);
            Assert.Null(target.SelectedValue);
            Assert.Equal(2, changes.Count);
            Assert.Equal("bar", Assert.Single(changes[0].AddedItems));
            Assert.Empty(changes[0].RemovedItems);
            Assert.Equal("bar", Assert.Single(changes[1].RemovedItems));
            Assert.Empty(changes[1].AddedItems);
        }

        [Theory]
        [InlineData(SelectionMode.Single)]
        [InlineData(SelectionMode.Multiple)]
        public void Reset_In_SelectedValue_Handler_During_Source_Replacement_Removes_Item_Once(SelectionMode mode)
        {
            var replacement = new ObservableCollection<string> { "bar", "baz" };
            var target = new ListBox
            {
                ItemsSource = new[] { "foo" },
                SelectionMode = mode,
                Template = Template(),
                SelectedIndex = 0,
            };
            var removed = new List<object?>();
            target.SelectionChanged += (_, change) => removed.AddRange(change.RemovedItems.Cast<object?>());
            target.PropertyChanged += (_, change) =>
            {
                if (change.Property == ListBox.SelectedValueProperty && target.SelectedValue is null)
                {
                    replacement.Clear();
                }
            };

            target.ItemsSource = replacement;

            Assert.Empty(replacement);
            Assert.Equal(new[] { "foo" }, removed);
        }

        [Theory]
        [InlineData(SelectionMode.Single)]
        [InlineData(SelectionMode.Multiple)]
        [InlineData(SelectionMode.AlwaysSelected)]
        [InlineData(SelectionMode.Multiple | SelectionMode.AlwaysSelected)]
        public void Reset_Removes_Item_Selected_In_SelectedIndex_Handler_During_Source_Replacement(SelectionMode mode)
        {
            var replacement = new ObservableCollection<string> { "bar" };
            var target = new ListBox
            {
                SelectionMode = mode,
                ItemsSource = new[] { "foo" },
                SelectedIndex = 0,
            };
            var handled = false;
            target.PropertyChanged += (_, change) =>
            {
                if (!handled && change.Property == ListBox.SelectedIndexProperty && target.SelectedIndex == -1)
                {
                    handled = true;
                    target.SelectedIndex = 0;
                }
            };

            target.ItemsSource = replacement;

            Assert.True(handled);
            Assert.Equal("bar", target.SelectedItem);
            Assert.Equal("bar", target.SelectedValue);

            var changes = new List<SelectionChangedEventArgs>();
            target.SelectionChanged += (_, change) => changes.Add(change);
            replacement.Clear();

            var removal = Assert.Single(changes);
            Assert.Equal("bar", Assert.Single(removal.RemovedItems));
            Assert.Empty(removal.AddedItems);
            Assert.Empty(target.SelectedItems!);
            Assert.Null(target.SelectedValue);
        }

        [Fact]
        public void SelectedValue_Handler_Can_Replace_ItemsSource_After_Reset()
        {
            var items = new ObservableCollection<string> { "foo" };
            var replacement = new[] { "bar" };
            var target = new ListBox
            {
                ItemsSource = items,
                Template = Template(),
                SelectedIndex = 0,
            };
            target.PropertyChanged += (_, change) =>
            {
                if (change.Property == ListBox.SelectedValueProperty && target.SelectedValue is null)
                {
                    target.ItemsSource = replacement;
                }
            };

            items.Clear();

            Assert.Null(target.SelectedValue);
            Assert.Same(replacement, target.ItemsSource);
            Assert.Same(replacement, target.Selection.Source);
            target.SelectedIndex = 0;
            Assert.Equal("bar", target.SelectedItem);
        }

        [Fact]
        public void Reset_Does_Not_Drop_Removal_When_SelectedValue_Handler_Adds_An_Item()
        {
            var items = new ObservableCollection<string> { "foo" };
            var target = new ListBox
            {
                ItemsSource = items,
                SelectionMode = SelectionMode.AlwaysSelected,
                SelectedIndex = 0,
                Template = Template(),
            };
            var changes = new List<SelectionChangedEventArgs>();
            target.SelectionChanged += (_, e) => changes.Add(e);
            target.PropertyChanged += (_, e) =>
            {
                if (e.Property == ListBox.SelectedValueProperty && target.SelectedValue is null)
                    items.Add("bar");
            };

            items.Clear();

            Assert.Equal(2, changes.Count);
            Assert.Equal("foo", Assert.Single(changes[0].RemovedItems));
            Assert.Equal("bar", Assert.Single(changes[1].AddedItems));
            Assert.Equal("bar", target.SelectedValue);
            Assert.Equal("bar", Assert.Single(target.SelectedItems!));
        }

        [Fact]
        public void SelectedValue_Handler_Throwing_During_Reset_Does_Not_Affect_Next_Selection()
        {
            var items = new ObservableCollection<string> { "foo" };
            var target = new ListBox
            {
                ItemsSource = items,
                Template = Template(),
                SelectedIndex = 0,
            };
            target.PropertyChanged += (_, e) =>
            {
                if (e.Property == ListBox.SelectedValueProperty && target.SelectedValue is null)
                    throw new InvalidOperationException();
            };

            Assert.Throws<InvalidOperationException>(() => items.Clear());

            var changes = new List<SelectionChangedEventArgs>();
            target.SelectionChanged += (_, e) => changes.Add(e);
            items.Add("bar");
            target.SelectedIndex = 0;

            Assert.Equal("bar", Assert.Single(target.SelectedItems!));
            Assert.Empty(Assert.Single(changes).RemovedItems);
            Assert.Equal("bar", Assert.Single(changes[0].AddedItems));
        }

        [Fact]
        public void Nested_Selection_Changes_During_Source_Replacement_Are_Reported_In_Order()
        {
            var target = new ListBox
            {
                ItemsSource = new[] { "foo" },
                Template = Template(),
                SelectedIndex = 0,
            };
            var changes = new List<SelectionChangedEventArgs>();
            target.PropertyChanged += (_, e) =>
            {
                if (e.Property == ListBox.SelectedValueProperty && target.SelectedValue is null && changes.Count == 0)
                    target.SelectedIndex = 1;
            };
            target.SelectionChanged += (_, e) =>
            {
                changes.Add(e);
                if (changes.Count == 1)
                    target.Selection.Clear();
            };

            target.ItemsSource = new[] { "bar", "baz" };

            Assert.Equal(3, changes.Count);
            Assert.Equal("foo", Assert.Single(changes[0].RemovedItems));
            Assert.Equal("baz", Assert.Single(changes[1].AddedItems));
            Assert.Equal("baz", Assert.Single(changes[2].RemovedItems));
            Assert.Empty(target.Selection.SelectedItems);
            Assert.Null(target.SelectedValue);
        }

        [Fact]
        public void Adding_To_SelectedItems_When_An_Item_Is_Removed_Does_Not_Add_It_Twice()
        {
            var items = new ObservableCollection<string> { "foo", "bar" };
            var target = new ListBox
            {
                ItemsSource = items,
                SelectionMode = SelectionMode.Multiple,
                Template = Template(),
                SelectedIndex = 0,
            };
            target.SelectionChanged += (_, e) =>
            {
                if (e.RemovedItems.Contains("foo"))
                    target.SelectedItems!.Add("bar");
            };

            items.RemoveAt(0);

            Assert.Equal("bar", Assert.Single(target.Selection.SelectedItems));
            Assert.Equal("bar", Assert.Single(target.SelectedItems!));
        }

        [Theory]
        [InlineData(SelectionMode.Single)]
        [InlineData(SelectionMode.Multiple)]
        [InlineData(SelectionMode.AlwaysSelected)]
        [InlineData(SelectionMode.Multiple | SelectionMode.AlwaysSelected)]
        public void Selecting_After_Removing_From_SelectedItems_During_An_Index_Shift_Updates_The_List(
            SelectionMode mode)
        {
            var items = new ObservableCollection<string> { "foo", "bar", "baz" };
            var target = new ListBox
            {
                ItemsSource = items,
                SelectionMode = mode,
                SelectedIndex = 1,
            };
            var changes = new List<SelectionChangedEventArgs>();
            target.PropertyChanged += (_, e) =>
            {
                if (e.Property == ListBox.SelectedIndexProperty && target.SelectedIndex == 2)
                {
                    target.SelectedItems!.Remove("bar");
                    target.Selection.Select(3);
                }
            };
            target.SelectionChanged += (_, e) =>
            {
                changes.Add(e);
                Assert.Equal("baz", Assert.Single(target.SelectedItems!));
            };

            items.Insert(0, "insert");

            var change = Assert.Single(changes);
            Assert.Equal("bar", Assert.Single(change.RemovedItems));
            Assert.Equal("baz", Assert.Single(change.AddedItems));
            Assert.Equal("baz", Assert.Single(target.Selection.SelectedItems));
            Assert.Equal("baz", Assert.Single(target.SelectedItems!));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Removal_Handler_Can_Select_Through_Both_SelectedItems_And_The_Model(bool listFirst)
        {
            var items = new ObservableCollection<string> { "foo", "bar", "baz" };
            var selected = new ObservableCollection<string> { "foo" };
            var target = new ListBox
            {
                ItemsSource = items,
                SelectionMode = SelectionMode.Multiple,
                SelectedItems = selected,
            };
            var changes = new List<SelectionChangedEventArgs>();
            var listChanges = 0;
            selected.CollectionChanged += (_, _) => ++listChanges;
            target.SelectionChanged += (_, e) =>
            {
                changes.Add(e);
                if (e.RemovedItems.Contains("foo"))
                {
                    if (listFirst)
                    {
                        selected.Add("baz");
                        target.Selection.Select(0);
                    }
                    else
                    {
                        target.Selection.Select(0);
                        selected.Add("baz");
                    }
                }
            };

            items.RemoveAt(0);

            Assert.Equal(2, changes.Count);
            Assert.Equal("foo", Assert.Single(changes[0].RemovedItems));
            Assert.Equal(new[] { "bar", "baz" }, changes[1].AddedItems.Cast<string>());
            Assert.Equal(new[] { "bar", "baz" }, target.Selection.SelectedItems);
            Assert.Equal(new[] { "baz", "bar" }, selected);
            Assert.Equal(3, listChanges);
        }

        [Fact]
        public void Deferred_Range_Selection_Preserves_Null_And_Equal_Items_At_Different_Indexes()
        {
            var items = new ObservableCollection<string?> { "foo", "bar", null, "baz", "baz" };
            var target = new ListBox
            {
                ItemsSource = items,
                SelectionMode = SelectionMode.Multiple,
                SelectedIndex = 1,
            };
            target.PropertyChanged += (_, e) =>
            {
                if (e.Property == ListBox.SelectedIndexProperty && target.SelectedIndex == 2)
                {
                    target.SelectedItems!.Add("baz");
                    target.Selection.Clear();
                    target.Selection.SelectRange(3, 5);
                }
            };

            items.Insert(0, "insert");

            Assert.Equal(new[] { null, "baz", "baz" }, target.Selection.SelectedItems);
            Assert.Equal(new[] { "baz", null, "baz" }, target.SelectedItems!.Cast<string?>());
        }

        [Fact]
        public void Replacing_Bound_Selection_Does_Not_Reorder_Or_Rewrite_The_New_List()
        {
            using var application = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);
            var next = new SelectionViewModel
            {
                Items = { "foo", "bar", "baz" },
                SelectedItems = { "baz", "foo" },
            };
            var target = new ListBox
            {
                SelectionMode = SelectionMode.Multiple,
                [!ListBox.ItemsSourceProperty] = new Binding("Items"),
                [!ListBox.SelectedItemsProperty] = new Binding("SelectedItems"),
                DataContext = new SelectionViewModel { Items = { "other" }, SelectedItems = { "other" } },
            };
            Prepare(target);
            var changes = 0;
            next.SelectedItems.CollectionChanged += (_, _) => ++changes;

            target.DataContext = next;

            Assert.Equal(0, changes);
            Assert.Equal(new[] { "baz", "foo" }, next.SelectedItems);
            Assert.Equal(new[] { "foo", "baz" }, target.Selection.SelectedItems);
        }

        [Fact]
        public void Selection_From_Removal_Handler_Precedes_The_Next_Collection_Change()
        {
            var items = new ObservableCollection<string> { "foo", "bar", "baz" };
            var target = new ListBox
            {
                ItemsSource = items,
                Template = Template(),
                SelectionMode = SelectionMode.Multiple,
                SelectedIndex = 0,
            };
            target.SelectionChanged += (_, e) =>
            {
                if (e.RemovedItems.Contains("foo"))
                    target.Selection.Select(1);
            };
            target.PropertyChanged += (_, e) =>
            {
                if (e.Property == ListBox.SelectedIndexProperty && items.Count == 2)
                    items.RemoveAt(1);
            };

            items.RemoveAt(0);

            Assert.Equal(new[] { "bar" }, items);
            Assert.Equal(-1, target.SelectedIndex);
            Assert.Empty(target.Selection.SelectedItems);
            Assert.Empty(target.SelectedItems!);
        }

        [Theory]
        [InlineData(nameof(ListBox.SelectedIndex))]
        [InlineData(nameof(ListBox.SelectedItem))]
        [InlineData(nameof(ListBox.SelectedValue))]
        public void Reading_SelectedItems_During_EndInit_Preserves_The_Previous_List(string propertyName)
        {
            var first = new ObservableCollection<string> { "foo" };
            var next = new ObservableCollection<string> { "baz" };
            var target = new ListBox
            {
                ItemsSource = new[] { "foo" },
                SelectedItems = first,
            };
            var changes = new List<AvaloniaPropertyChangedEventArgs>();
            IList? observed = null;
            target.PropertyChanged += (_, e) =>
            {
                if (e.Property.Name == propertyName)
                    observed = target.SelectedItems;
                if (e.Property == ListBox.SelectedItemsProperty)
                    changes.Add(e);
            };

            target.BeginInit();
            target.ItemsSource = new[] { "bar", "baz" };
            target.SelectedItems = next;
            target.EndInit();

            Assert.Same(next, observed);
            var change = Assert.Single(changes);
            Assert.Same(first, change.OldValue);
            Assert.Same(next, change.NewValue);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Replacing_SelectedItems_In_SelectionChanged_Reports_Each_List_In_Order(bool replaceDataContext)
        {
            using var application = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);
            var first = new SelectionViewModel { Items = { "foo" }, SelectedItems = { "foo" } };
            var second = new SelectionViewModel { Items = { "bar", "baz" }, SelectedItems = { "baz" } };
            var third = new SelectionViewModel { Items = { "bar", "baz" }, SelectedItems = { "bar" } };
            var target = new ListBox
            {
                SelectionMode = SelectionMode.Multiple,
                [!ListBox.ItemsSourceProperty] = new Binding("Items"),
                [!ListBox.SelectedItemsProperty] = new Binding("SelectedItems"),
                DataContext = first,
            };
            Prepare(target);

            var changes = new List<AvaloniaPropertyChangedEventArgs>();
            target.PropertyChanged += (_, e) =>
            {
                if (e.Property == ListBox.SelectedItemsProperty)
                {
                    Assert.Same(e.NewValue, target.SelectedItems);
                    changes.Add(e);
                }
            };
            target.SelectionChanged += (_, e) =>
            {
                if (e.AddedItems.Contains("baz"))
                {
                    if (replaceDataContext)
                        target.DataContext = third;
                    else
                        target.SelectedItems = third.SelectedItems;
                }
            };

            target.DataContext = second;

            Assert.Equal(2, changes.Count);
            Assert.Same(first.SelectedItems, changes[0].OldValue);
            Assert.Same(second.SelectedItems, changes[0].NewValue);
            Assert.Same(second.SelectedItems, changes[1].OldValue);
            Assert.Same(third.SelectedItems, changes[1].NewValue);
            Assert.Same(third.SelectedItems, target.SelectedItems);
            Assert.Equal("bar", target.SelectedItem);
        }

        [Fact]
        public void Two_Handlers_Assigning_The_Same_SelectedItems_List_Report_The_Replacement_Once()
        {
            var first = new ObservableCollection<string> { "foo" };
            var second = new ObservableCollection<string> { "baz" };
            var third = new ObservableCollection<string> { "bar" };
            var target = new ListBox
            {
                ItemsSource = new[] { "foo" },
                SelectedItems = first,
            };
            var changes = new List<AvaloniaPropertyChangedEventArgs>();
            target.PropertyChanged += (_, e) =>
            {
                if (e.Property == ListBox.SelectedItemsProperty)
                {
                    changes.Add(e);
                    if (e.NewValue == second)
                        target.SelectedItems = third;
                }
                else if (e.Property == ListBox.SelectedIndexProperty && target.SelectedIndex == 1)
                {
                    target.SelectedItems = third;
                }
            };

            target.BeginInit();
            target.ItemsSource = new[] { "bar", "baz" };
            target.SelectedItems = second;
            target.EndInit();

            Assert.Equal(2, changes.Count);
            Assert.Same(first, changes[0].OldValue);
            Assert.Same(second, changes[0].NewValue);
            Assert.Same(second, changes[1].OldValue);
            Assert.Same(third, changes[1].NewValue);
            Assert.Same(third, target.SelectedItems);
        }

        [Fact]
        public void Throwing_During_EndInit_Does_Not_Defer_The_Next_SelectedItems_Change()
        {
            var second = new ObservableCollection<string> { "baz" };
            var third = new ObservableCollection<string> { "bar" };
            var target = new ListBox
            {
                ItemsSource = new[] { "foo" },
                SelectedItems = new ObservableCollection<string> { "foo" },
            };
            target.SelectionChanged += (_, e) =>
            {
                if (e.AddedItems.Contains("baz"))
                    throw new InvalidOperationException();
            };

            target.BeginInit();
            target.ItemsSource = new[] { "bar", "baz" };
            target.SelectedItems = second;
            Assert.Throws<InvalidOperationException>(target.EndInit);
            Assert.Same(second, target.SelectedItems);

            var changes = new List<AvaloniaPropertyChangedEventArgs>();
            target.PropertyChanged += (_, e) =>
            {
                if (e.Property == ListBox.SelectedItemsProperty)
                    changes.Add(e);
            };
            target.SelectedItems = third;

            var change = Assert.Single(changes);
            Assert.Same(second, change.OldValue);
            Assert.Same(third, change.NewValue);
        }

        [Fact]
        public void SelectedItems_Handler_Sees_The_Selection_Of_The_New_DataContext()
        {
            using var application = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);
            var first = new SelectionViewModel { Items = { "foo" }, SelectedItems = { "foo" } };
            var next = new SelectionViewModel { Items = { "bar", "baz" }, SelectedItems = { "baz" } };
            var target = new ListBox
            {
                SelectionMode = SelectionMode.Multiple,
                [!ListBox.ItemsSourceProperty] = new Binding("Items"),
                [!ListBox.SelectedItemsProperty] = new Binding("SelectedItems"),
                DataContext = first,
            };
            Prepare(target);
            var calls = 0;
            target.PropertyChanged += (_, e) =>
            {
                if (e.Property == ListBox.SelectedItemsProperty)
                {
                    ++calls;
                    Assert.Same(next.SelectedItems, target.SelectedItems);
                    Assert.Equal("baz", target.SelectedItem);
                    next.Items.Insert(0, "new");
                }
            };

            target.DataContext = next;

            Assert.Equal(1, calls);
            Assert.Equal(2, target.SelectedIndex);
            Assert.Equal("baz", target.SelectedValue);
            Assert.Equal("baz", Assert.Single(next.SelectedItems));
            Assert.Equal("foo", Assert.Single(first.SelectedItems));
        }

        [Fact]
        public void SelectedValue_Handler_Can_Replace_The_Source_Before_SelectionChanged_Selects_An_Item()
        {
            var items = new ObservableCollection<string> { "foo" };
            var target = new ListBox
            {
                SelectionMode = SelectionMode.AlwaysSelected,
                ItemsSource = items,
                Template = Template(),
                SelectedIndex = 0,
            };
            var replacement = new[] { "bar", "baz" };
            target.PropertyChanged += (_, e) =>
            {
                if (e.Property == ListBox.SelectedValueProperty && target.SelectedValue is null)
                    target.ItemsSource = replacement;
            };
            target.SelectionChanged += (_, e) =>
            {
                if (e.RemovedItems.Contains("foo"))
                    target.SelectedIndex = 1;
            };

            items.Clear();

            Assert.Same(replacement, target.Selection.Source);
            Assert.Equal("baz", target.SelectedValue);
            Assert.Equal("baz", Assert.Single(target.SelectedItems!));
        }

        [Fact]
        public void Replacing_The_Source_In_A_Removal_Handler_Completes_The_New_Selection()
        {
            var items = new ObservableCollection<string> { "foo", "bar", "baz", "qux" };
            var target = new ListBox
            {
                ItemsSource = items,
                Template = Template(),
                SelectionMode = SelectionMode.Multiple,
                SelectedIndex = 0,
            };
            target.Selection.Select(3);
            var replacement = new[] { "other" };
            target.SelectionChanged += (_, e) =>
            {
                if (e.RemovedItems.Contains("foo"))
                    target.ItemsSource = replacement;
            };

            items.RemoveAt(0);

            Assert.Same(replacement, target.Selection.Source);
            Assert.Equal(-1, target.SelectedIndex);
            Assert.Empty(target.Selection.SelectedItems);
            Assert.Empty(target.SelectedItems!);
            Assert.Null(target.SelectedValue);
        }

        [Fact]
        public void Removing_The_Item_Selected_By_A_SelectedValue_Handler_Reports_Both_Removals()
        {
            var items = new ObservableCollection<string> { "foo", "bar", "baz" };
            var target = new ListBox
            {
                ItemsSource = items,
                Template = Template(),
                SelectionMode = SelectionMode.Multiple,
                SelectedIndex = 0,
            };
            var changes = new List<SelectionChangedEventArgs>();
            target.PropertyChanged += (_, e) =>
            {
                if (e.Property == ListBox.SelectedValueProperty && target.SelectedValue is null && items.Count == 2)
                    target.SelectedItems!.Add("baz");
            };
            target.SelectionChanged += (_, e) =>
            {
                changes.Add(e);
                if (e.RemovedItems.Contains("foo"))
                    items.Remove("baz");
            };

            items.Remove("foo");

            Assert.Equal(3, changes.Count);
            Assert.Equal("foo", Assert.Single(changes[0].RemovedItems));
            Assert.Equal("baz", Assert.Single(changes[1].AddedItems));
            Assert.Equal("baz", Assert.Single(changes[2].RemovedItems));
            Assert.Empty(target.Selection.SelectedItems);
            Assert.Empty(target.SelectedItems!);
            Assert.Null(target.SelectedValue);
        }

        [Fact]
        public void Reselecting_An_Item_While_Clearing_SelectedItems_During_A_Source_Change_Updates_The_List()
        {
            using var application = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);
            var target = new ListBox
            {
                SelectionMode = SelectionMode.Multiple,
                [!ListBox.ItemsSourceProperty] = new Binding("Items"),
                DataContext = new SelectionViewModel { Items = { "foo", "bar" } },
                Template = Template(),
            };

            Prepare(target);
            target.SelectedIndex = 1;
            var cleared = false;
            target.SelectionChanged += (_, e) =>
            {
                if (!cleared && e.AddedItems.Contains("bar"))
                {
                    cleared = true;
                    target.SelectedItems!.Clear();
                }
            };
            target.PropertyChanged += (_, e) =>
            {
                if (e.Property == ListBox.SelectedValueProperty && target.SelectedValue is null)
                    target.SelectedIndex = 1;
            };

            target.DataContext = new SelectionViewModel { Items = { "baz", "bar" } };

            Assert.True(cleared);
            Assert.Equal("bar", Assert.Single(target.Selection.SelectedItems));
            Assert.Equal("bar", Assert.Single(target.SelectedItems!));
        }

        [Theory]
        [InlineData(SelectionMode.Single, -1, null)]
        [InlineData(SelectionMode.AlwaysSelected, 0, "new")]
        public void Replacing_The_Source_When_An_Insertion_Shifts_The_Restored_Selection_Completes_The_Change(
            SelectionMode mode, int expectedIndex, string? expectedItem)
        {
            using var application = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);
            var target = new ListBox
            {
                SelectionMode = mode,
                [!ListBox.ItemsSourceProperty] = new Binding("Items"),
                DataContext = new SelectionViewModel { Items = { "foo", "bar" } },
                Template = Template(),
            };

            Prepare(target);
            target.SelectedIndex = 1;
            var next = new SelectionViewModel { Items = { "baz", "bar" } };
            var replacement = new[] { "new", "other" };
            var removed = new List<object?>();
            target.SelectionChanged += (_, e) =>
            {
                removed.AddRange(e.RemovedItems.Cast<object?>());
                if (e.AddedItems.Contains("bar"))
                    next.Items.Insert(0, "first");
            };
            target.PropertyChanged += (_, e) =>
            {
                if (e.Property == ListBox.SelectedIndexProperty && target.SelectedIndex == 2)
                    target.ItemsSource = replacement;
            };

            target.DataContext = next;

            Assert.Same(replacement, target.Selection.Source);
            Assert.Equal(expectedIndex, target.SelectedIndex);
            Assert.Equal(expectedItem, target.SelectedItem);
            Assert.Equal(expectedItem, target.SelectedValue);
            Assert.Equal(target.Selection.SelectedItems, target.SelectedItems!.Cast<object?>());
            Assert.Equal(new[] { "bar", "bar" }, removed);
        }

        [Theory]
        [InlineData(SelectionMode.Multiple)]
        [InlineData(SelectionMode.Multiple | SelectionMode.AlwaysSelected)]
        public void Nested_Reset_Reports_Each_Removed_Item_Once_When_The_First_Reset_Retains_An_Item(SelectionMode mode)
        {
            using var application = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);
            var items = new ResettingCollection(3);
            var target = new ListBox
            {
                ItemsSource = items,
                SelectionMode = mode,
                Template = Template(),
                SelectedIndex = 0,
            };
            target.Selection.Select(2);
            Prepare(target);

            var changes = new List<SelectionChangedEventArgs>();
            target.SelectionChanged += (_, e) => changes.Add(e);
            target.PropertyChanged += (_, e) =>
            {
                if (e.Property == ListBox.SelectedValueProperty && Equals(target.SelectedValue, "Item2"))
                    items.Reset(Array.Empty<string>());
            };

            items.Reset(new[] { "Item1", "Item2" });

            Assert.Equal(new[] { "Item0", "Item2" }, changes.SelectMany(e => e.RemovedItems.Cast<object?>()));
            Assert.All(changes, e => Assert.Empty(e.AddedItems));
            Assert.Empty(target.Selection.SelectedItems);
            Assert.Empty(target.SelectedItems!);
            Assert.Null(target.SelectedValue);
        }

        [Fact]
        public void Setting_SelectedIndex_After_An_Insertion_In_SelectedValue_Handler_Replaces_Multiple_Selection()
        {
            using var application = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);
            var next = new SelectionViewModel
            {
                Items = { "foo", "bar" },
                SelectedItems = { "bar", "foo" },
            };
            var target = new ListBox
            {
                SelectionMode = SelectionMode.Multiple,
                [!ListBox.ItemsSourceProperty] = new Binding("Items"),
                [!ListBox.SelectedItemsProperty] = new Binding("SelectedItems"),
                DataContext = new SelectionViewModel { Items = { "baz" }, SelectedItems = { "baz" } },
            };
            target.PropertyChanged += (_, e) =>
            {
                if (e.Property == ListBox.SelectedValueProperty && Equals(target.SelectedValue, "bar"))
                    next.Items.Insert(0, "first");
            };
            target.SelectionChanged += (_, e) =>
            {
                if (e.AddedItems.Contains("bar"))
                    target.SelectedIndex = 2;
            };

            target.DataContext = next;

            Assert.Equal(2, target.SelectedIndex);
            Assert.Equal("bar", Assert.Single(target.Selection.SelectedItems));
            Assert.Equal("bar", Assert.Single(next.SelectedItems));
        }

        [Fact]
        public void Changing_ItemsSource_With_AlwaysSelected_Looks_Up_The_Retained_Item_Once()
        {
            var target = new ListBox
            {
                SelectionMode = SelectionMode.AlwaysSelected,
                ItemsSource = new[] { "foo", "bar" },
                SelectedIndex = 1,
            };
            var items = new IndexOfCountingList { "baz", "qux", "bar" };

            target.ItemsSource = items;

            Assert.Equal(1, items.IndexOfCalls);
            Assert.Equal(2, target.SelectedIndex);
            Assert.Equal("bar", target.SelectedValue);
            Assert.Equal("bar", Assert.Single(target.SelectedItems!));
        }

        [Theory]
        [InlineData(SelectionMode.Single)]
        [InlineData(SelectionMode.Multiple)]
        [InlineData(SelectionMode.AlwaysSelected)]
        [InlineData(SelectionMode.Multiple | SelectionMode.AlwaysSelected)]
        public void Source_Handler_Changes_SelectedItems_Before_The_New_Selection_Is_Reported(SelectionMode mode)
        {
            var target = new ListBox
            {
                SelectionMode = mode,
                ItemsSource = new[] { "foo" },
                SelectedIndex = 0,
            };
            var selectedItems = target.SelectedItems!;
            var changes = new List<SelectionChangedEventArgs>();
            target.SelectionChanged += (_, e) => changes.Add(e);
            target.Selection.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(target.Selection.Source))
                    selectedItems[0] = "baz";
            };

            target.ItemsSource = new[] { "bar", "baz" };

            Assert.Equal(1, target.SelectedIndex);
            Assert.Equal("baz", target.SelectedItem);
            Assert.Equal("baz", target.SelectedValue);
            Assert.Equal("baz", Assert.Single(target.Selection.SelectedItems));
            Assert.Equal("baz", Assert.Single(selectedItems));
            Assert.Collection(changes,
                removed =>
                {
                    Assert.Equal("foo", Assert.Single(removed.RemovedItems));
                    Assert.Empty(removed.AddedItems);
                },
                added =>
                {
                    Assert.Empty(added.RemovedItems);
                    Assert.Equal("baz", Assert.Single(added.AddedItems));
                });
        }

        [Fact]
        public void SelectionChanged_Handler_Can_Select_Another_Item_After_The_Source_Handler_Changes_SelectedItems()
        {
            var target = new ListBox
            {
                SelectionMode = SelectionMode.AlwaysSelected,
                ItemsSource = new[] { "foo" },
            };
            target.Selection.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(target.Selection.Source))
                    target.SelectedItems![0] = "baz";
            };
            var added = new List<object?>();
            target.SelectionChanged += (_, e) =>
            {
                added.AddRange(e.AddedItems.Cast<object?>());
                if (e.AddedItems.Contains("baz"))
                    target.SelectedIndex = 2;
            };

            target.ItemsSource = new[] { "bar", "baz", "qux" };

            Assert.Equal(new[] { "baz", "qux" }, added);
            Assert.Equal(2, target.SelectedIndex);
            Assert.Equal("qux", target.SelectedValue);
            Assert.Equal("qux", Assert.Single(target.SelectedItems!));
        }

        [Theory]
        [InlineData(false, 1)]
        [InlineData(true, 2)]
        public void Changing_SelectedItems_During_Source_Replacement_Uses_The_New_Item_Index(
            bool retainOldItem, int expectedIndex)
        {
            var target = new ListBox
            {
                SelectionMode = SelectionMode.AlwaysSelected,
                ItemsSource = new[] { "foo" },
            };
            var changes = new List<SelectionChangedEventArgs>();
            target.SelectionChanged += (_, e) =>
            {
                changes.Add(e);
                if (e.AddedItems.Contains("bar"))
                    target.SelectedItems![0] = "baz";
            };

            target.ItemsSource = retainOldItem ? new[] { "bar", "foo", "baz" } : new[] { "bar", "baz" };

            Assert.Equal(expectedIndex, target.SelectedIndex);
            Assert.Equal("baz", target.SelectedValue);
            Assert.Equal("baz", Assert.Single(target.SelectedItems!));
            Assert.Equal(3, changes.Count);
            Assert.Equal("foo", Assert.Single(changes[0].RemovedItems));
            Assert.Empty(changes[0].AddedItems);
            Assert.Empty(changes[1].RemovedItems);
            Assert.Equal("bar", Assert.Single(changes[1].AddedItems));
            Assert.Equal("bar", Assert.Single(changes[2].RemovedItems));
            Assert.Equal("baz", Assert.Single(changes[2].AddedItems));
        }

        private sealed class IndexOfCountingList : Collection<string>, IList
        {
            public int IndexOfCalls { get; private set; }

            int IList.IndexOf(object? value)
            {
                ++IndexOfCalls;
                return IndexOf((string)value!);
            }
        }
    }
}
