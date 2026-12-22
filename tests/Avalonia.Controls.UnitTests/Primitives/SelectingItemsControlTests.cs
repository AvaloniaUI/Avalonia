using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Collections;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Selection;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Data;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.UnitTests;
using Avalonia.VisualTree;
using Moq;
using Xunit;

namespace Avalonia.Controls.UnitTests.Primitives
{
    public partial class SelectingItemsControlTests : ScopedTestBase
    {
        private MouseTestHelper _helper = new MouseTestHelper();

        [Fact]
        public void SelectedIndex_Should_Initially_Be_Minus_1()
        {
            var items = new[]
            {
                new Item(),
                new Item(),
            };

            var target = new SelectingItemsControl
            {
                ItemsSource = items,
                Template = Template(),
            };

            Assert.Equal(-1, target.SelectedIndex);
        }

        [Fact]
        public void Item_IsSelected_Should_Initially_Be_False()
        {
            var items = new[]
            {
                new Item(),
                new Item(),
            };

            var target = new SelectingItemsControl
            {
                ItemsSource = items,
                Template = Template(),
            };

            Prepare(target);

            Assert.False(items[0].IsSelected);
            Assert.False(items[1].IsSelected);
        }

        [Fact]
        public void Setting_SelectedItem_Should_Set_Item_IsSelected_True()
        {
            var items = new[]
            {
                new Item(),
                new Item(),
            };

            var target = new SelectingItemsControl
            {
                ItemsSource = items,
                Template = Template(),
            };

            Prepare(target);

            target.SelectedItem = items[1];

            Assert.False(items[0].IsSelected);
            Assert.True(items[1].IsSelected);
        }

        [Fact]
        public void Setting_SelectedItem_Before_ApplyTemplate_Should_Set_Item_IsSelected_True()
        {
            var items = new[]
            {
                new Item(),
                new Item(),
            };

            var target = new SelectingItemsControl
            {
                ItemsSource = items,
                Template = Template(),
            };

            target.SelectedItem = items[1];
            Prepare(target);

            Assert.False(items[0].IsSelected);
            Assert.True(items[1].IsSelected);
        }

        [Fact]
        public void SelectedIndex_Should_Be_Minus_1_After_Initialize()
        {
            var items = new[]
            {
                new Item(),
                new Item(),
            };

            var target = new ListBox();
            target.BeginInit();
            target.ItemsSource = items;
            target.Template = Template();
            target.EndInit();

            Assert.Equal(-1, target.SelectedIndex);
        }

        [Fact]
        public void SelectedIndex_Should_Be_Minus_1_Without_Initialize()
        {
            var items = new[]
            {
                new Item(),
                new Item(),
            };

            var target = new ListBox();
            target.ItemsSource = items;
            target.Template = Template();
            target.DataContext = new object();

            Assert.Equal(-1, target.SelectedIndex);
        }

        [Fact]
        public void SelectedIndex_Should_Be_0_After_Initialize_With_AlwaysSelected()
        {
            var items = new[]
            {
                new Item(),
                new Item(),
            };

            var target = new ListBox();
            target.BeginInit();
            target.SelectionMode = SelectionMode.Single | SelectionMode.AlwaysSelected;
            target.ItemsSource = items;
            target.Template = Template();
            target.EndInit();

            Prepare(target);

            Assert.Equal(0, target.SelectedIndex);
        }

        [Fact]
        public void Setting_SelectedIndex_During_Initialize_Should_Select_Item_When_AlwaysSelected_Is_Used()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

            var listBox = new ListBox
            {
                SelectionMode = SelectionMode.Single | SelectionMode.AlwaysSelected
            };

            listBox.BeginInit();

            listBox.SelectedIndex = 1;
            var items = new AvaloniaList<string>();
            listBox.ItemsSource = items;
            items.Add("A");
            items.Add("B");
            items.Add("C");

            listBox.EndInit();

            Prepare(listBox);

            Assert.Equal("B", listBox.SelectedItem);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Setting_SelectedIndex_During_Initialize_Raises_SelectionChanged_Once(bool comboBox)
        {
            // The order XAML uses: rooted, SelectedIndex set and inline items added before EndInit
            SelectingItemsControl target = comboBox ? new ComboBox() : new ListBox();
            var first = "first";
            var second = "second";
            var raised = new List<(object[] Added, object[] Removed)>();
            var root = new TestRoot();

            root.BeginInit();
            target.BeginInit();
            root.Child = target;
            target.SelectedIndex = 0;
            target.SelectionChanged += (_, e) => raised.Add((e.AddedItems.Cast<object>().ToArray(), e.RemovedItems.Cast<object>().ToArray()));
            target.Items.Add(first);
            target.Items.Add(second);
            target.EndInit();
            root.EndInit();

            var change = Assert.Single(raised);
            Assert.Equal(new object[] { first }, change.Added);
            Assert.Empty(change.Removed);
            Assert.Same(first, target.SelectedItem);
        }

        [Fact]
        public void Setting_SelectedIndex_Before_Initialize_Should_Retain_Selection()
        {
            var listBox = new ListBox
            {
                SelectionMode = SelectionMode.Single,
                ItemsSource = new[] { "foo", "bar", "baz" },
                SelectedIndex = 1
            };

            listBox.BeginInit();

            listBox.EndInit();

            Assert.Equal(1, listBox.SelectedIndex);
            Assert.Equal("bar", listBox.SelectedItem);
        }

        [Fact]
        public void Setting_SelectedIndex_During_Initialize_Should_Take_Priority_Over_Previous_Value()
        {
            var listBox = new ListBox
            {
                SelectionMode = SelectionMode.Single,
                ItemsSource = new[] { "foo", "bar", "baz" },
                SelectedIndex = 2
            };

            listBox.BeginInit();

            listBox.SelectedIndex = 1;

            listBox.EndInit();

            Assert.Equal(1, listBox.SelectedIndex);
            Assert.Equal("bar", listBox.SelectedItem);
        }

        [Fact]
        public void Setting_SelectedItem_Before_Initialize_Should_Retain_Selection()
        {
            var listBox = new ListBox
            {
                SelectionMode = SelectionMode.Single,
                ItemsSource = new[] { "foo", "bar", "baz" },
                SelectedItem = "bar"
            };

            listBox.BeginInit();

            listBox.EndInit();

            Assert.Equal(1, listBox.SelectedIndex);
            Assert.Equal("bar", listBox.SelectedItem);
        }


        [Fact]
        public void Setting_SelectedItems_Before_Initialize_Should_Retain_Selection()
        {
            var listBox = new ListBox
            {
                SelectionMode = SelectionMode.Multiple,
                ItemsSource = new[] { "foo", "bar", "baz" },
            };

            var selected = new[] { "foo", "bar" };

            foreach (var v in selected)
            {
                listBox.SelectedItems!.Add(v);
            }

            listBox.BeginInit();

            listBox.EndInit();

            Assert.Equal(selected, listBox.SelectedItems);
        }

        [Fact]
        public void Setting_SelectedItems_During_Initialize_Should_Take_Priority_Over_Previous_Value()
        {
            var listBox = new ListBox
            {
                SelectionMode = SelectionMode.Multiple,
                ItemsSource = new[] { "foo", "bar", "baz" },
            };

            var selected = new[] { "foo", "bar" };

            foreach (var v in new[] { "bar", "baz" })
            {
                listBox.SelectedItems!.Add(v);
            }

            listBox.BeginInit();

            listBox.SelectedItems = new AvaloniaList<object>(selected);

            listBox.EndInit();

            Assert.Equal(selected, listBox.SelectedItems);
        }

        [Fact]
        public void Setting_SelectedIndex_Before_Initialize_With_AlwaysSelected_Should_Retain_Selection()
        {
            var listBox = new ListBox
            {
                SelectionMode = SelectionMode.Single | SelectionMode.AlwaysSelected,

                ItemsSource = new[] { "foo", "bar", "baz" },
                SelectedIndex = 1
            };

            listBox.BeginInit();

            listBox.EndInit();

            Assert.Equal(1, listBox.SelectedIndex);
            Assert.Equal("bar", listBox.SelectedItem);
        }

        [Fact]
        public void Setting_SelectedIndex_Before_ApplyTemplate_Should_Set_Item_IsSelected_True()
        {
            var items = new[]
            {
                new Item(),
                new Item(),
            };

            var target = new SelectingItemsControl
            {
                ItemsSource = items,
                Template = Template(),
            };

            target.SelectedIndex = 1;
            Prepare(target);

            Assert.False(items[0].IsSelected);
            Assert.True(items[1].IsSelected);
        }

        [Fact]
        public void Setting_SelectedItem_Should_Set_SelectedIndex()
        {
            var items = new[]
            {
                new Item(),
                new Item(),
            };

            var target = new SelectingItemsControl
            {
                ItemsSource = items,
                Template = Template(),
            };

            target.ApplyTemplate();
            target.SelectedItem = items[1];

            Assert.Equal(items[1], target.SelectedItem);
            Assert.Equal(1, target.SelectedIndex);
        }

        [Fact]
        public void SelectedIndex_Item_Is_Updated_As_Items_Removed_When_Last_Item_Is_Selected()
        {
            var items = new ObservableCollection<string>
            {
               "Foo",
               "Bar",
               "FooBar"
            };

            var target = new SelectingItemsControl
            {
                ItemsSource = items,
                Template = Template(),
            };

            target.ApplyTemplate();
            target.SelectedItem = items[2];

            Assert.Equal(items[2], target.SelectedItem);
            Assert.Equal(2, target.SelectedIndex);

            items.RemoveAt(0);

            Assert.Equal(items[1], target.SelectedItem);
            Assert.Equal(1, target.SelectedIndex);
        }

        [Fact]
        public void Setting_SelectedItem_To_Not_Present_Item_Should_Clear_Selection()
        {
            var items = new[]
            {
                new Item(),
                new Item(),
            };

            var target = new SelectingItemsControl
            {
                ItemsSource = items,
                Template = Template(),
            };

            target.ApplyTemplate();
            target.SelectedItem = items[1];

            Assert.Equal(items[1], target.SelectedItem);
            Assert.Equal(1, target.SelectedIndex);

            target.SelectedItem = new Item();

            Assert.Null(target.SelectedItem);
            Assert.Equal(-1, target.SelectedIndex);
        }

        [Fact]
        public void Setting_SelectedIndex_Should_Set_SelectedItem()
        {
            var items = new[]
            {
                new Item(),
                new Item(),
            };

            var target = new SelectingItemsControl
            {
                ItemsSource = items,
                Template = Template(),
            };

            target.ApplyTemplate();
            target.SelectedIndex = 1;

            Assert.Equal(items[1], target.SelectedItem);
        }

        [Fact]
        public void Setting_SelectedIndex_Out_Of_Bounds_With_ItemsSource_Should_Clear_Selection()
        {
            var items = new[]
            {
                new Item(),
                new Item(),
            };

            var target = new SelectingItemsControl
            {
                ItemsSource = items,
                Template = Template(),
            };

            target.ApplyTemplate();
            target.SelectedIndex = 2;

            Assert.Equal(-1, target.SelectedIndex);
        }

        [Fact]
        public void Setting_SelectedIndex_Out_Of_Bounds_Without_ItemsSource_Should_Keep_Selection_Until_ItemsSource_Is_Set()
        {
            var target = new SelectingItemsControl
            {
                Template = Template()
            };

            target.ApplyTemplate();
            target.SelectedIndex = 2;

            Assert.Equal(2, target.SelectedIndex);

            target.ItemsSource = Array.Empty<Item>();

            Assert.Equal(-1, target.SelectedIndex);
        }

        [Fact]
        public void Setting_SelectedIndex_Without_ItemsSource_Should_Keep_Selection_If_Index_Exists_When_ItemsSource_IsSet()
        {
            var target = new SelectingItemsControl
            {
                Template = Template()
            };

            target.ApplyTemplate();
            target.SelectedIndex = 2;

            Assert.Equal(2, target.SelectedIndex);

            var items = new Item[] { new(), new(), new(), new() };
            target.ItemsSource = items;

            Assert.Equal(2, target.SelectedIndex);
            Assert.Same(items[2], target.SelectedItem);
        }

