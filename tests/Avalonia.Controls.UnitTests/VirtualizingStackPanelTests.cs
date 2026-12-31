using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Linq;
using Avalonia.Collections;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Selection;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.UnitTests;
using Avalonia.VisualTree;
using Xunit;

#nullable enable

namespace Avalonia.Controls.UnitTests
{
    public class VirtualizingStackPanelTests : ScopedTestBase
    {
        private static FuncDataTemplate<ItemWithHeight> CanvasWithHeightTemplate = new((_, _) =>
            new CanvasCountingMeasureArrangeCalls
            {
                Width = 100,
                [!Layoutable.HeightProperty] = new Binding("Height"),
            });

        private static FuncDataTemplate<ItemWithWidth> CanvasWithWidthTemplate = new((_, _) =>
            new CanvasCountingMeasureArrangeCalls
            {
                Height = 100,
                [!Layoutable.WidthProperty] = new Binding("Width"),
            });

        [Theory]
        [InlineData(0d  , 10)]
        [InlineData(0.5d, 20)]
        public void Creates_Initial_Items(double bufferFactor, int expectedCount)
        {
            using var app = App();
            var (target, scroll, itemsControl) = CreateTarget(bufferFactor:bufferFactor);

            Assert.Equal(1000, scroll.Extent.Height);

            AssertRealizedItems(target, itemsControl, 0, expectedCount);
        }

        [Theory]
        [InlineData(0d, 10)]
        [InlineData(0.5d, 20)]  // Buffer factor of 0.5. Since at start there is no room, the 10 additional items are just appended
        public void Initializes_Initial_Control_Items(double bufferFactor, int expectedCount)
        {
            using var app = App();
            var items = Enumerable.Range(0, 100).Select(x => new Button { Width = 25, Height = 10 });
            var (target, scroll, itemsControl) = CreateTarget(items: items, itemTemplate: null, bufferFactor:bufferFactor);

            Assert.Equal(1000, scroll.Extent.Height);

            AssertRealizedControlItems<Button>(target, itemsControl, 0, expectedCount);
        }

        [Theory]
        [InlineData(0d, 2)]
        [InlineData(0.5d, 2)]  
        public void Creates_Reassigned_Items(double bufferFactor, int expectedCount)
        {
            using var app = App();
            var (target, scroll, itemsControl) = CreateTarget(items: Array.Empty<object>(), bufferFactor: bufferFactor);

            Assert.Empty(itemsControl.GetRealizedContainers());

            itemsControl.ItemsSource = new[] { "foo", "bar" };
            Layout(target);

            AssertRealizedItems(target, itemsControl, 0, expectedCount);
        }

        [Theory]
        [InlineData(0d, 1, 10)]
        [InlineData(0.5d, 0, 20)]
        public void Scrolls_Down_One_Item(double bufferFactor, int expectedFirstIndex, int expectedCount)
        {
            using var app = App();
            var (target, scroll, itemsControl) = CreateTarget(bufferFactor:bufferFactor);

            scroll.Offset = new Vector(0, 10);
            Layout(target);

            AssertRealizedItems(target, itemsControl, expectedFirstIndex, expectedCount);
        }

        [Theory]
        [InlineData(0d, 20,10)]
        [InlineData(0.5d, 15,20)]
        public void Scrolls_Down_More_Than_A_Page(double bufferFactor, int expectedFirstIndex, int expectedCount)
        {
            using var app = App();
            var (target, scroll, itemsControl) = CreateTarget(bufferFactor:bufferFactor);

            scroll.Offset = new Vector(0, 200);
            Layout(target);

            AssertRealizedItems(target, itemsControl, expectedFirstIndex, expectedCount);
        }

        [Theory]
        [InlineData(0d, 11, 10)]
        [InlineData(0.5d, 6, 20)]
        public void Scrolls_Down_To_Index(double bufferFactor, int expectedFirstIndex, int expectedCount)
        {
            using var app = App();
            var (target, scroll, itemsControl) = CreateTarget(bufferFactor: bufferFactor);

            target.ScrollIntoView(20);

            AssertRealizedItems(target, itemsControl, expectedFirstIndex, expectedCount);
        }

        [Theory]
        [InlineData(0d, 90, 20, 10)]
        [InlineData(0.5d, 80, 15, 20)]
        public void Scrolls_Up_To_Index(double bufferFactor, int firstRealizedIndex, int expectedFirstIndex, int expectedCount)
        {
            using var app = App();
            var (target, scroll, itemsControl) = CreateTarget(bufferFactor:bufferFactor);

            scroll.ScrollToEnd();
            Layout(target);

            Assert.Equal(firstRealizedIndex, target.FirstRealizedIndex);

            target.ScrollIntoView(20);

            AssertRealizedItems(target, itemsControl, expectedFirstIndex, expectedCount);
        }

        [Theory]
        [InlineData(Orientation.Vertical, 0d)]
        [InlineData(Orientation.Vertical, 0.5d)]
        [InlineData(Orientation.Horizontal, 0d)]
        [InlineData(Orientation.Horizontal, 0.5d)]
        public void ScrollToEnd_Arrives_At_End_When_Items_Have_Different_Sizes(Orientation orientation, double bufferFactor)
        {
            using var app = App();
            var horizontal = orientation == Orientation.Horizontal;
            var items = Enumerable.Range(0, 100)
                .Select(x => horizontal ? (object)new ItemWithWidth(x, x < 60 ? 20 : 50) : new ItemWithHeight(x, x < 60 ? 20 : 50))
                .ToList();
            var (target, scroll, itemsControl) = CreateUnrootedTarget<ItemsControl>(
                items: items,
                itemTemplate: horizontal ? CanvasWithWidthTemplate : CanvasWithHeightTemplate,
                orientation: orientation,
                bufferFactor: bufferFactor);
            scroll.Template = ScrollViewerTemplateWithScrollBars();
            CreateRoot(itemsControl).LayoutManager.ExecuteInitialLayoutPass();

            (horizontal ? scroll.HorizontalScrollBar : scroll.VerticalScrollBar)?.ScrollToEnd();
            Layout(target);

            Assert.Equal(
                horizontal ? scroll.Extent.Width - scroll.Viewport.Width : scroll.Extent.Height - scroll.Viewport.Height,
                horizontal ? scroll.Offset.X : scroll.Offset.Y);
            Assert.Equal(items.Count - 1, target.LastRealizedIndex);
            Assert.Equal(
                horizontal ? target.ViewPort.Right : target.ViewPort.Bottom,
                horizontal ? target.GetRealizedElements().Last()!.Bounds.Right : target.GetRealizedElements().Last()!.Bounds.Bottom);
        }

        [Fact]
        public void Item_Of_Content_Sized_Panel_Is_Positioned_At_Start()
        {
            using var app = App();

            var items = new ObservableCollection<string>();
            var (target, _, itemsControl) = CreateUnrootedTarget<ItemsControl>(items: items);

            // Size the control to its content rather than to the viewport.
            itemsControl.VerticalAlignment = VerticalAlignment.Top;

            CreateRoot(itemsControl).LayoutManager.ExecuteInitialLayoutPass();

            items.Add("Item 0");
            Layout(target);

            var container = Assert.IsAssignableFrom<Control>(target.ContainerFromIndex(0));

            Assert.Equal(0, container.Bounds.Y);
            Assert.Equal(container.Bounds.Height, target.Bounds.Height);
        }

        [Theory]
        [InlineData(0d, 10)]
        [InlineData(0.5d, 20)]
        public void Scrolling_Up_To_Index_Does_Not_Create_A_Page_Of_Unrealized_Elements(double bufferFactor, int expectedCount)
        {
            using var app = App();
            var (target, scroll, itemsControl) = CreateTarget(bufferFactor:bufferFactor);

            scroll.ScrollToEnd();
            Layout(target);
            target.ScrollIntoView(20);

            Assert.Equal(expectedCount, target.Children.Count);
        }

        [Theory]
        [InlineData(0d, 
            10, 
            11, 
            "-1, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10", 
            10)]
        [InlineData(0.5d,
            20,
            21,
            "-1, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20",
            20)]
        public void Creates_Elements_On_Item_Insert_1(double bufferFactor, 
            int firstCount,
            int secondCount, 
            string indexesRaw, 
            int thirdCount)
        {
            using var app = App();
            var (target, _, itemsControl) = CreateTarget(bufferFactor:bufferFactor);
            var items = (IList)itemsControl.ItemsSource!;

            Assert.Equal(firstCount, target.GetRealizedElements().Count);

            items.Insert(0, "new");

            Assert.Equal(secondCount, target.GetRealizedElements().Count);

            var indexes = GetRealizedIndexes(target, itemsControl);

            // Blank space inserted in realized elements and subsequent indexes updated.
            Assert.Equal(indexesRaw.Split(", ").Select(Int32.Parse).ToArray(), indexes);

            var elements = target.GetRealizedElements().ToList();
            Layout(target);

            indexes = GetRealizedIndexes(target, itemsControl);

            // After layout an element for the new element is created.
            Assert.Equal(Enumerable.Range(0, thirdCount), indexes);

            // But apart from the new element and the removed last element, all existing elements
            // should be the same.
            elements[0] = target.GetRealizedElements().ElementAt(0);
            elements.RemoveAt(elements.Count - 1);
            Assert.Equal(elements, target.GetRealizedElements());
        }

        [Theory]
        [InlineData(0d,
            10,
            11,
            "0, 1, -1, 3, 4, 5, 6, 7, 8, 9, 10",
            10)]
        [InlineData(0.5d,
            20,
            21,
            "0, 1, -1, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20",
            20)]
        public void Creates_Elements_On_Item_Insert_2(double bufferFactor,
            int firstCount,
            int secondCount,
            string indexesRaw,
            int thirdCount)
        {
            using var app = App();
            var (target, _, itemsControl) = CreateTarget(bufferFactor:bufferFactor);
            var items = (IList)itemsControl.ItemsSource!;

            Assert.Equal(firstCount, target.GetRealizedElements().Count);

            items.Insert(2, "new");

            Assert.Equal(secondCount, target.GetRealizedElements().Count);

            var indexes = GetRealizedIndexes(target, itemsControl);

            // Blank space inserted in realized elements and subsequent indexes updated.
            Assert.Equal(indexesRaw.Split(", ").Select(Int32.Parse).ToArray(), indexes);

            var elements = target.GetRealizedElements().ToList();
            Layout(target);

            indexes = GetRealizedIndexes(target, itemsControl);

            // After layout an element for the new element is created.
            Assert.Equal(Enumerable.Range(0, thirdCount), indexes);

            // But apart from the new element and the removed last element, all existing elements
            // should be the same.
            elements[2] = target.GetRealizedElements().ElementAt(2);
            elements.RemoveAt(elements.Count - 1);
            Assert.Equal(elements, target.GetRealizedElements());
        }

        [Theory]
        [InlineData(0d)]
        [InlineData(0.5d)]
        public void ScrollIntoView_Inserted_Item_Does_Not_Recycle_Elements_Before_It(double bufferFactor)
        {
            using var app = App();
            var (target, _, itemsControl) = CreateTarget(bufferFactor: bufferFactor);
            var items = (IList)itemsControl.ItemsSource!;
            var elementsBefore = target.GetRealizedElements().Take(5).ToList();
            var cleared = new List<Control>();

            itemsControl.ContainerClearing += (_, e) => cleared.Add(e.Container);

            items.Insert(5, "new");
            target.ScrollIntoView(5);

            // The elements before the inserted item are still in the viewport, so they should be kept
            // as they are rather than being recycled and realized again.
            Assert.Equal(Enumerable.Range(0, 6), GetRealizedIndexes(target, itemsControl).Take(6));
            Assert.Equal(elementsBefore, target.GetRealizedElements().Take(5));
            Assert.Empty(cleared.Intersect(elementsBefore));
        }

        [Theory]
        [InlineData(0d)]
        [InlineData(0.5d)]
        public void Updates_Elements_On_Item_Moved(double bufferFactor)
        {
            // Arrange

            using var app = App();

            var actualItems = new AvaloniaList<string>(Enumerable
                .Range(0, 100)
                .Select(x => $"Item {x}"));

            var (target, _, itemsControl) = CreateTarget(items: actualItems, bufferFactor:bufferFactor);

            var expectedRealizedElementContents = new[] { 1, 2, 0, 3, 4, 5, 6, 7, 8, 9 }
                .Select(x => $"Item {x}");

            // Act

            actualItems.Move(0, 2);
            Layout(target);

            // Assert

            var actualRealizedElementContents = target
                .GetRealizedElements()
                .Cast<ContentPresenter>()
                .Select(x => x.Content);

            Assert.Equivalent(expectedRealizedElementContents, actualRealizedElementContents);
        }

        [Theory]
        [InlineData(0d)]
        [InlineData(0.5d)]
        public void Updates_Elements_On_Item_Range_Moved(double bufferFactor)
        {
            // Arrange

            using var app = App();

            var actualItems = new AvaloniaList<string>(Enumerable
                .Range(0, 100)
                .Select(x => $"Item {x}"));

            var (target, _, itemsControl) = CreateTarget(items: actualItems, bufferFactor: bufferFactor);

            var expectedRealizedElementContents = new[] { 2, 0, 1, 3, 4, 5, 6, 7, 8, 9 }
                .Select(x => $"Item {x}");

            // Act

            actualItems.MoveRange(0, 2, 3);
            Layout(target);

            // Assert

            var actualRealizedElementContents = target
                .GetRealizedElements()
                .Cast<ContentPresenter>()
                .Select(x => x.Content);

            Assert.Equivalent(expectedRealizedElementContents, actualRealizedElementContents);
        }

        [Theory]
        [InlineData(0d, 10, 9)]
        [InlineData(0.5d, 20, 19)]
        public void Updates_Elements_On_Item_Remove(double bufferFactor, int firstCount, int secondCount)
        {
            using var app = App();
            var (target, _, itemsControl) = CreateTarget(bufferFactor: bufferFactor);
            var items = (IList)itemsControl.ItemsSource!;

            Assert.Equal(firstCount, target.GetRealizedElements().Count);

            var toRecycle = target.GetRealizedElements().ElementAt(2);
            items.RemoveAt(2);

            var indexes = GetRealizedIndexes(target, itemsControl);

            // Item removed from realized elements and subsequent row indexes updated.
            Assert.Equal(Enumerable.Range(0, secondCount), indexes);

            var elements = target.GetRealizedElements().ToList();
            Layout(target);

            indexes = GetRealizedIndexes(target, itemsControl);

            // After layout an element for the newly visible last row is created and indexes updated.
            Assert.Equal(Enumerable.Range(0, firstCount), indexes);

            // And the removed row should now have been recycled as the last row.
            elements.Add(toRecycle);
            Assert.Equal(elements, target.GetRealizedElements());
        }

        [Theory]
        [InlineData(0d, 10, "0, 1, -1, 3, 4, 5, 6, 7, 8, 9")]
        [InlineData(0.5d, 20, "0, 1, -1, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19")]
        public void Updates_Elements_On_Item_Replace(double bufferFactor, int firstCount, string indexesRaw)
        {
            using var app = App();
            var (target, _, itemsControl) = CreateTarget(bufferFactor: bufferFactor);
            var items = (ObservableCollection<string>)itemsControl.ItemsSource!;

            Assert.Equal(firstCount, target.GetRealizedElements().Count);

            var toReplace = target.GetRealizedElements().ElementAt(2);
            items[2] = "new";

            // Container being replaced should have been recycled.
            Assert.DoesNotContain(toReplace, target.GetRealizedElements());
            Assert.Null(toReplace!.GetVisualParent());

            var indexes = GetRealizedIndexes(target, itemsControl);

            // Item removed from realized elements at old position and space inserted at new position.
            Assert.Equal(indexesRaw.Split(", ").Select(Int32.Parse).ToArray(), indexes);

            Layout(target);

            indexes = GetRealizedIndexes(target, itemsControl);

            // After layout the missing container should have been created.
            Assert.Equal(Enumerable.Range(0, firstCount), indexes);
        }

        [Theory]
        [InlineData(0d, 10, "0, 1, 2, 3, 4, 5, -1, 7, 8, 9")]
        [InlineData(0.5d, 20, "0, 1, 2, 3, 4, 5, -1, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19")]
        public void Updates_Elements_On_Item_Move(double bufferFactor, int firstCount, string indexesRaw)
        {
            using var app = App();
            var (target, _, itemsControl) = CreateTarget(bufferFactor:bufferFactor);
            var items = (ObservableCollection<string>)itemsControl.ItemsSource!;

            Assert.Equal(firstCount, target.GetRealizedElements().Count);

            var toMove = target.GetRealizedElements().ElementAt(2);
            items.Move(2, 6);

            // Container being moved should have been recycled.
            Assert.DoesNotContain(toMove, target.GetRealizedElements());
            Assert.Null(toMove!.GetVisualParent());

            var indexes = GetRealizedIndexes(target, itemsControl);

            // Item removed from realized elements at old position and space inserted at new position.
            Assert.Equal(indexesRaw.Split(", ").Select(Int32.Parse).ToArray(), indexes);

            Layout(target);

            indexes = GetRealizedIndexes(target, itemsControl);

            // After layout the missing container should have been created.
            Assert.Equal(Enumerable.Range(0, firstCount), indexes);
        }
       
        [Theory]
        [InlineData(0d)]
        [InlineData(0.5d)]
        public void Removes_Control_Items_From_Panel_On_Item_Remove(double bufferFactor)
        {
            using var app = App();
            var items = new ObservableCollection<Button>(Enumerable.Range(0, 100).Select(x => new Button { Width = 25, Height = 10 }));
            var (target, scroll, itemsControl) = CreateTarget(items: items, itemTemplate: null, bufferFactor:bufferFactor);

            Assert.Equal(1000, scroll.Extent.Height);

            var removed = items[1];
            items.RemoveAt(1);

            Assert.Null(removed.Parent);
            Assert.Null(removed.VisualParent);
        }

        [Theory]
        [InlineData(0d)]
        [InlineData(0.5d)]
        public void Does_Not_Recycle_Focused_Element(double bufferFactor)
        {
            using var app = App();
            var (target, scroll, itemsControl) = CreateTarget(bufferFactor: bufferFactor);

            var focused = target.GetRealizedElements().First()!;
            focused.Focusable = true;
            focused.Focus();
            Assert.True(target.GetRealizedElements().First()!.IsKeyboardFocusWithin);

            scroll.Offset = new Vector(0, 200);
            Layout(target);

            Assert.All(target.GetRealizedElements(), x => Assert.False(x!.IsKeyboardFocusWithin));
        }

        [Theory]
        [InlineData(0d)]
        [InlineData(0.5d)]
        public void Removing_Item_Of_Focused_Element_Clears_Focus(double bufferFactor)
        {
            using var app = App();
            var (target, scroll, itemsControl) = CreateTarget(bufferFactor: bufferFactor);
            var items = (IList)itemsControl.ItemsSource!;

            var focused = target.GetRealizedElements().First()!;
            focused.Focusable = true;
            focused.Focus();
            Assert.True(focused.IsKeyboardFocusWithin);
            Assert.Equal(focused, KeyboardNavigation.GetTabOnceActiveElement(itemsControl));

            scroll.Offset = new Vector(0, 200);
            Layout(target);

            items.RemoveAt(0);

            Assert.All(target.GetRealizedElements(), x => Assert.False(x!.IsKeyboardFocusWithin));
            Assert.All(target.GetRealizedElements(), x => Assert.NotSame(focused, x));
        }