        [Fact]
        public void Setting_SelectedItem_To_Non_Existent_Item_With_ItemsSource_Should_Clear_Selection()
        {
            var target = new SelectingItemsControl
            {
                ItemsSource = Array.Empty<Item>(),
                Template = Template()
            };

            target.ApplyTemplate();
            target.SelectedItem = new Item();

            Assert.Equal(-1, target.SelectedIndex);
            Assert.Null(target.SelectedItem);
        }

        [Fact]
        public void Setting_SelectedItem_To_Non_Existent_Item_Without_ItemsSource_Should_Keep_Selection_Until_ItemsSource_Is_Set()
        {
            var item = new Item();

            var target = new SelectingItemsControl
            {
                Template = Template()
            };

            target.ApplyTemplate();
            target.SelectedItem = item;

            Assert.Equal(-1, target.SelectedIndex);
            Assert.Same(item, target.SelectedItem);

            target.ItemsSource = Array.Empty<Item>();

            Assert.Equal(-1, target.SelectedIndex);
            Assert.Null(target.SelectedItem);
        }

        [Fact]
        public void Setting_SelectedItem_Without_ItemsSource_Should_Keep_Selection_If_Item_Exists_When_ItemsSource_IsSet()
        {
            var item = new Item();

            var target = new SelectingItemsControl
            {
                Template = Template()
            };

            target.ApplyTemplate();
            target.SelectedItem = item;

            Assert.Equal(-1, target.SelectedIndex);
            Assert.Same(item, target.SelectedItem);

            target.ItemsSource = new[] { new(), new(), item, new() };

            Assert.Equal(2, target.SelectedIndex);
            Assert.Same(item, target.SelectedItem);
        }

        [Fact]
        public void Adding_Selected_Item_Should_Update_Selection()
        {
            var items = new AvaloniaList<Item>(new[]
            {
                new Item(),
                new Item(),
            });

            var target = new SelectingItemsControl
            {
                ItemsSource = items,
                Template = Template(),
            };

            Prepare(target);
            items.Add(new Item { IsSelected = true });

            Assert.Equal(2, target.SelectedIndex);
            Assert.Equal(items[2], target.SelectedItem);
        }

        [Fact]
        public void Setting_Items_To_Null_Should_Clear_Selection()
        {
            var items = new AvaloniaList<Item>
            {
                new Item(),
                new Item(),
            };

            var target = new SelectingItemsControl
            {
                ItemsSource = items,
                Template = Template(),
            };

            target.ApplyTemplate();
            target.SelectedIndex = 1;

            Assert.Equal(items[1], target.SelectedItem);
            Assert.Equal(1, target.SelectedIndex);

            target.ItemsSource = null;

            Assert.Null(target.SelectedItem);
            Assert.Equal(-1, target.SelectedIndex);
        }

        [Fact]
        public void Removing_Selected_Item_Should_Clear_Selection()
        {
            var items = new AvaloniaList<Item>
            {
                new Item(),
                new Item(),
            };

            var target = new SelectingItemsControl
            {
                ItemsSource = items,
                Template = Template(),
            };

            Prepare(target);
            target.SelectedIndex = 1;

            Assert.Equal(items[1], target.SelectedItem);
            Assert.Equal(1, target.SelectedIndex);

            SelectionChangedEventArgs? receivedArgs = null;

            target.SelectionChanged += (_, args) => receivedArgs = args;

            var removed = items[1];

            items.RemoveAt(1);

            Assert.Null(target.SelectedItem);
            Assert.Equal(-1, target.SelectedIndex);
            Assert.NotNull(receivedArgs);
            Assert.Empty(receivedArgs.AddedItems);
            Assert.Equal(new[] { removed }, receivedArgs.RemovedItems);
            Assert.False(items.Single().IsSelected);
        }

        [Fact]
        public void Removing_Selected_Item_Should_Update_Selection_With_AlwaysSelected()
        {
            var item0 = new Item();
            var item1 = new Item();
            var items = new AvaloniaList<Item>
            {
                item0,
                item1,
            };

            var target = new TestSelector
            {
                ItemsSource = items,
                Template = Template(),
                SelectionMode = SelectionMode.AlwaysSelected,
            };

            Prepare(target);
            target.SelectedIndex = 1;

            Assert.Equal(items[1], target.SelectedItem);
            Assert.Equal(1, target.SelectedIndex);

            SelectionChangedEventArgs? receivedArgs = null;

            target.SelectionChanged += (_, args) => receivedArgs = args;

            items.RemoveAt(1);

            Assert.Same(item0, target.SelectedItem);
            Assert.Equal(0, target.SelectedIndex);
            Assert.NotNull(receivedArgs);
            Assert.Equal(new[] { item0 }, receivedArgs.AddedItems);
            Assert.Equal(new[] { item1 }, receivedArgs.RemovedItems);
            Assert.True(items.Single().IsSelected);
        }

        [Fact]
        public void Removing_Selected_Item_Should_Clear_Selection_With_BeginInit()
        {
            var items = new AvaloniaList<Item>
            {
                new Item(),
                new Item(),
            };

            var target = new SelectingItemsControl();
            target.BeginInit();
            target.ItemsSource = items;
            target.Template = Template();
            target.EndInit();

            Prepare(target);
            target.SelectedIndex = 0;

            Assert.Equal(items[0], target.SelectedItem);
            Assert.Equal(0, target.SelectedIndex);

            SelectionChangedEventArgs? receivedArgs = null;

            target.SelectionChanged += (_, args) => receivedArgs = args;

            var removed = items[0];

            items.RemoveAt(0);

            Assert.Null(target.SelectedItem);
            Assert.Equal(-1, target.SelectedIndex);
            Assert.NotNull(receivedArgs);
            Assert.Empty(receivedArgs.AddedItems);
            Assert.Equal(new[] { removed }, receivedArgs.RemovedItems);
            Assert.False(items.Single().IsSelected);
        }

        [Fact]
        public void Replacing_Selected_Item_Should_Clear_Selection()
        {
            var items = new AvaloniaList<Item>
            {
                new Item(),
                new Item(),
            };

            var target = new SelectingItemsControl
            {
                ItemsSource = items,
                Template = Template(),
            };

            Prepare(target);
            target.SelectedIndex = 1;

            Assert.Equal(items[1], target.SelectedItem);
            Assert.Equal(1, target.SelectedIndex);

            SelectionChangedEventArgs? receivedArgs = null;

            target.SelectionChanged += (_, args) => receivedArgs = args;

            var removed = items[1];
            items[1] = new Item();

            Assert.Null(target.SelectedItem);
            Assert.Equal(-1, target.SelectedIndex);
            Assert.NotNull(receivedArgs);
            Assert.Empty(receivedArgs.AddedItems);
            Assert.Equal(new[] { removed }, receivedArgs.RemovedItems);
            Assert.All(items, x => Assert.False(x.IsSelected));
        }

        [Fact]
        public void Moving_Selected_Item_Should_Clear_Selection()
        {
            using var app = Start();
            var items = new ObservableCollection<string> { "foo", "bar" };
            var target = new SelectingItemsControl
            {
                ItemsSource = items,
                Template = Template(),
            };

            Prepare(target);
            target.SelectedIndex = 1;

            Assert.Equal(items[1], target.SelectedItem);
            Assert.Equal(1, target.SelectedIndex);

            SelectionChangedEventArgs? receivedArgs = null;

            target.SelectionChanged += (_, args) => receivedArgs = args;

            var removed = items[1];
            items.Move(1, 0);

            Assert.Null(target.SelectedItem);
            Assert.Equal(-1, target.SelectedIndex);
            Assert.NotNull(receivedArgs);
            Assert.Empty(receivedArgs.AddedItems);
            Assert.Equal(new[] { removed }, receivedArgs.RemovedItems);
        }

        [Fact]
        public void Moving_Selected_Container_Should_Not_Clear_Selection()
        {
            var items = new AvaloniaList<Item>
            {
                new Item(),
                new Item(),
            };

            var target = new SelectingItemsControl
            {
                ItemsSource = items,
                Template = Template(),
            };

            Prepare(target);
            target.SelectedIndex = 1;

            Assert.Equal(items[1], target.SelectedItem);
            Assert.Equal(1, target.SelectedIndex);

            var receivedArgs = new List<SelectionChangedEventArgs>();

            target.SelectionChanged += (_, args) => receivedArgs.Add(args);

            var moved = items[1];
            items.Move(1, 0);

            // Because the moved container is still marked as selected on the insert part of the
            // move, it will remain selected.
            Assert.Same(moved, target.SelectedItem);
            Assert.Equal(0, target.SelectedIndex);
            Assert.NotNull(receivedArgs);
            Assert.Equal(2, receivedArgs.Count);
            Assert.Equal(new[] { moved }, receivedArgs[0].RemovedItems);
            Assert.Equal(new[] { moved }, receivedArgs[1].AddedItems);
            Assert.True(items[0].IsSelected);
            Assert.False(items[1].IsSelected);
        }

        [Fact]
        public void Resetting_Items_Collection_Should_Clear_Selection()
        {
            // Need to use ObservableCollection here as AvaloniaList signals a Clear as an
            // add + remove.
            var items = new ObservableCollection<Item>
            {
                new Item(),
                new Item(),
            };

            var target = new SelectingItemsControl
            {
                ItemsSource = items,
                Template = Template(),
            };

            target.ApplyTemplate();
            target.SelectedIndex = 1;

            Assert.Equal(items[1], target.SelectedItem);
            Assert.Equal(1, target.SelectedIndex);

            items.Clear();

            Assert.Null(target.SelectedItem);
            Assert.Equal(-1, target.SelectedIndex);
        }

        [Fact]
        public void Resetting_Items_Collection_Should_Raise_SelectionChanged()
        {
            var items = new ObservableCollection<Item>
            {
                new Item(),
                new Item(),
                new Item(),
            };

            var target = new SelectingItemsControl
            {
                ItemsSource = items,
                Template = Template(),
            };

            Prepare(target);
            target.SelectedIndex = 1;

            var selectedItem = items[1];

            var receivedArgs = new List<SelectionChangedEventArgs>();
            target.SelectionChanged += (_, args) => receivedArgs.Add(args);

            items.Clear();

            Assert.Null(target.SelectedItem);
            Assert.Equal(-1, target.SelectedIndex);
            Assert.Single(receivedArgs);
            Assert.Empty(receivedArgs[0].AddedItems);
            Assert.Equal(new[] { selectedItem }, receivedArgs[0].RemovedItems);
        }

        [Fact]
        public void Resetting_Items_Collection_Twice_Should_Raise_SelectionChanged_Once()
        {
            var items = new ObservableCollection<Item>
            {
                new Item(),
                new Item(),
            };

            var target = new SelectingItemsControl
            {
                ItemsSource = items,
                Template = Template(),
            };

            Prepare(target);
            target.SelectedIndex = 1;

            var selectedItem = items[1];

            var receivedArgs = new List<SelectionChangedEventArgs>();
            target.SelectionChanged += (_, args) => receivedArgs.Add(args);

            items.Clear();
            items.Add(new Item());
            items.Clear();

            Assert.Single(receivedArgs);
            Assert.Equal(new[] { selectedItem }, receivedArgs[0].RemovedItems);
        }

        [Fact]
        public void Resetting_Items_To_Empty_With_Multiple_Selection_Should_Raise_SelectionChanged()
        {
            var items = new ObservableCollection<Item>
            {
                new Item(),
                new Item(),
                new Item(),
            };

            var target = new TestSelector
            {
                ItemsSource = items,
                Template = Template(),
                SelectionMode = SelectionMode.Multiple,
            };

            Prepare(target);
            target.SelectedIndex = 0;
            target.Selection.Select(2);

            var selected0 = items[0];
            var selected2 = items[2];

            var receivedArgs = new List<SelectionChangedEventArgs>();
            target.SelectionChanged += (_, args) => receivedArgs.Add(args);

            items.Clear();

            Assert.Null(target.SelectedItem);
            Assert.Equal(-1, target.SelectedIndex);
            Assert.Single(receivedArgs);
            Assert.Empty(receivedArgs[0].AddedItems);
            Assert.Equal(2, receivedArgs[0].RemovedItems.Count);
            Assert.Contains(selected0, receivedArgs[0].RemovedItems.Cast<object>());
            Assert.Contains(selected2, receivedArgs[0].RemovedItems.Cast<object>());
        }

        [Fact]
        public void Resetting_Items_With_Preserved_Selection_Should_Not_Report_Deselection()
        {
            var items = new ResettingCollection(3);

            var target = new SelectingItemsControl
            {
                ItemsSource = items,
                Template = Template(),
            };

            target.ApplyTemplate();
            target.SelectedIndex = 1;

            var receivedArgs = new List<SelectionChangedEventArgs>();
            target.SelectionChanged += (_, args) => receivedArgs.Add(args);

            items.Reset(new[] { "Item2", "Item0", "Item1" });

            Assert.Equal("Item1", target.SelectedItem);
            Assert.Single(receivedArgs);
            Assert.Empty(receivedArgs[0].RemovedItems);
        }

        [Fact]
        public void Raising_IsSelectedChanged_On_Item_Should_Update_Selection()
        {
            var items = new[]
            {
                new Item(),
                new Item(),
            };

            var target = new SelectingItemsControl
            {
                ItemsSource = items,
                Template = Template(),
            };

            Prepare(target);
            target.SelectedItem = items[1];

            Assert.False(items[0].IsSelected);
            Assert.True(items[1].IsSelected);

            items[0].IsSelected = true;
            items[0].RaiseEvent(new RoutedEventArgs(SelectingItemsControl.IsSelectedChangedEvent));

            Assert.Equal(0, target.SelectedIndex);
            Assert.Equal(items[0], target.SelectedItem);
            Assert.True(items[0].IsSelected);
            Assert.False(items[1].IsSelected);
        }

        [Fact]
        public void Clearing_IsSelected_And_Raising_IsSelectedChanged_On_Item_Should_Update_Selection()
        {
            var items = new[]
            {
                new Item(),
                new Item(),
            };

            var target = new SelectingItemsControl
            {
                ItemsSource = items,
                Template = Template(),
            };

            Prepare(target);
            target.SelectedItem = items[1];

            Assert.False(items[0].IsSelected);
            Assert.True(items[1].IsSelected);

            items[1].IsSelected = false;
            items[1].RaiseEvent(new RoutedEventArgs(SelectingItemsControl.IsSelectedChangedEvent));

            Assert.Equal(-1, target.SelectedIndex);
            Assert.Null(target.SelectedItem);
        }

        [Fact]
        public void Raising_IsSelectedChanged_On_Someone_Elses_Item_Should_Not_Update_Selection()
        {
            var items = new[]
            {
                new Item(),
                new Item(),
            };

            var target = new SelectingItemsControl
            {
                ItemsSource = items,
                Template = Template(),
            };

            target.ApplyTemplate();
            target.SelectedItem = items[1];

            var notChild = new Item
            {
                IsSelected = true,
            };

            target.RaiseEvent(new RoutedEventArgs
            {
                RoutedEvent = SelectingItemsControl.IsSelectedChangedEvent,
                Source = notChild,
            });

            Assert.Equal(target.SelectedItem, items[1]);
        }

        [Fact]
        public void Setting_SelectedIndex_Should_Raise_SelectionChanged_Event()
        {
            var items = new[]
            {
                new Item(),
                new Item(),
            };

            var target = new SelectingItemsControl
            {
                ItemsSource = items,
                Template = Template(),
            };

            var called = false;

            target.SelectionChanged += (s, e) =>
            {
                Assert.Same(items[1], e.AddedItems.Cast<object>().Single());
                Assert.Empty(e.RemovedItems);
                called = true;
            };

            target.SelectedIndex = 1;

            Assert.True(called);
        }

        [Fact]
        public void Clearing_SelectedIndex_Should_Raise_SelectionChanged_Event()
        {
            var items = new[]
            {
                new Item(),
                new Item(),
            };

            var target = new SelectingItemsControl
            {
                ItemsSource = items,
                Template = Template(),
                SelectedIndex = 1,
            };

            Prepare(target);

            var called = false;

            target.SelectionChanged += (s, e) =>
            {
                Assert.Same(items[1], e.RemovedItems.Cast<object>().Single());
                Assert.Empty(e.AddedItems);
                called = true;
            };

            target.SelectedIndex = -1;

            Assert.True(called);
        }

        [Fact]
        public void Changing_ItemsSource_During_SelectionChanged_When_Selection_Lost_Does_Not_Throw()
        {
            // Issue #7536.
            var target = new SelectingItemsControl
            {
                ItemsSource = new ObservableCollection<Item> { new(), new(), new() },
                SelectedIndex = 0,
            };
            var raised = 0;

            target.SelectionChanged += (s, e) =>
            {
                target.ItemsSource = new ObservableCollection<Item> { new(), new() };
                ++raised;
            };

            target.SelectedIndex = -1;

            Assert.Equal(1, raised);
        }

        [Fact]
        public void Changing_ItemsSource_In_SelectedItem_Change_Handler_Does_Not_Throw()
        {
            var target = new ListBox
            {
                ItemsSource = new[] { "foo", "bar", "baz", "qux" },
                SelectedIndex = 3,
            };

            target.PropertyChanged += (s, e) =>
            {
                if (e.Property == ListBox.SelectedItemProperty && Equals(e.NewValue, "foo"))
                {
                    target.ItemsSource = Array.Empty<string>();
                }
            };

            target.SelectedIndex = 0;

            Assert.Equal(-1, target.SelectedIndex);
            Assert.Null(target.SelectedItem);
            Assert.Empty(target.SelectedItems!);
        }

        [Fact]
        public void Changing_ItemsSource_From_SelectedItem_Binding_Selects_Item_In_New_Source()
        {
            var vm = new SelectionViewModel();
            var target = new ListBox
            {
                DataContext = vm,
                ItemsSource = new[] { "foo", "bar", "baz", "qux" },
                [!ListBox.SelectedItemProperty] = new Binding(nameof(vm.SelectedItem)),
            };
            var raised = 0;

            target.SelectedIndex = 3;

            vm.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(vm.SelectedItem) && Equals(vm.SelectedItem, "foo") && raised++ == 0)
                {
                    target.ItemsSource = new[] { "quux", "foo" };
                }
            };

            target.SelectedIndex = 0;