        [Theory]
        [InlineData(0d)]
        [InlineData(0.5d)]
        public void Scrolling_Back_To_Focused_Element_Uses_Correct_Element(double bufferFactor)
        {
            using var app = App();
            var (target, scroll, itemsControl) = CreateTarget(bufferFactor: bufferFactor);

            var focused = target.GetRealizedElements().First()!;
            focused.Focusable = true;
            focused.Focus();
            Assert.True(focused.IsKeyboardFocusWithin);

            scroll.Offset = new Vector(0, 200);
            Layout(target);

            scroll.Offset = new Vector(0, 0);
            Layout(target);

            Assert.Same(focused, target.GetRealizedElements().First());
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Tab_Returns_To_Selected_Own_Container_Outside_The_Viewport(bool selectAfterScrolling)
        {
            using var app = App();
            var items = Enumerable.Range(0, 100).Select(_ => new ListBoxItem
            {
                Template = ListBoxItemTemplate(),
            }).ToArray();
            var (target, scroll, listBox) = CreateUnrootedTarget<ListBox>(items: items);
            var button = new Button();
            var root = CreateRoot(new DockPanel { Children = { button, listBox } });
            new KeyboardNavigationHandler().SetOwner(root);
            root.LayoutManager.ExecuteInitialLayoutPass();

            listBox.AutoScrollToSelectedItem = false;
            if (!selectAfterScrolling)
                listBox.SelectedIndex = 0;
            Assert.True(button.Focus());
            scroll.Offset = new Vector(0, 200);
            Layout(target);
            if (selectAfterScrolling)
            {
                Assert.Null(items[0].VisualParent);
                listBox.SelectedIndex = 0;
                Layout(target);
            }
            Assert.True(target.FirstRealizedIndex > 0);

            button.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Tab });
            Assert.Same(items[0], root.FocusManager.GetFocusedElement());
            Assert.True(items[target.FirstRealizedIndex].Focus());
            Assert.Null(items[0].VisualParent);
            Assert.Same(listBox, items[0].Parent);
            Assert.True(items[0].IsVisible);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Measuring_A_Preselected_Own_Container_Does_Not_Change_Selection(bool autoScroll)
        {
            using var app = App();
            var items = Enumerable.Range(0, 100).Select(_ => new ListBoxItem { Template = ListBoxItemTemplate() }).ToArray();
            items[19].IsSelected = true;
            var (panel, scroll, list) = CreateTarget<ListBox, VirtualizingStackPanel>(items: items);
            list.AutoScrollToSelectedItem = autoScroll;
            list.SelectedIndex = 0;
            var changes = 0;
            list.SelectionChanged += (_, _) => ++changes;

            scroll.Offset = new Vector(0, 200);
            Layout(panel);

            Assert.Equal(0, changes);
            Assert.Equal(0, list.SelectedIndex);
            Assert.Equal(20, panel.FirstRealizedIndex);
            Assert.Null(items[19].VisualParent);

            scroll.Offset = new Vector(0, 190);
            Layout(panel);
            Assert.Equal(19, list.SelectedIndex);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Replacing_Selection_Model_Updates_Detached_Own_Containers(bool initiallySelected)
        {
            using var app = App();
            var items = Enumerable.Range(0, 100).Select(_ => new ListBoxItem { Template = ListBoxItemTemplate() }).ToArray();
            var (panel, scroll, list) = CreateTarget<ListBox, VirtualizingStackPanel>(items: items);
            list.AutoScrollToSelectedItem = false;
            list.SelectionMode = SelectionMode.Multiple;
            if (initiallySelected)
                list.Selection.Select(5);
            list.Selection.Select(6);
            scroll.Offset = new Vector(0, 200);
            Layout(panel);
            Assert.Null(items[5].VisualParent);
            Assert.Equal(initiallySelected, items[5].IsSelected);

            list.Selection = new SelectionModel<object> { SelectedIndex = initiallySelected ? 7 : 5 };
            Assert.Equal(!initiallySelected, items[5].IsSelected);
            scroll.Offset = default;
            Layout(panel);
            Assert.Equal(!initiallySelected, items[5].IsSelected);
        }

        [Fact]
        public void Replacing_ItemsSource_Keeps_Logical_Parent_Only_For_Retained_Containers()
        {
            using var app = App();
            var items = Enumerable.Range(0, 100).Select(_ => new ListBoxItem { Template = ListBoxItemTemplate() }).ToArray();
            var (panel, scroll, list) = CreateTarget<ListBox, VirtualizingStackPanel>(items: items);
            scroll.Offset = new Vector(0, 200);
            Layout(panel);
            Assert.Null(items[5].VisualParent);

            list.ItemsSource = items.Where(item => item != items[4]).ToArray();
            Layout(panel);
            Assert.Same(list, items[5].Parent);
            Assert.Null(items[4].Parent);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Measuring_A_Selected_Predecessor_Preserves_The_Tab_Stop(bool hasTabStop)
        {
            using var app = App();
            var style = new Style(x => x.OfType<ListBoxItem>())
            {
                Setters = { new Setter(TemplatedControl.TemplateProperty, ListBoxItemTemplate()) },
            };
            var (target, scroll, listBox) = CreateTarget<ListBox, VirtualizingStackPanel>(styles: new[] { style });
            listBox.AutoScrollToSelectedItem = false;
            listBox.SelectedIndex = 19;
            var previous = hasTabStop ? target.ContainerFromIndex(0) : null;
            if (hasTabStop)
                Assert.True(previous!.Focus());
            var tabChanges = 0;
            listBox.PropertyChanged += (_, e) =>
            {
                if (e.Property == KeyboardNavigation.TabOnceActiveElementProperty)
                    ++tabChanges;
            };
            scroll.Offset = new Vector(0, 200);
            Layout(target);
            Assert.Equal(20, target.FirstRealizedIndex);
            Assert.Equal(0, tabChanges);
            Assert.Same(previous, KeyboardNavigation.GetTabOnceActiveElement(listBox));
            if (hasTabStop)
            {
                Assert.Same(target, previous!.VisualParent);
                Assert.Same(previous, target.ContainerFromIndex(0));
            }

            scroll.Offset = new Vector(0, 190);
            Layout(target);
            var selected = Assert.IsType<ListBoxItem>(target.ContainerFromIndex(19));
            Assert.True(selected.IsSelected);
            Assert.Same(target, selected.VisualParent);
            Assert.Same(selected, KeyboardNavigation.GetTabOnceActiveElement(listBox));
        }

        [Theory]
        [InlineData(0d)]
        [InlineData(0.5d)]
        public void Focused_Element_Outside_Realized_Range_Is_Not_Arranged_In_Viewport(double bufferFactor)
        {
            using var app = App();

            // Item 0 is much taller than the others, so the average-based position estimated for
            // it once it has left the realized range lands inside the viewport (#17935).
            var items = Enumerable.Range(0, 100).Select(x => new ItemWithHeight(x, x == 0 ? 100 : 10));
            var (target, scroll, itemsControl) = CreateTarget(
                items: items,
                itemTemplate: CanvasWithHeightTemplate,
                bufferFactor: bufferFactor);

            var focused = target.GetRealizedElements().First()!;
            focused.Focusable = true;
            focused.Focus();
            Assert.True(focused.IsKeyboardFocusWithin);

            scroll.Offset = new Vector(0, 160);
            Layout(target);

            var viewport = new Rect(scroll.Offset.X, scroll.Offset.Y, scroll.Viewport.Width, scroll.Viewport.Height);
            Assert.True(focused.IsKeyboardFocusWithin);
            Assert.False(focused.Bounds.Intersects(viewport));

            scroll.Offset = new Vector(0, 0);
            Layout(target);

            Assert.Same(focused, target.GetRealizedElements().First());
            Assert.Equal(new Rect(0, 0, 100, 100), focused.Bounds);
        }

        [Theory]
        [InlineData(0d)]
        [InlineData(0.5d)]
        public void Focusing_Another_Element_Recycles_Original_Focus_Element(double bufferFactor)
        {
            using var app = App();
            var (target, scroll, itemsControl) = CreateTarget(bufferFactor: bufferFactor);

            var originalFocused = target.GetRealizedElements().First()!;
            originalFocused.Focusable = true;
            originalFocused.Focus();

            scroll.Offset = new Vector(0, 500);
            Layout(target);

            var newFocused = target.GetRealizedElements().First()!;
            newFocused.Focusable = true;
            newFocused.Focus();

            Assert.Null(originalFocused.GetVisualParent());
        }

        [Theory]
        [InlineData(0d)]
        [InlineData(0.5d)]
        public void Focused_Element_Losing_Focus_Does_Not_Reset_Selection(double bufferFactor)
        {
            using var app = App();
            var (target, scroll, listBox) = CreateTarget<ListBox, VirtualizingStackPanel>(
                styles: new[]
                {
                    new Style(x => x.OfType<ListBoxItem>())
                    {
                        Setters =
                        {
                            new Setter(ListBoxItem.TemplateProperty, ListBoxItemTemplate()),
                        }
                    }
                }, bufferFactor: bufferFactor);

            listBox.SelectedIndex = 0;

            var selectedContainer = target.GetRealizedElements().First()!;
            selectedContainer.Focusable = true;
            selectedContainer.Focus();

            scroll.Offset = new Vector(0, 500);
            Layout(target);

            var newFocused = target.GetRealizedElements().First()!;
            newFocused.Focusable = true;
            newFocused.Focus();

            Assert.Equal(0, listBox.SelectedIndex);
        }

        [Theory]
        [InlineData(0d, 90, 10, 10)]
        [InlineData(0.5d, 80, 0, 20)]
        public void Removing_Range_When_Scrolled_To_End_Updates_Viewport(double bufferFactor, int firstIndex, int secondIndex, int count)
        {
            using var app = App();
            var items = new AvaloniaList<string>(Enumerable.Range(0, 100).Select(x => $"Item {x}"));
            var (target, scroll, itemsControl) = CreateTarget(items: items, bufferFactor: bufferFactor);

            scroll.Offset = new Vector(0, 900);
            Layout(target);

            AssertRealizedItems(target, itemsControl, firstIndex, count);

            items.RemoveRange(0, 80);
            Layout(target);

            AssertRealizedItems(target, itemsControl, secondIndex, count);
            Assert.Equal(new Vector(0, 100), scroll.Offset);
        }

        [Theory]
        [InlineData(0d, 90, 10)]
        [InlineData(0.5d, 80, 20)]
        public void Removing_Range_To_Have_Less_Than_A_Page_Of_Items_When_Scrolled_To_End_Updates_Viewport(double bufferFactor, int firstIndex, int count)
        {
            using var app = App();
            var items = new AvaloniaList<string>(Enumerable.Range(0, 100).Select(x => $"Item {x}"));
            var (target, scroll, itemsControl) = CreateTarget(items: items, bufferFactor: bufferFactor);

            scroll.Offset = new Vector(0, 900);
            Layout(target);

            AssertRealizedItems(target, itemsControl, firstIndex, count);

            items.RemoveRange(0, 95);
            Layout(target);

            AssertRealizedItems(target, itemsControl, 0, 5);
            Assert.Equal(new Vector(0, 0), scroll.Offset);
        }

        [Theory]
        [InlineData(0d, 90, 10, 10)]
        [InlineData(0.5d, 80,0, 20)]
        public void Resetting_Collection_To_Have_Less_Items_When_Scrolled_To_End_Updates_Viewport(double bufferFactor, int firstIndex, int secondIndex, int count)
        {
            using var app = App();
            var items = new ResettingCollection(Enumerable.Range(0, 100).Select(x => $"Item {x}"));
            var (target, scroll, itemsControl) = CreateTarget(items: items, bufferFactor: bufferFactor);

            scroll.Offset = new Vector(0, 900);
            Layout(target);

            AssertRealizedItems(target, itemsControl, firstIndex, count);

            items.Reset(Enumerable.Range(0, 20).Select(x => $"Item {x}"));
            Layout(target);

            AssertRealizedItems(target, itemsControl, secondIndex, count);
            Assert.Equal(new Vector(0, 100), scroll.Offset);
        }

        [Theory]
        [InlineData(0d, 90, 10)]
        [InlineData(0.5d, 80, 20)]
        public void Resetting_Collection_To_Have_Less_Than_A_Page_Of_Items_When_Scrolled_To_End_Updates_Viewport(double bufferFactor, int firstIndex, int count)
        {
            using var app = App();
            var items = new ResettingCollection(Enumerable.Range(0, 100).Select(x => $"Item {x}"));
            var (target, scroll, itemsControl) = CreateTarget(items: items, bufferFactor: bufferFactor);

            scroll.Offset = new Vector(0, 900);
            Layout(target);

            AssertRealizedItems(target, itemsControl, firstIndex, count);

            items.Reset(Enumerable.Range(0, 5).Select(x => $"Item {x}"));
            Layout(target);

            AssertRealizedItems(target, itemsControl, 0, 5);
            Assert.Equal(new Vector(0, 0), scroll.Offset);
        }

        [Fact]
        public void Shrinking_Viewport_Then_Growing_Back_Triggers_Remeasure()
        {
            // Regression test for stale _extendedViewport comparison in OnEffectiveViewportChanged.
            //
            // When the viewport shrinks (e.g., ComboBox popup shrinks during filtering),
            // OnEffectiveViewportChanged doesn't trigger a measure (needsMeasure=false because
            // the smaller viewport is within the old extended viewport). The _extendedViewport
            // comparison baseline is NOT updated. When the viewport later grows back,
            // OnEffectiveViewportChanged compares against the stale large _extendedViewport,
            // concludes "no significant change", and skips the measure. This prevents item
            // realization when the only measure trigger is OnEffectiveViewportChanged.
            //
            // The fix uses a separate _lastKnownExtendedViewport that is always updated,
            // so the comparison correctly detects viewport growth after a shrink.
            //
            // Key: ScrollContentPresenter passes infinite height for vertical scroll, so
            // the panel's MeasureOverride is NOT called from the layout cascade when only
            // the root size changes. OnEffectiveViewportChanged is the sole measure trigger.
            using var app = App();

            var items = Enumerable.Range(0, 20).Select(x => $"Item {x}");
            var (target, scroll, itemsControl) =
               CreateUnrootedTarget<ItemsControl, VirtualizingStackPanelCountingMeasureArrange>(
                  items: items, bufferFactor: 0);
            var root = CreateRoot(itemsControl, new Size(100, 100));

            root.LayoutManager.ExecuteInitialLayoutPass();

            // Initial state: viewport 0-100, 10 items visible, _extendedViewport = (0,0,100,100)
            AssertRealizedItems(target, itemsControl, 0, 10);

            // Shrink viewport (simulates popup shrinking when items are filtered).
            // Panel MeasureOverride is NOT called (ScrollContentPresenter passes infinite height).
            // OnEffectiveViewportChanged fires with small viewport but needsMeasure=false
            // because the small viewport is within the old _extendedViewport.
            root.ClientSize = new Size(100, 10);
            root.InvalidateMeasure();
            Layout(target);

            // Reset counters after shrink
            target.ResetMeasureArrangeCounters();

            // Grow viewport back (simulates popup growing when filter is removed).
            // Panel MeasureOverride is NOT called from layout cascade (same infinite constraint).
            // OnEffectiveViewportChanged is the ONLY path to trigger a remeasure.
            root.ClientSize = new Size(100, 100);
            root.InvalidateMeasure();
            Layout(target);

            // Without fix: OnEffectiveViewportChanged compares new viewport (0-100) against
            // stale _extendedViewport (0-100, never updated during shrink). Sees no change.
            // needsMeasure=false. No remeasure triggered. Measure count = 0.
            //
            // With fix: compares against _lastKnownExtendedViewport (0-10, updated during
            // shrink). Detects that viewport grew past it (100 > 10). needsMeasure=true.
            // InvalidateMeasure called. Measure count >= 1.
            Assert.True(target.Measured >= 1,
               "Panel should be re-measured when viewport grows back after a previous shrink. " +
               "OnEffectiveViewportChanged must detect viewport growth by comparing against " +
               "the last known extended viewport, not the stale _extendedViewport.");
        }

        [Theory]
        [InlineData(0d, 10, "4,9")]
        [InlineData(0.5d, 20, "4,9,14,19")]
        public void NthChild_Selector_Works(double bufferFactor, int count, string indexesRaw)
        {
            using var app = App();

            var style = new Style(x => x.OfType<ContentPresenter>().NthChild(5, 0))
            {
                Setters = { new Setter(ListBoxItem.BackgroundProperty, Brushes.Red) },
            };

            var (target, _, _) = CreateTarget(styles: new[] { style }, bufferFactor: bufferFactor);
            var realized = target.GetRealizedContainers()!.Cast<ContentPresenter>().ToList();

            Assert.Equal(count, realized.Count);

            for (var i = 0; i < count; ++i)
            {
                var container = realized[i];
                var index = target.IndexFromContainer(container);
                var redIndexes = indexesRaw.Split(",").Select(Int32.Parse).ToArray();
                var expectedBackground = redIndexes.Contains(i) ? Brushes.Red : null;

                Assert.Equal(i, index);
                Assert.Equal(expectedBackground, container.Background);
            }
        }

        // https://github.com/AvaloniaUI/Avalonia/issues/12838
        [Theory]
        [InlineData(0d, 10, "4,9")]
        [InlineData(0.5d, 20, "4,9,14,19")]
        public void NthChild_Selector_Works_For_ItemTemplate_Children(double bufferFactor, int count, string indexesRaw)
        {
            using var app = App();

            var style = new Style(x => x.OfType<ContentPresenter>().NthChild(5, 0).Child().OfType<Canvas>())
            {
                Setters = { new Setter(Panel.BackgroundProperty, Brushes.Red) },
            };

            var (target, _, _) = CreateTarget(styles: new[] { style }, bufferFactor: bufferFactor);
            var realized = target.GetRealizedContainers()!.Cast<ContentPresenter>().ToList();

            Assert.Equal(count, realized.Count);

            for (var i = 0; i < count; ++i)
            {
                var container = realized[i];
                var index = target.IndexFromContainer(container);
                var redIndexes = indexesRaw.Split(",").Select(Int32.Parse).ToArray();
                var expectedBackground = redIndexes.Contains(i) ? Brushes.Red : null;

                Assert.Equal(i, index);
                Assert.Equal(expectedBackground, ((Canvas)container.Child!).Background);
            }
        }

        [Theory]
        [InlineData(0d, 10, "0,5")]
        [InlineData(0.5d, 20, "0,5,10,15")]
        public void NthLastChild_Selector_Works(double bufferFactor, int count, string indexesRaw)
        {
            using var app = App();

            var style = new Style(x => x.OfType<ContentPresenter>().NthLastChild(5, 0))
            {
                Setters = { new Setter(ListBoxItem.BackgroundProperty, Brushes.Red) },
            };

            var (target, _, _) = CreateTarget(styles: new[] { style }, bufferFactor: bufferFactor);
            var realized = target.GetRealizedContainers()!.Cast<ContentPresenter>().ToList();

            Assert.Equal(count, realized.Count);

            for (var i = 0; i < count; ++i)
            {
                var container = realized[i];
                var index = target.IndexFromContainer(container);
                var redIndexes = indexesRaw.Split(",").Select(Int32.Parse).ToArray();
                var expectedBackground = redIndexes.Contains(i) ? Brushes.Red : null;

                Assert.Equal(i, index);
                Assert.Equal(expectedBackground, container.Background);
            }
        }

        // https://github.com/AvaloniaUI/Avalonia/issues/12838
        [Theory]
        [InlineData(0d, 10, "0,5")]
        [InlineData(0.5d, 20, "0,5,10,15")]
        public void NthLastChild_Selector_Works_For_ItemTemplate_Children(double bufferFactor, int count, string indexesRaw)
        {
            using var app = App();

            var style = new Style(x => x.OfType<ContentPresenter>().NthLastChild(5, 0).Child().OfType<Canvas>())
            {
                Setters = { new Setter(Panel.BackgroundProperty, Brushes.Red) },
            };

            var (target, _, _) = CreateTarget(styles: new[] { style }, bufferFactor: bufferFactor);
            var realized = target.GetRealizedContainers()!.Cast<ContentPresenter>().ToList();

            Assert.Equal(count, realized.Count);

            for (var i = 0; i < count; ++i)
            {
                var container = realized[i];
                var index = target.IndexFromContainer(container);
                var redIndexes = indexesRaw.Split(",").Select(Int32.Parse).ToArray();
                var expectedBackground = redIndexes.Contains(i) ? Brushes.Red : null;

                Assert.Equal(i, index);
                Assert.Equal(expectedBackground, ((Canvas)container.Child!).Background);
            }
        }

        [Theory]
        [InlineData(0d, 10)]
        [InlineData(0.5d, 15)]
        public void ContainerPrepared_Is_Raised_When_Scrolling(double bufferFactor, int expectedRaised)
        {
            using var app = App();
            var (target, scroll, itemsControl) = CreateTarget(bufferFactor: bufferFactor);
            var raised = 0;

            itemsControl.ContainerPrepared += (s, e) => ++raised;

            scroll.Offset = new Vector(0, 200);
            Layout(target);

            Assert.Equal(expectedRaised, raised);
        }

        [Theory]
        [InlineData(0d, 10)]
        [InlineData(0.5d, 15)]
        public void ContainerClearing_Is_Raised_When_Scrolling(double bufferFactor, int expectedRaised)
        {
            using var app = App();
            var (target, scroll, itemsControl) = CreateTarget(bufferFactor: bufferFactor);
            var raised = 0;

            itemsControl.ContainerClearing += (s, e) => ++raised;

            scroll.Offset = new Vector(0, 200);
            Layout(target);

            Assert.Equal(expectedRaised, raised);
        }

        [Theory]
        [InlineData(Orientation.Vertical, 0d, false)]
        [InlineData(Orientation.Vertical, 0.5d, false)]
        [InlineData(Orientation.Horizontal, 0d, false)]
        [InlineData(Orientation.Horizontal, 0.5d, false)]
        [InlineData(Orientation.Vertical, 0d, true)]
        [InlineData(Orientation.Vertical, 0.5d, true)]
        [InlineData(Orientation.Horizontal, 0d, true)]
        [InlineData(Orientation.Horizontal, 0.5d, true)]
        public void Sequential_Scrolling_Only_Builds_Templates_For_Entering_Rows(
            Orientation orientation, double bufferFactor, bool supportsRecycling)
        {
            using var app = App();
            var horizontal = orientation == Orientation.Horizontal;
            var builtItems = new List<object?>();
            var template = new FuncDataTemplate<object>((item, _) =>
            {
                builtItems.Add(item);
                return new Canvas { Width = horizontal ? 10 : 100, Height = horizontal ? 100 : 10 };
            }, supportsRecycling);
            var (target, scroll, itemsControl) = CreateTarget(itemTemplate: template,
                orientation: orientation, bufferFactor: bufferFactor);
            scroll.Offset = horizontal ? new Vector(500, 0) : new Vector(0, 500);
            Layout(target);
            var prepared = 0;
            var cleared = 0;
            itemsControl.ContainerPrepared += (_, _) => ++prepared;
            itemsControl.ContainerClearing += (_, _) => ++cleared;

            for (var offset = 510; offset <= 650; offset += 10)
                ScrollTo(offset);
            Assert.True(target.FirstRealizedIndex > 50);
            for (var offset = 640; offset >= 350; offset -= 10)
                ScrollTo(offset);
            Assert.True(target.FirstRealizedIndex < 50);

            void ScrollTo(int offset)
            {
                prepared = cleared = 0;
                builtItems.Clear();
                var first = target.FirstRealizedIndex;
                var last = target.LastRealizedIndex;
                scroll.Offset = horizontal ? new Vector(offset, 0) : new Vector(0, offset);
                Layout(target);

                var newFirst = target.FirstRealizedIndex;
                var newLast = target.LastRealizedIndex;
                Assert.Equal(Math.Max(0, first - newFirst) + Math.Max(0, newLast - last), prepared);
                Assert.Equal(Math.Max(0, newFirst - first) + Math.Max(0, last - newLast), cleared);
                Assert.All(builtItems.Where(item => item is not null), item =>
                {
                    var index = itemsControl.Items.IndexOf(item);
                    Assert.InRange(index, newFirst, newLast);
                    Assert.False(index >= first && index <= last);
                });
            }
        }

        [Theory]
        [InlineData(Orientation.Vertical)]
        [InlineData(Orientation.Horizontal)]
        public void Local_Resize_Measures_Duplicate_Prefix_Sample_Once(Orientation orientation)
        {
            using var app = App();
            var horizontal = orientation == Orientation.Horizontal;
            var items = Enumerable.Range(0, 100).Select(i => new ItemWithHeight(i, 50)).ToArray();
            var builds = 0;
            var template = new FuncDataTemplate<ItemWithHeight>((item, _) =>
            {
                if (item == items[0])
                    ++builds;
                return new Canvas
                {
                    Width = horizontal ? double.NaN : 100,
                    Height = horizontal ? 100 : double.NaN,
                    [!(horizontal ? Layoutable.WidthProperty : Layoutable.HeightProperty)] = new Binding("Height"),
                };
            });
            var (target, scroll, itemsControl) = CreateTarget(items: items, itemTemplate: template, orientation: orientation);
            scroll.Offset = horizontal ? new Vector(50, 0) : new Vector(0, 50);
            Layout(target);
            Assert.Equal(1, target.FirstRealizedIndex);
            var anchor = target.ContainerFromIndex(1)!;
            var prepared = 0;
            var cleared = 0;
            itemsControl.ContainerPrepared += (_, _) => ++prepared;
            itemsControl.ContainerClearing += (_, _) => ++cleared;

            builds = 0;
            items[1].Height = 60;
            Layout(target);

            Assert.Equal(1, builds);
            Assert.Equal(0, prepared);
            Assert.Equal(0, cleared);
            Assert.Same(anchor, target.ContainerFromIndex(1));
            Assert.Equal(50, horizontal ? anchor.Bounds.Left : anchor.Bounds.Top);
        }

        [Theory]
        [InlineData(Orientation.Vertical)]
        [InlineData(Orientation.Horizontal)]
        public void Backward_Scroll_With_Constraint_Change_Skips_Offscreen_Predecessor(Orientation orientation)
        {
            using var app = App();
            var horizontal = orientation == Orientation.Horizontal;
            var items = Enumerable.Range(0, 100).Select(i => new ItemWithHeight(i, 50)).ToArray();
            var builds = 0;
            var template = new FuncDataTemplate<ItemWithHeight>((item, _) =>
            {
                if (item == items[1])
                    ++builds;
                return new Canvas { Width = horizontal ? 50 : 100, Height = horizontal ? 100 : 50 };
            });
            var (target, scroll, itemsControl) = CreateUnrootedTarget<ItemsControl>(
                items: items, itemTemplate: template, orientation: orientation);
            var root = CreateRoot(itemsControl);
            root.LayoutManager.ExecuteInitialLayoutPass();
            scroll.Offset = horizontal ? new Vector(150, 0) : new Vector(0, 150);
            Layout(target);
            Assert.Equal(3, target.FirstRealizedIndex);
            builds = 0;
            var prepared = 0;
            itemsControl.ContainerPrepared += (_, e) => { if (e.Index == 1) ++prepared; };

            scroll.Offset = horizontal ? new Vector(100, 0) : new Vector(0, 100);
            root.ClientSize = horizontal ? new Size(100, 80) : new Size(80, 100);
            root.InvalidateMeasure();
            Layout(target);

            Assert.Equal(2, target.FirstRealizedIndex);
            Assert.Equal(0, builds);
            Assert.Equal(0, prepared);
        }

        [Theory]
        [InlineData(0d, 9)]
        [InlineData(0.5d, 19)]
        public void ContainerIndexChanged_Is_Raised_On_Insert(double bufferFactor, int expectedRaised)
        {
            using var app = App();
            var (target, scroll, itemsControl) = CreateTarget(bufferFactor: bufferFactor);
            var items = (IList)itemsControl.ItemsSource!;
            var raised = 0;
            var index = 1;

            itemsControl.ContainerIndexChanged += (s, e) =>
            {
                ++raised;
                Assert.Equal(index, e.OldIndex);
                Assert.Equal(++index, e.NewIndex);
            };

            items.Insert(index, "new");

            Assert.Equal(expectedRaised, raised);
        }

        [Theory]
        [InlineData(0d, 10, 20)]
        [InlineData(0.5d, 20, 15)]
        public void ContainerIndexChanged_Is_Raised_When_Item_Inserted_Before_Realized_Elements(double bufferFactor, int expectedRaised, int index)
        {
            using var app = App();
            var (target, scroll, itemsControl) = CreateTarget(bufferFactor: bufferFactor);
            var items = (IList)itemsControl.ItemsSource!;
            var raised = 0;

            itemsControl.ContainerIndexChanged += (s, e) =>
            {
                ++raised;
                Assert.Equal(index, e.OldIndex);
                Assert.Equal(++index, e.NewIndex);
            };

            scroll.Offset = new Vector(0, 200);
            Layout(target);

            items.Insert(10, "new");

            Assert.Equal(expectedRaised, raised);
        }

        [Theory]
        [InlineData(0d, 8)]
        [InlineData(0.5d, 18)]
        public void ContainerIndexChanged_Is_Raised_On_Remove(double bufferFactor, int expectedRaised)
        {
            using var app = App();
            var (target, scroll, itemsControl) = CreateTarget(bufferFactor: bufferFactor);
            var items = (IList)itemsControl.ItemsSource!;
            var raised = 0;
            var index = 1;

            itemsControl.ContainerIndexChanged += (s, e) =>
            {
                ++raised;
                Assert.Equal(index + 1, e.OldIndex);
                Assert.Equal(index++, e.NewIndex);
            };

            items.RemoveAt(index);

            Assert.Equal(expectedRaised, raised);
        }

        [Theory]
        [InlineData(0d, 10, 20)]
        [InlineData(0.5d, 20, 15)]
        public void ContainerIndexChanged_Is_Raised_When_Item_Removed_Before_Realized_Elements(double bufferFactor, int expectedRaised, int index)
        {
            using var app = App();
            var (target, scroll, itemsControl) = CreateTarget(bufferFactor: bufferFactor);
            var items = (IList)itemsControl.ItemsSource!;
            var raised = 0;

            itemsControl.ContainerIndexChanged += (s, e) =>
            {
                Assert.Equal(index, e.OldIndex);
                Assert.Equal(index - 1, e.NewIndex);
                ++index;
                ++raised;
            };

            scroll.Offset = new Vector(0, 200);
            Layout(target);

            items.RemoveAt(10);

            Assert.Equal(expectedRaised, raised);
        }

        [Theory]
        [InlineData(0d)]
        [InlineData(0.5d)]
        public void Fires_Correct_Container_Lifecycle_Events_On_Replace(double bufferFactor)
        {
            using var app = App();
            var (target, scroll, itemsControl) = CreateTarget(bufferFactor: bufferFactor);
            var items = (IList)itemsControl.ItemsSource!;
            var events = new List<string>();

            itemsControl.ContainerPrepared += (s, e) => events.Add($"Prepared #{e.Container.GetHashCode()} = {e.Index}");
            itemsControl.ContainerClearing += (s, e) => events.Add($"Clearing #{e.Container.GetHashCode()}");
            itemsControl.ContainerIndexChanged += (s, e) => events.Add($"IndexChanged #{e.Container.GetHashCode()} {e.OldIndex} -> {e.NewIndex}");

            var toReplace = target.GetRealizedElements().ElementAt(2)!;
            items[2] = "New Item";

            Assert.Equal(
                new[] { $"Clearing #{toReplace.GetHashCode()}" },
                events);
            events.Clear();

            itemsControl.UpdateLayout();

            Assert.Equal(
                new[] { $"Prepared #{toReplace.GetHashCode()} = 2" },
                events);
            events.Clear();
        }

        [Theory]
        [InlineData(0d)]
        [InlineData(0.5d)]
        public void Scrolling_Down_With_Larger_Element_Does_Not_Cause_Jump_And_Arrives_At_End(double bufferFactor)
        {
            using var app = App();

            var items = Enumerable.Range(0, 1000).Select(x => new ItemWithHeight(x)).ToList();
            items[20].Height = 200;

            var (target, scroll, itemsControl) = CreateTarget(items: items, itemTemplate: CanvasWithHeightTemplate, bufferFactor: bufferFactor);

            var index = target.FirstRealizedIndex;

            // Scroll down to the larger element.
            while (target.LastRealizedIndex < items.Count - 1)
            {
                scroll.LineDown();
                Layout(target);

                Assert.True(
                    target.FirstRealizedIndex >= index,
                    $"{target.FirstRealizedIndex} is not greater or equal to {index}");

                if (scroll.Offset.Y + scroll.Viewport.Height == scroll.Extent.Height)
                    Assert.Equal(items.Count - 1, target.LastRealizedIndex);

                index = target.FirstRealizedIndex;
            }
        }

        [Theory]
        [InlineData(0d)]
        [InlineData(0.5d)]
        public void Scrolling_Up_To_Larger_Element_Does_Not_Cause_Jump(double bufferFactor)
        {
            using var app = App();

            var items = Enumerable.Range(0, 100).Select(x => new ItemWithHeight(x)).ToList();
            items[20].Height = 200;

            var (target, scroll, itemsControl) = CreateTarget(items: items, itemTemplate: CanvasWithHeightTemplate, bufferFactor: bufferFactor);

            // Scroll past the larger element.
            scroll.Offset = new Vector(0, 600);
            Layout(target);

            // Precondition checks
            Assert.True(target.FirstRealizedIndex > 20);

            var index = target.FirstRealizedIndex;

            // Scroll up to the top.
            while (scroll.Offset.Y > 0)
            {
                scroll.LineUp();
                Layout(target);

                Assert.True(target.FirstRealizedIndex <= index, $"{target.FirstRealizedIndex} is not less than {index}");
                index = target.FirstRealizedIndex;
            }
        }

        [Theory]
        [InlineData(0d)]
        [InlineData(0.5d)]
        public void Scrolling_Up_To_Smaller_Element_Does_Not_Cause_Jump(double bufferFactor)
        {
            using var app = App();

            var items = Enumerable.Range(0, 100).Select(x => new ItemWithHeight(x, 30)).ToList();
            items[20].Height = 25;

            var (target, scroll, itemsControl) = CreateTarget(items: items, 
                itemTemplate: CanvasWithHeightTemplate, 
                bufferFactor: bufferFactor);

            var additionalItemsCount = bufferFactor == 0d
                ? 1
                // buffer factor of 0.5 and 7 visible items => will be rounded up to 4
                // => when we scroll up and are near the _extended_ viewport,
                // 4 additional items will be inserted above the current viewport
                : Math.Round(target.Children.Count * target.CacheLength, MidpointRounding.AwayFromZero);

            // Scroll past the larger element.
            scroll.Offset = new Vector(0, 25 * items[0].Height);
            Layout(target);

            // Precondition checks
            Assert.True(target.FirstRealizedIndex > 20);

            var index = target.FirstRealizedIndex;

            // Scroll up to the top.
            while (scroll.Offset.Y > 0)
            {
                scroll.Offset = scroll.Offset - new Vector(0, 5);
                Layout(target);

                Assert.True(
                    target.FirstRealizedIndex <= index,
                    $"{target.FirstRealizedIndex} is not less than {index}");
                Assert.True(
                    index - target.FirstRealizedIndex <= additionalItemsCount,
                    $"FirstIndex changed from {index} to {target.FirstRealizedIndex}");

                index = target.FirstRealizedIndex;
            }
        }

        [Theory]
        [InlineData(0d)]
        [InlineData(0.5d)]
        public void Does_Not_Throw_When_Estimating_Viewport_With_Ancestor_Margin(double bufferFactor)
        {
            // Issue #11272
            using var app = App();
            var (_, _, itemsControl) = CreateUnrootedTarget<ItemsControl>(bufferFactor: bufferFactor);
            var container = new Decorator { Margin = new Thickness(100) };
            var root = new TestRoot(true, container);

            root.LayoutManager.ExecuteInitialLayoutPass();

            container.Child = itemsControl;

            root.LayoutManager.ExecuteLayoutPass();
        }

        [Theory]
        [InlineData(0d, 20)]
        [InlineData(0.5d, 200)]
        public void Supports_Null_Recycle_Key_When_Scrolling(double bufferFactor, int offset)
        {
            using var app = App();
            var (_, scroll, itemsControl) = CreateUnrootedTarget<NonRecyclingItemsControl>(bufferFactor: bufferFactor);
            var root = CreateRoot(itemsControl);

            root.LayoutManager.ExecuteInitialLayoutPass();

            var firstItem = itemsControl.ContainerFromIndex(0)!;
            scroll.Offset = new(0, offset);

            Layout(itemsControl);

            Assert.Null(firstItem.Parent);
            Assert.Null(firstItem.VisualParent);
            Assert.DoesNotContain(firstItem, itemsControl.ItemsPanelRoot!.Children);
        }

        [Theory]
        [InlineData(0d)]
        [InlineData(0.5d)]
        public void Supports_Null_Recycle_Key_When_Clearing_Items(double bufferFactor)
        {
            using var app = App();
            var (_, _, itemsControl) = CreateUnrootedTarget<NonRecyclingItemsControl>(bufferFactor: bufferFactor);
            var root = CreateRoot(itemsControl);

            root.LayoutManager.ExecuteInitialLayoutPass();

            var firstItem = itemsControl.ContainerFromIndex(0)!;
            itemsControl.ItemsSource = null;

            Layout(itemsControl);

            Assert.Null(firstItem.Parent);
            Assert.Null(firstItem.VisualParent);
            Assert.Empty(itemsControl.ItemsPanelRoot!.Children);
        }

        [Theory]
        [InlineData(0d)]
        [InlineData(0.5d)]
        public void ScrollIntoView_On_Effectively_Invisible_Panel_Does_Not_Create_Ghost_Elements(double bufferFactor)
        {
            var items = new[] { "foo", "bar", "baz" };
            var (target, _, itemsControl) = CreateUnrootedTarget<ItemsControl>(items: items, bufferFactor: bufferFactor);
            var container = new Decorator { Margin = new Thickness(100), Child = itemsControl };
            var root = new TestRoot(true, container);

            root.LayoutManager.ExecuteInitialLayoutPass();

            // Clear the items and do a layout to recycle all elements.
            itemsControl.ItemsSource = null;
            root.LayoutManager.ExecuteLayoutPass();

            // Should have no realized elements and no unrealized elements.
            Assert.Equal(0, target.GetRealizedElements().Count);
            Assert.Equal(0, target.Children.Count);

            // Make the panel effectively invisible and set items.
            container.IsVisible = false;
            itemsControl.ItemsSource = items;

            // Try to scroll into view while effectively invisible.
            target.ScrollIntoView(0);

            // Make the panel visible and layout.
            container.IsVisible = true;
            root.LayoutManager.ExecuteLayoutPass();

            // Should have 3 realized elements and no unrealized elements.
            Assert.Equal(3, target.GetRealizedElements().Count);
            Assert.Equal(3, target.Children.Count);
        }

        // https://github.com/AvaloniaUI/Avalonia/issues/10968
        [Theory]
        [InlineData(0d)]
        [InlineData(0.5d)]
        public void Does_Not_Realize_Items_If_Self_Outside_Viewport(double bufferFactor)
        {
            using var app = App();
            var (panel, _, itemsControl) = CreateUnrootedTarget<ItemsControl>(bufferFactor: bufferFactor);
            itemsControl.Margin = new Thickness(0.0, 200.0, 0.0, 0.0);

            var scrollContentPresenter = new ScrollContentPresenter
            {
                Width = 100,
                Height = 100,
                Content = itemsControl
            };

            var root = CreateRoot(scrollContentPresenter);
            root.LayoutManager.ExecuteInitialLayoutPass();
            Assert.Equal(1, panel.VisualChildren.Count);

            scrollContentPresenter.Content = null;
            root.LayoutManager.ExecuteLayoutPass();

            scrollContentPresenter.Content = itemsControl;
            root.LayoutManager.ExecuteLayoutPass();

            Assert.Equal(1, panel.VisualChildren.Count);
        }

        [Theory]
        [InlineData(0d, 0, 8, 1,9)]
        [InlineData(0.5d, 0, 17, 0, 17)]
        public void Alternating_Backgrounds_Should_Be_Correct_After_Scrolling(double bufferFactor, 
            int firstIndex1, 
            int lastIndex1,
            int firstIndex2,
            int lastIndex2)
        {
            // Issue #12381.
            static void AssertColors(VirtualizingStackPanel target)
            {
                var containers = target.GetRealizedContainers()!
                    .Cast<ListBoxItem>()
                    .ToList();

                for (var i = target.FirstRealizedIndex; i <= target.LastRealizedIndex; i++)
                {
                    var container = Assert.IsType<ListBoxItem>(target.ContainerFromIndex(i));
                    var expectedBackground = i % 2 == 0 ? Colors.Green : Colors.Red;
                    var brush = Assert.IsAssignableFrom<ISolidColorBrush>(container.Background);

                    Assert.Equal(expectedBackground, brush.Color);
                }
            }

            using var app = App();
            var styles = new[]
            {
                new Style(x => x.OfType<ListBoxItem>())
                {
                    Setters = { new Setter(ListBoxItem.BackgroundProperty, Brushes.White) },
                },
                new Style(x => x.OfType<ListBoxItem>().NthChild(2, 1))
                {
                    Setters = { new Setter(ListBoxItem.BackgroundProperty, Brushes.Green) },
                },
                new Style(x => x.OfType<ListBoxItem>().NthChild(2, 0))
                {
                    Setters = { new Setter(ListBoxItem.BackgroundProperty, Brushes.Red) },
                },
            };
            var (target, scroll, itemsControl) = CreateUnrootedTarget<ListBox>(bufferFactor: bufferFactor);

            // We need to display an odd number of items to reproduce the issue.
            var root = CreateRoot(itemsControl, clientSize: new(100, 90), styles: styles);
            root.LayoutManager.ExecuteInitialLayoutPass();

            var containers = target.GetRealizedContainers()!
                .Cast<ListBoxItem>()
                .ToList();

            Assert.Equal(firstIndex1, target.FirstRealizedIndex);
            Assert.Equal(lastIndex1, target.LastRealizedIndex);
            AssertColors(target);

            scroll.Offset = new Vector(0, 10);
            target.UpdateLayout();

            Assert.Equal(firstIndex2, target.FirstRealizedIndex);
            Assert.Equal(lastIndex2, target.LastRealizedIndex);
            AssertColors(target);
        }

        [Theory]
        [InlineData(0d, 20)]
        [InlineData(0.5d, 15)]
        public void Inserting_And_Removing_Before_Viewport_Preserves_Offset_And_Overlapping_Containers(
            double bufferFactor, int firstIndex)
        {
            // Issue #12744
            using var app = App();
            var (target, scroll, itemsControl) = CreateTarget(bufferFactor: bufferFactor);
            var items = (IList)itemsControl.ItemsSource!;

            // Scroll down 20 items.
            scroll.Offset = new Vector(0, 200);
            target.UpdateLayout();
            Assert.Equal(firstIndex, target.FirstRealizedIndex);

            var first = target.ContainerFromIndex(firstIndex);
            var prepared = 0;
            var cleared = 0;
            itemsControl.ContainerPrepared += (_, _) => ++prepared;
            itemsControl.ContainerClearing += (_, _) => ++cleared;

            // Insert an item at the beginning.
            items.Insert(0, "New Item");
            target.UpdateLayout();

            // The first realized index should still be 20 as the scroll should be unchanged.
            Assert.Equal(firstIndex, target.FirstRealizedIndex);
            Assert.Equal(new(0, 200), scroll.Offset);
            Assert.Same(first, target.ContainerFromIndex(firstIndex + 1));
            Assert.Equal(1, prepared);
            Assert.Equal(1, cleared);

            // Undoing the insertion should not move the viewport up by one row.
            items.RemoveAt(0);
            target.UpdateLayout();
            Assert.Equal(firstIndex, target.FirstRealizedIndex);
            Assert.Equal(new Vector(0, 200), scroll.Offset);
            Assert.Same(first, target.ContainerFromIndex(firstIndex));
            Assert.Equal(2, prepared);
            Assert.Equal(2, cleared);
        }

        [Theory]
        [InlineData(24, false)]
        [InlineData(49, false)]
        [InlineData(49, true)]
        public void Returning_To_A_Distant_Viewport_Refreshes_Offscreen_Sizes(int changedRow, bool replace)
        {
            using var app = App();
            var items = new ObservableCollection<ItemWithHeight>(
                Enumerable.Range(0, 200).Select(i => new ItemWithHeight(i, 10)));
            var builds = 0;
            var template = new FuncDataTemplate<ItemWithHeight>((item, _) =>
            {
                if (item is not null)
                    ++builds;
                return new Canvas { Width = 100, [!Layoutable.HeightProperty] = new Binding("Height") };
            });
            var (panel, scroll, _) = CreateTarget(items: items, itemTemplate: template);
            ScrollTo(50);
            ScrollTo(150);
            if (replace)
                items[changedRow] = new ItemWithHeight(changedRow, 30);
            else
                items[changedRow].Height = 30;
            Layout(panel);
            builds = 0;
            ScrollTo(50);
            // Ten rows in the viewport plus at most four offscreen size samples.
            Assert.InRange(builds, 10, 14);
            var anchor = panel.ContainerFromIndex(50)!;
            items[50].Height = 20;
            Layout(panel);
            Assert.Same(anchor, panel.ContainerFromIndex(50));
            Assert.Equal(500, anchor.Bounds.Top);
            Assert.Equal(500, scroll.Offset.Y);

            void ScrollTo(int index)
            {
                scroll.Offset = new Vector(0, index * 10);
                Layout(panel);
                Assert.Equal(index, panel.FirstRealizedIndex);
            }
        }

        [Theory]
        [InlineData(Orientation.Vertical)]
        [InlineData(Orientation.Horizontal)]
        public void Initially_Collapsed_Rows_Do_Not_Prevent_Viewport_Realization(Orientation orientation)
        {
            using var app = App();
            var items = Enumerable.Range(0, 100).Select(i => new Canvas
            {
                IsVisible = i >= 3, Width = 10, Height = 10,
            }).ToArray();
            var (panel, scroll, _) = CreateTarget(items: items, orientation: orientation);

            Assert.Same(panel, items[3].VisualParent);
            Assert.Equal(new Point(0, 0), items[3].Bounds.Position);
            Assert.InRange(panel.Children.Count, 4, 13);

            scroll.Offset = orientation == Orientation.Horizontal ? new Vector(500, 0) : new Vector(0, 500);
            Layout(panel);
            Assert.True(panel.FirstRealizedIndex > 3);
        }

        [Theory]
        [InlineData(0d)]
        [InlineData(0.5d)]
        public void Can_Bind_Item_IsVisible(double bufferFactor)
        {
            using var app = App();
            var style = CreateIsVisibleBindingStyle();
            var items = Enumerable.Range(0, 100).Select(x => new ItemWithIsVisible(x)).ToList();
            var (target, scroll, itemsControl) = CreateTarget(items: items, styles: new[] { style }, bufferFactor: bufferFactor);
            var container = target.ContainerFromIndex(2)!;

            Assert.True(container.IsVisible);
            Assert.Equal(20, container.Bounds.Top);

            items[2].IsVisible = false;
            Layout(target);

            Assert.False(container.IsVisible);

            // Next container should be in correct position.
            Assert.Equal(20, target.ContainerFromIndex(3)!.Bounds.Top);
        }

        [Theory]
        [InlineData(0d)]
        [InlineData(0.5d)]
        public void IsVisible_Binding_Persists_After_Scrolling(double bufferFactor)
        {
            using var app = App();
            var style = CreateIsVisibleBindingStyle();
            var items = Enumerable.Range(0, 100).Select(x => new ItemWithIsVisible(x)).ToList();
            var (target, scroll, itemsControl) = CreateTarget(items: items, styles: new[] { style }, bufferFactor: bufferFactor);
            var container = target.ContainerFromIndex(2)!;

            Assert.True(container.IsVisible);
            Assert.Equal(20, container.Bounds.Top);

            items[2].IsVisible = false;
            scroll.Offset = new Vector(0, 200);
            Layout(target);

            scroll.Offset = new Vector(0, 0);
            Layout(target);

            container = target.ContainerFromIndex(2)!;
            Assert.False(container.IsVisible);
        }

        [Theory]
        [InlineData(0d)]
        [InlineData(0.5d)]
        public void Can_Hide_Alternating_Items_While_Scrolled_Then_Scroll_Back(double bufferFactor)
        {
            using var app = App();
            var items = Enumerable.Range(0, 100).Select(x => new ItemWithIsVisible(x)).ToArray();
            var (target, scroll, _) = CreateTarget(items: items,
                styles: new[] { CreateIsVisibleBindingStyle() }, bufferFactor: bufferFactor);

            scroll.Offset = new Vector(0, 500);
            Layout(target);

            for (var i = 1; i < items.Length; i += 2)
                items[i].IsVisible = false;
            Layout(target);

            // Scroll upwards in steps so recycling and origin estimation are exercised
            // before reaching the panel origin, which would mask a stale prefix.
            for (var offset = 300; offset >= 0; offset -= 100)
            {
                scroll.Offset = new Vector(0, offset);
                Layout(target);

                var visible = target.GetRealizedContainers()!.Where(x => x.IsVisible).ToArray();
                Assert.NotEmpty(visible);
                for (var i = 0; i < visible.Length; ++i)
                {
                    var container = visible[i];
                    var index = target.IndexFromContainer(container);
                    Assert.Equal(0, index % 2);
                    if (i > 0)
                        Assert.Equal(visible[i - 1].Bounds.Bottom, container.Bounds.Top);
                    if (offset == 0)
                        Assert.Equal(index / 2 * 10, container.Bounds.Top);
                }
                Assert.True(visible[0].Bounds.Top <= scroll.Offset.Y);
                Assert.True(visible[^1].Bounds.Bottom >= scroll.Offset.Y + scroll.Viewport.Height);
                // The extent is estimated from a range with an uneven number of hidden rows.
                Assert.InRange(scroll.Extent.Height, 450, 550);
            }
        }

        [Theory]
        [InlineData(Orientation.Vertical, false)]
        [InlineData(Orientation.Horizontal, false)]
        [InlineData(Orientation.Vertical, true)]
        [InlineData(Orientation.Horizontal, true)]
        public void All_Containers_Can_Be_Hidden_While_Scrolled_Then_Shown(
            Orientation orientation, bool changeConstraint)
        {
            using var app = App();
            var horizontal = orientation == Orientation.Horizontal;
            var items = Enumerable.Range(0, 1000).Select(i => new ItemWithIsVisible(i)).ToArray();
            var template = new FuncDataTemplate<ItemWithIsVisible>((_, _) => new Canvas
            {
                Width = horizontal ? 50 : 100,
                Height = horizontal ? 100 : 50,
            });
            var (target, scroll, itemsControl) = CreateUnrootedTarget<ItemsControl>(
                items: items, itemTemplate: template, orientation: orientation);
            var root = CreateRoot(itemsControl, styles: new[] { CreateIsVisibleBindingStyle() });
            root.LayoutManager.ExecuteInitialLayoutPass();
            scroll.Offset = horizontal ? new Vector(25000, 0) : new Vector(0, 25000);
            Layout(target);

            foreach (var item in items)
                item.IsVisible = false;
            if (changeConstraint)
            {
                root.ClientSize = horizontal ? new Size(100, 50) : new Size(50, 100);
                root.InvalidateMeasure();
            }
            Layout(target);

            Assert.Equal(0, horizontal ? scroll.Extent.Width : scroll.Extent.Height);
            Assert.Equal(default(Vector), scroll.Offset);
            Assert.All(target.GetRealizedContainers()!, c => Assert.False(c.IsVisible));

            foreach (var item in items)
                item.IsVisible = true;
            Layout(target);
            Assert.Equal(50000, horizontal ? scroll.Extent.Width : scroll.Extent.Height);
            Assert.Equal(0, target.FirstRealizedIndex);
            Assert.True(target.ContainerFromIndex(0)!.IsVisible);
        }

        [Theory]
        [InlineData(Orientation.Vertical, false, null)]
        [InlineData(Orientation.Horizontal, false, null)]
        [InlineData(Orientation.Vertical, true, null)]
        [InlineData(Orientation.Horizontal, true, null)]
        [InlineData(Orientation.Vertical, false, NotifyCollectionChangedAction.Add)]
        [InlineData(Orientation.Horizontal, true, NotifyCollectionChangedAction.Add)]
        [InlineData(Orientation.Vertical, true, NotifyCollectionChangedAction.Replace)]
        [InlineData(Orientation.Horizontal, false, NotifyCollectionChangedAction.Replace)]
        public void Showing_A_Previously_Hidden_Collection_Only_Measures_The_Viewport(
            Orientation orientation, bool ownContainers, NotifyCollectionChangedAction? change)
        {
            using var app = App();
            var horizontal = orientation == Orientation.Horizontal;
            var models = Enumerable.Range(0, 1000)
                .Select(i => new ItemWithIsVisible(i)).ToList();
            var controls = new List<MeasureCountingControl>();
            MeasureCountingControl CreateControl(ItemWithIsVisible model)
            {
                var control = new MeasureCountingControl
                {
                    DataContext = model,
                    Width = horizontal ? 50 : 100,
                    Height = horizontal ? 100 : 50,
                };
                if (ownContainers)
                    control.Bind(Visual.IsVisibleProperty, new Binding("IsVisible"));
                controls.Add(control);
                return control;
            }
            object CreateItem(ItemWithIsVisible model) => ownContainers ? CreateControl(model) : model;
            var items = new ObservableCollection<object>(models.Select(CreateItem));
            var template = new FuncDataTemplate<ItemWithIsVisible>((model, _) => model is null ? null : CreateControl(model));
            var (target, scroll, _) = CreateTarget(items: items, itemTemplate: template,
                orientation: orientation, styles: new[] { CreateIsVisibleBindingStyle() });
            var measureSize = horizontal ? new Size(double.PositiveInfinity, 100) :
                new Size(100, double.PositiveInfinity);

            var offset = horizontal ? new Vector(25000, 0) : new Vector(0, 25000);
            var sizeProperty = horizontal ? Layoutable.WidthProperty : Layoutable.HeightProperty;

            for (var cycle = 0; cycle < 2; ++cycle)
            {
                scroll.Offset = offset;
                Layout(target);
                foreach (var model in models)
                    model.IsVisible = false;
                // Show again before the ScrollViewer processes the empty extent and
                // reduces the fully hidden realized range to the viewport.
                target.Measure(measureSize);
                Assert.Equal(0, target.FirstRealizedIndex);
                Assert.Equal(items.Count - 1, target.LastRealizedIndex);
                if (change is not null)
                {
                    var model = new ItemWithIsVisible(1000 + cycle) { IsVisible = false };
                    if (change == NotifyCollectionChangedAction.Add)
                    {
                        models.Insert(10, model);
                        items.Insert(10, CreateItem(model));
                    }
                    else
                    {
                        models[10] = model;
                        items[10] = CreateItem(model);
                    }
                }

                foreach (var control in controls)
                    control.MeasureCount = 0;
                var previousCount = controls.Count;
                foreach (var model in models)
                    model.IsVisible = true;
                Layout(target);

                Assert.InRange(controls.Sum(c => c.MeasureCount), 1, 8);
                Assert.InRange(controls.Count - previousCount, 0, 8);
                Assert.Equal(items.Count * 50, horizontal ? scroll.Extent.Width : scroll.Extent.Height);
                Assert.Equal(offset, scroll.Offset);
                Assert.Equal(500, target.FirstRealizedIndex);
                Assert.InRange(target.LastRealizedIndex, 501, 503);

                // A skipped prefix row must not look like a subsequent bulk resize.
                var first = target.ContainerFromIndex(500)!;
                var position = first.Bounds.Position;
                first.SetValue(sizeProperty, 40);
                Layout(target);
                Assert.Equal(500, target.FirstRealizedIndex);
                Assert.Same(first, target.ContainerFromIndex(500));
                Assert.Equal(position, first.Bounds.Position);
                Assert.Equal(offset, scroll.Offset);
                if (ownContainers)
                    first.SetValue(sizeProperty, 50);
                else
                    first.ClearValue(sizeProperty);
                Layout(target);
            }
        }

        [Theory]
        [InlineData(Orientation.Vertical, "local")]
        [InlineData(Orientation.Horizontal, "local")]
        [InlineData(Orientation.Vertical, "binding")]
        [InlineData(Orientation.Horizontal, "binding")]
        [InlineData(Orientation.Vertical, "style")]
        [InlineData(Orientation.Horizontal, "style")]
        public void Own_Container_Visibility_Is_Preserved_When_Realized_And_Recycled(
            Orientation orientation, string source)
        {
            using var app = App();
            var horizontal = orientation == Orientation.Horizontal;
            var models = Enumerable.Range(0, 100).Select(i => new ItemWithIsVisible(i)
            {
                IsVisible = i % 2 == 0,
            }).ToArray();
            var items = models.Select(model => new Canvas
            {
                DataContext = model,
                Width = horizontal ? 50 : 100,
                Height = horizontal ? 100 : 50,
            }).ToArray();
            for (var i = 0; i < items.Length; ++i)
            {
                if (source == "local")
                    items[i].IsVisible = models[i].IsVisible;
                else if (source == "binding")
                    items[i].Bind(Visual.IsVisibleProperty, new Binding("IsVisible"));
            }
            var style = new Style(x => x.OfType<Canvas>())
            {
                Setters = { new Setter(Visual.IsVisibleProperty, new Binding("IsVisible")) },
            };
            var (target, scroll, itemsControl) = CreateTarget(items: items, itemTemplate: null, orientation: orientation,
                styles: source == "style" ? new[] { style } : null);
            var preparedAgain = false;
            itemsControl.ContainerPrepared += (_, e) => preparedAgain |= ReferenceEquals(e.Container, items[0]);

            foreach (var offset in new[] { 0, 500, 1000, 0 })
            {
                scroll.Offset = horizontal ? new Vector(offset, 0) : new Vector(0, offset);
                Layout(target);
                foreach (var container in target.GetRealizedContainers()!)
                {
                    var index = target.IndexFromContainer(container);
                    Assert.Equal(models[index].IsVisible, container.IsVisible);
                    Assert.Same(target, container.GetVisualParent());
                }
            }

            // A value written while a container is virtualized must survive re-realization.
            scroll.Offset = horizontal ? new Vector(1000, 0) : new Vector(0, 1000);
            Layout(target);
            models[0].IsVisible = false;
            if (source == "local")
                items[0].IsVisible = false;
            scroll.Offset = default;
            Layout(target);
            Assert.False(items[0].IsVisible);
            models[0].IsVisible = true;
            if (source == "local")
                items[0].IsVisible = true;
            Layout(target);
            Assert.True(items[0].IsVisible);
            Assert.False(preparedAgain);
        }

        [Theory]
        [InlineData("remove")]
        [InlineData("replace")]
        [InlineData("reset")]
        [InlineData("panel")]
        public void Removing_A_Recycled_Own_Container_Restores_Its_Application_Visibility(string change)
        {
            using var app = App();
            var original = new Canvas { Width = 100, Height = 50 };
            var items = new ObservableCollection<Control>(Enumerable.Range(0, 100)
                .Select(i => i == 0 ? original : new Canvas { Width = 100, Height = 50 }));
            var (target, scroll, itemsControl) = CreateTarget(items: items, itemTemplate: null);
            scroll.Offset = new Vector(0, 1000);
            Layout(target);
            Assert.Null(original.GetVisualParent());

            switch (change)
            {
                case "remove": items.RemoveAt(0); break;
                case "replace": items[0] = new Canvas { Width = 100, Height = 50 }; break;
                case "reset": items.Clear(); break;
                case "panel":
                    itemsControl.ItemsPanel = new FuncTemplate<Panel?>(() => new StackPanel());
                    break;
            }
            Layout(itemsControl);
            Assert.True(original.IsVisible);
            if (change != "panel")
            {
                Assert.Null(original.GetVisualParent());
                Assert.Null(original.Parent);
                items.Insert(0, original);
                scroll.Offset = default;
                Layout(target);
                Assert.Same(original, target.ContainerFromIndex(0));
                Assert.Same(target, original.GetVisualParent());
            }
        }

        [Theory]
        [InlineData(0d)]
        [InlineData(0.5d)]
        public void Recycling_A_Hidden_Control_Shows_It(double bufferFactor)
        {
            using var app = App();
            var style = CreateIsVisibleBindingStyle();
            var itemsList = Enumerable.Range(0, 3).Select(x => new ItemWithIsVisible(x)).ToList();
            var items = new ObservableCollection<ItemWithIsVisible>(itemsList);
            var (target, scroll, itemsControl) = CreateTarget(items: items, styles: new[] { style }, bufferFactor: bufferFactor);
            var container = target.ContainerFromIndex(2)!;

            Assert.True(container.IsVisible);
            Assert.Equal(20, container.Bounds.Top);

            items[2].IsVisible = false;
            Layout(target);

            Assert.False(container.IsVisible);

            items.RemoveAt(2);
            items.Add(new ItemWithIsVisible(3));
            Layout(target);

            Assert.True(container.IsVisible);
        }

        [Theory]
        [InlineData(0d)]
        [InlineData(0.5d)]
        public void ScrollIntoView_With_TargetRect_Outside_Viewport_Should_Scroll_To_Item(double bufferFactor)
        {
            using var app = App();
            var items = Enumerable.Range(0, 101).Select(x => new ItemWithHeight(x, x * 100 + 1));
            var itemTemplate = new FuncDataTemplate<ItemWithHeight>((x, _) =>
                new Border
                {
                    Height = 10,
                    [!Layoutable.WidthProperty] = new Binding("Height"),
                });
            var (target, scroll, itemsControl) = CreateTarget(
                items: items,
                itemTemplate: itemTemplate,
                styles: new[]
                {
                    new Style(x => x.OfType<ScrollViewer>())
                    {
                        Setters =
                        {
                            new Setter(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Visible),
                        }
                    }
                },
                bufferFactor: bufferFactor);
            itemsControl.ContainerPrepared += (_, ev) =>
            {
                ev.Container.AddHandler(Control.RequestBringIntoViewEvent, (_, e) =>
                {
                    var dataContext = (ItemWithHeight)e.TargetObject!.DataContext!;
                    e.TargetRect = new Rect(dataContext.Height - 50, 0, 50, 10);
                });
            };

            target.ScrollIntoView(100);

            Assert.Equal(9901, scroll.Offset.X);
        }

        [Theory]
        [InlineData(0d, 10, 10)]
        [InlineData(0.5d, 5, 15)]
        public void ScrollIntoView_Correctly_Scrolls_Down_To_A_Page_Of_Smaller_Items(double bufferFactor, int firstIndex, int count)
        {
            using var app = App();

            // First 10 items have height of 20, next 10 have height of 10.
            var items = Enumerable.Range(0, 20).Select(x => new ItemWithHeight(x, ((29 - x) / 10) * 10));
            var (target, scroll, itemsControl) = CreateTarget(items: items, itemTemplate: CanvasWithHeightTemplate, bufferFactor: bufferFactor);

            // Scroll the last item into view.
            target.ScrollIntoView(19);

            // At the time of the scroll, the average item height is 20, so the requested item
            // should be placed at 380 (19 * 20) which therefore results in an extent of 390 to
            // accommodate the item height of 10. This is obviously not a perfect answer, but
            // it's the best we can do without knowing the actual item heights.
            var container = Assert.IsType<ContentPresenter>(target.ContainerFromIndex(19));
            Assert.Equal(new Rect(0, 380, 100, 10), container.Bounds);
            Assert.Equal(new Size(100, 100), scroll.Viewport);
            Assert.Equal(new Size(100, 390), scroll.Extent);
            Assert.Equal(new Vector(0, 290), scroll.Offset);

            // Items 10-19 should be visible.
            AssertRealizedItems(target, itemsControl, firstIndex, count);
        }

        [Theory]
        [InlineData(0d, 15, 5, 190, 210, 110)]
        [InlineData(0.5d, 10, 10, 253, 273, 173)]
        public void ScrollIntoView_Correctly_Scrolls_Down_To_A_Page_Of_Larger_Items(double bufferFactor, int firstIndex, int count, int y, int extentHeight, int offset)
        {
            using var app = App();

            // First 10 items have height of 10, next 10 have height of 20.
            var items = Enumerable.Range(0, 20).Select(x => new ItemWithHeight(x, ((x / 10) + 1) * 10));
            var (target, scroll, itemsControl) = CreateTarget(items: items, itemTemplate: CanvasWithHeightTemplate, bufferFactor: bufferFactor);

            // Scroll the last item into view.
            target.ScrollIntoView(19);

            // At the time of the scroll, the average item height is 10, so the requested item
            // should be placed at 190 (19 * 10) which therefore results in an extent of 210 to
            // accommodate the item height of 20. This is obviously not a perfect answer, but
            // it's the best we can do without knowing the actual item heights.
            var container = Assert.IsType<ContentPresenter>(target.ContainerFromIndex(19));
            Assert.Equal(new Rect(0, y, 100, 20), container.Bounds);
            Assert.Equal(new Size(100, 100), scroll.Viewport);
            Assert.Equal(new Size(100, extentHeight), scroll.Extent);
            Assert.Equal(new Vector(0, offset), scroll.Offset);

            // Items 15-19 should be visible.
            AssertRealizedItems(target, itemsControl, firstIndex, count);
        }

        [Theory]
        [InlineData(0d, 10,10)]
        [InlineData(0.5d, 5, 15)]
        public void ScrollIntoView_Correctly_Scrolls_Right_To_A_Page_Of_Smaller_Items(double bufferFactor, int firstIndex, int count)
        {
            using var app = App();

            // First 10 items have width of 20, next 10 have width of 10.
            var items = Enumerable.Range(0, 20).Select(x => new ItemWithWidth(x, ((29 - x) / 10) * 10));
            var (target, scroll, itemsControl) = CreateTarget(items: items,
                itemTemplate: CanvasWithWidthTemplate,
                orientation: Orientation.Horizontal,
                bufferFactor: bufferFactor);

            // Scroll the last item into view.
            target.ScrollIntoView(19);

            // At the time of the scroll, the average item width is 20, so the requested item
            // should be placed at 380 (19 * 20) which therefore results in an extent of 390 to
            // accommodate the item width of 10. This is obviously not a perfect answer, but
            // it's the best we can do without knowing the actual item widths.
            var container = Assert.IsType<ContentPresenter>(target.ContainerFromIndex(19));
            Assert.Equal(new Rect(380, 0, 10, 100), container.Bounds);
            Assert.Equal(new Size(100, 100), scroll.Viewport);
            Assert.Equal(new Size(390, 100), scroll.Extent);
            Assert.Equal(new Vector(290, 0), scroll.Offset);

            // Items 10-19 should be visible.
            AssertRealizedItems(target, itemsControl, firstIndex, count);
        }

        [Theory]
        [InlineData(0d, 15, 5, 190, 210, 110)]
        [InlineData(0.5d, 10, 10, 253, 273, 173)]
        public void ScrollIntoView_Correctly_Scrolls_Right_To_A_Page_Of_Larger_Items(double bufferFactor, int firstIndex, int count, int x, int extentWidth, int offset)
        {
            using var app = App();

            // First 10 items have width of 10, next 10 have width of 20.
            var items = Enumerable.Range(0, 20).Select(x => new ItemWithWidth(x, ((x / 10) + 1) * 10));
            var (target, scroll, itemsControl) = CreateTarget(items: items,
                itemTemplate: CanvasWithWidthTemplate,
                orientation: Orientation.Horizontal,
                bufferFactor: bufferFactor);

            // Scroll the last item into view.
            target.ScrollIntoView(19);

            // At the time of the scroll, the average item width is 10, so the requested item
            // should be placed at 190 (19 * 10) which therefore results in an extent of 210 to
            // accommodate the item width of 20. This is obviously not a perfect answer, but
            // it's the best we can do without knowing the actual item widths.
            var container = Assert.IsType<ContentPresenter>(target.ContainerFromIndex(19));
            Assert.Equal(new Rect(x, 0, 20, 100), container.Bounds);
            Assert.Equal(new Size(100, 100), scroll.Viewport);
            Assert.Equal(new Size(extentWidth, 100), scroll.Extent);
            Assert.Equal(new Vector(offset, 0), scroll.Offset);

            // Items 15-19 should be visible.
            AssertRealizedItems(target, itemsControl, firstIndex, count);
        }

        [Theory]
        [InlineData(0d, 4, 5, 8, 11)]
        [InlineData(0.5d, 3, 6, 6, 13)]
        public void Extent_And_Offset_Should_Be_Updated_When_Containers_Resize(double bufferFactor,
            int firstIndex1, int lastIndex1,
            int firstIndex2, int lastIndex2)
        {
            using var app = App();

            // All containers start off with a height of 50 (2 containers fit in viewport).
            var items = Enumerable.Range(0, 20).Select(x => new ItemWithHeight(x, 50)).ToList();
            var (target, scroll, itemsControl) = CreateTarget(items: items, itemTemplate: CanvasWithHeightTemplate, bufferFactor: bufferFactor);

            // Scroll to index 5 (containers 4 and 5 should be visible).
            target.ScrollIntoView(5);
            Assert.Equal(firstIndex1, target.FirstRealizedIndex);
            Assert.Equal(lastIndex1, target.LastRealizedIndex);

            // The extent should be 1000 (20 * 50) and the offset should be 200 (4 * 50).
            var container = Assert.IsType<ContentPresenter>(target.ContainerFromIndex(5));
            Assert.Equal(new Rect(0, 250, 100, 50), container.Bounds);
            Assert.Equal(new Size(100, 100), scroll.Viewport);
            Assert.Equal(new Size(100, 1000), scroll.Extent);
            Assert.Equal(new Vector(0, 200), scroll.Offset);

            // Update the height of all items to 25 and run a layout pass.
            foreach (var item in items)
                item.Height = 25;
            target.UpdateLayout();

            // The extent should be updated to reflect the new heights. The offset should be
            // unchanged but the first visible index should be updated to 8 (200 / 25).
            Assert.Equal(new Size(100, 100), scroll.Viewport);
            Assert.Equal(new Size(100, 500), scroll.Extent);
            Assert.Equal(new Vector(0, 200), scroll.Offset);
            Assert.Equal(firstIndex2, target.FirstRealizedIndex);
            Assert.Equal(lastIndex2, target.LastRealizedIndex);
        }

        [Theory]
        [InlineData(25d)]
        [InlineData(40d)]
        public void Collection_Wide_Resize_With_Heterogeneous_Row_Sizes_Updates_Extent(double newHeight)
        {
            using var app = App();

            // Include an unchanged trailing row in the realized range when newHeight is 40.
            var items = Enumerable.Range(0, 100)
                .Select(x => new ItemWithHeight(x, x % 2 == 0 ? 60 : 40))
                .ToList();
            var (target, scroll, itemsControl) = CreateTarget(
                items: items, itemTemplate: CanvasWithHeightTemplate);

            // Capture the initial extent (alternating 60/40 heights across 100 items).
            var initialExtent = scroll.Extent.Height;
            Assert.True(initialExtent > 0, "Initial extent should be positive");

            // Scroll to a position where multiple rows with different sizes are realized.
            scroll.Offset = new Vector(0, 1000);
            Layout(target);

            foreach (var item in items)
                item.Height = newHeight;
            target.UpdateLayout();

            Assert.Equal(100 * newHeight, scroll.Extent.Height);
        }

        [Theory]
        [InlineData(Orientation.Vertical, false)]
        [InlineData(Orientation.Horizontal, false)]
        [InlineData(Orientation.Vertical, true)]
        [InlineData(Orientation.Horizontal, true)]
        public void Collection_Wide_Resize_With_One_Realized_Item_Updates_Extent(Orientation orientation, bool appendItem)
        {
            using var app = App();
            var horizontal = orientation == Orientation.Horizontal;
            var items = new ObservableCollection<ItemWithHeight>(Enumerable.Range(0, 100)
                .Select(i => new ItemWithHeight(i, 500)));
            var template = new FuncDataTemplate<ItemWithHeight>((_, _) => new Canvas
            {
                Width = horizontal ? double.NaN : 100,
                Height = horizontal ? 100 : double.NaN,
                [!(horizontal ? Layoutable.WidthProperty : Layoutable.HeightProperty)] = new Binding("Height"),
            });
            var (target, scroll, _) = CreateTarget(items: items, itemTemplate: template, orientation: orientation);
            scroll.Offset = horizontal ? new Vector(25000, 0) : new Vector(0, 25000);
            Layout(target);
            Assert.Equal(50, target.FirstRealizedIndex);
            Assert.Equal(50, target.LastRealizedIndex);

            if (appendItem)
            {
                items.Add(new ItemWithHeight(100, 500));
                Layout(target);
            }

            foreach (var item in items)
                item.Height = 25;
            Layout(target);

            Assert.Equal(items.Count * 25, horizontal ? scroll.Extent.Width : scroll.Extent.Height);
            Assert.Equal(items.Count * 25 - 100, horizontal ? scroll.Offset.X : scroll.Offset.Y);
            Assert.Equal(items.Count - 4, target.FirstRealizedIndex);
            Assert.Equal(items.Count - 1, target.LastRealizedIndex);
        }

        [Theory]
        [InlineData(Orientation.Vertical, "remove")]
        [InlineData(Orientation.Horizontal, "remove")]
        [InlineData(Orientation.Vertical, "move")]
        [InlineData(Orientation.Horizontal, "move")]
        [InlineData(Orientation.Vertical, "reset")]
        [InlineData(Orientation.Horizontal, "reset")]
        public void Collection_Edit_Followed_By_Local_And_Bulk_Resize_Updates_Prefix_Baselines(
            Orientation orientation, string change)
        {
            using var app = App();
            var horizontal = orientation == Orientation.Horizontal;
            var items = new ObservableCollection<ItemWithHeight>(Enumerable.Range(0, 100)
                .Select(i => new ItemWithHeight(i, 500)));
            var template = new FuncDataTemplate<ItemWithHeight>((_, _) => new Canvas
            {
                Width = horizontal ? double.NaN : 100,
                Height = horizontal ? 100 : double.NaN,
                [!(horizontal ? Layoutable.WidthProperty : Layoutable.HeightProperty)] = new Binding("Height"),
            });
            var (target, scroll, itemsControl) = CreateTarget(items: items, itemTemplate: template, orientation: orientation);
            scroll.Offset = horizontal ? new Vector(25000, 0) : new Vector(0, 25000);
            Layout(target);

            switch (change)
            {
                case "remove":
                    items.RemoveAt(0);
                    items.RemoveAt(0);
                    break;
                case "move":
                    items.Move(0, 20);
                    break;
                case "reset":
                    itemsControl.ItemsSource = items.ToArray();
                    break;
            }
            Layout(target);
            var index = target.FirstRealizedIndex;
            var container = target.ContainerFromIndex(index)!;
            var before = container.Bounds.Position;
            var offsetBefore = scroll.Offset;

            items[index].Height = 400;
            Layout(target);
            Assert.Same(container, target.ContainerFromIndex(index));
            Assert.Equal(before, container.Bounds.Position);
            Assert.Equal(offsetBefore, scroll.Offset);

            foreach (var item in items)
                item.Height = 25;
            Layout(target);
            Assert.Equal(items.Count * 25, horizontal ? scroll.Extent.Width : scroll.Extent.Height);
            Assert.Equal(items.Count * 25 - 100, horizontal ? scroll.Offset.X : scroll.Offset.Y);
            Assert.Equal(items.Count - 4, target.FirstRealizedIndex);
            Assert.Equal(items.Count - 1, target.LastRealizedIndex);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Collection_Wide_Resize_Can_Remain_Heterogeneous(bool resizeWidthFirst)
        {
            using var app = App();
            var items = Enumerable.Range(0, 100).Select(i => new ItemWithHeight(i, i % 2 == 0 ? 60 : 40)).ToArray();
            var (target, scroll, list) = CreateUnrootedTarget<ItemsControl>(
                items: items, itemTemplate: CanvasWithHeightTemplate);
            var root = CreateRoot(list);
            root.LayoutManager.ExecuteInitialLayoutPass();
            scroll.Offset = new Vector(0, 1000);
            Layout(target);
            if (resizeWidthFirst)
            {
                root.ClientSize = new Size(75, 100);
                root.InvalidateMeasure();
                Layout(target);
            }
            Assert.Equal(20, target.FirstRealizedIndex);

            foreach (var item in items)
                item.Height *= 2;
            Layout(target);

            // The new extent is still estimated from the visible rows. The old prefix
            // must no longer pin item 20 at offset 1000 after all preceding rows doubled.
            Assert.InRange(target.FirstRealizedIndex, 8, 12);
            Assert.True(scroll.Extent.Height > 5000);
        }

        [Theory]
        [InlineData(Orientation.Vertical)]
        [InlineData(Orientation.Horizontal)]
        public void Insertion_And_Bulk_Resize_In_Same_Pass_Refresh_Prefix_Baselines(Orientation orientation)
        {
            using var app = App();
            var horizontal = orientation == Orientation.Horizontal;
            var sizeProperty = horizontal ? Layoutable.WidthProperty : Layoutable.HeightProperty;
            var items = new ObservableCollection<Canvas>(Enumerable.Range(0, 100)
                .Select(_ => new Canvas { Width = 50, Height = 50 }));
            var (target, scroll, _) = CreateTarget(items: items, itemTemplate: null, orientation: orientation);
            scroll.Offset = horizontal ? new Vector(1000, 0) : new Vector(0, 1000);
            Layout(target);
            Assert.Equal(20, target.FirstRealizedIndex);

            items.Insert(10, new Canvas { Width = 50, Height = 50 });
            foreach (var item in items)
                item.SetValue(sizeProperty, 40);
            Layout(target);

            Assert.Equal(25, target.FirstRealizedIndex);
            var index = target.FirstRealizedIndex;
            var first = items[index];
            var position = first.Bounds.Position;
            var offset = scroll.Offset;
            first.SetValue(sizeProperty, 30);
            Layout(target);

            Assert.Equal(index, target.FirstRealizedIndex);
            Assert.Equal(position, first.Bounds.Position);
            Assert.Equal(offset, scroll.Offset);
        }

        [Fact]
        public void Shrinking_Data_Rows_With_Fixed_Headers_And_Predecessor_Updates_Origin()
        {
            using var app = App();
            var items = Enumerable.Range(0, 100).Select(i => new ItemWithHeight(i, 500)).ToArray();
            var (panel, scroll, _) = CreateTarget(items: items, itemTemplate: CanvasWithHeightTemplate);
            scroll.Offset = new Vector(0, 25000);
            Layout(panel);
            Assert.Equal(50, panel.FirstRealizedIndex);

            for (var i = 2; i < items.Length; ++i)
            {
                if (i != 49)
                    items[i].Height = 25;
            }
            Layout(panel);

            Assert.InRange(scroll.Extent.Height, 2500, items.Sum(item => item.Height));
            Assert.Equal(99, panel.LastRealizedIndex);
            Assert.Equal(scroll.Extent.Height - scroll.Viewport.Height, scroll.Offset.Y);
        }

        [Theory]
        [InlineData("replace", true)]
        [InlineData("replace-both", true)]
        [InlineData("insert", true)]
        [InlineData("replace", false)]
        [InlineData("replace-both", false)]
        [InlineData("insert", false)]
        [InlineData("remove", false)]
        [InlineData("move", false)]
        public void Prefix_Change_Followed_By_Collection_Wide_Shrink_Updates_Extent(string change, bool layoutAfterChange)
        {
            using var app = App();
            var items = new ObservableCollection<ItemWithHeight>(Enumerable.Range(0, 100)
                .Select(i => new ItemWithHeight(i, 500)));
            var (target, scroll, _) = CreateTarget(items: items, itemTemplate: CanvasWithHeightTemplate);
            scroll.Offset = new Vector(0, 25000);
            Layout(target);
            Assert.Equal(50, target.FirstRealizedIndex);
            Assert.Equal(50, target.LastRealizedIndex);

            if (change == "insert")
                items.Insert(0, new ItemWithHeight(100, 500));
            else if (change == "move")
                items.Move(0, 1);
            else if (change == "remove")
                items.RemoveAt(0);
            else
            {
                items[0] = new ItemWithHeight(100, 500);
                if (change == "replace-both")
                    items[1] = new ItemWithHeight(101, 500);
            }
            if (layoutAfterChange)
                Layout(target);

            foreach (var item in items)
                item.Height = 25;
            Layout(target);

            Assert.Equal(items.Count * 25, scroll.Extent.Height);
            Assert.Equal(items.Count * 25 - 100, scroll.Offset.Y);
            Assert.Equal(items.Count - 4, target.FirstRealizedIndex);
            Assert.Equal(items.Count - 1, target.LastRealizedIndex);
        }

        [Theory]
        [InlineData(Orientation.Vertical)]
        [InlineData(Orientation.Horizontal)]
        public void Collection_Wide_Shrink_With_One_Realized_Item_Updates_Origin(Orientation orientation)
        {
            using var app = App();
            var horizontal = orientation == Orientation.Horizontal;
            var items = Enumerable.Range(0, 100).Select(_ => new Canvas
            {
                Width = horizontal ? 500 : 100,
                Height = horizontal ? 100 : 500,
            }).ToArray();
            var (target, scroll, _) = CreateTarget(items: items, itemTemplate: null, orientation: orientation);
            scroll.Offset = horizontal ? new Vector(25000, 0) : new Vector(0, 25000);
            Layout(target);
            Assert.Equal(50, target.FirstRealizedIndex);
            Assert.Equal(50, target.LastRealizedIndex);

            foreach (var item in items)
            {
                if (horizontal)
                    item.Width = 250;
                else
                    item.Height = 250;
            }
            Layout(target);

            Assert.Equal(25000, horizontal ? scroll.Extent.Width : scroll.Extent.Height);
            Assert.Equal(24900, horizontal ? scroll.Offset.X : scroll.Offset.Y);
            Assert.Equal(99, target.FirstRealizedIndex);
            Assert.Equal(99, target.LastRealizedIndex);
        }

        [Fact]
        public void Width_Change_With_Fixed_Headers_Preserves_Wrapping_Row_Anchor()
        {
            using var app = App();
            var items = Enumerable.Range(0, 100).Select(i => new ItemWithHeight(i, 50)).ToArray();
            var template = new FuncDataTemplate<ItemWithHeight>((item, _) => item == items[0] || item == items[1] ?
                new Canvas { Width = 100, Height = 50 } : new WrappingControl());
            var (target, scroll, itemsControl) = CreateUnrootedTarget<ItemsControl>(items: items, itemTemplate: template);
            var root = CreateRoot(itemsControl);
            root.LayoutManager.ExecuteInitialLayoutPass();
            scroll.Offset = new Vector(0, 1000);
            Layout(target);
            Assert.Equal(20, target.FirstRealizedIndex);
            var anchor = target.ContainerFromIndex(20)!;

            root.ClientSize = new Size(50, 100);
            root.InvalidateMeasure();
            Layout(target);

            Assert.Equal(20, target.FirstRealizedIndex);
            Assert.Same(anchor, target.ContainerFromIndex(20));
            Assert.Equal(0, anchor.Bounds.Top - scroll.Offset.Y);
            Assert.True(scroll.Extent.Height > 5000);
        }

        [Theory]
        [InlineData(Orientation.Vertical)]
        [InlineData(Orientation.Horizontal)]
        public void Cross_Axis_Resize_With_Fixed_Prefix_Preserves_Origin(Orientation orientation)
        {
            using var app = App();
            var horizontal = orientation == Orientation.Horizontal;
            var items = Enumerable.Range(0, 100).Select(i => new ItemWithHeight(i, 50)).ToArray();
            var template = new FuncDataTemplate<ItemWithHeight>((item, _) =>
                new ConstraintResizingControl(orientation, Array.IndexOf(items, item) >= 20));
            var (target, scroll, itemsControl) = CreateUnrootedTarget<ItemsControl>(
                items: items, itemTemplate: template, orientation: orientation);
            var root = CreateRoot(itemsControl);
            root.LayoutManager.ExecuteInitialLayoutPass();
            scroll.Offset = horizontal ? new Vector(1000, 0) : new Vector(0, 1000);
            Layout(target);
            Assert.Equal(20, target.FirstRealizedIndex);
            var anchor = target.ContainerFromIndex(20)!;

            root.ClientSize = horizontal ? new Size(100, 50) : new Size(50, 100);
            root.InvalidateMeasure();
            Layout(target);

            Assert.Equal(20, target.FirstRealizedIndex);
            Assert.Same(anchor, target.ContainerFromIndex(20));
            Assert.Equal(1000, horizontal ? anchor.Bounds.Left : anchor.Bounds.Top);
            Assert.Equal(100, horizontal ? anchor.DesiredSize.Width : anchor.DesiredSize.Height);
            Assert.Equal(1000, horizontal ? scroll.Offset.X : scroll.Offset.Y);

            // The refreshed prefix baseline must also preserve the anchor on a later local edit.
            if (horizontal)
                anchor.Width = 110;
            else
                anchor.Height = 110;
            Layout(target);
            Assert.Same(anchor, target.ContainerFromIndex(20));
            Assert.Equal(1000, horizontal ? anchor.Bounds.Left : anchor.Bounds.Top);
            Assert.Equal(1000, horizontal ? scroll.Offset.X : scroll.Offset.Y);
        }

        [Theory]
        [InlineData(Orientation.Vertical, 0d, 1000d)]
        [InlineData(Orientation.Vertical, 0.5d, 1000d)]
        [InlineData(Orientation.Horizontal, 0d, 1000d)]
        [InlineData(Orientation.Horizontal, 0.5d, 1000d)]
        [InlineData(Orientation.Vertical, 0d, 75d)]
        [InlineData(Orientation.Vertical, 0.5d, 75d)]
        [InlineData(Orientation.Horizontal, 0d, 75d)]
        [InlineData(Orientation.Horizontal, 0.5d, 75d)]
        [InlineData(Orientation.Vertical, 0d, 4900d)]
        [InlineData(Orientation.Vertical, 0.5d, 4900d)]
        [InlineData(Orientation.Horizontal, 0d, 4900d)]
        [InlineData(Orientation.Horizontal, 0.5d, 4900d)]
        public void Repeated_Cross_Axis_Resizing_Preserves_Provider_Anchor(
            Orientation orientation, double bufferFactor, double offset)
        {
            using var app = App();
            var horizontal = orientation == Orientation.Horizontal;
            foreach (var pattern in new[] { "all", "fixed-prefix", "fixed-samples" })
            {
                var items = Enumerable.Range(0, 100).Select(i => new ItemWithHeight(i, 50)).ToArray();
                var template = new FuncDataTemplate<ItemWithHeight>((item, _) =>
                {
                    var index = Array.IndexOf(items, item);
                    var resizes = pattern == "all" || (pattern == "fixed-prefix" ? index >= 20 : index >= 2 && index != 19);
                    return new ConstraintResizingControl(orientation, resizes);
                });
                var (target, scroll, itemsControl) = CreateUnrootedTarget<ItemsControl>(
                    items: items, itemTemplate: template, orientation: orientation, bufferFactor: bufferFactor);
                var root = CreateRoot(itemsControl);
                root.LayoutManager.ExecuteInitialLayoutPass();
                scroll.Offset = horizontal ? new Vector(offset, 0) : new Vector(0, offset);
                Layout(target);
                var provider = (IScrollAnchorProvider)scroll.GetVisualDescendants().OfType<ScrollContentPresenter>().Single();

                foreach (var crossSize in new[] { 50d, 100d, 1d, 100d })
                {
                    var anchor = provider.CurrentAnchor!;
                    Assert.NotNull(anchor);
                    var index = target.IndexFromContainer(anchor);
                    var before = horizontal ? anchor.Bounds.Left - scroll.Offset.X : anchor.Bounds.Top - scroll.Offset.Y;
                    root.ClientSize = horizontal ? new Size(100, crossSize) : new Size(crossSize, 100);
                    root.InvalidateMeasure();
                    Layout(target);

                    Assert.True(ReferenceEquals(anchor, target.ContainerFromIndex(index)),
                        $"{pattern}, cross size {crossSize}: anchor {index} left the realized range.");
                    var after = horizontal ? anchor.Bounds.Left - scroll.Offset.X : anchor.Bounds.Top - scroll.Offset.Y;
                    Assert.True(Math.Abs(before - after) < 0.001,
                        $"{pattern}, cross size {crossSize}: anchor {index} moved from {before} to {after}.");
                    var first = target.ContainerFromIndex(target.FirstRealizedIndex)!;
                    Assert.True((horizontal ? first.Bounds.Left : first.Bounds.Top) >= 0);
                    Assert.True(double.IsFinite(scroll.Offset.X) && double.IsFinite(scroll.Offset.Y));
                    var containers = target.GetRealizedContainers()!.ToArray();
                    for (var i = 1; i < containers.Length; ++i)
                        Assert.Equal(horizontal ? containers[i - 1].Bounds.Right : containers[i - 1].Bounds.Bottom,
                            horizontal ? containers[i].Bounds.Left : containers[i].Bounds.Top);
                }

                scroll.Offset = default;
                Layout(target);
                Assert.Equal(0, target.FirstRealizedIndex);
                var firstItem = target.ContainerFromIndex(0)!;
                Assert.Equal(0, horizontal ? firstItem.Bounds.Left : firstItem.Bounds.Top);
                Assert.Same(target, firstItem.GetVisualParent());
            }
        }

        [Theory]
        [InlineData(Orientation.Vertical, false, 0d)]
        [InlineData(Orientation.Horizontal, false, 0d)]
        [InlineData(Orientation.Vertical, true, 0d)]
        [InlineData(Orientation.Horizontal, true, 0d)]
        [InlineData(Orientation.Vertical, true, 0.5d)]
        [InlineData(Orientation.Horizontal, true, 0.5d)]
        public void Cross_Axis_Resize_Deep_In_List_Only_Builds_Realized_Rows(
            Orientation orientation, bool reflow, double bufferFactor)
        {
            using var app = App();
            var horizontal = orientation == Orientation.Horizontal;
            var items = Enumerable.Range(0, 10000).Select(i => new ItemWithHeight(i, 50)).ToArray();
            var builds = 0;
            var template = new FuncDataTemplate<ItemWithHeight>((item, _) =>
            {
                if (item is not null)
                    ++builds;
                return new ConstraintResizingControl(orientation, reflow);
            });
            var (target, scroll, itemsControl) = CreateUnrootedTarget<ItemsControl>(
                items: items, itemTemplate: template, orientation: orientation, bufferFactor: bufferFactor);
            var root = CreateRoot(itemsControl);
            root.LayoutManager.ExecuteInitialLayoutPass();
            scroll.Offset = horizontal ? new Vector(250000, 0) : new Vector(0, 250000);
            Layout(target);
            var anchor = target.ContainerFromIndex(5000)!;
            var prepared = 0;
            itemsControl.ContainerPrepared += (_, _) => ++prepared;

            foreach (var crossSize in new[] { 50d, 1d, 100d })
            {
                prepared = builds = 0;
                root.ClientSize = horizontal ? new Size(100, crossSize) : new Size(crossSize, 100);
                root.InvalidateMeasure();
                Layout(target);

                Assert.Same(anchor, target.ContainerFromIndex(5000));
                Assert.Equal(0, horizontal ? anchor.Bounds.Left - scroll.Offset.X : anchor.Bounds.Top - scroll.Offset.Y);
                Assert.InRange(prepared, 0, 4);
                Assert.Equal(prepared, builds);
            }
        }

        [Theory]
        [InlineData(Orientation.Vertical)]
        [InlineData(Orientation.Horizontal)]
        public void Cross_Axis_Resize_With_Insertion_Inside_Realized_Range_Preserves_Anchor(Orientation orientation)
        {
            using var app = App();
            var horizontal = orientation == Orientation.Horizontal;
            var items = new ObservableCollection<ItemWithHeight>(Enumerable.Range(0, 100)
                .Select(i => new ItemWithHeight(i, 50)));
            var template = new FuncDataTemplate<ItemWithHeight>((_, _) => new ConstraintResizingControl(orientation, true));
            var (target, scroll, itemsControl) = CreateUnrootedTarget<ItemsControl>(
                items: items, itemTemplate: template, orientation: orientation, bufferFactor: 0.5);
            var root = CreateRoot(itemsControl);
            root.LayoutManager.ExecuteInitialLayoutPass();
            scroll.Offset = horizontal ? new Vector(1000, 0) : new Vector(0, 1000);
            Layout(target);

            var anchor = target.ContainerFromIndex(20)!;
            Assert.True(target.FirstRealizedIndex < 20);
            items.Insert(target.FirstRealizedIndex, new ItemWithHeight(100, 50));
            root.ClientSize = horizontal ? new Size(100, 50) : new Size(50, 100);
            root.InvalidateMeasure();
            Layout(target);

            Assert.Same(anchor, target.ContainerFromIndex(21));
            Assert.Equal(0, horizontal ? anchor.Bounds.Left - scroll.Offset.X : anchor.Bounds.Top - scroll.Offset.Y);
            Assert.True(double.IsFinite(scroll.Extent.Width) && double.IsFinite(scroll.Extent.Height));
            Assert.True(double.IsFinite(scroll.Offset.X) && double.IsFinite(scroll.Offset.Y));
            Assert.All(target.GetRealizedContainers()!, container =>
            {
                Assert.True(double.IsFinite(container.Bounds.X) && double.IsFinite(container.Bounds.Y));
                Assert.Same(target, container.GetVisualParent());
            });
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Scrolling_Back_Still_Detects_Bulk_Resize_After_Headers(bool jumpToMiddle)
        {
            using var app = App();
            var items = Enumerable.Range(0, 100).Select(i => new ItemWithHeight(i, 50)).ToArray();
            var (panel, scroll, _) = CreateTarget(items: items, itemTemplate: CanvasWithHeightTemplate);
            if (!jumpToMiddle)
            {
                for (var index = 1; index < 50; ++index)
                    ScrollTo(index);
            }
            for (var index = 50; index >= 20; --index)
                ScrollTo(index);
            Assert.Equal(20, panel.FirstRealizedIndex);

            foreach (var item in items.Skip(5))
                item.Height = 25;
            Layout(panel);

            Assert.InRange(panel.FirstRealizedIndex, 35, 40);

            void ScrollTo(int index)
            {
                scroll.Offset = new Vector(0, index * 50);
                Layout(panel);
            }
        }

        [Theory]
        [InlineData(Orientation.Vertical, 2, true)]
        [InlineData(Orientation.Horizontal, 2, true)]
        [InlineData(Orientation.Vertical, 5, true)]
        [InlineData(Orientation.Horizontal, 5, true)]
        [InlineData(Orientation.Vertical, 2, false)]
        [InlineData(Orientation.Horizontal, 2, false)]
        public void Row_Resize_After_Fixed_Headers_Uses_Prefix_Context(
            Orientation orientation, int headerCount, bool bulkResize)
        {
            using var app = App();
            var horizontal = orientation == Orientation.Horizontal;
            var items = Enumerable.Range(0, 100).Select(i => new ItemWithHeight(i, 50)).ToArray();
            var template = new FuncDataTemplate<ItemWithHeight>((_, _) => new Canvas
            {
                Width = horizontal ? double.NaN : 100,
                Height = horizontal ? 100 : double.NaN,
                [!(horizontal ? Layoutable.WidthProperty : Layoutable.HeightProperty)] = new Binding("Height"),
            });
            var (target, scroll, _) = CreateTarget(items: items, itemTemplate: template, orientation: orientation);
            scroll.Offset = horizontal ? new Vector(1000, 0) : new Vector(0, 1000);
            Layout(target);
            Assert.Equal(20, target.FirstRealizedIndex);

            var anchor = target.ContainerFromIndex(20)!;
            var resizedItems = bulkResize ? items.Skip(headerCount) : items.Skip(20).Take(2);
            foreach (var item in resizedItems)
                item.Height = 25;
            Layout(target);

            Assert.Equal(1000, horizontal ? scroll.Offset.X : scroll.Offset.Y);
            if (!bulkResize)
            {
                Assert.Same(anchor, target.ContainerFromIndex(20));
                Assert.Equal(1000, horizontal ? anchor.Bounds.Left : anchor.Bounds.Top);
                return;
            }

            // The extent is estimated while the headers are unrealized, but the old
            // origin must not leave row 20 pinned at 1000 after the data rows shrink.
            Assert.InRange(target.FirstRealizedIndex, 35, 40);
            Assert.InRange(horizontal ? scroll.Extent.Width : scroll.Extent.Height, 2500, 2750);
        }

        [Theory]
        [InlineData(Orientation.Vertical)]
        [InlineData(Orientation.Horizontal)]
        public void Own_Container_Probes_Remain_Attached_After_Scrolled_Resize(Orientation orientation)
        {
            using var app = App();
            var horizontal = orientation == Orientation.Horizontal;
            var items = Enumerable.Range(0, 100).Select(_ => new Canvas
            {
                Width = horizontal ? 50 : 100,
                Height = horizontal ? 100 : 50,
            }).ToArray();
            var (target, scroll, itemsControl) = CreateTarget(items: items, itemTemplate: null, orientation: orientation);
            scroll.Offset = horizontal ? new Vector(1000, 0) : new Vector(0, 1000);
            Layout(target);

            foreach (var item in items)
            {
                if (horizontal)
                    item.Width = 25;
                else
                    item.Height = 25;
            }
            Layout(target);

            scroll.Offset = default;
            Layout(target);

            for (var i = 0; i < 4; ++i)
            {
                Assert.Same(items[i], target.ContainerFromIndex(i));
                Assert.Same(target, items[i].GetVisualParent());
                Assert.Same(itemsControl, items[i].Parent);
                Assert.Contains(items[i], target.Children);
                Assert.True(items[i].IsVisible);
                Assert.Equal(i * 25, horizontal ? items[i].Bounds.Left : items[i].Bounds.Top);
            }
        }

        [Theory]
        [InlineData(100d)]
        [InlineData(25d)]
        public void Local_Resize_Preserves_Origin_Even_When_New_Sizes_Are_Uniform(double newHeight)
        {
            using var app = App();
            var items = Enumerable.Range(0, 100).Select(i => new ItemWithHeight(i, i % 2 == 0 ? 100 : 50)).ToArray();
            var (target, scroll, itemsControl) = CreateUnrootedTarget<ItemsControl>(
                items: items, itemTemplate: CanvasWithHeightTemplate);
            var root = CreateRoot(itemsControl, clientSize: new Size(100, 150));
            root.LayoutManager.ExecuteInitialLayoutPass();
            scroll.Offset = new Vector(0, 1500);
            Layout(target);
            var index = target.FirstRealizedIndex;
            Assert.NotNull(target.ContainerFromIndex(index + 1));
            var container = target.ContainerFromIndex(index)!;
            var before = container.Bounds.Top;
            var offsetBefore = scroll.Offset.Y;

            items[index + 1].Height = newHeight;
            Layout(target);

            Assert.Same(container, target.ContainerFromIndex(index));
            Assert.Equal(before, container.Bounds.Top);
            Assert.Equal(offsetBefore, scroll.Offset.Y);
        }

        [Theory]
        [InlineData(400d)]
        [InlineData(600d)]
        public void Local_Resize_With_One_Realized_Item_Preserves_Origin(double newHeight)
        {
            using var app = App();
            var items = Enumerable.Range(0, 100).Select(i => new ItemWithHeight(i, 500)).ToArray();
            var (target, scroll, _) = CreateTarget(items: items, itemTemplate: CanvasWithHeightTemplate);
            scroll.Offset = new Vector(0, 25000);
            Layout(target);
            var container = target.ContainerFromIndex(50)!;
            Assert.Equal(50, target.FirstRealizedIndex);
            Assert.Equal(50, target.LastRealizedIndex);

            items[50].Height = newHeight;
            Layout(target);

            Assert.Same(container, target.ContainerFromIndex(50));
            Assert.Equal(25000, container.Bounds.Top);
            Assert.Equal(25000, scroll.Offset.Y);
        }

        [Fact]
        public void Width_Change_Resizes_Heterogeneous_Rows_While_Preserving_Anchor()
        {
            using var app = App();
            var items = Enumerable.Range(0, 100).Select(i => new ItemWithHeight(i, i % 2 == 0 ? 60 : 40)).ToArray();
            var template = new FuncDataTemplate<ItemWithHeight>((_, _) => new WrappingControl());
            var (target, scroll, itemsControl) = CreateUnrootedTarget<ItemsControl>(items: items, itemTemplate: template);
            var root = CreateRoot(itemsControl);
            root.LayoutManager.ExecuteInitialLayoutPass();
            scroll.Offset = new Vector(0, 1000);
            Layout(target);
            Assert.Equal(20, target.FirstRealizedIndex);
            var anchor = target.ContainerFromIndex(20)!;

            root.ClientSize = new Size(50, 100);
            root.InvalidateMeasure();
            Layout(target);

            Assert.Equal(20, target.FirstRealizedIndex);
            Assert.Same(anchor, target.ContainerFromIndex(20));
            Assert.Equal(0, anchor.Bounds.Top - scroll.Offset.Y);
            Assert.Equal(50, anchor.DesiredSize.Width);
            Assert.Equal(120, anchor.DesiredSize.Height);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Bulk_Resize_During_Or_After_Width_Change_Establishes_New_Baseline(bool samePass)
        {
            using var app = App();
            var items = Enumerable.Range(0, 100).Select(i => new ItemWithHeight(i, 50)).ToArray();
            var (panel, scroll, list) = CreateUnrootedTarget<ItemsControl>(
                items: items, itemTemplate: CanvasWithHeightTemplate);
            var root = CreateRoot(list);
            root.LayoutManager.ExecuteInitialLayoutPass();
            scroll.Offset = new Vector(0, 1000);
            Layout(panel);

            root.ClientSize = new Size(75, 100);
            root.InvalidateMeasure();
            if (!samePass)
                Layout(panel);
            foreach (var item in items)
                item.Height = 25;
            Layout(panel);

            var index = samePass ? 20 : 40;
            Assert.Equal(index, panel.FirstRealizedIndex);
            var anchor = panel.ContainerFromIndex(index)!;
            items[index].Height = 30;
            Layout(panel);

            Assert.Same(anchor, panel.ContainerFromIndex(index));
            Assert.Equal(1000, anchor.Bounds.Top);
            Assert.Equal(1000, scroll.Offset.Y);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Local_Row_Resize_After_Width_Change_Preserves_Viewport_Origin(bool heterogeneous)
        {
            using var app = App();
            var items = Enumerable.Range(0, 100)
                .Select(i => new ItemWithHeight(i, heterogeneous ? (i % 2 == 0 ? 60 : 40) : 50))
                .ToArray();
            var template = new FuncDataTemplate<ItemWithHeight>((_, _) => new WrappingControl());
            var (target, scroll, itemsControl) = CreateUnrootedTarget<ItemsControl>(items: items, itemTemplate: template);
            var root = CreateRoot(itemsControl);
            root.LayoutManager.ExecuteInitialLayoutPass();
            scroll.Offset = new Vector(0, 1000);
            Layout(target);
            Assert.Equal(20, target.FirstRealizedIndex);

            root.ClientSize = new Size(50, 100);
            root.InvalidateMeasure();
            Layout(target);
            Assert.Equal(20, target.FirstRealizedIndex);

            var index = target.FirstRealizedIndex;
            var container = target.ContainerFromIndex(index)!;
            var before = container.Bounds.Top;
            var offsetBefore = scroll.Offset;
            var resizedHeight = container.DesiredSize.Height + 10;
            container.Height = resizedHeight;
            Layout(target);

            Assert.Same(container, target.ContainerFromIndex(index));
            Assert.Equal(resizedHeight, container.DesiredSize.Height);
            Assert.Equal(before, container.Bounds.Top);
            Assert.Equal(offsetBefore, scroll.Offset);
        }


        [Fact]
        public void Recycled_Container_Respects_Dynamic_Height_Change()
        {
            using var app = App();

            // Regression: when a container is recycled and re-realized, it should respect
            // the new height from its binding, not the old height from the previous item
            // it displayed. This reproduces GitHub issue #12464.
            var items = Enumerable.Range(0, 100)
                .Select(x => new ItemWithHeight(x, 50))
                .ToList();
            var (target, scroll, itemsControl) = CreateUnrootedTarget<ItemsControl>(
                items: items, itemTemplate: CanvasWithHeightTemplate);
            var root = CreateRoot(itemsControl, clientSize: new Size(100, 200));
            root.LayoutManager.ExecuteInitialLayoutPass();

            // All items are 50px. Initial extent: 100 * 50 = 5000.
            Assert.Equal(5000, scroll.Extent.Height);

            // Change items 0-9 to 10px (they may be realized initially).
            for (int i = 0; i < 10; i++)
                items[i].Height = 10;
            target.UpdateLayout();

            // Scroll down far enough to recycle all containers that displayed items 0-9.
            scroll.Offset = new Vector(0, 2000);
            Layout(target);

            // The first realized index should be well past item 9.
            Assert.True(target.FirstRealizedIndex > 9,
                $"Expected first realized index > 9, got {target.FirstRealizedIndex}");

            // Scroll back to the top to re-realize items 0-9.
            scroll.Offset = new Vector(0, 0);
            Layout(target);

            // The extent should reflect the new heights: 10 * 10 + 90 * 50 = 4600.
            Assert.Equal(4600, scroll.Extent.Height);

            // Item 5 should be at position 5 * 10 = 50.
            var container5 = target.ContainerFromIndex(5);
            Assert.NotNull(container5);
            Assert.True(Math.Abs(container5.Bounds.Top - 50) < 0.001,
                $"Container at index 5 should be at position 50, but was at {container5.Bounds.Top}");

            // Item 10 should be at position 10 * 10 + 0 * 50 = 100.
            var container10 = target.ContainerFromIndex(10);
            Assert.NotNull(container10);
            Assert.True(Math.Abs(container10.Bounds.Top - 100) < 0.001,
                $"Container at index 10 should be at position 100, but was at {container10.Bounds.Top}");
        }

        [Fact]
        public void Recycled_Container_Respects_Dynamic_Width_Change_Horizontal()
        {
            using var app = App();

            // Regression: horizontal variant of the recycled container dynamic size bug.
            var items = Enumerable.Range(0, 100)
                .Select(x => new ItemWithWidth(x, 50))
                .ToList();
            var (target, scroll, itemsControl) = CreateUnrootedTarget<ItemsControl>(
                items: items, itemTemplate: CanvasWithWidthTemplate, orientation: Orientation.Horizontal);
            var root = CreateRoot(itemsControl, clientSize: new Size(100, 100));
            root.LayoutManager.ExecuteInitialLayoutPass();

            // All items are 50px wide. Initial extent: 100 * 50 = 5000.
            Assert.Equal(5000, scroll.Extent.Width);

            // Change items 0-9 to 10px wide.
            for (int i = 0; i < 10; i++)
                items[i].Width = 10;
            target.UpdateLayout();

            // Scroll right far enough to recycle all containers that displayed items 0-9.
            scroll.Offset = new Vector(2000, 0);
            Layout(target);

            // The first realized index should be well past item 9.
            Assert.True(target.FirstRealizedIndex > 9,
                $"Expected first realized index > 9, got {target.FirstRealizedIndex}");

            // Scroll back to the left to re-realize items 0-9.
            scroll.Offset = new Vector(0, 0);
            Layout(target);

            // The extent should reflect the new widths: 10 * 10 + 90 * 50 = 4600.
            Assert.Equal(4600, scroll.Extent.Width);

            // Item 5 should be at position 5 * 10 = 50.
            var container5 = target.ContainerFromIndex(5);
            Assert.NotNull(container5);
            Assert.True(Math.Abs(container5.Bounds.Left - 50) < 0.001,
                $"Container at index 5 should be at position 50, but was at {container5.Bounds.Left}");
        }

        [Theory]
        [InlineData(6000d, 3d)]
        [InlineData(12000d, 500d)]
        public void Growing_Visible_Variable_Height_Item_Preserves_Viewport_Position(double offset, double growth)
        {
            using var app = App();

            // Regression for #17635: resizing a realized item must not replace the
            // known viewport anchor with an estimate based on the new average size.
            var items = Enumerable.Range(0, 300)
                .Select(i => new ItemWithHeight(i, 50 + i * 37 % 90))
                .ToArray();
            var (target, scroll, itemsControl) = CreateUnrootedTarget<ItemsControl>(
                items: items, itemTemplate: CanvasWithHeightTemplate);
            var root = CreateRoot(itemsControl, clientSize: new Size(100, 400));
            root.LayoutManager.ExecuteInitialLayoutPass();

            scroll.Offset = new Vector(0, offset);
            Layout(target);

            // Grow an item in the middle of the viewport, leaving all preceding
            // item heights unchanged. Its top should therefore stay in place.
            var index = Enumerable.Range(target.FirstRealizedIndex,
                    target.LastRealizedIndex - target.FirstRealizedIndex + 1)
                .First(i =>
                {
                    var y = target.ContainerFromIndex(i)!.Bounds.Top - scroll.Offset.Y;
                    return y >= 120 && y <= 300;
                });
            var container = Assert.IsType<ContentPresenter>(target.ContainerFromIndex(index));
            var before = container.Bounds.Top - scroll.Offset.Y;
            var offsetBefore = scroll.Offset.Y;

            items[index].Height += growth;
            Layout(target);

            var resizedContainer = target.ContainerFromIndex(index);
            Assert.True(resizedContainer is not null,
                $"Item {index} left the realized range after growing by {growth}: " +
                $"viewport top was {before}, scroll offset {offsetBefore} -> {scroll.Offset.Y}, " +
                $"realized range is now {target.FirstRealizedIndex}..{target.LastRealizedIndex}.");
            container = Assert.IsType<ContentPresenter>(resizedContainer);
            Assert.Equal(items[index].Height, container.DesiredSize.Height);
            var after = container.Bounds.Top - scroll.Offset.Y;
            Assert.True(Math.Abs(before - after) <= 1,
                $"Item {index} grew by {growth}: viewport top {before} -> {after}, " +
                $"scroll offset {offsetBefore} -> {scroll.Offset.Y}.");
        }

        [Theory]
        [InlineData(Orientation.Vertical)]
        [InlineData(Orientation.Horizontal)]
        public void Growing_Single_Visible_Item_Preserves_Viewport_Position(Orientation orientation)
        {
            using var app = App();
            var horizontal = orientation == Orientation.Horizontal;
            var items = Enumerable.Range(0, 100).Select(_ => new Canvas
            {
                Width = horizontal ? 500 : 100,
                Height = horizontal ? 100 : 500,
            }).ToArray();
            var (target, scroll, itemsControl) = CreateUnrootedTarget<ItemsControl>(
                items: items, itemTemplate: null, orientation: orientation);
            var root = CreateRoot(itemsControl);
            root.LayoutManager.ExecuteInitialLayoutPass();

            scroll.Offset = horizontal ? new Vector(25000, 0) : new Vector(0, 25000);
            Layout(target);
            Assert.Same(items[50], target.ContainerFromIndex(50));
            var before = horizontal ? items[50].Bounds.Left - scroll.Offset.X : items[50].Bounds.Top - scroll.Offset.Y;

            if (horizontal)
                items[50].Width += 3;
            else
                items[50].Height += 3;
            Layout(target);

            Assert.Same(items[50], target.ContainerFromIndex(50));
            var after = horizontal ? items[50].Bounds.Left - scroll.Offset.X : items[50].Bounds.Top - scroll.Offset.Y;
            Assert.Equal(before, after);
        }

        [Theory]
        [InlineData(0d,
            4, 5,
            8, 11)]
        [InlineData(0.5d,
            3, 6,
            6, 13)]
        public void Focused_Container_Is_Positioned_Correctly_when_Container_Size_Change_Causes_It_To_Be_Moved_Out_Of_Visible_Viewport(double bufferFactor,
            int firstIndex1, int lastIndex1,
            int firstIndex2, int lastIndex2)
        {
            using var app = App();

            // All containers start off with a height of 50 (2 containers fit in viewport).
            var items = Enumerable.Range(0, 20).Select(x => new ItemWithHeight(x, 50)).ToList();
            var (target, scroll, itemsControl) = CreateTarget(items: items, itemTemplate: CanvasWithHeightTemplate, bufferFactor: bufferFactor);

            // Scroll to the 5th item (containers 4 and 5 should be visible).
            target.ScrollIntoView(5);
            Assert.Equal(firstIndex1, target.FirstRealizedIndex);
            Assert.Equal(lastIndex1, target.LastRealizedIndex);

            // Focus the 5th item.
            var container = Assert.IsType<ContentPresenter>(target.ContainerFromIndex(5));
            container.Focusable = true;
            container.Focus();

            // Update the height of all items to 25 and run a layout pass.
            foreach (var item in items)
                item.Height = 25;
            target.UpdateLayout();

            // The focused container should now be outside the realized range.
            Assert.Equal(firstIndex2, target.FirstRealizedIndex);
            Assert.Equal(lastIndex2, target.LastRealizedIndex);

            // The container should still exist and be positioned outside the visible viewport.
            container = Assert.IsType<ContentPresenter>(target.ContainerFromIndex(5));
            Assert.Equal(new Rect(0, 125, 100, 25), container.Bounds);
        }

        [Fact]
        public void Focused_Container_Is_Positioned_Outside_Viewport_When_Scrolled_Past_Items_With_Different_Heights()
        {
            using var app = App();

            var items = Enumerable.Range(0, 20)
                .Select(x => new ItemWithHeight(x, x < 10 ? 10 : 50))
                .ToList();

            var (target, scroll, _) = CreateTarget(items: items, itemTemplate: CanvasWithHeightTemplate);

            var focused = Assert.IsType<ContentPresenter>(target.ContainerFromIndex(5));
            focused.Focusable = true;
            focused.Focus();

            target.ScrollIntoView(15);
            Layout(target);

            Assert.True(target.FirstRealizedIndex > 5);

            var firstRealized = Assert.IsType<ContentPresenter>(
                target.ContainerFromIndex(target.FirstRealizedIndex));
            focused = Assert.IsType<ContentPresenter>(target.ContainerFromIndex(5));

            // The focused container's position is estimated, as it's outside the realized range.
            // The estimate must never place it before the panel origin...
            Assert.True(focused.Bounds.Top >= 0);

            // ...must keep it above the realized range rather than overlapping it...
            Assert.True(focused.Bounds.Bottom <= firstRealized.Bounds.Top);

            // ...and must keep it out of the viewport, so it can't appear as a ghost item.
            Assert.True(focused.Bounds.Bottom <= scroll.Offset.Y);
        }

        [Theory]
        [InlineData(0d, 
            4, 7,
            3, 6, 
            3, 7)]
        [InlineData(0.5d,
            0, 7,
            0, 7,
            0, 9)]
        public void Focused_Container_Is_Positioned_Correctly_when_Container_Size_Change_Causes_It_To_Be_Moved_Into_Visible_Viewport(double bufferFactor, 
            int firstIndex1, int lastIndex1,
            int firstIndex2, int lastIndex2,
            int firstIndex3, int lastIndex3)
        {
            using var app = App();

            // All containers start off with a height of 25 (4 containers fit in viewport).
            var items = Enumerable.Range(0, 20).Select(x => new ItemWithHeight(x, 25)).ToList();
            var (target, scroll, itemsControl) = CreateTarget(items: items, itemTemplate: CanvasWithHeightTemplate, bufferFactor: bufferFactor);

            // Scroll to the 5th item (containers 4-7 should be visible).
            target.ScrollIntoView(7);
            Assert.Equal(firstIndex1, target.FirstRealizedIndex);
            Assert.Equal(lastIndex1, target.LastRealizedIndex);

            // Focus the 7th item.
            var container = Assert.IsType<ContentPresenter>(target.ContainerFromIndex(7));
            container.Focusable = true;
            container.Focus();

            // Scroll up to the 3rd item (containers 3-6 should still be visible).
            target.ScrollIntoView(3);
            Assert.Equal(firstIndex2, target.FirstRealizedIndex);
            Assert.Equal(lastIndex2, target.LastRealizedIndex);

            // Update the height of all items to 20 and run a layout pass.
            foreach (var item in items)
                item.Height = 20;
            target.UpdateLayout();

            // The focused container should now be inside the realized range.
            Assert.Equal(firstIndex3, target.FirstRealizedIndex);
            Assert.Equal(lastIndex3, target.LastRealizedIndex);

            // The container should be positioned correctly.
            container = Assert.IsType<ContentPresenter>(target.ContainerFromIndex(7));
            Assert.Equal(new Rect(0, 140, 100, 20), container.Bounds);
        }

        [Theory]
        [InlineData(25, Orientation.Vertical)]
        [InlineData(99, Orientation.Vertical)]
        [InlineData(25, Orientation.Horizontal)]
        [InlineData(99, Orientation.Horizontal)]
        public void ScrollIntoView_With_Variable_Size_Items_Keeps_Target_In_Viewport(int targetIndex, Orientation orientation)
        {
            using var app = App();

            var firstHalfSize = targetIndex < 60 ? 20 : 40;
            var secondHalfSize = targetIndex < 60 ? 40 : 20;
            var horizontal = orientation == Orientation.Horizontal;
            IEnumerable<object> items = horizontal ?
                Enumerable.Range(0, 100).Select(x => new ItemWithWidth(x, x < 50 ? firstHalfSize : secondHalfSize)) :
                Enumerable.Range(0, 100).Select(x => new ItemWithHeight(x, x < 50 ? firstHalfSize : secondHalfSize));
            Optional<IDataTemplate?> itemTemplate = horizontal ? CanvasWithWidthTemplate : CanvasWithHeightTemplate;
            var (target, scroll, _) = CreateTarget(items: items, itemTemplate: itemTemplate, orientation: orientation);

            target.ScrollIntoView(60);
            target.ScrollIntoView(targetIndex);

            var container = Assert.IsType<ContentPresenter>(target.ContainerFromIndex(targetIndex));
            var message = $"Bounds={container.Bounds}, Offset={scroll.Offset}, Viewport={scroll.Viewport}, Extent={scroll.Extent}";

            var containerStart = horizontal ? container.Bounds.Left : container.Bounds.Top;
            var containerEnd = horizontal ? container.Bounds.Right : container.Bounds.Bottom;
            var viewportStart = horizontal ? scroll.Offset.X : scroll.Offset.Y;
            var viewportEnd = viewportStart + (horizontal ? scroll.Viewport.Width : scroll.Viewport.Height);

            Assert.True(containerStart > 0, message);
            Assert.True(containerStart >= viewportStart, message);
            Assert.True(containerEnd <= viewportEnd, message);
        }

        [Fact]
        public void When_Vertical_Calculates_ViewPort_At_Start_Of_List()
        {
            // Arrange
            using var app = App();

            var items = Enumerable.Range(0, 100).Select(x => new ItemWithHeight(x)).ToList();

            // Act
            var (target, scroll, itemsControl) = 
                CreateTarget<ItemsControl, VirtualizingStackPanelCountingMeasureArrange>(
                    items: items, 
                    itemTemplate: CanvasWithHeightTemplate,
                    bufferFactor:0.5d);

            // Assert
            Assert.Equal(0, target.ViewPort.Top);
            Assert.Equal(100, target.ViewPort.Bottom);

            Assert.Equal(0, target.LastMeasuredExtendedViewPort.Top);
            Assert.Equal(200, target.LastMeasuredExtendedViewPort.Bottom);
        }

        [Fact]
        public void When_Vertical_Calculates_ViewPort_At_End_Of_List()
        {
            // Arrange
            using var app = App();

            var items = Enumerable.Range(0, 100).Select(x => new ItemWithHeight(x)).ToList();
            var (target, scroll, itemsControl) = 
                CreateTarget<ItemsControl, VirtualizingStackPanelCountingMeasureArrange>(
                    items: items, 
                    itemTemplate: CanvasWithHeightTemplate,
                    bufferFactor: 0.5d);

            // Act
            scroll.Offset = new Vector(0, 910); // scroll to end
            Layout(target);

            // Assert
            Assert.Equal(900, target.ViewPort.Top);
            Assert.Equal(1000, target.ViewPort.Bottom);

            Assert.Equal(800, target.LastMeasuredExtendedViewPort.Top);
            Assert.Equal(1000, target.LastMeasuredExtendedViewPort.Bottom);
        }

        [Fact]
        public void When_Vertical_Calculates_ViewPort_In_Middle_Of_List()
        {
            // Arrange
            using var app = App();

            var items = Enumerable.Range(0, 100).Select(x => new ItemWithHeight(x)).ToList();
            var (target, scroll, itemsControl) = 
                CreateTarget<ItemsControl, VirtualizingStackPanelCountingMeasureArrange>(
                    items: items,
                    itemTemplate: CanvasWithHeightTemplate,
                    bufferFactor: 0.5d);

            // Act
            scroll.Offset = new Vector(0, 500); // scroll to end
            Layout(target);

            // Assert
            Assert.Equal(500, target.ViewPort.Top);
            Assert.Equal(600, target.ViewPort.Bottom);

            Assert.Equal(450, target.LastMeasuredExtendedViewPort.Top);
            Assert.Equal(650, target.LastMeasuredExtendedViewPort.Bottom);
        }

        [Fact]
        public void When_Horizontal_Calculates_ViewPort_At_Start_Of_List()
        {
            // Arrange
            using var app = App();

            var items = Enumerable.Range(0, 100).Select(x => new ItemWithWidth(x)).ToList();

            // Act
            var (target, scroll, itemsControl) = 
                CreateTarget<ItemsControl, VirtualizingStackPanelCountingMeasureArrange>(
                    items: items, 
                    itemTemplate: CanvasWithWidthTemplate, 
                    orientation: Orientation.Horizontal,
                    bufferFactor: 0.5d);

            // Assert
            Assert.Equal(0, target.ViewPort.Left);
            Assert.Equal(100, target.ViewPort.Right);

            Assert.Equal(0, target.LastMeasuredExtendedViewPort.Left);
            Assert.Equal(200, target.LastMeasuredExtendedViewPort.Right);
        }

        [Fact]
        public void When_Horizontal_Calculates_ViewPort_At_End_Of_List()
        {
            // Arrange
            using var app = App();

            var items = Enumerable.Range(0, 100).Select(x => new ItemWithWidth(x)).ToList();
            var (target, scroll, itemsControl) = 
                CreateTarget<ItemsControl, VirtualizingStackPanelCountingMeasureArrange>(
                    items: items, 
                    itemTemplate: CanvasWithWidthTemplate, 
                    orientation: Orientation.Horizontal,
                    bufferFactor: 0.5d);
            // Act
            scroll.Offset = new Vector(900, 0); // scroll to end
            Layout(target);

            // Assert
            Assert.Equal(900, target.ViewPort.Left);
            Assert.Equal(1000, target.ViewPort.Right);

            Assert.Equal(800, target.LastMeasuredExtendedViewPort.Left);
            Assert.Equal(1000, target.LastMeasuredExtendedViewPort.Right);
        }

        [Fact]
        public void When_Horizontal_Calculates_ViewPort_In_Middle_Of_List()
        {
            // Arrange
            using var app = App();

            var items = Enumerable.Range(0, 100).Select(x => new ItemWithWidth(x)).ToList();
            var (target, scroll, itemsControl) =
                CreateTarget<ItemsControl, VirtualizingStackPanelCountingMeasureArrange>(
                    items: items, 
                    itemTemplate: CanvasWithWidthTemplate, 
                    orientation: Orientation.Horizontal,
                    bufferFactor: 0.5d);

            // Act
            scroll.Offset = new Vector(500, 0); // scroll to end
            Layout(target);

            // Assert
            Assert.Equal(500, target.ViewPort.Left);
            Assert.Equal(600, target.ViewPort.Right);

            Assert.Equal(450, target.LastMeasuredExtendedViewPort.Left);
            Assert.Equal(650, target.LastMeasuredExtendedViewPort.Right);
        }

        [Fact]
        public void Scrolling_Down_Does_Not_Measure_Or_Arrange_Until_Extended_ViewPort_Bounds_Are_Reached()
        {
            using var app = App();

            var items = Enumerable.Range(0, 100).Select(x => new ItemWithHeightAndMeasureArrangeCount(x)).ToList();

            var (target, scroll, itemsControl) = 
                CreateTarget<ItemsControl, VirtualizingStackPanelCountingMeasureArrange>(
                    items: items, 
                    itemTemplate: CanvasWithHeightTemplate,
                    bufferFactor: 0.5d);

            Assert.True(target.LastRealizedIndex == 19,
                $"Should show 20 items but last realized index was {target.LastRealizedIndex}");

            // reset counters
            target.ResetMeasureArrangeCounters();
            // shows 20 items, each is 10 high.
            // visible are 10 => need to scroll down 100px until the next 5 (visible*BufferFactor) additional items are added.
            // until then no measure-arrange call should happen

            var count = 0;
            // Scroll down until the extended viewport bounds are reached
            while (target.LastRealizedIndex < 20)
            {
                scroll.Offset = new Vector(0, scroll.Offset.Y + 5);
                Layout(target);
                count++;
                if (count > 1000)
                    throw new InvalidOperationException("infinite scroll detected");
            }

            // Assert
            Assert.True(target.Measured == 1, "should be measured only once");
            Assert.True(target.Arranged == 1, "should be arranged only once");

            // the first 5 additional items will be reused when scrolling down, but the remaining 10 visible + 5 additional not touched at all
            var expectedUntouchedItems =
                items.Skip(5 /*additional items*/).Take(15).ToList();
            foreach (var itm in expectedUntouchedItems)
            {
                Assert.True(itm.Measured == 0, $"{itm.Caption} should not be measured but was {itm.Measured} times");
                Assert.True(itm.Arranged == 0, $"{itm.Caption} should not be arranged but was {itm.Arranged} times");
            }

            var newAdditionalItems = items.Skip(20).Take(5);
            foreach (var itm in newAdditionalItems)
            {
                Assert.True(itm.Measured == 1, $"{itm.Caption} should be measured but was {itm.Measured} times");
                Assert.True(itm.Arranged == 1, $"{itm.Caption} should be measured but was {itm.Arranged} times");
            }
        }

        [Fact]
        public void Scrolling_Up_Does_Not_Measure_Or_Arrange_Until_Extended_ViewPort_Bounds_Are_Reached()
        {
            using var app = App();

            var items = Enumerable.Range(0, 100).Select(x => new ItemWithHeightAndMeasureArrangeCount(x)).ToList();

            var (target, scroll, itemsControl) = 
                CreateTarget<ItemsControl, VirtualizingStackPanelCountingMeasureArrange>(
                    items: items, 
                    itemTemplate: CanvasWithHeightTemplate,
                    bufferFactor: 0.5d);

            // scroll a bit down so we are not near the start of the list
            scroll.Offset = new Vector(0, 200);
            Layout(target);

            Assert.True(target.FirstRealizedIndex == 15,
                $"Should show items from 20 to 30 (so 15 to 35 including additional items) but first realized index was {target.FirstRealizedIndex}");

            // reset counters
            target.ResetMeasureArrangeCounters();
            // shows 20 items, each is 10 high.
            // visible are 10 => need to scroll down 100px until the next 5 (visible*BufferFactor) additional items are added.
            // until then no measure-arrange call should happen

            var initialFirstRealizedIndex = target.FirstRealizedIndex;

            var count = 0;
            // Scroll down until the extended viewport bounds are reached
            while (target.FirstRealizedIndex >= 15)
            {
                scroll.Offset = new Vector(0, scroll.Offset.Y - 5);
                Layout(target);
                count++;
                if (count > 1000)
                    throw new InvalidOperationException("infinite scroll detected");
            }

            // Assert
            Assert.True(target.Measured == 1, "should be measured only once");
            Assert.True(target.Arranged == 1, "should be arranged only once");

            // the last 5 additional items will be reused when scrolling up, but the remaining 10 visible + 5 additional not touched at all
            var expectedUntouchedItems = items.Skip(initialFirstRealizedIndex + 1).Take(15).ToList();
            foreach (var itm in expectedUntouchedItems)
            {
                Assert.True(itm.Measured == 0, $"{itm.Caption} should not be measured but was {itm.Measured} times");
                Assert.True(itm.Arranged == 0, $"{itm.Caption} should not be arranged but was {itm.Arranged} times");
            }

            // now that we scrolled up to index 19, items 18,17,16,15 and 14 should be the "additional" ones
            var newAdditionalItems = items.Skip(initialFirstRealizedIndex - 6).Take(6);
            foreach (var itm in newAdditionalItems)
            {
                Assert.True(itm.Measured == 1, $"{itm.Caption} should be measured but was {itm.Measured} times");
                Assert.True(itm.Arranged == 1, $"{itm.Caption} should be measured but was {itm.Arranged} times");
            }
        }

        [Fact]
        public void Scrolling_Down_To_End_Of_List_Only_Measures_Once_When_Last_Item_Is_Reached()
        {
            using var app = App();

            var items = Enumerable.Range(0, 100).Select(x => new ItemWithHeightAndMeasureArrangeCount(x)).ToList();

            var (target, scroll, itemsControl) = 
                CreateTarget<ItemsControl, VirtualizingStackPanelCountingMeasureArrange>(
                    items: items, 
                    itemTemplate: CanvasWithHeightTemplate,
                    bufferFactor: 0.5d);

            // scroll a bit down so we are near the end of the list
            scroll.Offset = new Vector(0, 800); // so we render 75 to 95 with a buffer size of 5
            Layout(target);

            Assert.True(target.LastRealizedIndex == 94,
                $"Should show 20 items but last realized index was {target.LastRealizedIndex}");

            // reset counters
            target.ResetMeasureArrangeCounters();
            // shows 20 items, each is 10 high.
            // visible are 10 => need to scroll down 100px until the next 5 (visible*BufferFactor) additional items are added.
            // until then no measure-arrange call should happen

            var initialLastRealizedIndex = target.LastRealizedIndex;

            var count = 0;
            // Scroll down until we reached the very last item
            while (target.LastRealizedIndex < 99)
            {
                scroll.Offset = new Vector(0, scroll.Offset.Y + 5);
                Layout(target);
                count++;
                if (count > 1000)
                    throw new InvalidOperationException("infinite scroll detected");
            }

            // Assert
            Assert.True(target.Measured == 1, "should be measured only once even though we are at the end of the list");
            Assert.True(target.Arranged == 1, "should be arranged only once even though we are at the end of the list");

            // the first 5 additional items will be reused when scrolling down, but the remaining 10 visible + 5 additional not touched at all
            var expectedUntouchedItems =
                items.Skip(initialLastRealizedIndex + 1 - 15).Take(15).ToList();
            foreach (var itm in expectedUntouchedItems)
            {
                Assert.True(itm.Measured == 0, $"{itm.Caption} should not be measured but was {itm.Measured} times");
                Assert.True(itm.Arranged == 0, $"{itm.Caption} should not be arranged but was {itm.Arranged} times");
            }

            var newAdditionalItems = items.Skip(initialLastRealizedIndex + 1).Take(5);
            foreach (var itm in newAdditionalItems)
            {
                Assert.True(itm.Measured == 1, $"{itm.Caption} should be measured but was {itm.Measured} times");
                Assert.True(itm.Arranged == 1, $"{itm.Caption} should be measured but was {itm.Arranged} times");
            }
        }

        [Fact]
        public void Scrolling_Up_To_Start_Of_List_Only_Measures_Once_When_First_Item_Is_Reached()
        {
            using var app = App();

            var items = Enumerable.Range(0, 100).Select(x => new ItemWithHeightAndMeasureArrangeCount(x)).ToList();

            var (target, scroll, itemsControl) = 
                CreateTarget<ItemsControl, VirtualizingStackPanelCountingMeasureArrange>(
                    items: items, 
                    itemTemplate: CanvasWithHeightTemplate,
                    bufferFactor: 0.5d);

            // scroll a bit down so we are not near the start of the list
            scroll.Offset = new Vector(0, 105);
            Layout(target);

            Assert.True(target.FirstRealizedIndex == 5,
                $"Should show items from 10 to 20 (so 5 to 25 including additional items) but first realized index was {target.FirstRealizedIndex}");

            // reset counters
            target.ResetMeasureArrangeCounters();
            // shows 20 items, each is 10 high.
            // visible are 10 => need to scroll down 100px until the next 5 (visible*BufferFactor) additional items are added.
            // until then no measure-arrange call should happen

            var count = 0;
            // Scroll down until the extended viewport bounds are reached
            while (target.FirstRealizedIndex > 0)
            {
                scroll.Offset = new Vector(0, scroll.Offset.Y - 5);
                Layout(target);
                count++;
                if (count > 1000)
                    throw new InvalidOperationException("infinite scroll detected");
            }

            // Assert
            Assert.True(target.Measured == 1, "should be measured only once even though we are at the start of the list");
            Assert.True(target.Arranged == 1, "should be arranged only once even though we are at the start of the list");

            // only the 5 items coming into the extended viewport are measured, the realized items are reused
            var expectedMeasuredItems = items.Take(5).ToList();
            foreach (var itm in expectedMeasuredItems)
            {
                Assert.True(itm.Measured == 1, $"{itm.Caption} should be measured but was {itm.Measured} times");
                Assert.True(itm.Arranged == 1, $"{itm.Caption} should be arranged but was {itm.Arranged} times");
            }

            var untouchedItems = items.Skip(5).ToList();
            foreach (var itm in untouchedItems)
            {
                Assert.True(itm.Measured == 0, $"{itm.Caption} should not be measured but was {itm.Measured} times");
                Assert.True(itm.Arranged == 0, $"{itm.Caption} should not be measured but was {itm.Arranged} times");
            }
        }

        [Theory]
        [InlineData(Orientation.Vertical, 0d, 50, 10, true)]
        [InlineData(Orientation.Vertical, 0.5d, 150, 20, true)]
        [InlineData(Orientation.Vertical, 1d, 250, 30, true)]
        [InlineData(Orientation.Vertical, 1d, 411, 31, false)]
        [InlineData(Orientation.Horizontal, 0d, 50, 10, true)]
        [InlineData(Orientation.Horizontal, 0.5d, 150, 20, true)]
        [InlineData(Orientation.Horizontal, 1d, 250, 30, true)]
        public void Returning_To_Start_Of_List_Reuses_Existing_Containers(
            Orientation orientation, double cacheLength, double offset, int expectedPoolSize, bool expectOverlap)
        {
            using var app = App();

            var vertical = orientation == Orientation.Vertical;
            var template = new FuncDataTemplate<object>((_, _) => new Canvas
            {
                Width = vertical ? 100 : 10,
                Height = vertical ? 10 : 100,
            });
            var (target, scroll, itemsControl) = CreateTarget(
                itemTemplate: template, orientation: orientation, bufferFactor: cacheLength);
            var lastAtStart = target.LastRealizedIndex;
            var containers = new HashSet<Control>(target.GetRealizedContainers()!);
            var preparations = new List<int>();
            itemsControl.ContainerPrepared += (_, e) =>
            {
                containers.Add(e.Container);
                preparations.Add(e.Index);
            };

            scroll.Offset = vertical ? new Vector(0, offset) : new Vector(offset, 0);
            Layout(target);
            var first = target.FirstRealizedIndex;
            Assert.True(first > 0);
            Assert.Equal(expectedPoolSize, containers.Count);

            var overlapping = new List<(int Index, Control Container)>();
            for (var i = first; i <= Math.Min(lastAtStart, target.LastRealizedIndex); ++i)
            {
                var container = target.ContainerFromIndex(i);
                Assert.NotNull(container);
                overlapping.Add((i, container));
            }

            Assert.Equal(expectOverlap, overlapping.Count > 0);
            preparations.Clear();

            scroll.Offset = default;
            Layout(target);
            Assert.Equal(0, target.FirstRealizedIndex);
            Assert.Equal(expectedPoolSize, containers.Count);
            foreach (var (index, container) in overlapping)
            {
                Assert.Same(container, target.ContainerFromIndex(index));
                Assert.DoesNotContain(index, preparations);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Returning_To_Start_Measures_A_Changed_Offscreen_Prefix(bool shrink)
        {
            using var app = App();

            var items = Enumerable.Range(0, 100).Select(i => new ItemWithHeight(i)).ToList();
            var (target, scroll, _) = CreateTarget(items: items, itemTemplate: CanvasWithHeightTemplate);

            scroll.Offset = new Vector(0, 50);
            Layout(target);
            Assert.Equal(5, target.FirstRealizedIndex);
            // This container is outside the old coordinates of the start viewport.
            Assert.Equal(100, target.ContainerFromIndex(10)!.Bounds.Top);

            for (var i = 0; i < 5; ++i)
                items[i].Height = (shrink ? 2 : 20) + (i * 2);

            scroll.Offset = default;
            Layout(target);

            Assert.Equal(0, target.FirstRealizedIndex);
            Assert.Equal(shrink, target.LastRealizedIndex >= 10);
            var realized = new HashSet<Control>();
            var position = 0d;
            var index = 0;
            while (position < 100)
            {
                var container = target.ContainerFromIndex(index);
                Assert.NotNull(container);
                Assert.True(realized.Add(container));
                Assert.Same(items[index], Assert.IsAssignableFrom<ContentPresenter>(container).Content);
                Assert.Equal(position, container.Bounds.Top);
                Assert.Equal(items[index].Height, container.Bounds.Height);
                position += items[index].Height;
                ++index;
            }

            Assert.Equal(index - 1, target.LastRealizedIndex);
        }

        [Theory]
        [InlineData(0d)]
        [InlineData(0.5d)]
        public void Jumping_To_Start_Of_List_Reuses_Existing_Containers(double bufferFactor)
        {
            using var app = App();

            var (target, scroll, itemsControl) = CreateTarget(bufferFactor: bufferFactor);
            var containers = new HashSet<Control>(target.GetRealizedContainers()!);
            var initialCount = containers.Count;

            itemsControl.ContainerPrepared += (_, e) => containers.Add(e.Container);

            scroll.Offset = new Vector(0, 500);
            Layout(target);
            scroll.Offset = new Vector(0, 0);
            Layout(target);

            Assert.Equal(0, target.FirstRealizedIndex);
            Assert.Equal(initialCount, containers.Count);
        }

        [Theory]
        [InlineData(Orientation.Vertical, 0d)]
        [InlineData(Orientation.Vertical, 0.5d)]
        [InlineData(Orientation.Horizontal, 0d)]
        [InlineData(Orientation.Horizontal, 0.5d)]
        public void Repeated_Jumps_To_Start_Keep_Container_Counts_Bounded(Orientation orientation, double bufferFactor)
        {
            using var app = App();

            var vertical = orientation == Orientation.Vertical;
            var template = new FuncDataTemplate<object>((_, _) => new Canvas
            {
                Width = vertical ? 100 : 10,
                Height = vertical ? 10 : 100,
            });
            var (target, scroll, itemsControl) = CreateTarget(
                itemTemplate: template,
                orientation: orientation,
                bufferFactor: bufferFactor);
            var containers = new HashSet<Control>(target.GetRealizedContainers()!);
            var initialCount = containers.Count;
            var prepared = 0;
            var cleared = 0;

            itemsControl.ContainerPrepared += (_, e) =>
            {
                containers.Add(e.Container);
                ++prepared;
            };
            itemsControl.ContainerClearing += (_, _) => ++cleared;

            for (var cycle = 0; cycle < 5; ++cycle)
            {
                scroll.Offset = vertical ? new Vector(0, 500) : new Vector(500, 0);
                Layout(target);
                Assert.NotEqual(0, target.FirstRealizedIndex);
                Assert.Equal(initialCount, target.GetRealizedContainers()!.Count());
                Assert.Equal(initialCount, containers.Count);

                scroll.Offset = default;
                Layout(target);
                Assert.Equal(0, target.FirstRealizedIndex);
                Assert.Equal(initialCount, target.GetRealizedContainers()!.Count());
                Assert.Equal(initialCount, containers.Count);
                Assert.Equal(initialCount * 2 * (cycle + 1), prepared);
                Assert.Equal(prepared, cleared);
            }
        }

        [Theory]
        [InlineData(Orientation.Vertical)]
        [InlineData(Orientation.Horizontal)]
        public void Scrolling_To_Start_After_Jump_Places_Elements_At_Their_Measured_Positions(Orientation orientation)
        {
            using var app = App();

            var vertical = orientation == Orientation.Vertical;
            var sizes = Enumerable.Range(0, 200).Select(x => x < 100 ? 10d : 20d).ToList();
            IEnumerable<object> items = vertical
                ? sizes.Select((size, i) => (object)new ItemWithHeight(i, size)).ToList()
                : sizes.Select((size, i) => (object)new ItemWithWidth(i, size)).ToList();
            var (target, scroll, _) = CreateTarget(
                items: items,
                itemTemplate: vertical ? CanvasWithHeightTemplate : CanvasWithWidthTemplate,
                orientation: orientation,
                bufferFactor: 0.5);

            // The elements realized at the start are smaller than the rest, so after a jump the realized
            // positions are based on an estimated element size which is too small.
            scroll.Offset = vertical ? new Vector(0, 1500) : new Vector(1500, 0);
            Layout(target);

            while ((vertical ? scroll.Offset.Y : scroll.Offset.X) > 0)
            {
                var offset = Math.Max(0, (vertical ? scroll.Offset.Y : scroll.Offset.X) - 25);
                scroll.Offset = vertical ? new Vector(0, offset) : new Vector(offset, 0);
                Layout(target);
            }

            Assert.Equal(0, target.FirstRealizedIndex);

            var expected = 0d;
            for (var i = 0; i <= target.LastRealizedIndex; i++)
            {
                var container = target.ContainerFromIndex(i);
                Assert.NotNull(container);
                Assert.Equal(expected, vertical ? container.Bounds.Top : container.Bounds.Left);
                expected += sizes[i];
            }
        }

        [Fact]
        public void Scrolling_Right_Does_Not_Measure_Or_Arrange_Until_Extended_ViewPort_Bounds_Are_Reached()
        {
            using var app = App();

            var items = Enumerable.Range(0, 100).Select(x => new ItemWithWidthAndMeasureArrangeCount(x)).ToList();

            var (target, scroll, itemsControl) = 
                CreateTarget<ItemsControl, VirtualizingStackPanelCountingMeasureArrange>(
                    items: items,
                    itemTemplate: CanvasWithWidthTemplate, 
                    orientation: Orientation.Horizontal,
                    bufferFactor: 0.5d);

            Assert.True(target.LastRealizedIndex == 19,
                $"Should show 20 items but last realized index was {target.LastRealizedIndex}");

            // reset counters
            target.ResetMeasureArrangeCounters();
            // shows 20 items, each is 10 high.
            // visible are 10 => need to scroll down 100px until the next 5 (visible*BufferFactor) additional items are added.
            // until then no measure-arrange call should happen
            var count = 0;
            // Scroll down until the extended viewport bounds are reached
            while (target.LastRealizedIndex < 20)
            {
                scroll.Offset = new Vector(scroll.Offset.X + 5, 0);
                Layout(target);
                count++;
                if (count > 1000)
                    throw new InvalidOperationException("infinite scroll detected");
            }

            // Assert
            Assert.True(target.Measured == 1, "should be measured only once");
            Assert.True(target.Arranged == 1, "should be arranged only once");

            // the first 5 additional items will be reused when scrolling down, but the remaining 10 visible + 5 additional not touched at all
            var expectedUntouchedItems =
                items.Skip(5 /*additional items*/).Take(15).ToList();
            foreach (var itm in expectedUntouchedItems)
            {
                Assert.True(itm.Measured == 0, $"{itm.Caption} should not be measured but was {itm.Measured} times");
                Assert.True(itm.Arranged == 0, $"{itm.Caption} should not be arranged but was {itm.Arranged} times");
            }

            var newAdditionalItems = items.Skip(20).Take(5);
            foreach (var itm in newAdditionalItems)
            {
                Assert.True(itm.Measured == 1, $"{itm.Caption} should be measured but was {itm.Measured} times");
                Assert.True(itm.Arranged == 1, $"{itm.Caption} should be measured but was {itm.Arranged} times");
            }
        }

        [Fact]
        public void Scrolling_Left_Does_Not_Measure_Or_Arrange_Until_Extended_ViewPort_Bounds_Are_Reached()
        {
            using var app = App();

            var items = Enumerable.Range(0, 100).Select(x => new ItemWithWidthAndMeasureArrangeCount(x)).ToList();

            var (target, scroll, itemsControl) = 
                CreateTarget<ItemsControl, VirtualizingStackPanelCountingMeasureArrange>(
                    items: items,
                    itemTemplate: CanvasWithWidthTemplate, 
                    orientation: Orientation.Horizontal,
                    bufferFactor: 0.5d);

            // scroll a bit down so we are not near the start of the list
            scroll.Offset = new Vector(200, 0);
            Layout(target);

            Assert.True(target.FirstRealizedIndex == 15,
                $"Should show items from 20 to 30 (so 15 to 35 including additional items) but first realized index was {target.FirstRealizedIndex}");

            // reset counters
            target.ResetMeasureArrangeCounters();
            // shows 20 items, each is 10 high.
            // visible are 10 => need to scroll down 100px until the next 5 (visible*BufferFactor) additional items are added.
            // until then no measure-arrange call should happen

            var initialFirstRealizedIndex = target.FirstRealizedIndex;
            var count = 0;
            // Scroll down until the extended viewport bounds are reached
            while (target.FirstRealizedIndex >= 15)
            {
                scroll.Offset = new Vector(scroll.Offset.X - 5, 0);
                Layout(target);
                count++;
                if (count > 1000)
                    throw new InvalidOperationException("infinite scroll detected");
            }

            // Assert
            Assert.True(target.Measured == 1, "should be measured only once");
            Assert.True(target.Arranged == 1, "should be arranged only once");

            // the last 5 additional items will be reused when scrolling up, but the remaining 10 visible + 5 additional not touched at all
            var expectedUntouchedItems = items.Skip(initialFirstRealizedIndex + 1).Take(15).ToList();
            foreach (var itm in expectedUntouchedItems)
            {
                Assert.True(itm.Measured == 0, $"{itm.Caption} should not be measured but was {itm.Measured} times");
                Assert.True(itm.Arranged == 0, $"{itm.Caption} should not be arranged but was {itm.Arranged} times");
            }

            // now that we scrolled up to index 19, items 18,17,16,15 and 14 should be the "additional" ones
            var newAdditionalItems = items.Skip(initialFirstRealizedIndex - 6).Take(6);
            foreach (var itm in newAdditionalItems)
            {
                Assert.True(itm.Measured == 1, $"{itm.Caption} should be measured but was {itm.Measured} times");
                Assert.True(itm.Arranged == 1, $"{itm.Caption} should be measured but was {itm.Arranged} times");
            }
        }

        [Fact]
        public void Scrolling_Right_To_End_Of_List_Only_Measures_Once_When_Last_Item_Is_Reached()
        {
            using var app = App();

            var items = Enumerable.Range(0, 100).Select(x => new ItemWithWidthAndMeasureArrangeCount(x)).ToList();

            var (target, scroll, itemsControl) = 
                CreateTarget<ItemsControl, VirtualizingStackPanelCountingMeasureArrange>(
                    items: items,
                    itemTemplate: CanvasWithWidthTemplate,
                    orientation: Orientation.Horizontal,
                    bufferFactor: 0.5d);

            // scroll a bit down so we are near the end of the list
            scroll.Offset = new Vector(800, 0); // so we render 75 to 95 with a buffer size of 5
            Layout(target);

            Assert.True(target.LastRealizedIndex == 94,
                $"Should show 20 items but last realized index was {target.LastRealizedIndex}");

            // reset counters
            target.ResetMeasureArrangeCounters();
            // shows 20 items, each is 10 high.
            // visible are 10 => need to scroll down 100px until the next 5 (visible*BufferFactor) additional items are added.
            // until then no measure-arrange call should happen

            var initialLastRealizedIndex = target.LastRealizedIndex;

            var count = 0;
            // Scroll down until we reached the very last item
            while (target.LastRealizedIndex < 99)
            {
                scroll.Offset = new Vector(scroll.Offset.X + 5, 0);
                Layout(target);
                count++;
                if (count > 1000)
                    throw new InvalidOperationException("infinite scroll detected");
            }

            // Assert
            Assert.True(target.Measured == 1, "should be measured only once even though we are at the end of the list");
            Assert.True(target.Arranged == 1, "should be arranged only once even though we are at the end of the list");

            // the first 5 additional items will be reused when scrolling down, but the remaining 10 visible + 5 additional not touched at all
            var expectedUntouchedItems =
                items.Skip(initialLastRealizedIndex + 1 - 15).Take(15).ToList();
            foreach (var itm in expectedUntouchedItems)
            {
                Assert.True(itm.Measured == 0, $"{itm.Caption} should not be measured but was {itm.Measured} times");
                Assert.True(itm.Arranged == 0, $"{itm.Caption} should not be arranged but was {itm.Arranged} times");
            }

            var newAdditionalItems = items.Skip(initialLastRealizedIndex + 1).Take(5);
            foreach (var itm in newAdditionalItems)
            {
                Assert.True(itm.Measured == 1, $"{itm.Caption} should be measured but was {itm.Measured} times");
                Assert.True(itm.Arranged == 1, $"{itm.Caption} should be measured but was {itm.Arranged} times");
            }
        }

        [Fact]
        public void Scrolling_Left_To_Start_Of_List_Only_Measures_Once_When_First_Item_Is_Reached()
        {
            using var app = App();

            var items = Enumerable.Range(0, 100).Select(x => new ItemWithWidthAndMeasureArrangeCount(x)).ToList();

            var (target, scroll, itemsControl) = 
                CreateTarget<ItemsControl, VirtualizingStackPanelCountingMeasureArrange>(
                    items: items,
                    itemTemplate: CanvasWithWidthTemplate, 
                    orientation: Orientation.Horizontal,
                    bufferFactor: 0.5d);

            // scroll a bit down so we are not near the start of the list
            scroll.Offset = new Vector(105, 0);
            Layout(target);

            Assert.True(target.FirstRealizedIndex == 5,
                $"Should show items from 10 to 20 (so 5 to 25 including additional items) but first realized index was {target.FirstRealizedIndex}");

            // reset counters
            target.ResetMeasureArrangeCounters();
            // shows 20 items, each is 10 high.
            // visible are 10 => need to scroll down 100px until the next 5 (visible*BufferFactor) additional items are added.
            // until then no measure-arrange call should happen

            var count = 0;
            // Scroll down until the extended viewport bounds are reached
            while (target.FirstRealizedIndex > 0)
            {
                scroll.Offset = new Vector(scroll.Offset.X - 5, 0);
                Layout(target);
                count++;
                if (count > 1000)
                    throw new InvalidOperationException("infinite scroll detected");
            }

            // Assert
            Assert.True(target.Measured == 1, "should be measured only once even though we are at the start of the list");
            Assert.True(target.Arranged == 1, "should be arranged only once even though we are at the start of the list");

            // only the 5 items coming into the extended viewport are measured, the realized items are reused
            var expectedMeasuredItems = items.Take(5).ToList();
            foreach (var itm in expectedMeasuredItems)
            {
                Assert.True(itm.Measured == 1, $"{itm.Caption} should be measured but was {itm.Measured} times");
                Assert.True(itm.Arranged == 1, $"{itm.Caption} should be arranged but was {itm.Arranged} times");
            }

            var untouchedItems = items.Skip(5).ToList();
            foreach (var itm in untouchedItems)
            {
                Assert.True(itm.Measured == 0, $"{itm.Caption} should not be measured but was {itm.Measured} times");
                Assert.True(itm.Arranged == 0, $"{itm.Caption} should not be measured but was {itm.Arranged} times");
            }
        }

        [Fact]
        public void Replacing_Panel_Releases_Generated_Containers()
        {
            using var app = App();
            var (panel, _, list) = CreateTarget();
            var rows = list.GetRealizedContainers().ToArray();
            Assert.NotEmpty(rows);

            list.ItemsPanel = new FuncTemplate<Panel?>(() => new VirtualizingStackPanel());
            Layout(list);

            Assert.Empty(panel.Children);
            Assert.All(rows, row => Assert.Null(row.Parent));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Insert_Before_Selection_Updates_The_Active_Index_Once(bool detached)
        {
            using var app = App();
            var items = new ObservableCollection<ListBoxItem>(
                Enumerable.Range(0, 100).Select(_ => new ListBoxItem { Template = ListBoxItemTemplate() }));
            var (panel, scroll, list) = CreateTarget<ListBox, VirtualizingStackPanel>(items: items);
            list.AutoScrollToSelectedItem = false;
            list.SelectedIndex = 5;
            var selected = items[5];
            if (detached)
            {
                Assert.True(items[6].Focus());
                scroll.Offset = new Vector(0, 200);
                Layout(panel);
                Assert.Null(selected.VisualParent);
            }

            items.Insert(0, new ListBoxItem { Template = ListBoxItemTemplate() });
            Layout(panel);

            Assert.Equal(6, list.SelectedIndex);
            Assert.Equal(6, list.IndexFromContainer(selected));
            Assert.Same(selected, KeyboardNavigation.GetTabOnceActiveElement(list));
        }

        [Fact]
        public void Selection_On_A_Detached_Own_Container_Updates_The_List()
        {
            using var app = App();
            var items = Enumerable.Range(0, 100).Select(_ => new ListBoxItem { Template = ListBoxItemTemplate() }).ToArray();
            var (panel, scroll, list) = CreateTarget<ListBox, VirtualizingStackPanel>(items: items);
            list.AutoScrollToSelectedItem = false;
            scroll.Offset = new Vector(0, 200);
            Layout(panel);
            Assert.Null(items[5].VisualParent);

            items[5].IsSelected = true;
            Layout(panel);

            Assert.Equal(5, list.SelectedIndex);
            Assert.Equal(20, panel.FirstRealizedIndex);
            Assert.Same(items[5], KeyboardNavigation.GetTabOnceActiveElement(list));
        }

        [Fact]
        public void Moving_A_Detached_Own_Container_Updates_Its_NthChild_Style()
        {
            using var app = App();
            var items = new ObservableCollection<ListBoxItem>(
                Enumerable.Range(0, 100).Select(_ => new ListBoxItem { Template = ListBoxItemTemplate() }));
            var style = new Style(x => x.OfType<ListBoxItem>().NthChild(2, 0))
            {
                Setters = { new Setter(TemplatedControl.BackgroundProperty, Brushes.Red) },
            };
            var (panel, scroll, list) = CreateTarget<ListBox, VirtualizingStackPanel>(items: items, styles: new[] { style });
            var moved = items[5];
            Assert.Same(Brushes.Red, moved.Background);
            scroll.Offset = new Vector(0, 200);
            Layout(panel);
            Assert.Null(moved.VisualParent);

            items.Move(5, 6);
            Layout(panel);
            Assert.Equal(6, list.IndexFromContainer(moved));
            scroll.Offset = default;
            Layout(panel);

            Assert.Same(moved, list.ContainerFromIndex(6));
            Assert.Null(moved.Background);
            Assert.Same(Brushes.Red, items[5].Background);
        }

        [Fact]
        public void Replacement_Panel_Prepares_Previously_Detached_Own_Containers()
        {
            using var app = App();
            var items = Enumerable.Range(0, 100).Select(_ => new ListBoxItem { Template = ListBoxItemTemplate() }).ToArray();
            var (panel, scroll, list) = CreateTarget<ListBox, VirtualizingStackPanel>(items: items);
            scroll.Offset = new Vector(0, 200);
            Layout(panel);
            Assert.Null(items[5].VisualParent);
            var preparations = 0;
            list.ContainerPrepared += (_, e) =>
            {
                if (e.Container == items[5])
                    ++preparations;
            };

            var replacement = new VirtualizingStackPanel();
            list.ItemsPanel = new FuncTemplate<Panel?>(() => replacement);
            Layout(list);
            scroll.Offset = default;
            Layout(list);

            Assert.Same(replacement, items[5].VisualParent);
            Assert.Same(list, items[5].Parent);
            Assert.Equal(1, preparations);
        }

        [Fact]
        public void Replacing_Source_Releases_The_Generated_Tab_Stop()
        {
            using var app = App();
            var style = new Style(x => x.OfType<ListBoxItem>())
            {
                Setters = { new Setter(TemplatedControl.TemplateProperty, ListBoxItemTemplate()) },
            };
            var items = Enumerable.Range(0, 100).Select(i => $"Item {i}").ToArray();
            var (panel, scroll, list) = CreateTarget<ListBox, VirtualizingStackPanel>(items: items, styles: new[] { style });
            list.AutoScrollToSelectedItem = false;
            list.SelectedIndex = 5;
            scroll.Offset = new Vector(0, 200);
            Layout(panel);
            Assert.Same(list.ContainerFromIndex(5), KeyboardNavigation.GetTabOnceActiveElement(list));

            list.ItemsSource = items.ToArray();
            Layout(panel);

            Assert.Null(list.ContainerFromIndex(5));
            Assert.Null(KeyboardNavigation.GetTabOnceActiveElement(list));
        }

        [Fact]
        public void Replacing_Source_Preserves_Active_Container_Index_And_Position()
        {
            using var app = App();
            var items = Enumerable.Range(0, 100).Select(_ => new ListBoxItem { Template = ListBoxItemTemplate() }).ToArray();
            var (panel, scroll, list) = CreateTarget<ListBox, VirtualizingStackPanel>(items: items);
            list.AutoScrollToSelectedItem = false;
            list.SelectedIndex = 5;
            scroll.Offset = new Vector(0, 200);
            Layout(panel);

            list.ItemsSource = items.ToArray();
            Layout(panel);
            scroll.Offset = default;
            Layout(panel);

            Assert.Equal(5, list.IndexFromContainer(items[5]));
            Assert.Equal(50, items[5].Bounds.Top);
            list.SelectedIndex = 6;
            Layout(panel);
            Assert.Same(panel, items[5].VisualParent);
        }

        [Fact]
        public void Locally_Hidden_Generated_Container_Does_Not_Hide_The_Next_Item()
        {
            using var app = App();
            var style = new Style(x => x.OfType<ListBoxItem>())
            {
                Setters = { new Setter(TemplatedControl.TemplateProperty, ListBoxItemTemplate()) },
            };
            var (panel, scroll, list) = CreateTarget<ListBox, VirtualizingStackPanel>(styles: new[] { style });
            list.ContainerPrepared += (_, e) =>
            {
                if (e.Index == 15)
                    e.Container.IsVisible = false;
            };

            scroll.Offset = new Vector(0, 100);
            Layout(panel);
            Assert.False(list.ContainerFromIndex(15)!.IsVisible);
            scroll.Offset = new Vector(0, 500);
            Layout(panel);

            Assert.True(panel.FirstRealizedIndex > 15);
            Assert.All(list.GetRealizedContainers(), c => Assert.True(c.IsVisible));
        }

        [Fact]
        public void Prefix_Measurement_Does_Not_Double_Prepare_Supplied_Containers()
        {
            using var app = App();
            var items = Enumerable.Range(0, 100).Select(_ => new ListBoxItem { Template = ListBoxItemTemplate() }).ToArray();
            var (panel, scroll, list) = CreateTarget<PreparationCountingListBox, VirtualizingStackPanel>(items: items);
            scroll.Offset = new Vector(0, 200);
            Layout(panel);
            Assert.Equal(20, panel.FirstRealizedIndex);
            scroll.Offset = new Vector(0, 190);
            Layout(panel);

            Assert.Same(panel, items[19].VisualParent);
            Assert.Equal(1, list.PreparationsOfRow19);
        }

        private sealed class PreparationCountingListBox : ListBox
        {
            public int PreparationsOfRow19 { get; private set; }

            protected internal override void PrepareContainerForItemOverride(Control container, object? item, int index)
            {
                base.PrepareContainerForItemOverride(container, item, index);
                if (index == 19)
                    ++PreparationsOfRow19;
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Shrinking_Data_Between_Fixed_Rows_Is_Independent_Of_Previous_Jump(bool intermediateJump)
        {
            using var app = App();
            var items = Enumerable.Range(0, 100).Select(i => new ItemWithHeight(i, 500)).ToArray();
            var (panel, scroll, _) = CreateTarget(items: items, itemTemplate: CanvasWithHeightTemplate);
            if (intermediateJump)
            {
                scroll.Offset = new Vector(0, 10000);
                Layout(panel);
            }
            scroll.Offset = new Vector(0, 25000);
            Layout(panel);
            Assert.Equal(50, panel.FirstRealizedIndex);

            // Two headers and every tenth row retain their original height.
            for (var i = 2; i < items.Length; ++i)
            {
                if (i % 10 != 9)
                    items[i].Height = 25;
            }
            Layout(panel);

            Assert.InRange(scroll.Extent.Height, 2500, items.Sum(item => item.Height));
            Assert.Equal(items.Length - 1, panel.LastRealizedIndex);
        }

        [Fact]
        public void Resizing_A_Former_Prefix_Row_Does_Not_Invalidate_A_Later_Local_Edit()
        {
            using var app = App();
            var items = Enumerable.Range(0, 100).Select(i => new ItemWithHeight(i, 10)).ToArray();
            var (panel, scroll, _) = CreateTarget(items: items, itemTemplate: CanvasWithHeightTemplate);
            scroll.Offset = new Vector(0, 500);
            Layout(panel);
            scroll.Offset = new Vector(0, 490);
            Layout(panel);
            Assert.Equal(49, panel.FirstRealizedIndex);

            items[49].Height = 20;
            Layout(panel);
            scroll.Offset = new Vector(0, 510);
            Layout(panel);
            var anchor = panel.ContainerFromIndex(50)!;
            items[50].Height = 30;
            Layout(panel);

            Assert.Equal(50, panel.FirstRealizedIndex);
            Assert.Same(anchor, panel.ContainerFromIndex(50));
            Assert.Equal(510, anchor.Bounds.Top);
        }

        [Fact]
        public void Local_Resize_Matching_Header_Height_After_Width_Change_Preserves_Origin()
        {
            using var app = App();
            var items = Enumerable.Range(0, 100).Select(i => new ItemWithHeight(i, i < 2 ? 25 : 50)).ToArray();
            var (panel, scroll, list) = CreateUnrootedTarget<ItemsControl>(
                items: items, itemTemplate: CanvasWithHeightTemplate);
            var root = CreateRoot(list, clientSize: new Size(100, 150));
            root.LayoutManager.ExecuteInitialLayoutPass();
            scroll.Offset = new Vector(0, 1000);
            Layout(panel);
            root.ClientSize = new Size(75, 150);
            root.InvalidateMeasure();
            Layout(panel);
            var index = panel.FirstRealizedIndex;
            var anchor = panel.ContainerFromIndex(index)!;
            var position = anchor.Bounds.Top - scroll.Offset.Y;

            items[index + 1].Height = 25;
            Layout(panel);

            Assert.Equal(index, panel.FirstRealizedIndex);
            Assert.Same(anchor, panel.ContainerFromIndex(index));
            Assert.Equal(position, anchor.Bounds.Top - scroll.Offset.Y);
        }

        [Fact]
        public void Bulk_Resize_To_An_Existing_Row_Height_After_Width_Change_Updates_Origin()
        {
            using var app = App();
            var items = Enumerable.Range(0, 100).Select(i => new ItemWithHeight(i, i == 21 ? 25 : 50)).ToArray();
            var (panel, scroll, list) = CreateUnrootedTarget<ItemsControl>(
                items: items, itemTemplate: CanvasWithHeightTemplate);
            var root = CreateRoot(list, clientSize: new Size(100, 150));
            root.LayoutManager.ExecuteInitialLayoutPass();
            scroll.Offset = new Vector(0, 1000);
            Layout(panel);
            root.ClientSize = new Size(75, 150);
            root.InvalidateMeasure();
            Layout(panel);
            Assert.Equal(20, panel.FirstRealizedIndex);

            foreach (var item in items)
                item.Height = 25;
            Layout(panel);

            Assert.Equal(40, panel.FirstRealizedIndex);
            Assert.Equal(2500, scroll.Extent.Height);
        }

        [Fact]
        public void Fixed_Anchor_With_Width_And_Bulk_Resize_Then_Local_Edit()
        {
            using var app = App();
            var items = Enumerable.Range(0, 100).Select(i => new ItemWithHeight(i, 50)).ToArray();
            var (panel, scroll, list) = CreateUnrootedTarget<ItemsControl>(
                items: items, itemTemplate: CanvasWithHeightTemplate);
            var root = CreateRoot(list);
            root.LayoutManager.ExecuteInitialLayoutPass();
            scroll.Offset = new Vector(0, 1000);
            Layout(panel);
            root.ClientSize = new Size(75, 100);
            root.InvalidateMeasure();
            for (var i = 0; i < items.Length; ++i)
                if (i != 20)
                    items[i].Height = 25;
            Layout(panel);
            Assert.Equal(20, panel.FirstRealizedIndex);
            items[21].Height = 30;
            Layout(panel);
            Assert.Equal(20, panel.FirstRealizedIndex);
            Assert.Equal(1000, scroll.Offset.Y);
        }

        [Fact]
        public void Replacing_The_Predecessor_Preserves_Bulk_Resize_Detection()
        {
            using var app = App();
            var items = new ObservableCollection<ItemWithHeight>(
                Enumerable.Range(0, 200).Select(i => new ItemWithHeight(i, 50)));
            var (panel, scroll, _) = CreateTarget(items: items, itemTemplate: CanvasWithHeightTemplate);
            scroll.Offset = new Vector(0, 2500);
            Layout(panel);
            Assert.Equal(50, panel.FirstRealizedIndex);
            items[49] = new ItemWithHeight(49, 50);
            Layout(panel);
            for (var i = 2; i < items.Count; ++i)
                if (i != 24)
                    items[i].Height = 25;
            Layout(panel);
            Assert.InRange(panel.FirstRealizedIndex, 97, 100);
        }

        [Theory]
        [InlineData(50, 25)]
        [InlineData(25, 50)]
        [InlineData(200, 25)]
        public void Resize_Affecting_Only_Narrow_Layout(int initialHeight, int newHeight)
        {
            using var app = App();
            var items = Enumerable.Range(0, 100).Select(i => new ItemWithHeight(i, initialHeight)).ToArray();
            var template = new FuncDataTemplate<ItemWithHeight>((_, _) =>
                new NarrowLayoutRow { [!Layoutable.MinHeightProperty] = new Binding("Height") });
            var (panel, scroll, list) = CreateUnrootedTarget<ItemsControl>(
                items: items, itemTemplate: template);
            var root = CreateRoot(list);
            root.LayoutManager.ExecuteInitialLayoutPass();
            var offset = 20 * Math.Max(50, initialHeight);
            scroll.Offset = new Vector(0, offset);
            Layout(panel);
            root.ClientSize = new Size(75, 100);
            root.InvalidateMeasure();
            Layout(panel);
            Assert.Equal(20, panel.FirstRealizedIndex);
            foreach (var item in items)
                item.Height = newHeight;
            Layout(panel);
            var extent = items.Length * newHeight;
            Assert.Equal(Math.Min(offset, extent - 100) / newHeight, panel.FirstRealizedIndex);
            Assert.Equal(extent, scroll.Extent.Height);
        }

        private sealed class NarrowLayoutRow : Control
        {
            protected override Size MeasureOverride(Size availableSize) =>
                new(availableSize.Width, availableSize.Width >= 100 ? 50 : 0);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Prefix_Measurements_Respect_Index_Dependent_MinHeight(bool fromEnd)
        {
            using var app = App();
            var items = Enumerable.Range(0, 100).Select(i => new ItemWithHeight(i, 10)).ToArray();
            var style = new Style(x => fromEnd ?
                x.OfType<ContentPresenter>().NthLastChild(2, 0) :
                x.OfType<ContentPresenter>().NthChild(2, 1))
            {
                Setters = { new Setter(Layoutable.MinHeightProperty, 20d) },
            };
            var (panel, scroll, _) = CreateTarget(items: items, itemTemplate: CanvasWithHeightTemplate,
                styles: new[] { style });
            Assert.Equal(20, panel.ContainerFromIndex(0)!.DesiredSize.Height);
            scroll.Offset = new Vector(0, 300);
            Layout(panel);
            var first = panel.FirstRealizedIndex;
            var anchor = panel.ContainerFromIndex(first)!;
            var before = anchor.Bounds.Top;

            // Both values are below the styled minimum, so the prefix is unchanged.
            items[0].Height = 15;
            items[first].Height = 60;
            Layout(panel);

            Assert.Same(anchor, panel.ContainerFromIndex(first));
            Assert.Equal(before, anchor.Bounds.Top);
            Assert.Equal(300, scroll.Offset.Y);
        }

        [Fact]
        public void Styling_A_Prefix_Sample_Does_Not_Select_Or_Prepare_It()
        {
            using var app = App();
            var template = new Style(x => x.OfType<ListBoxItem>())
            {
                Setters = { new Setter(TemplatedControl.TemplateProperty, ListBoxItemTemplate()) },
            };
            var selected = new Style(x => x.OfType<ListBoxItem>().NthChild(0, 20))
            {
                Setters = { new Setter(ListBoxItem.IsSelectedProperty, true) },
            };
            var (panel, scroll, list) = CreateTarget<ListBox, VirtualizingStackPanel>(
                styles: new[] { template, selected });
            list.AutoScrollToSelectedItem = false;
            var prepared = 0;
            var selectionChanges = 0;
            list.SelectionChanged += (_, _) => ++selectionChanges;
            list.ContainerPrepared += (_, e) => { if (e.Index == 19) ++prepared; };
            scroll.Offset = new Vector(0, 200);
            Layout(panel);

            Assert.Equal(20, panel.FirstRealizedIndex);
            Assert.Equal(-1, list.SelectedIndex);
            Assert.Equal(0, selectionChanges);
            Assert.Equal(0, prepared);
            scroll.Offset = new Vector(0, 190);
            Layout(panel);
            Assert.Same(panel, panel.ContainerFromIndex(19)!.VisualParent);
            Assert.Equal(1, prepared);
        }

        [Fact]
        public void Local_Resize_With_ContainerPrepared_Margins_Preserves_The_Anchor()
        {
            using var app = App();
            var (panel, scroll, list) = CreateUnrootedTarget<ItemsControl>();
            list.ContainerPrepared += (_, e) => e.Container.Margin = new Thickness(0, 5);
            list.ContainerClearing += (_, e) => e.Container.ClearValue(Layoutable.MarginProperty);
            var root = CreateRoot(list);
            root.LayoutManager.ExecuteInitialLayoutPass();
            scroll.Offset = new Vector(0, 400);
            Layout(panel);
            var anchor = panel.ContainerFromIndex(20)!;
            var before = anchor.Bounds.Top;

            anchor.Height = 40;
            Layout(panel);

            Assert.Same(anchor, panel.ContainerFromIndex(20));
            Assert.Equal(before, anchor.Bounds.Top);
            Assert.Equal(400, scroll.Offset.Y);
        }

        [Fact]
        public void Local_Resize_With_ContainerPrepared_Heights_Preserves_The_Anchor()
        {
            using var app = App();
            var (panel, scroll, list) = CreateUnrootedTarget<ItemsControl>();
            list.ContainerPrepared += (_, e) => e.Container.Height = 50;
            list.ContainerClearing += (_, e) => e.Container.ClearValue(Layoutable.HeightProperty);
            var root = CreateRoot(list);
            root.LayoutManager.ExecuteInitialLayoutPass();
            scroll.Offset = new Vector(0, 1000);
            Layout(panel);
            var anchor = list.ContainerFromIndex(20)!;

            anchor.Height = 100;
            Layout(panel);

            Assert.Same(anchor, list.ContainerFromIndex(20));
            Assert.Equal(1000, anchor.Bounds.Top);
            Assert.Equal(1000, scroll.Offset.Y);
        }

        [Fact]
        public void Same_Size_Prefix_Replacement_And_Local_Shrink_Preserve_Viewport()
        {
            using var app = App();
            var items = new ObservableCollection<ItemWithHeight>(
                Enumerable.Range(0, 100).Select(i => new ItemWithHeight(i, 500)));
            var (panel, scroll, _) = CreateTarget(items: items, itemTemplate: CanvasWithHeightTemplate);
            scroll.Offset = new Vector(0, 25000);
            Layout(panel);
            Assert.Equal(50, panel.FirstRealizedIndex);

            items[10] = new ItemWithHeight(10, 500);
            items[50].Height = 25;
            Layout(panel);

            Assert.Equal(25000, scroll.Offset.Y);
            Assert.Equal(50, panel.FirstRealizedIndex);
        }

        [Fact]
        public void Tab_Follows_The_Anchor_Of_A_Replacement_Selection_Model()
        {
            using var app = App();
            var items = Enumerable.Range(0, 100).Select(_ => new ListBoxItem { Template = ListBoxItemTemplate() }).ToArray();
            var (panel, scroll, list) = CreateUnrootedTarget<ListBox>(items: items);
            var button = new Button();
            var root = CreateRoot(new DockPanel { Children = { button, list } });
            new KeyboardNavigationHandler().SetOwner(root);
            root.LayoutManager.ExecuteInitialLayoutPass();
            list.AutoScrollToSelectedItem = false;
            list.SelectedIndex = 5;
            Assert.True(button.Focus());
            scroll.Offset = new Vector(0, 200);
            Layout(panel);

            list.Selection = new SelectionModel<object> { SelectedIndex = 6 };
            Layout(panel);
            button.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Tab });

            Assert.Same(items[6], root.FocusManager.GetFocusedElement());
        }

        private static IReadOnlyList<int> GetRealizedIndexes(VirtualizingStackPanel target, ItemsControl itemsControl)
        {
            return target.GetRealizedElements()
                .Select(x => x is null ? -1 : itemsControl.IndexFromContainer((Control)x))
                .ToList();
        }

        private static void AssertRealizedItems(
            VirtualizingStackPanel target,
            ItemsControl itemsControl,
            int firstIndex,
            int count)
        {
            Assert.All(target.GetRealizedContainers()!, x => Assert.Same(target, x.VisualParent));
            Assert.All(target.GetRealizedContainers()!, x => Assert.Same(itemsControl, x.Parent));

            var childIndexes = target.GetRealizedContainers()!
                .Select(x => itemsControl.IndexFromContainer(x))
                .Where(x => x >= 0)
                .OrderBy(x => x)
                .ToList();
            Assert.Equal(Enumerable.Range(firstIndex, count), childIndexes);

            var visibleChildren = target.Children
                .Where(x => x.IsVisible)
                .ToList();
            Assert.Equal(count, visibleChildren.Count);
        }

        private static void AssertRealizedControlItems<TContainer>(
            VirtualizingStackPanel target,
            ItemsControl itemsControl,
            int firstIndex,
            int count)
        {
            Assert.All(target.GetRealizedContainers()!, x => Assert.IsType<TContainer>(x));
            Assert.All(target.GetRealizedContainers()!, x => Assert.Same(target, x.VisualParent));
            Assert.All(target.GetRealizedContainers()!, x => Assert.Same(itemsControl, x.Parent));

            var childIndexes = target.GetRealizedContainers()!
                .Select(x => itemsControl.IndexFromContainer(x))
                .Where(x => x >= 0)
                .OrderBy(x => x)
                .ToList();
            Assert.Equal(Enumerable.Range(firstIndex, count), childIndexes);
        }
        private static (VirtualizingStackPanel, ScrollViewer, ItemsControl) CreateTarget(
            IEnumerable<object>? items = null,
            Optional<IDataTemplate?> itemTemplate = default,
            IEnumerable<Style>? styles = null,
            Orientation orientation = Orientation.Vertical,
            double bufferFactor = 0.0d)
        {
            return CreateTarget<ItemsControl, VirtualizingStackPanel>(
                items: items,
                itemTemplate: itemTemplate,
                styles: styles,
                orientation: orientation,
                bufferFactor: bufferFactor);
        }


        private static (TStackPanel, ScrollViewer, T) CreateTarget<T, TStackPanel>(
            IEnumerable<object>? items = null,
            Optional<IDataTemplate?> itemTemplate = default,
            IEnumerable<Style>? styles = null,
            Orientation orientation = Orientation.Vertical,
            double bufferFactor = 0.0d)
                where T : ItemsControl, new()
                where TStackPanel : VirtualizingStackPanel, new()
        {
            var (target, scroll, itemsControl) = CreateUnrootedTarget<T, TStackPanel>(items, itemTemplate, orientation, bufferFactor: bufferFactor);

            var root = CreateRoot(itemsControl, styles: styles);

            root.LayoutManager.ExecuteInitialLayoutPass();

            return (target, scroll, itemsControl);
        }

        private static (VirtualizingStackPanel, ScrollViewer, T) CreateUnrootedTarget<T>(
            IEnumerable<object>? items = null,
            Optional<IDataTemplate?> itemTemplate = default,
            Orientation orientation = Orientation.Vertical,
            double bufferFactor = 0.0d)
                where T : ItemsControl, new()
            => CreateUnrootedTarget<T, VirtualizingStackPanel>(items, itemTemplate, orientation, bufferFactor);

        private static (TStackPanel, ScrollViewer, T) CreateUnrootedTarget<T, TStackPanel>(
            IEnumerable<object>? items = null,
            Optional<IDataTemplate?> itemTemplate = default,
            Orientation orientation = Orientation.Vertical,
            double bufferFactor = 0.0d)
                where T : ItemsControl, new()
                where TStackPanel : VirtualizingStackPanel, new()
        {
            var target = new TStackPanel
            {
                Orientation = orientation,
                CacheLength = bufferFactor,
            };

            items ??= new ObservableCollection<string>(Enumerable.Range(0, 100).Select(x => $"Item {x}"));

            var presenter = new ItemsPresenter
            {
                [~ItemsPresenter.ItemsPanelProperty] = new TemplateBinding(ItemsPresenter.ItemsPanelProperty),
            };

            var scroll = new ScrollViewer
            {
                Name = "PART_ScrollViewer",
                Content = presenter,
            };

            if (orientation == Orientation.Horizontal)
            {
                scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
                scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            }

            scroll.Template = ScrollViewerTemplate();

            var itemsControl = new T
            {
                ItemsSource = items,
                Template = new FuncControlTemplate<T>((_, ns) => scroll.RegisterInNameScope(ns)),
                ItemsPanel = new FuncTemplate<Panel?>(() => target),
                ItemTemplate = itemTemplate.GetValueOrDefault(DefaultItemTemplate()),
            };

            return (target, scroll, itemsControl);
        }

        private static TestRoot CreateRoot(
            Control? child,
            Size? clientSize = null,
            IEnumerable<Style>? styles = null)
        {
            var root = new TestRoot(true, child);
            root.ClientSize = clientSize ?? new(100, 100);

            if (styles is not null)
                root.Styles.AddRange(styles);

            return root;
        }

        private static Style CreateIsVisibleBindingStyle()
        {
            return new Style(x => x.OfType<ContentPresenter>())
            {
                Setters =
                {
                    new Setter(Visual.IsVisibleProperty, new Binding("IsVisible")),
                }
            };
        }

        private static IDataTemplate DefaultItemTemplate()
        {
            return new FuncDataTemplate<object>((x, _) => new Canvas { Width = 100, Height = 10 });
        }

        private static void Layout(Control target)
        {
            target.GetLayoutManager()?.ExecuteLayoutPass();
        }

        private static IControlTemplate ListBoxItemTemplate()
        {
            return new FuncControlTemplate<ListBoxItem>((x, ns) =>
                new ContentPresenter
                {
                    Name = "PART_ContentPresenter",
                    Width = 100,
                    Height = 10,
                }.RegisterInNameScope(ns));
        }

        private static IControlTemplate ScrollViewerTemplate()
        {
            return new FuncControlTemplate<ScrollViewer>((x, ns) =>
                new ScrollContentPresenter
                {
                    Name = "PART_ScrollContentPresenter",
                }.RegisterInNameScope(ns));
        }

        private static IControlTemplate ScrollViewerTemplateWithScrollBars()
        {
            return new FuncControlTemplate<ScrollViewer>((_, ns) =>
            {
                var presenter = new ScrollContentPresenter
                {
                    Name = "PART_ScrollContentPresenter",
                }.RegisterInNameScope(ns);

                var horizontalScrollBar = new ScrollBar
                {
                    Name = "PART_HorizontalScrollBar",
                    Orientation = Orientation.Horizontal,
                    VerticalAlignment = VerticalAlignment.Bottom
                }.RegisterInNameScope(ns);

                var verticalScrollBar = new ScrollBar
                {
                    Name = "PART_VerticalScrollBar",
                    Orientation = Orientation.Vertical,
                    HorizontalAlignment = HorizontalAlignment.Right
                }.RegisterInNameScope(ns);

                return new Panel { Children = { presenter, horizontalScrollBar, verticalScrollBar } };
            });
        }

        private static IDisposable App() => UnitTestApplication.Start(TestServices.RealFocus);

        private class ItemWithHeight : NotifyingBase
        {
            private double _height;

            public ItemWithHeight(int index, double height = 10)
            {
                Caption = $"Item {index}";
                Height = height;
            }

            public string Caption { get; set; }

            public double Height
            {
                get => _height;
                set => SetField(ref _height, value);
            }
        }

        private class ItemWithWidth : NotifyingBase
        {
            private double _width;

            public ItemWithWidth(int index, double width = 10)
            {
                Caption = $"Item {index}";
                Width = width;
            }

            public string Caption { get; set; }

            public double Width
            {
                get => _width;
                set => SetField(ref _width, value);
            }
        }

        private class ItemWithIsVisible : NotifyingBase
        {
            private bool _isVisible = true;

            public ItemWithIsVisible(int index)
            {
                Caption = $"Item {index}";
            }

            public string Caption { get; set; }

            public bool IsVisible
            {
                get => _isVisible;
                set => SetField(ref _isVisible, value);
            }
        }

        private class ResettingCollection : List<string>, INotifyCollectionChanged
        {
            public ResettingCollection(IEnumerable<string> items)
            {
                AddRange(items);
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

        private class NonRecyclingItemsControl : ItemsControl
        {
            protected override Type StyleKeyOverride => typeof(ItemsControl);

            protected internal override bool NeedsContainerOverride(object? item, int index, out object? recycleKey)
            {
                recycleKey = null;
                return true;
            }
        }

        private interface ICountMeasureArrangeCalls
        {
            int Measured { get; set; }
            int Arranged { get; set; }
        }

        [DebuggerDisplay("{DebuggerDisplay}")]
        private class ItemWithHeightAndMeasureArrangeCount : ItemWithHeight, ICountMeasureArrangeCalls
        {
            public ItemWithHeightAndMeasureArrangeCount(int index, double height = 10) : base(index, height)
            {
            }

            public int Measured { get; set; }
            public int Arranged { get; set; }

            private string DebuggerDisplay => $"{Caption} (height: {Height} m:{Measured} a: {Arranged})";
        }

        [DebuggerDisplay("{DebuggerDisplay}")]
        private class ItemWithWidthAndMeasureArrangeCount : ItemWithWidth, ICountMeasureArrangeCalls
        {
            public ItemWithWidthAndMeasureArrangeCount(int index, double width = 10) : base(index, width)
            {
            }

            public int Measured { get; set; }
            public int Arranged { get; set; }

            private string DebuggerDisplay => $"{Caption} (width: {Width} m:{Measured} a: {Arranged})";
        }


        private class VirtualizingStackPanelCountingMeasureArrange : VirtualizingStackPanel
        {
            public int Measured { get; set; }
            public int Arranged { get; set; }

            public void ResetMeasureArrangeCounters()
            {
                // reset counters
                Measured = 0;
                Arranged = 0;
                foreach (var itm in Items.OfType<ICountMeasureArrangeCalls>())
                {
                    itm.Measured = 0;
                    itm.Arranged = 0;
                }
            }

            protected override Size MeasureOverride(Size availableSize)
            {
                Measured++;
                return base.MeasureOverride(availableSize);
            }

            protected override Size ArrangeOverride(Size finalSize)
            {
                Arranged++;
                return base.ArrangeOverride(finalSize);
            }
        }

        private class ConstraintResizingControl(Orientation orientation, bool resizes) : Control
        {
            protected override Size MeasureOverride(Size availableSize)
            {
                var horizontal = orientation == Orientation.Horizontal;
                var crossSize = horizontal ? availableSize.Height : availableSize.Width;
                var size = resizes ? 50 * Math.Ceiling(100 / crossSize) : 50;
                return horizontal ? new Size(size, crossSize) : new Size(crossSize, size);
            }
        }

        private class MeasureCountingControl : Control
        {
            public int MeasureCount { get; set; }

            protected override Size MeasureOverride(Size availableSize)
            {
                ++MeasureCount;
                return base.MeasureOverride(availableSize);
            }
        }

        private class WrappingControl : Control
        {
            protected override Size MeasureOverride(Size availableSize) =>
                new(availableSize.Width, ((ItemWithHeight?)DataContext)?.Height * Math.Ceiling(100 / availableSize.Width) ?? 0);
        }

        private class CanvasCountingMeasureArrangeCalls : Canvas
        {
            protected override Size MeasureOverride(Size availableSize)
            {
                if(DataContext is ICountMeasureArrangeCalls itm)
                    itm.Measured++;

                return base.MeasureOverride(availableSize);
            }

            protected override Size ArrangeOverride(Size finalSize)
            {
                if(DataContext is ICountMeasureArrangeCalls itm)
                    itm.Arranged++;

                return base.ArrangeOverride(finalSize);
            }
        }
    }
}