            Assert.Equal(1, target.SelectedIndex);
            Assert.Equal("foo", target.SelectedItem);
            Assert.Equal("foo", vm.SelectedItem);
            Assert.Equal(new[] { "foo" }, target.SelectedItems);
        }

        [Fact]
        public void Removing_Selected_Item_In_SelectedItem_Change_Handler_Raises_SelectionChanged_In_Order()
        {
            var items = new ObservableCollection<string> { "foo", "bar", "baz" };
            var target = new ListBox { ItemsSource = items };
            var raised = 0;

            target.PropertyChanged += (s, e) =>
            {
                if (e.Property == ListBox.SelectedItemProperty && Equals(e.NewValue, "baz"))
                {
                    items.Remove("baz");
                }
            };

            target.SelectionChanged += (s, e) =>
            {
                if (raised == 0)
                {
                    Assert.Empty(e.RemovedItems);
                    Assert.Equal(new[] { "baz" }, e.AddedItems);
                }
                else
                {
                    Assert.Equal(new[] { "baz" }, e.RemovedItems);
                    Assert.Empty(e.AddedItems);
                }

                ++raised;
            };

            target.SelectedIndex = 2;

            Assert.Equal(2, raised);
            Assert.Equal(-1, target.SelectedIndex);
            Assert.Null(target.SelectedItem);
            Assert.Empty(target.SelectedItems!);
        }

        [Fact]
        public void Removing_Item_Before_Selected_Item_In_SelectedIndex_Change_Handler_Selects_Container_Of_Selected_Item()
        {
            using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);
            var items = new ObservableCollection<string> { "foo", "bar", "baz", "qux" };
            var target = new ListBox { ItemsSource = items };

            Prepare(target);

            target.PropertyChanged += (s, e) =>
            {
                if (e.Property == ListBox.SelectedIndexProperty && Equals(e.NewValue, 2))
                {
                    items.RemoveAt(0);
                }
            };

            target.SelectedIndex = 2;
            target.UpdateLayout();

            Assert.Equal(1, target.SelectedIndex);
            Assert.Equal("baz", target.SelectedItem);
            Assert.True(((ListBoxItem)target.ContainerFromIndex(1)!).IsSelected);
            Assert.False(((ListBoxItem)target.ContainerFromIndex(2)!).IsSelected);
        }

        [Fact]
        public void Setting_ItemsSource_After_Removing_Selected_Items_Without_Notification_Clears_Selection()
        {
            using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);
            var items = new List<string> { "foo", "bar", "baz" };
            var target = new ListBox { ItemsSource = items, SelectionMode = SelectionMode.Multiple };

            Prepare(target);
            target.Selection.SelectRange(1, 2);
            items.RemoveAt(2);

            target.ItemsSource = new[] { "qux" };

            Assert.Equal(-1, target.SelectedIndex);
            Assert.Empty(target.SelectedItems!);
            Assert.Empty(target.Selection.SelectedIndexes);
        }

        [Fact]
        public void Clearing_SelectedItems_In_SelectedIndex_Change_Handler_Clears_Selection()
        {
            using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);
            var items = new ObservableCollection<string> { "foo", "bar" };
            var target = new ListBox { ItemsSource = items, SelectedIndex = 1 };

            Prepare(target);

            target.PropertyChanged += (s, e) =>
            {
                if (e.Property == ListBox.SelectedIndexProperty && Equals(e.NewValue, 0))
                {
                    target.SelectedItems!.Clear();
                }
            };

            target.SelectedIndex = 0;

            Assert.Equal(-1, target.SelectedIndex);
            Assert.Empty(target.SelectedItems!);
            Assert.Empty(target.Selection.SelectedItems);
        }

        [Fact]
        public void Adding_To_Bound_SelectedItems_In_SelectedIndex_Change_Handler_Selects_Item()
        {
            using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);
            var items = new ObservableCollection<string> { "foo", "bar", "baz" };
            var selectedItems = new ObservableCollection<object>();
            var target = new ListBox
            {
                ItemsSource = items,
                SelectionMode = SelectionMode.Multiple,
                SelectedItems = selectedItems,
            };

            Prepare(target);
            target.SelectedIndex = 1;

            // ObservableCollection rejects reentrant changes when multiple handlers subscribe to CollectionChanged.
            selectedItems.CollectionChanged += (s, e) => { };

            target.PropertyChanged += (s, e) =>
            {
                if (e.Property == ListBox.SelectedIndexProperty && Equals(e.NewValue, 0))
                {
                    selectedItems.Add("baz");
                }
            };

            target.SelectedIndex = 0;

            Assert.Equal(new[] { "foo", "baz" }, target.Selection.SelectedItems);
            Assert.Equal(new object[] { "foo", "baz" }, selectedItems);
        }

        [Fact]
        public void Setting_SelectedIndex_Should_Raise_PropertyChanged_Events()
        {
            var items = new ObservableCollection<string> { "foo", "bar", "baz" };

            var target = new TestSelector
            {
                ItemsSource = items,
                Template = Template(),
            };

            var selectedIndexRaised = 0;
            var selectedItemRaised = 0;

            target.PropertyChanged += (s, e) =>
            {
                if (e.Property == SelectingItemsControl.SelectedIndexProperty)
                {
                    Assert.Equal(-1, e.OldValue);
                    Assert.Equal(1, e.NewValue);
                    ++selectedIndexRaised;
                }
                else if (e.Property == SelectingItemsControl.SelectedItemProperty)
                {
                    Assert.Null(e.OldValue);
                    Assert.Equal("bar", e.NewValue);
                    ++selectedItemRaised;
                }
            };

            target.SelectedIndex = 1;

            Assert.Equal(1, selectedIndexRaised);
            Assert.Equal(1, selectedItemRaised);
        }

        [Fact]
        public void Removing_Selected_Item_Should_Raise_PropertyChanged_Events()
        {
            var items = new ObservableCollection<string> { "foo", "bar", "baz" };

            var target = new TestSelector
            {
                ItemsSource = items,
                Template = Template(),
            };

            var selectedIndexRaised = 0;
            var selectedItemRaised = 0;
            target.SelectedIndex = 1;

            target.PropertyChanged += (s, e) =>
            {
                if (e.Property == SelectingItemsControl.SelectedIndexProperty)
                {
                    Assert.Equal(1, e.OldValue);
                    Assert.Equal(-1, e.NewValue);
                    ++selectedIndexRaised;
                }
                else if (e.Property == SelectingItemsControl.SelectedItemProperty)
                {
                    Assert.Equal("bar", e.OldValue);
                    Assert.Null(e.NewValue);
                }
            };

            items.RemoveAt(1);

            Assert.Equal(1, selectedIndexRaised);
            Assert.Equal(0, selectedItemRaised);
        }

        [Fact]
        public void Removing_Selected_Item0_Should_Raise_PropertyChanged_Events_With_AlwaysSelected()
        {
            var items = new ObservableCollection<string> { "foo", "bar", "baz" };

            var target = new TestSelector
            {
                ItemsSource = items,
                Template = Template(),
                SelectionMode = SelectionMode.AlwaysSelected,
            };

            var selectedIndexRaised = 0;
            var selectedItemRaised = 0;
            target.SelectedIndex = 0;

            target.PropertyChanged += (s, e) =>
            {
                if (e.Property == SelectingItemsControl.SelectedIndexProperty)
                {
                    ++selectedIndexRaised;
                }
                else if (e.Property == SelectingItemsControl.SelectedItemProperty)
                {
                    Assert.Equal("foo", e.OldValue);
                    Assert.Equal("bar", e.NewValue);
                    ++selectedItemRaised;
                }
            };

            items.RemoveAt(0);

            Assert.Equal(0, selectedIndexRaised);
            Assert.Equal(1, selectedItemRaised);
        }

        [Fact]
        public void Removing_Selected_Item1_Should_Raise_PropertyChanged_Events_With_AlwaysSelected()
        {
            var items = new ObservableCollection<string> { "foo", "bar", "baz" };

            var target = new TestSelector
            {
                ItemsSource = items,
                Template = Template(),
                SelectionMode = SelectionMode.AlwaysSelected,
            };

            var selectedIndexRaised = 0;
            var selectedItemRaised = 0;
            target.SelectedIndex = 1;

            target.PropertyChanged += (s, e) =>
            {
                if (e.Property == SelectingItemsControl.SelectedIndexProperty)
                {
                    Assert.Equal(1, e.OldValue);
                    Assert.Equal(0, e.NewValue);
                    ++selectedIndexRaised;
                }
                else if (e.Property == SelectingItemsControl.SelectedItemProperty)
                {
                    Assert.Equal("bar", e.OldValue);
                    Assert.Equal("foo", e.NewValue);
                }
            };

            items.RemoveAt(1);

            Assert.Equal(1, selectedIndexRaised);
            Assert.Equal(0, selectedItemRaised);
        }

        [Fact]
        public void Removing_Item_Before_Selection_Should_Raise_PropertyChanged_Events()
        {
            var items = new ObservableCollection<string> { "foo", "bar", "baz" };

            var target = new SelectingItemsControl
            {
                ItemsSource = items,
                Template = Template(),
            };

            var selectedIndexRaised = 0;
            var selectedItemRaised = 0;
            target.SelectedIndex = 1;

            target.PropertyChanged += (s, e) =>
            {
                if (e.Property == SelectingItemsControl.SelectedIndexProperty)
                {
                    Assert.Equal(1, e.OldValue);
                    Assert.Equal(0, e.NewValue);
                    ++selectedIndexRaised;
                }
                else if (e.Property == SelectingItemsControl.SelectedItemProperty)
                {
                    ++selectedItemRaised;
                }
            };

            items.RemoveAt(0);

            Assert.Equal(1, selectedIndexRaised);
            Assert.Equal(0, selectedItemRaised);
        }

        [Fact]
        public void Setting_SelectedIndex_In_PropertyChanged_Handler_Should_Raise_PropertyChanged_Events()
        {
            var target = new SelectingItemsControl
            {
                ItemsSource = new[] { "foo", "bar", "baz" },
                Template = Template(),
            };

            var raised = new List<(object?, object?)>();

            target.PropertyChanged += (s, e) =>
            {
                if (e.Property == SelectingItemsControl.SelectedIndexProperty)
                {
                    raised.Add((e.OldValue, e.NewValue));

                    if (raised.Count == 1)
                    {
                        target.SelectedIndex = 2;
                    }
                }
            };

            target.SelectedIndex = 1;
            target.SelectedIndex = 1;

            Assert.Equal(new (object?, object?)[] { (-1, 1), (1, 2), (2, 1) }, raised);
        }

        [Fact]
        public void Setting_SelectedItem_In_PropertyChanged_Handler_Should_Raise_PropertyChanged_Events()
        {
            var target = new SelectingItemsControl
            {
                ItemsSource = new[] { "foo", "bar", "baz" },
                Template = Template(),
            };

            var raised = new List<(object?, object?)>();

            target.PropertyChanged += (s, e) =>
            {
                if (e.Property == SelectingItemsControl.SelectedItemProperty)
                {
                    raised.Add((e.OldValue, e.NewValue));

                    if (raised.Count == 1)
                    {
                        target.SelectedItem = "baz";
                    }
                }
            };

            target.SelectedItem = "bar";
            target.SelectedItem = "bar";

            Assert.Equal(new (object?, object?)[] { (null, "bar"), ("bar", "baz"), ("baz", "bar") }, raised);
        }

        [Fact]
        public void Order_Of_Setting_Items_And_SelectedIndex_During_Initialization_Should_Not_Matter()
        {
            using var app = Start();
            var items = new[] { "Foo", "Bar" };
            var target = new SelectingItemsControl();

            ((ISupportInitialize)target).BeginInit();
            target.SelectedIndex = 1;
            target.ItemsSource = items;
            ((ISupportInitialize)target).EndInit();

            Prepare(target);

            Assert.Equal(1, target.SelectedIndex);
            Assert.Equal("Bar", target.SelectedItem);
        }

        [Fact]
        public void Order_Of_Setting_Items_And_SelectedItem_During_Initialization_Should_Not_Matter()
        {
            using var app = Start();
            var items = new[] { "Foo", "Bar" };
            var target = new SelectingItemsControl();

            ((ISupportInitialize)target).BeginInit();
            target.SelectedItem = "Bar";
            target.ItemsSource = items;
            ((ISupportInitialize)target).EndInit();

            Prepare(target);

            Assert.Equal(1, target.SelectedIndex);
            Assert.Equal("Bar", target.SelectedItem);
        }

        [Fact]
        public void Changing_DataContext_Should_Not_Clear_Nested_ViewModel_SelectedItem()
        {
            var items = new[]
            {
                new Item(),
                new Item(),
            };

            var vm = new MasterViewModel
            {
                Child = new ChildViewModel
                {
                    Items = items,
                    SelectedItem = items[1],
                }
            };

            var target = new SelectingItemsControl { DataContext = vm };
            var itemsBinding = new Binding("Child.Items");
            var selectedBinding = new Binding("Child.SelectedItem");

            target.Bind(SelectingItemsControl.ItemsSourceProperty, itemsBinding);
            target.Bind(SelectingItemsControl.SelectedItemProperty, selectedBinding);

            Assert.Equal(1, target.SelectedIndex);
            Assert.Same(vm.Child.SelectedItem, target.SelectedItem);

            items = new[]
            {
                new Item { Value = "Item1" },
                new Item { Value = "Item2" },
                new Item { Value = "Item3" },
            };

            vm = new MasterViewModel
            {
                Child = new ChildViewModel
                {
                    Items = items,
                    SelectedItem = items[2],
                }
            };

            target.DataContext = vm;

            Assert.Equal(2, target.SelectedIndex);
            Assert.Same(vm.Child.SelectedItem, target.SelectedItem);
        }

        [Fact]
        public void Nested_ListBox_Does_Not_Change_Parent_SelectedIndex()
        {
            SelectingItemsControl nested;

            var root = new SelectingItemsControl
            {
                Template = Template(),
                ItemsSource = new Control[]
                {
                    new Border(),
                    nested = new ListBox
                    {
                        Template = Template(),
                        ItemsSource = new[] { "foo", "bar" },
                        SelectedIndex = 1,
                    }
                },
                SelectedIndex = 0,
            };

            root.ApplyTemplate();
            root.Presenter!.ApplyTemplate();
            nested.ApplyTemplate();
            nested.Presenter!.ApplyTemplate();

            Assert.Equal(0, root.SelectedIndex);
            Assert.Equal(1, nested.SelectedIndex);

            nested.SelectedIndex = 0;

            Assert.Equal(0, root.SelectedIndex);
        }

        [Fact]
        public void TabOnceActiveElement_Should_Be_Initialized_With_SelectedItem()
        {
            using (UnitTestApplication.Start(TestServices.MockPlatformRenderInterface))
            {
                var target = new ListBox
                {
                    Template = Template(),
                    ItemsSource = new[] { "Foo", "Bar", "Baz " },
                    SelectedIndex = 1,
                };

                Prepare(target);

                var container = target.ContainerFromIndex(1)!;
                Assert.Same(container, KeyboardNavigation.GetTabOnceActiveElement(target));
            }
        }

        [Fact]
        public void Setting_SelectedItem_With_Pointer_Should_Set_TabOnceActiveElement()
        {
            using (UnitTestApplication.Start(TestServices.MockPlatformRenderInterface))
            {
                var target = new ListBox
                {
                    Template = Template(),
                    ItemsSource = new[] { "Foo", "Bar", "Baz " },
                };
                AvaloniaLocator.CurrentMutable.Bind<PlatformHotkeyConfiguration>().ToConstant(new PlatformHotkeyConfiguration());
                Prepare(target);

                var container = target.ContainerFromIndex(1)!;
                _helper.Down(container);

                var panel = target.Presenter!.Panel;

                Assert.Same(container, KeyboardNavigation.GetTabOnceActiveElement(target));
            }
        }

        [Fact]
        public void Removing_SelectedItem_Should_Clear_TabOnceActiveElement()
        {
            using (UnitTestApplication.Start(TestServices.MockPlatformRenderInterface))
            {
                var items = new ObservableCollection<string>(new[] { "Foo", "Bar", "Baz " });

                var target = new ListBox
                {
                    Template = Template(),
                    ItemsSource = items,
                };
                AvaloniaLocator.CurrentMutable.Bind<PlatformHotkeyConfiguration>().ToConstant(new PlatformHotkeyConfiguration());
                Prepare(target);

                var panel = target.Presenter!.Panel!;
                _helper.Down(panel.Children[1]);

                items.RemoveAt(1);

                Assert.Null(KeyboardNavigation.GetTabOnceActiveElement((InputElement)panel));
            }
        }

        [Fact]
        public void Resetting_Items_Collection_Should_Retain_Selection()
        {
            var itemsMock = new Mock<List<string>>();
            var itemsMockAsINCC = itemsMock.As<INotifyCollectionChanged>();

            itemsMock.Object.AddRange(new[] { "Foo", "Bar", "Baz" });
            var target = new SelectingItemsControl
            {
                ItemsSource = itemsMock.Object
            };

            target.SelectedIndex = 1;

            itemsMockAsINCC.Raise(e => e.CollectionChanged += null, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));

            Assert.True(target.SelectedIndex == 1);
        }

        [Fact]
        public void Binding_With_DelayedBinding_And_Initialization_Where_DataContext_Is_Root_Works()
        {
            // Test for #1932.
            var root = new RootWithItems();

            root.BeginInit();
            root.DataContext = root;

            var target = new ListBox();
            target.BeginInit();
            root.Child = target;

            DelayedBinding.Add(target, ItemsControl.ItemsSourceProperty, new Binding(nameof(RootWithItems.Items)));
            DelayedBinding.Add(target, ListBox.SelectedItemProperty, new Binding(nameof(RootWithItems.Selected)));
            target.EndInit();
            root.EndInit();

            Assert.Equal("b", target.SelectedItem);
        }

        [Fact]
        public void Mode_For_SelectedIndex_Is_TwoWay_By_Default()
        {
            var items = new[]
            {
                new Item(),
                new Item(),
                new Item(),
            };

            var vm = new MasterViewModel
            {
                Child = new ChildViewModel
                {
                    Items = items,
                    SelectedIndex = 1,
                }
            };

            var target = new SelectingItemsControl { DataContext = vm };
            var itemsBinding = new Binding("Child.Items");
            var selectedIndBinding = new Binding("Child.SelectedIndex");

            target.Bind(SelectingItemsControl.ItemsSourceProperty, itemsBinding);
            target.Bind(SelectingItemsControl.SelectedIndexProperty, selectedIndBinding);

            Assert.Equal(1, target.SelectedIndex);

            target.SelectedIndex = 2;

            Assert.Equal(2, target.SelectedIndex);
            Assert.Equal(2, vm.Child.SelectedIndex);
        }

        [Fact]
        public void Should_Select_Correct_Item_When_Duplicate_Items_Are_Present()
        {
            using (UnitTestApplication.Start(TestServices.MockPlatformRenderInterface))
            {
                var target = new ListBox
                {
                    Template = Template(),
                    ItemsSource = new[] { "Foo", "Bar", "Baz", "Foo", "Bar", "Baz" },
                };
                AvaloniaLocator.CurrentMutable.Bind<PlatformHotkeyConfiguration>().ToConstant(new PlatformHotkeyConfiguration());
                Prepare(target);
                _helper.Down((Interactive)target.Presenter!.Panel!.Children[3]);

                Assert.Equal(3, target.SelectedIndex);
            }
        }

        [Fact]
        public void Should_Apply_Selected_Pseudoclass_To_Correct_Item_When_Duplicate_Items_Are_Present()
        {
            using (UnitTestApplication.Start(TestServices.MockPlatformRenderInterface))
            {
                var target = new ListBox
                {
                    Template = Template(),
                    ItemsSource = new[] { "Foo", "Bar", "Baz", "Foo", "Bar", "Baz" },
                };
                AvaloniaLocator.CurrentMutable.Bind<PlatformHotkeyConfiguration>().ToConstant(new PlatformHotkeyConfiguration());
                Prepare(target);
                _helper.Down((Interactive)target.Presenter!.Panel!.Children[3]);

                Assert.Equal(new[] { ":pressed", ":selected" }, target.Presenter.Panel.Children[3].Classes);
            }
        }

        [Fact]
        public void Adding_Item_Before_SelectedItem_Should_Update_SelectedIndex()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

            var items = new ObservableCollection<string>
            {
               "Foo",
               "Bar",
               "Baz"
            };

            var target = new ListBox
            {
                Template = Template(),
                ItemsSource = items,
                SelectedIndex = 1,
            };

            Prepare(target);

            items.Insert(0, "Qux");

            Assert.Equal(2, target.SelectedIndex);
            Assert.Equal("Bar", target.SelectedItem);
        }

        [Fact]
        public void Removing_Item_Before_SelectedItem_Should_Update_SelectedIndex()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

            var items = new ObservableCollection<string>
            {
               "Foo",
               "Bar",
               "Baz"
            };

            var target = new ListBox
            {
                Template = Template(),
                ItemsSource = items,
                SelectedIndex = 1,
            };

            Prepare(target);

            items.RemoveAt(0);

            Assert.Equal(0, target.SelectedIndex);
            Assert.Equal("Bar", target.SelectedItem);
        }

        [Fact]
        public void Binding_SelectedIndex_Selects_Correct_Item()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

            // Issue #4496 (part 2)
            var items = new ObservableCollection<string>();

            var other = new ListBox
            {
                Template = Template(),
                ItemsSource = items,
                SelectionMode = SelectionMode.AlwaysSelected,
            };

            var target = new ListBox
            {
                Template = Template(),
                ItemsSource = items,
                [!ListBox.SelectedIndexProperty] = other[!ListBox.SelectedIndexProperty],
            };

            Prepare(other);
            Prepare(target);

            items.Add("Foo");

            Assert.Equal(0, other.SelectedIndex);
            Assert.Equal(0, target.SelectedIndex);
        }

        [Fact]
        public void Binding_SelectedItem_Selects_Correct_Item()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

            // Issue #4496 (part 2)
            var items = new ObservableCollection<string>();

            var other = new ListBox
            {
                Template = Template(),
                ItemsSource = items,
                SelectionMode = SelectionMode.AlwaysSelected,
            };

            var target = new ListBox
            {
                Template = Template(),
                ItemsSource = items,
                [!ListBox.SelectedItemProperty] = other[!ListBox.SelectedItemProperty],
            };

            Prepare(target);
            other.ApplyTemplate();
            other.Presenter!.ApplyTemplate();

            items.Add("Foo");

            Assert.Equal(0, other.SelectedIndex);
            Assert.Equal(0, target.SelectedIndex);
        }

        [Fact]
        public void Replacing_Selected_Item_Should_Update_SelectedItem()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

            var items = new ObservableCollection<string>
            {
               "Foo",
               "Bar",
               "Baz"
            };

            var target = new ListBox
            {
                Template = Template(),
                ItemsSource = items,
                SelectedIndex = 1,
            };

            Prepare(target);

            items[1] = "Qux";

            Assert.Equal(-1, target.SelectedIndex);
            Assert.Null(target.SelectedItem);
        }

        [Fact]
        public void AutoScrollToSelectedItem_Causes_Scroll_To_SelectedItem()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

            var items = new ObservableCollection<string>
            {
               "Foo",
               "Bar",
               "Baz"
            };

            var target = new ListBox
            {
                Template = Template(),
                ItemsSource = items,
            };

            var raised = false;

            Prepare(target);
            target.AddHandler(Control.RequestBringIntoViewEvent, (s, e) => raised = true);
            target.SelectedIndex = 2;
            Threading.Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);
            Assert.True(raised);
        }

        [Fact]
        public void AutoScrollToSelectedItem_Causes_Scroll_To_Initial_SelectedItem()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

            var items = new ObservableCollection<string>
            {
               "Foo",
               "Bar",
               "Baz"
            };

            var target = new ListBox
            {
                Template = Template(),
                ItemsSource = items,
            };

            var raised = false;

            target.AddHandler(Control.RequestBringIntoViewEvent, (s, e) => raised = true);
            target.SelectedIndex = 2;
            Prepare(target);
            Threading.Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);
            Assert.True(raised);
        }

        [Fact]
        public void AutoScrollToSelectedItem_On_Reset_Works()
        {
            // Issue #3148
            using (UnitTestApplication.Start(TestServices.StyledWindow))
            {
                var items = new ResettingCollection(100);

                var target = new ListBox
                {
                    ItemsSource = items,
                    ItemTemplate = new FuncDataTemplate<string>((x, _) =>
                        new TextBlock
                        {
                            Text = x,
                            Width = 100,
                            Height = 10
                        }),
                    AutoScrollToSelectedItem = true,
                };

                var root = new TestRoot(true, target);
                root.Measure(new Size(100, 100));
                root.Arrange(new Rect(0, 0, 100, 100));

                var panel = target.Presenter!.Panel!;
                Assert.True(panel.Children.Count > 0);
                Assert.True(panel.Children.Count < 100);

                target.SelectedItem = "Item99";

                // #3148 triggered here.
                items.Reset(new[] { "Item99" });
                Layout(target);

                Assert.Equal(0, target.SelectedIndex);
                Assert.Equal(1, panel.Children.Count(x => x.IsVisible));
            }
        }

        [Fact]
        public void AutoScrollToSelectedItem_Scrolls_When_Reattached_To_Visual_Tree_If_Selection_Changed_While_Detached_From_Visual_Tree()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

            var items = new ObservableCollection<string>
            {
               "Foo",
               "Bar",
               "Baz"
            };

            var target = new ListBox
            {
                Template = Template(),
                ItemsSource = items,
                SelectedIndex = 2,
            };

            var raised = false;

            Prepare(target);

            var root = (TestRoot)target.Parent!;

            target.AddHandler(Control.RequestBringIntoViewEvent, (s, e) => raised = true);

            root.Child = null;
            target.SelectedIndex = 1;
            root.Child = target;
            Threading.Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);
            Assert.True(raised);
        }

        [Fact]
        public void AutoScrollToSelectedItem_Doesnt_Scroll_If_Reattached_To_Visual_Tree_With_No_Selection_Change()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

            var items = new ObservableCollection<string>
            {
               "Foo",
               "Bar",
               "Baz"
            };

            var target = new ListBox
            {
                Template = Template(),
                ItemsSource = items,
                SelectedIndex = 2,
            };

            var raised = false;

            Prepare(target);

            var root = (TestRoot)target.Parent!;

            target.AddHandler(Control.RequestBringIntoViewEvent, (s, e) => raised = true);

            root.Child = null;
            root.Child = target;

            Assert.False(raised);
        }

        [Fact]
        public void AutoScrollToSelectedItem_Causes_Scroll_When_Turned_On()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

            var items = new ObservableCollection<string>
            {
               "Foo",
               "Bar",
               "Baz"
            };

            var target = new ListBox
            {
                Template = Template(),
                ItemsSource = items,
                AutoScrollToSelectedItem = false,
            };

            Prepare(target);

            var raised = false;
            target.AddHandler(Control.RequestBringIntoViewEvent, (s, e) => raised = true);
            target.SelectedIndex = 2;
            Threading.Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);
            Assert.False(raised);

            target.AutoScrollToSelectedItem = true;
            Threading.Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);
            Assert.True(raised);
        }

        [Fact]
        public void AutoScrollToSelectedItem_Scrolls_Synchronously_When_Laid_Out()
        {
            using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

            var items = new ObservableCollection<string>
            {
               "Foo",
               "Bar",
               "Baz"
            };

            var target = new ListBox
            {
                Template = Template(),
                ItemsSource = items,
            };

            var raised = false;

            Prepare(target);
            target.AddHandler(Control.RequestBringIntoViewEvent, (_, _) => raised = true);
            target.SelectedIndex = 2;

            Assert.True(raised);
        }

        [Fact]
        public void Can_Set_Both_SelectedItem_And_SelectedItems_During_Initialization()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

            // Issue #2969.
            var target = new ListBox();
            var selectedItems = new List<object>();

            target.BeginInit();
            target.Template = Template();
            target.ItemsSource = new[] { "Foo", "Bar", "Baz" };
            target.SelectedItems = selectedItems;
            target.SelectedItem = "Bar";
            target.EndInit();

            Prepare(target);

            Assert.Equal("Bar", target.SelectedItem);
            Assert.Equal(1, target.SelectedIndex);
            Assert.Same(selectedItems, target.SelectedItems);
            Assert.Equal(new[] { "Bar" }, selectedItems);
        }

        [Fact(Timeout = 2000)]
        public Task MoveSelection_Wrap_Does_Not_Hang_With_No_Focusable_Controls() =>
            // Timeout in xUnit doesn't work with synchronous methods so we need to apply hack below.
            // https://github.com/xunit/xunit/issues/2222
            ThreadRunHelper.RunOnDedicatedThread(() =>
            {
                using var _ = UnitTestApplication.Start();
                // Issue #3094.
                var target = new TestSelector
                {
                    Template = Template(),
                    Items =
                    {
                        new ListBoxItem { Focusable = false },
                        new ListBoxItem { Focusable = false },
                    },
                    SelectedIndex = 0,
                };

                target.Measure(new Size(100, 100));
                target.Arrange(new Rect(0, 0, 100, 100));
                
                target.MoveSelection(NavigationDirection.Next, true);
            });

        [Fact]
        public void MoveSelection_Skips_Non_Focusable_Controls_When_Moving_To_Last_Item()
        {
            var target = new TestSelector
            {
                Template = Template(),
                Items =
                {
                    new ListBoxItem(),
                    new ListBoxItem { Focusable = false },
                }
            };

            target.Measure(new Size(100, 100));
            target.Arrange(new Rect(0, 0, 100, 100));
            target.MoveSelection(NavigationDirection.Last, true);

            Assert.Equal(0, target.SelectedIndex);
        }

        [Fact]
        public void MoveSelection_Skips_Non_Focusable_Controls_When_Moving_To_First_Item()
        {
            var target = new TestSelector
            {
                Template = Template(),
                Items =
                {
                    new ListBoxItem { Focusable = false },
                    new ListBoxItem(),
                }
            };

            target.Measure(new Size(100, 100));
            target.Arrange(new Rect(0, 0, 100, 100));
            target.MoveSelection(NavigationDirection.Last, true);

            Assert.Equal(1, target.SelectedIndex);
        }

        [Fact(Timeout = 2000)]
        public Task MoveSelection_Does_Not_Hang_When_All_Items_Are_Non_Focusable_And_We_Move_To_First_Item() =>
            // Timeout in xUnit doesn't work with synchronous methods so we need to apply hack below.
            // https://github.com/xunit/xunit/issues/2222
            ThreadRunHelper.RunOnDedicatedThread(
                () =>
                {
                    using var _ = UnitTestApplication.Start();
                    var target = new TestSelector
                    {
                        Template = Template(),
                        Items =
                        {
                            new ListBoxItem { Focusable = false },
                            new ListBoxItem { Focusable = false },
                        }
                    };

                    target.Measure(new Size(100, 100));
                    target.Arrange(new Rect(0, 0, 100, 100));
                    
                    target.MoveSelection(NavigationDirection.First, true);

                    Assert.Equal(-1, target.SelectedIndex);
                });

        [Fact(Timeout = 2000)]
        public Task MoveSelection_Does_Not_Hang_When_All_Items_Are_Non_Focusable_And_We_Move_To_Last_Item()
            // Timeout in xUnit doesn't work with synchronous methods so we need to apply hack below.
            // https://github.com/xunit/xunit/issues/2222
            => ThreadRunHelper.RunOnDedicatedThread(() =>
            {
                using var _ = UnitTestApplication.Start();
                var target = new TestSelector
                {
                    Template = Template(),
                    Items =
                    {
                        new ListBoxItem { Focusable = false },
                        new ListBoxItem { Focusable = false },
                    }
                };

                target.Measure(new Size(100, 100));
                target.Arrange(new Rect(0, 0, 100, 100));
                
                target.MoveSelection(NavigationDirection.Last, true);

                Assert.Equal(-1, target.SelectedIndex);
            });

        [Fact]
        public void MoveSelection_Does_Select_Disabled_Controls()
        {
            // Issue #3426.
            var target = new TestSelector
            {
                Template = Template(),
                Items =
                {
                    new ListBoxItem(),
                    new ListBoxItem { IsEnabled = false },
                },
                SelectedIndex = 0,
            };

            target.Measure(new Size(100, 100));
            target.Arrange(new Rect(0, 0, 100, 100));
            target.MoveSelection(NavigationDirection.Next, true);

            Assert.Equal(0, target.SelectedIndex);
        }

        [Fact]
        public void Pre_Selecting_Item_Should_Set_Selection_After_It_Was_Added_When_AlwaysSelected()
        {
            var target = new TestSelector(SelectionMode.AlwaysSelected)
            {
                Template = Template()
            };

            var second = new Item { IsSelected = true };

            var items = new AvaloniaList<object>
            {
                new Item(),
                second
            };

            target.ItemsSource = items;

            Prepare(target);

            Assert.Equal(second, target.SelectedItem);

            Assert.Equal(1, target.SelectedIndex);
        }

        [Fact]
        public void Setting_SelectionMode_Should_Update_SelectionModel()
        {
            var target = new TestSelector();
            var model = target.Selection;

            Assert.True(model.SingleSelect);

            target.SelectionMode = SelectionMode.Multiple;

            Assert.False(model.SingleSelect);
        }

        [Fact]
        public void Does_The_Best_It_Can_With_AutoSelecting_ViewModel()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

            // Tests the following scenario:
            //
            // - Items changes from empty to having 1 item
            // - ViewModel auto-selects item 0 in CollectionChanged
            // - SelectionModel receives CollectionChanged
            // - And so adjusts the selected item from 0 to 1, which is past the end of the items.
            //
            // There's not much we can do about this situation because the order in which
            // CollectionChanged handlers are called can't be known (the problem also exists with
            // WPF). The best we can do is not select an invalid index.
            var vm = new SelectionViewModel();

            vm.Items.CollectionChanged += (s, e) =>
            {
                if (vm.SelectedIndex == -1 && vm.Items.Count > 0)
                {
                    vm.SelectedIndex = 0;
                }
            };

            var target = new ListBox
            {
                [!ListBox.ItemsSourceProperty] = new Binding("Items"),
                [!ListBox.SelectedIndexProperty] = new Binding("SelectedIndex"),
                DataContext = vm,
            };

            Prepare(target);

            vm.Items.Add("foo");
            vm.Items.Add("bar");

            Assert.Equal(0, target.SelectedIndex);
            Assert.Equal(new[] { 0 }, target.Selection.SelectedIndexes);
            Assert.Equal("foo", target.SelectedItem);
            Assert.Equal(new[] { "foo" }, target.SelectedItems);
        }

        [Fact]
        public void Preserves_Initial_SelectedItems_When_Bound()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

            // Issue #4272 (there are two issues there, this addresses the second one).
            var vm = new SelectionViewModel
            {
                Items = { "foo", "bar", "baz" },
                SelectedItems = { "bar" },
            };

            var target = new ListBox
            {
                [!ListBox.ItemsSourceProperty] = new Binding("Items"),
                [!ListBox.SelectedItemsProperty] = new Binding("SelectedItems"),
                DataContext = vm,
            };

            Prepare(target);

            Assert.Equal(1, target.SelectedIndex);
            Assert.Equal(new[] { 1 }, target.Selection.SelectedIndexes);
            Assert.Equal("bar", target.SelectedItem);
            Assert.Equal(new[] { "bar" }, target.SelectedItems);
        }

        [Theory]
        [InlineData(SelectionMode.Single)]
        [InlineData(SelectionMode.Multiple)]
        [InlineData(SelectionMode.Single | SelectionMode.AlwaysSelected)]
        public void Changing_DataContext_Selects_Bound_SelectedItems_Of_New_DataContext(SelectionMode mode)
        {
            using var _ = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

            var previous = new SelectionViewModel
            {
                Items = { "foo", "bar", "baz" },
                SelectedItems = { "bar" },
            };
            var next = new SelectionViewModel
            {
                Items = { "qux", "bar" },
                SelectedItems = { "bar" },
            };
            var target = new ListBox
            {
                SelectionMode = mode,
                [!ListBox.ItemsSourceProperty] = new Binding("Items"),
                [!ListBox.SelectedItemsProperty] = new Binding("SelectedItems"),
                DataContext = previous,
            };

            Prepare(target);
            target.DataContext = next;

            Assert.Equal(1, target.SelectedIndex);
            Assert.Equal(new[] { 1 }, target.Selection.SelectedIndexes);
            Assert.Equal("bar", target.SelectedItem);
            Assert.Equal("bar", target.SelectedValue);
            Assert.Equal(new[] { "bar" }, next.SelectedItems);
            Assert.Equal(new[] { "bar" }, previous.SelectedItems);
        }

        [Fact]
        public void Preserves_SelectedItem_When_Items_Changed()
        {
            // Issue #4048
            using var app = Start();
            var target = new SelectingItemsControl
            {
                ItemsSource = new[] { "foo", "bar", "baz"},
                SelectedItem = "bar",
            };

            Prepare(target);

            Assert.Equal(1, target.SelectedIndex);
            Assert.Equal("bar", target.SelectedItem);

            target.ItemsSource = new[] { "qux", "foo", "bar" };

            Assert.Equal(2, target.SelectedIndex);
            Assert.Equal("bar", target.SelectedItem);
        }

        [Fact]
        public void Setting_SelectedItems_Raises_PropertyChanged()
        {
            using var app = Start();
            var target = new TestSelector
            {
                ItemsSource = new[] { "foo", "bar", "baz" },
            };

            var raised = 0;
            var newValue = new AvaloniaList<object>();

            Prepare(target);

            target.PropertyChanged += (s, e) =>
            {
                if (e.Property == ListBox.SelectedItemsProperty)
                {
                    Assert.Null(e.OldValue);
                    Assert.Same(newValue, e.NewValue);
                    ++raised;
                }
            };

            target.SelectedItems = newValue;

            Assert.Equal(1, raised);
        }

        [Fact]
        public void Setting_Selection_Raises_SelectedItems_PropertyChanged()
        {
            using var app = Start();
            var target = new TestSelector
            {
                ItemsSource = new[] { "foo", "bar", "baz" },
            };

            var raised = 0;
            var oldValue = target.SelectedItems;

            Prepare(target);

            target.PropertyChanged += (s, e) =>
            {
                if (e.Property == ListBox.SelectedItemsProperty)
                {
                    Assert.Same(oldValue, e.OldValue);
                    Assert.Null(e.NewValue);
                    ++raised;
                }
            };

            target.Selection = new SelectionModel<int>();

            Assert.Equal(1, raised);
        }

        [Fact]
        public void Setting_SelectedItems_In_PropertyChanged_Handler_Should_Raise_PropertyChanged_Events()
        {
            var target = new ListBox
            {
                ItemsSource = new[] { "foo", "bar", "baz" },
            };

            var first = new AvaloniaList<object> { "foo" };
            var second = new AvaloniaList<object> { "bar" };
            var raised = new List<(object?, object?)>();

            target.PropertyChanged += (s, e) =>
            {
                if (e.Property == ListBox.SelectedItemsProperty)
                {
                    raised.Add((e.OldValue, e.NewValue));

                    if (raised.Count == 1)
                    {
                        target.SelectedItems = second;
                    }
                }
            };

            target.SelectedItems = first;
            target.SelectedItems = first;

            Assert.Equal(new (object?, object?)[] { (null, first), (first, second), (second, first) }, raised);
        }

        [Fact]
        public void Setting_Selection_In_SelectedItems_PropertyChanged_Handler_Should_Raise_PropertyChanged_Once()
        {
            var target = new ListBox
            {
                ItemsSource = new[] { "foo", "bar", "baz" },
            };

            var raised = 0;
            _ = target.SelectedItems;

            target.PropertyChanged += (s, e) =>
            {
                if (e.Property == ListBox.SelectedItemsProperty && ++raised == 1)
                {
                    target.Selection = new SelectionModel<int>();
                }
            };

            target.Selection = new SelectionModel<int>();

            Assert.Equal(1, raised);
        }

        [Fact]
        public void Handles_Removing_Last_Item_In_Two_Controls_With_Bound_SelectedIndex()
        {
            var items = new ObservableCollection<string> { "foo" };

            // Simulates problem with TabStrip and Carousel with bound SelectedIndex.
            var tabStrip = new TestSelector 
            { 
                ItemsSource = items, 
                SelectionMode = SelectionMode.AlwaysSelected,
            };

            var carousel = new TestSelector
            {
                ItemsSource = items,
                [!Carousel.SelectedIndexProperty] = tabStrip[!TabStrip.SelectedIndexProperty],
            };

            var tabStripRaised = 0;
            var carouselRaised = 0;

            tabStrip.SelectionChanged += (s, e) =>
            {
                Assert.Equal(new[] { "foo" }, e.RemovedItems);
                Assert.Empty(e.AddedItems);
                ++tabStripRaised;
            };

            carousel.SelectionChanged += (s, e) =>
            {
                Assert.Equal(new[] { "foo" }, e.RemovedItems);
                Assert.Empty(e.AddedItems);
                ++carouselRaised;
            };

            items.RemoveAt(0);

            Assert.Equal(1, tabStripRaised);
            Assert.Equal(1, carouselRaised);
        }

        [Fact]
        public void Handles_Removing_Last_Item_In_Controls_With_Bound_SelectedItem()
        {
            var items = new ObservableCollection<string> { "foo" };

            // Simulates problem with TabStrip and Carousel with bound SelectedItem.
            var tabStrip = new TestSelector
            {
                ItemsSource = items,
                SelectionMode = SelectionMode.AlwaysSelected,
            };

            var carousel = new TestSelector
            {
                ItemsSource = items,
                [!Carousel.SelectedItemProperty] = tabStrip[!TabStrip.SelectedItemProperty],
            };

            var tabStripRaised = 0;
            var carouselRaised = 0;

            tabStrip.SelectionChanged += (s, e) =>
            {
                Assert.Equal(new[] { "foo" }, e.RemovedItems);
                Assert.Empty(e.AddedItems);
                ++tabStripRaised;
            };

            carousel.SelectionChanged += (s, e) =>
            {
                Assert.Equal(new[] { "foo" }, e.RemovedItems);
                Assert.Empty(e.AddedItems);
                ++carouselRaised;
            };

            items.RemoveAt(0);

            Assert.Equal(1, tabStripRaised);
            Assert.Equal(1, carouselRaised);
        }

        [Fact]
        public void Setting_IsTextSearchEnabled_Enables_Or_Disables_Text_Search()
        {
            using (UnitTestApplication.Start(TestServices.StyledWindow.With()))
            {
                var items = new[]
                {
                    new Item { [TextSearch.TextProperty] = "Foo" }, 
                    new Item { [TextSearch.TextProperty] = "Bar" }
                };

                var target = new SelectingItemsControl
                {
                    ItemsSource = items, 
                    Template = Template(), 
                    IsTextSearchEnabled = false
                };

                Prepare(target);

                target.RaiseEvent(new TextInputEventArgs
                {
                    RoutedEvent = InputElement.TextInputEvent,
                    Text = "Foo"
                });

                Assert.Null(target.SelectedItem);

                target.IsTextSearchEnabled = true;

                target.RaiseEvent(new TextInputEventArgs
                {
                    RoutedEvent = InputElement.TextInputEvent, 
                    Text = "Foo"
                });

                Assert.Equal(items[0], target.SelectedItem);
            }
        }

        [Fact]
        public void Does_Not_Write_To_Bound_SelectedItem_When_DataContext_Changes()
        {
            // Issue #9438.
            var vm1 = new SelectionViewModel();
            vm1.Items.Add("foo");
            vm1.Items.Add("bar");
            vm1.SelectedItem = "bar";

            var vm2 = new SelectionViewModel();
            vm2.Items.Add("foo");
            vm2.Items.Add("bar");
            vm2.SelectedItem = "bar";

            var target = new SelectingItemsControl
            {
                DataContext = vm1,
                [!ItemsControl.ItemsSourceProperty] = new Binding("Items"),
                [!SelectingItemsControl.SelectedItemProperty] = new Binding("SelectedItem"),
                Template = Template(),
            };

            Assert.Equal("bar", target.SelectedItem);
            Assert.Equal(1, target.SelectedIndex);

            var selectedItemChangedRaised = 0;
            vm2.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(vm2.SelectedItem))
                {
                    ++selectedItemChangedRaised;
                }
            };

            target.DataContext = vm2;

            Assert.Equal(0, selectedItemChangedRaised);
        }
        
        [Fact]
        public void Should_First_Raise_Property_Changed_Notification_Then_Fire_Selection_Changed_Event()
        {
            using var _ = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

            // Issue #11006
            var items = new ObservableCollection<string>();
            
            var vm = new SelectionViewModel
            {
                SelectedItem = "" ,
            };
            
            var theListBox = new ListBox
            {
                DataContext = vm,
                Template = Template(), 
                ItemsSource = items, 
                SelectionMode = SelectionMode.AlwaysSelected,
                [!ListBox.SelectedItemProperty] = new Binding("SelectedItem"),
            };
            
            var target = new TextBox
            {
                Text = "",
            };

            Prepare(theListBox);
            
            items.Add("Default");
            items.Add("First");
            items.Add("Second");
            items.Add("Third");
            
            theListBox.SelectionChanged += (s, e) =>
            {
                target.Text = (string)vm.SelectedItem;
            };
            
            theListBox.SelectedIndex = 1;
            Assert.Equal("First", target.Text);

            theListBox.SelectedIndex = 2;
            Assert.Equal("Second", target.Text);

            theListBox.SelectedIndex = 3;
            Assert.Equal("Third", target.Text);

        }

        [Fact]
        public void Changing_DataContext_Respects_AlwaysSelected()
        {
            // Issue #12733
            var target = new ListBox 
            { 
                DataContext = Enumerable.Range(0, 10).ToList(),
                SelectionMode = SelectionMode.AlwaysSelected,
                Template = Template(),
                [!ListBox.ItemsSourceProperty] = new Binding(),
            };

            Assert.Equal(0, target.SelectedIndex);

            target.DataContext = Enumerable.Range(10, 10).ToList();

            Assert.Equal(0, target.SelectedIndex);
        }

        [Fact]
        public void Changing_ItemsSource_With_AlwaysSelected_Raises_SelectionChanged_With_Items_Of_New_Source()
        {
            var target = new ListBox
            {
                ItemsSource = new[] { "foo", "bar", "baz" },
                SelectionMode = SelectionMode.AlwaysSelected,
                Template = Template(),
            };
            var removed = new List<object?>();
            var added = new List<object?>();

            target.SelectedIndex = 1;
            target.SelectionChanged += (s, e) =>
            {
                removed.AddRange(e.RemovedItems.Cast<object?>());
                added.AddRange(e.AddedItems.Cast<object?>());
            };

            target.ItemsSource = new[] { "qux", "quux" };

            Assert.Equal(new[] { "bar" }, removed);
            Assert.Equal(new[] { "qux" }, added);
        }

        [Fact]
        public void Changing_ItemsSource_With_AlwaysSelected_Updates_SelectedItems()
        {
            var target = new ListBox
            {
                ItemsSource = new[] { "foo", "bar", "baz" },
                SelectionMode = SelectionMode.AlwaysSelected,
                Template = Template(),
            };

            target.SelectedIndex = 1;
            target.ItemsSource = new[] { "qux", "quux" };

            Assert.Equal("qux", target.SelectedItem);
            Assert.Equal(new[] { "qux" }, target.SelectedItems!.Cast<object>());
        }

        [Fact]
        public void Resetting_ItemsSource_With_AlwaysSelected_Updates_SelectedItems()
        {
            var items = new ResettingCollection(3);
            var target = new ListBox
            {
                ItemsSource = items,
                SelectionMode = SelectionMode.AlwaysSelected,
                Template = Template(),
            };

            target.SelectedIndex = 1;
            items.Reset(new[] { "qux", "quux" });

            Assert.NotNull(target.SelectedItem);
            Assert.Equal(new[] { target.SelectedItem }, target.SelectedItems!.Cast<object>());
        }

        [Fact]
        public void Setting_SelectedItems_With_AlwaysSelected_Updates_SelectedItems()
        {
            var target = new ListBox
            {
                ItemsSource = new[] { "foo", "bar", "baz" },
                SelectionMode = SelectionMode.AlwaysSelected,
                Template = Template(),
            };

            target.SelectedIndex = 1;
            target.SelectedItems = new AvaloniaList<object> { "qux" };

            Assert.Equal("foo", target.SelectedItem);
            Assert.Equal(new[] { "foo" }, target.SelectedItems.Cast<object>());
        }

        [Fact]
        public void Selecting_Item_In_SelectedIndex_PropertyChanged_Handler_While_Changing_ItemsSource_Raises_SelectionChanged()
        {
            var target = new ListBox
            {
                ItemsSource = new[] { "foo", "bar", "baz", "qux", "quux" },
                Template = Template(),
            };

            var selected = new List<object?> { "foo" };
            var handled = false;

            target.SelectedIndex = 0;

            target.SelectionChanged += (s, e) =>
            {
                foreach (var item in e.RemovedItems)
                {
                    selected.Remove(item);
                }

                foreach (var item in e.AddedItems)
                {
                    selected.Add(item);
                }
            };

            target.PropertyChanged += (s, e) =>
            {
                if (e.Property == ListBox.SelectedIndexProperty && !handled)
                {
                    handled = true;
                    target.SelectedIndex = 4;
                }
            };

            target.ItemsSource = new[] { "corge", "grault", "foo", "garply", "waldo" };

            Assert.Equal(new object?[] { "foo" }, selected);
            Assert.Equal(new[] { "foo" }, target.SelectedItems!.Cast<object>());
        }

        [Fact]
        public void Setting_Selection_Source_To_Null_Clears_SelectedValue()
        {
            var items = new[] { "foo", "bar" };
            var selection = new SelectionModel<string> { Source = items };
            var target = new ListBox
            {
                Template = Template(),
                ItemsSource = items,
                Selection = selection,
            };

            target.SelectedIndex = 1;
            selection.Source = null;

            Assert.Null(target.SelectedItem);
            Assert.Null(target.SelectedValue);
        }

        [Fact]
        public void Setting_SelectedItem_In_View_Model_While_Changing_ItemsSource_Selects_Item()
        {
            var viewModel = new DefaultSelectionViewModel();
            var target = new ListBox
            {
                DataContext = viewModel,
                Template = Template(),
                [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(DefaultSelectionViewModel.Items)),
                [!ListBox.SelectedItemProperty] = new Binding(nameof(DefaultSelectionViewModel.SelectedItem))
                {
                    Mode = BindingMode.TwoWay,
                },
            };

            viewModel.Items = new[] { "qux", "quux", "corge" };

            Assert.Equal("qux", viewModel.SelectedItem);
            Assert.Equal("qux", target.SelectedItem);
            Assert.Equal("qux", target.SelectedValue);
            Assert.Equal(0, target.SelectedIndex);
        }

        [Fact]
        public void Setting_ItemsSource_In_SelectedIndex_PropertyChanged_Handler_While_Changing_ItemsSource_Updates_Selection_Source()
        {
            var items = new[] { "qux", "quux" };
            var target = new ListBox
            {
                ItemsSource = new[] { "foo", "bar", "baz" },
                Template = Template(),
            };

            target.SelectedIndex = 1;

            target.PropertyChanged += (s, e) =>
            {
                if (e.Property == ListBox.SelectedIndexProperty && target.ItemsSource != items)
                {
                    target.ItemsSource = items;
                }
            };

            target.ItemsSource = new[] { "corge", "grault" };

            Assert.Same(items, target.ItemsSource);
            Assert.Same(items, target.Selection.Source);
        }

        [Theory]
        [InlineData(SelectionMode.Single)]
        [InlineData(SelectionMode.Multiple)]
        public void Changing_DataContext_Raises_SelectionChanged_With_Removed_Item(SelectionMode mode)
        {
            var target = new ListBox
            {
                SelectionMode = mode,
                DataContext = new { Items = new[] { "foo", "bar", "baz" } },
                Template = Template(),
                [!ListBox.ItemsSourceProperty] = new Binding("Items"),
            };
            var raised = 0;

            target.SelectedIndex = 1;

            target.SelectionChanged += (s, e) =>
            {
                if (raised == 0)
                {
                    Assert.Equal(new[] { "bar" }, e.RemovedItems);
                    Assert.Equal(new[] { "bar" }, e.AddedItems);
                }
                else
                {
                    Assert.Equal(new[] { "bar" }, e.RemovedItems);
                    Assert.Empty(e.AddedItems);
                }

                ++raised;
            };

            target.DataContext = new { Items = new[] { "qux", "bar" } };

            Assert.Equal(1, target.SelectedIndex);
            Assert.Equal(new[] { "bar" }, target.SelectedItems);

            target.DataContext = new { Items = new[] { "quux", "corge" } };

            Assert.Equal(2, raised);
            Assert.Equal(-1, target.SelectedIndex);
            Assert.Empty(target.SelectedItems!);
        }

        [Theory]
        [InlineData(SelectionMode.Single)]
        [InlineData(SelectionMode.Multiple)]
        public void Changing_DataContext_Reports_Index_Of_Removed_Item(SelectionMode mode)
        {
            var target = new ListBox
            {
                SelectionMode = mode,
                DataContext = new { Items = new[] { "foo", "bar", "baz" } },
                Template = Template(),
                [!ListBox.ItemsSourceProperty] = new Binding("Items"),
            };
            var raised = 0;

            target.SelectedIndex = 1;

            target.Selection.SelectionChanged += (s, e) =>
            {
                Assert.Equal(new[] { 1 }, e.DeselectedIndexes);
                Assert.Equal(new[] { "bar" }, e.DeselectedItems);
                Assert.Equal(new[] { 1 }, e.SelectedIndexes);
                Assert.Equal(new[] { "bar" }, e.SelectedItems);
                ++raised;
            };

            target.DataContext = new { Items = new[] { "qux", "bar" } };

            Assert.Equal(1, raised);
        }

        [Theory]
        [InlineData(SelectionMode.Single)]
        [InlineData(SelectionMode.Multiple)]
        public void Changing_DataContext_Keeps_Moved_Item_Once_In_SelectedItems(SelectionMode mode)
        {
            var target = new ListBox
            {
                SelectionMode = mode,
                DataContext = new { Items = new[] { "foo", "bar", "baz" } },
                Template = Template(),
                [!ListBox.ItemsSourceProperty] = new Binding("Items"),
            };
            var raised = 0;

            target.SelectedIndex = 1;

            target.SelectionChanged += (s, e) =>
            {
                Assert.Equal(new[] { "bar" }, e.RemovedItems);
                Assert.Equal(new[] { "bar" }, e.AddedItems);
                ++raised;
            };

            target.DataContext = new { Items = new[] { "bar", "qux" } };

            Assert.Equal(1, raised);
            Assert.Equal(0, target.SelectedIndex);
            Assert.Equal(new[] { "bar" }, target.SelectedItems);
        }

        [Fact]
        public void Changing_DataContext_With_AlwaysSelected_Raises_SelectionChanged_For_First_Item()
        {
            var target = new ListBox
            {
                SelectionMode = SelectionMode.AlwaysSelected,
                DataContext = new { Items = new[] { "foo", "bar" } },
                Template = Template(),
                [!ListBox.ItemsSourceProperty] = new Binding("Items"),
            };
            var raised = 0;

            target.SelectionChanged += (s, e) =>
            {
                Assert.Equal(new[] { "foo" }, e.RemovedItems);
                Assert.Equal(new[] { "qux" }, e.AddedItems);
                ++raised;
            };

            target.DataContext = new { Items = new[] { "qux", "quux" } };

            Assert.Equal(1, raised);
            Assert.Equal(0, target.SelectedIndex);
            Assert.Equal(new[] { "qux" }, target.SelectedItems);
        }

        [Theory]
        [MemberData(nameof(GetSelectionFieldPermutationParameters))]
        public void SelectedItem_And_Selection_Properties_Work_In_Any_Order_When_Initializing(SelectionField[] fields)
            => TestSelectionFields(vm => vm.SelectedItem = vm.Items[2], fields);

        [Theory]
        [MemberData(nameof(GetSelectionFieldPermutationParameters))]
        public void SelectedIndex_And_Selection_Properties_Work_In_Any_Order_When_Initializing(SelectionField[] fields)
            => TestSelectionFields(vm => vm.SelectedIndex = 2, fields);

        [Theory]
        [MemberData(nameof(GetSelectionFieldPermutationParameters))]
        public void SelectedValue_And_Selection_Properties_Work_In_Any_Order_When_Initializing(SelectionField[] fields)
            => TestSelectionFields(vm => vm.SelectedValue = 12, fields);

        private void TestSelectionFields(Action<FullSelectionViewModel> setItem2, SelectionField[] fields)
        {
            using var _ = Start();

            var vm = new FullSelectionViewModel
            {
                Items =
                {
                    new ItemModel { Id = 10, Name = "Item0" },
                    new ItemModel { Id = 11, Name = "Item1" },
                    new ItemModel { Id = 12, Name = "Item2" },
                    new ItemModel { Id = 13, Name = "Item3" }
                }
            };

            setItem2(vm);

            var root = new TestRoot
            {
                Width = 100,
                Height = 100
            };

            // Match the Begin/EndInit sequence emitted by the XAML compiler
            root.BeginInit();
            var target = new ListBox();
            target.BeginInit();
            root.Child = target;
            target.DataContext = vm;

            foreach (var field in fields)
            {
                switch (field)
                {
                    case SelectionField.ItemsSource:
                        target.Bind(ItemsControl.ItemsSourceProperty, new Binding(nameof(FullSelectionViewModel.Items)));
                        break;
                    case SelectionField.SelectedItem:
                        target.Bind(SelectingItemsControl.SelectedItemProperty, new Binding(nameof(FullSelectionViewModel.SelectedItem)));
                        break;
                    case SelectionField.SelectedIndex:
                        target.Bind(SelectingItemsControl.SelectedIndexProperty, new Binding(nameof(FullSelectionViewModel.SelectedIndex)));
                        break;
                    case SelectionField.SelectedValue:
                        target.Bind(SelectingItemsControl.SelectedValueProperty, new Binding(nameof(FullSelectionViewModel.SelectedValue)));
                        break;
                    case SelectionField.SelectedValueBinding:
                        target.SelectedValueBinding = new Binding(nameof(ItemModel.Id));
                        break;
                    default:
                        throw new InvalidOperationException($"Unknown field {field}");
                }
            }

            target.EndInit();
            root.EndInit();

            Assert.Equal(vm.Items[2], target.SelectedItem);
            Assert.Equal(2, target.SelectedIndex);
            Assert.Equal(12, target.SelectedValue);

            Assert.Equal(vm.Items[2], vm.SelectedItem);
            Assert.Equal(2, vm.SelectedIndex);
            Assert.Equal(12, vm.SelectedValue);
        }

        [Fact]
        public void SelectedItem_Can_Access_Selection_DuringInit()
        {
            using var _ = Start();

            var target = new ListBox();
            target.BeginInit();

            var item = new ItemModel();

            target.Selection = new SelectionModel<ItemModel> {
                SelectedItem = item
            };

            Assert.Equal(item, target.SelectedItem);
        }

        [Fact]
        public void SelectedIndex_Can_Access_Selection_DuringInit()
        {
            using var _ = Start();

            var target = new ListBox();
            target.BeginInit();

            target.Selection = new SelectionModel<ItemModel> {
                SelectedIndex = 42
            };

            Assert.Equal(42, target.SelectedIndex);
        }

        [Fact]
        public void AnchorIndex_Can_Access_Selection_DuringInit()
        {
            using var _ = Start();

            var target = new ListBox();
            target.BeginInit();

            target.Selection = new SelectionModel<ItemModel> {
                AnchorIndex = 42
            };

            Assert.Equal(42, target.GetAnchorIndex());
        }

        private static IDisposable Start()
        {
            return UnitTestApplication.Start(TestServices.StyledWindow);
        }

        private static void Prepare(SelectingItemsControl target)
        {
            var root = new TestRoot
            {
                Child = target,
                Width = 100,
                Height = 100,
                Styles =
                {
                    new Style(x => x.Is<SelectingItemsControl>())
                    {
                        Setters =
                        {
                            new Setter(ListBox.TemplateProperty, Template()),
                        },
                    },
                },
            };

            root.LayoutManager.ExecuteInitialLayoutPass();
        }

        private static void Layout(Control c)
        {
            c.GetLayoutManager()?.ExecuteLayoutPass();
        }

        private static FuncControlTemplate Template()
        {
            return new FuncControlTemplate<SelectingItemsControl>((control, scope) =>
                new ItemsPresenter
                {
                    Name = "itemsPresenter",
                    [~ItemsPresenter.ItemsPanelProperty] = control[~ItemsControl.ItemsPanelProperty],
                }.RegisterInNameScope(scope));
        }

        public static IEnumerable<object[]> GetSelectionFieldPermutationParameters()
            => Enum.GetValues<SelectionField>().Permutations().Select(fields => new object[] { fields });

        private class Item : Control, ISelectable
        {
            public string? Value { get; set; }

            public bool IsSelected 
            {
                get => SelectingItemsControl.GetIsSelected(this);
                set => SelectingItemsControl.SetIsSelected(this, value);
            }
        }

        private class MasterViewModel : NotifyingBase
        {
            private ChildViewModel? _child;

            public ChildViewModel? Child
            {
                get { return _child; }
                set
                {
                    _child = value;
                    RaisePropertyChanged();
                }
            }
        }

        private class ChildViewModel : NotifyingBase
        {
            public IList<Item> Items { get; set; } = [];
            public Item? SelectedItem { get; set; }
            public int SelectedIndex { get; set; }
        }

        private class SelectionViewModel : NotifyingBase
        {
            private int _selectedIndex = -1;
            private object? _selectedItem;

            public SelectionViewModel()
            {
                Items = new ObservableCollection<string>();
                SelectedItems = new ObservableCollection<string>();
            }

            public int SelectedIndex
            {
                get => _selectedIndex;
                set
                {
                    _selectedIndex = value;
                    RaisePropertyChanged();
                }
            }

            public object? SelectedItem
            {
                get => _selectedItem;
                set
                {
                    _selectedItem = value;
                    RaisePropertyChanged();
                }
            }

            public ObservableCollection<string> Items { get; }
            public ObservableCollection<string> SelectedItems { get; }
        }

        private sealed class DefaultSelectionViewModel : NotifyingBase
        {
            private string[] _items = { "foo", "bar", "baz" };
            private string? _selectedItem = "bar";

            public string[] Items
            {
                get => _items;
                set => SetField(ref _items, value);
            }

            public string? SelectedItem
            {
                get => _selectedItem;
                set => SetField(ref _selectedItem, value ?? _items.FirstOrDefault());
            }
        }

        private class RootWithItems : TestRoot
        {
            public List<string> Items { get; set; } = new List<string>() { "a", "b", "c", "d", "e" };
            public string Selected { get; set; } = "b";
        }

        private class TestSelector : SelectingItemsControl
        {
            public new static readonly DirectProperty<SelectingItemsControl, IList?> SelectedItemsProperty =
                SelectingItemsControl.SelectedItemsProperty;

            public TestSelector()
            {
                
            }

            public TestSelector(SelectionMode selectionMode)
            {
                SelectionMode = selectionMode;
            }

            public new ISelectionModel Selection
            {
                get => base.Selection;
                set => base.Selection = value;
            }

            public new IList? SelectedItems
            {
                get => base.SelectedItems;
                set => base.SelectedItems = value;
            }

            public new SelectionMode SelectionMode
            {
                get => base.SelectionMode;
                set => base.SelectionMode = value;
            }

            public bool MoveSelection(NavigationDirection direction, bool wrap)
            {
                return base.MoveSelection(direction, wrap);
            }
        }

        private class ResettingCollection : List<string>, INotifyCollectionChanged
        {
            public ResettingCollection(int itemCount)
            {
                AddRange(Enumerable.Range(0, itemCount).Select(x => $"Item{x}"));
            }

            public void Reset(IEnumerable<string> items)
            {
                Clear();
                AddRange(items);
                CollectionChanged?.Invoke(
                    this,
                    new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
            }

            public event NotifyCollectionChangedEventHandler? CollectionChanged;
        }

        private sealed class FullSelectionViewModel : NotifyingBase
        {
            private ItemModel? _selectedItem;
            private int _selectedIndex = -1;
            private int? _selectedValue;

            public ObservableCollection<ItemModel> Items { get; } = new();

            public ItemModel? SelectedItem
            {
                get => _selectedItem;
                set => SetField(ref _selectedItem, value);
            }

            public int SelectedIndex
            {
                get => _selectedIndex;
                set => SetField(ref _selectedIndex, value);
            }

            public int? SelectedValue
            {
                get => _selectedValue;
                set => SetField(ref _selectedValue, value);
            }
        }

        private sealed class ItemModel : NotifyingBase
        {
            private int _id;
            private string? _name;

            public int Id
            {
                get => _id;
                set => SetField(ref _id, value);
            }

            public string? Name
            {
                get => _name;
                set => SetField(ref _name, value);
            }
        }

        public enum SelectionField
        {
            ItemsSource,
            SelectedItem,
            SelectedIndex,
            SelectedValue,
            SelectedValueBinding
        }
    }
}
