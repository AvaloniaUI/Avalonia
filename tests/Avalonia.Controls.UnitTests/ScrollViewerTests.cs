using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.UnitTests;
using Avalonia.VisualTree;
using Moq;
using Xunit;

namespace Avalonia.Controls.UnitTests
{
    public class ScrollViewerTests : ScopedTestBase
    {
        private readonly MouseTestHelper _mouse = new();

        [Fact]
        public void Presenter_Preserves_Owner_Bindings_When_ScrollViewer_Is_Reattached()
        {
            using var app = UnitTestApplication.Start(TestServices.StyledWindow);
            var content = new Border { Width = 200, Height = 200 };
            var target = new ScrollViewer { Content = content };
            var window = new Window { Content = target, Width = 100, Height = 100 };
            window.Show();
            window.LayoutManager.ExecuteInitialLayoutPass();
            var presenter = Assert.IsType<ScrollContentPresenter>(target.Presenter);
            Assert.Same(content, presenter.Child);

            window.Content = null;
            Assert.Same(content, presenter.Child);
            var replacement = new Border { Width = 300, Height = 300 };
            target.Content = replacement;
            Assert.Null(presenter.Child);

            window.Content = target;
            window.LayoutManager.ExecuteLayoutPass();
            Assert.Same(presenter, target.Presenter);
            Assert.Same(replacement, presenter.Child);
            target.Offset = new Vector(0, 20);
            Assert.Equal(target.Offset, presenter.Offset);
            Assert.Equal(20, presenter.Offset.Y);
            window.Close();
        }

        [Fact]
        public void Content_Is_Created()
        {
            var target = new ScrollViewer
            {
                Template = new FuncControlTemplate<ScrollViewer>(CreateTemplate),
                Content = "Foo",
            };

            InitializeScrollViewer(target);

            Assert.IsType<TextBlock>(target.Presenter!.Child);
        }

        [Fact]
        public void Offset_Should_Be_Coerced_To_Viewport()
        {
            var target = new ScrollViewer
            {
                Extent = new Size(20, 20),
                Viewport = new Size(10, 10),
                Offset = new Vector(12, 12)
            };

            Assert.Equal(new Vector(10, 10), target.Offset);
        }

        [Fact]
        public void Setting_Offset_To_NaN_Does_Not_Cause_Infinite_Coerce_Recursion()
        {
            var target = new ScrollViewer
            {
                Template = new FuncControlTemplate<ScrollViewer>(CreateTemplate),
                Content = "Foo",
                Extent = new Size(100, 100),
                Viewport = new Size(10, 10),
            };

            InitializeScrollViewer(target);

            target.Offset = new Vector(0, double.NaN);

            Assert.False(double.IsNaN(target.Offset.X));
            Assert.False(double.IsNaN(target.Offset.Y));
        }

        [Fact]
        public void Test_ScrollToHome()
        {
            var target = new ScrollViewer
            {
                Extent = new Size(50, 50),
                Viewport = new Size(10, 10),
                Offset = new Vector(25, 25)
            };
            target.ScrollToHome();

            Assert.Equal(new Vector(0, 0), target.Offset);
        }

        [Fact]
        public void Test_ScrollToEnd()
        {
            var target = new ScrollViewer
            {
                Extent = new Size(50, 50),
                Viewport = new Size(10, 10),
                Offset = new Vector(25, 25)
            };
            target.ScrollToEnd();

            Assert.Equal(new Vector(0, 40), target.Offset);
        }

        [Fact]
        public void SmallChange_Should_Be_16()
        {
            var target = new ScrollViewer();

            Assert.Equal(new Size(16, 16), target.SmallChange);
        }

        [Fact]
        public void LargeChange_Should_Be_Viewport()
        {
            var target = new ScrollViewer
            {
                Viewport = new Size(104, 143)
            };
            Assert.Equal(new Size(104, 143), target.LargeChange);
        }

        [Fact]
        public void SmallChange_Should_Come_From_ILogicalScrollable_If_Present()
        {
            var child = new Mock<Control>();
            var logicalScroll = child.As<ILogicalScrollable>();

            logicalScroll.Setup(x => x.IsLogicalScrollEnabled).Returns(true);
            logicalScroll.Setup(x => x.ScrollSize).Returns(new Size(12, 43));

            var target = new ScrollViewer
            {
                Template = new FuncControlTemplate<ScrollViewer>(CreateTemplate),
                Content = child.Object,
            };

            InitializeScrollViewer(target);

            Assert.Equal(new Size(12, 43), target.SmallChange);
        }

        [Fact]
        public void LargeChange_Should_Come_From_ILogicalScrollable_If_Present()
        {
            var child = new Mock<Control>();
            var logicalScroll = child.As<ILogicalScrollable>();

            logicalScroll.Setup(x => x.IsLogicalScrollEnabled).Returns(true);
            logicalScroll.Setup(x => x.PageScrollSize).Returns(new Size(45, 67));

            var target = new ScrollViewer
            {
                Template = new FuncControlTemplate<ScrollViewer>(CreateTemplate),
                Content = child.Object,
            };

            InitializeScrollViewer(target);

            Assert.Equal(new Size(45, 67), target.LargeChange);
        }

        [Fact]
        public void Changing_Extent_Should_Raise_ScrollChanged()
        {
            var target = new ScrollViewer();
            var root = new TestRoot(target);
            var raised = 0;

            target.Extent = new Size(100, 100);
            target.Viewport = new Size(50, 50);
            target.Offset = new Vector(10, 10);

            root.LayoutManager.ExecuteInitialLayoutPass();

            target.ScrollChanged += (s, e) =>
            {
                Assert.Equal(new Vector(11, 12), e.ExtentDelta);
                Assert.Equal(default, e.OffsetDelta);
                Assert.Equal(default, e.ViewportDelta);
                ++raised;
            };

            target.Extent = new Size(111, 112);

            Assert.Equal(0, raised);

            root.LayoutManager.ExecuteLayoutPass();

            Assert.Equal(1, raised);
        }

        [Fact]
        public void Changing_Offset_Should_Raise_ScrollChanged()
        {
            var target = new ScrollViewer();
            var root = new TestRoot(target);
            var raised = 0;

            target.Extent = new Size(100, 100);
            target.Viewport = new Size(50, 50);
            target.Offset = new Vector(10, 10);

            root.LayoutManager.ExecuteInitialLayoutPass();

            target.ScrollChanged += (s, e) =>
            {
                Assert.Equal(default, e.ExtentDelta);
                Assert.Equal(new Vector(12, 14), e.OffsetDelta);
                Assert.Equal(default, e.ViewportDelta);
                ++raised;
            };

            target.Offset = new Vector(22, 24);

            Assert.Equal(0, raised);

            root.LayoutManager.ExecuteLayoutPass();

            Assert.Equal(1, raised);
        }

        [Fact]
        public void Changing_Viewport_Should_Raise_ScrollChanged()
        {
            var target = new ScrollViewer();
            var root = new TestRoot(target);
            var raised = 0;

            target.Extent = new Size(100, 100);
            target.Viewport = new Size(50, 50);
            target.Offset = new Vector(10, 10);

            root.LayoutManager.ExecuteInitialLayoutPass();

            target.ScrollChanged += (s, e) =>
            {
                Assert.Equal(default, e.ExtentDelta);
                Assert.Equal(default, e.OffsetDelta);
                Assert.Equal(new Vector(6, 8), e.ViewportDelta);
                ++raised;
            };

            target.Viewport = new Size(56, 58);

            Assert.Equal(0, raised);

            root.LayoutManager.ExecuteLayoutPass();

            Assert.Equal(1, raised);
        }

        [Fact]
        public void Reducing_Extent_Should_Constrain_Offset()
        {
            var target = new ScrollViewer
            {
                Template = new FuncControlTemplate<ScrollViewer>(CreateTemplate),
            };
            var root = new TestRoot(target);
            var raised = 0;

            target.Extent = new (100, 100);
            target.Viewport = new(50, 50);
            target.Offset = new Vector(50, 50);

            root.LayoutManager.ExecuteInitialLayoutPass();

            target.ScrollChanged += (s, e) =>
            {
                Assert.Equal(new Vector(-30, -30), e.ExtentDelta);
                Assert.Equal(new Vector(-30, -30), e.OffsetDelta);
                Assert.Equal(default, e.ViewportDelta);
                ++raised;
            };

            target.Extent = new(70, 70);

            Assert.Equal(0, raised);

            root.LayoutManager.ExecuteLayoutPass();

            Assert.Equal(1, raised);
            Assert.Equal(new Vector(20, 20), target.Offset); 
        }

        [Fact]
        public void Padding_Should_Be_Included_In_Extent()
        {
            const int itemCount = 19;
            const double itemHeight = 32;
            const double padding = 50;
            const double viewportHeight = 200;

            var content = new StackPanel();

            for (var i = 0; i < itemCount; ++i)
            {
                content.Children.Add(new Border { Height = itemHeight });
            }

            var target = new ScrollViewer
            {
                Template = new FuncControlTemplate<ScrollViewer>(CreateTemplate),
                Padding = new Thickness(padding),
                Height = viewportHeight,
                Content = content
            };

            var root = new TestRoot(target);
            root.LayoutManager.ExecuteInitialLayoutPass();

            Assert.Equal(viewportHeight, target.Viewport.Height);
            Assert.Equal(itemCount * itemHeight + 2 * padding, target.Extent.Height);

            // The content is arranged below the top padding and isn't squashed by it.
            Assert.Equal(padding, content.Bounds.Top);
            Assert.Equal(itemCount * itemHeight, content.Bounds.Height);

            target.ScrollToEnd();
            root.LayoutManager.ExecuteLayoutPass();

            Assert.Equal(itemCount * itemHeight + 2 * padding - viewportHeight, target.Offset.Y);

            // Once scrolled to the end, the last item is fully visible and the bottom padding is still displayed below it.
            Assert.Equal(viewportHeight - padding, content.Bounds.Bottom);
        }

        [Fact]
        public void Padding_Should_Not_Make_Content_Scrollable_When_ScrollViewer_Is_Sized_To_Content()
        {
            var target = new ScrollViewer
            {
                Template = new FuncControlTemplate<ScrollViewer>(CreateTemplate),
                Padding = new Thickness(50),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Content = new Border { Width = 100, Height = 100 },
            };

            var root = new TestRoot(target);
            root.LayoutManager.ExecuteInitialLayoutPass();

            // The padding is included in the desired size, so the content still fits exactly.
            Assert.Equal(new Size(200, 200), target.Bounds.Size);
            Assert.Equal(new Size(200, 200), target.Viewport);
            Assert.Equal(new Size(200, 200), target.Extent);
        }

        [Fact]
        public void Hiding_Content_Should_Not_Leave_Content_Scrollable()
        {
            var content = new Border { Height = 100 };
            var target = new ScrollViewer
            {
                Template = new FuncControlTemplate<ScrollViewer>(CreateTemplate),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalAlignment = VerticalAlignment.Top,
                MaxHeight = 300,
                Content = content,
            };

            var root = new TestRoot(target);
            root.LayoutManager.ExecuteInitialLayoutPass();

            Assert.Equal(100, target.Bounds.Height);
            Assert.Equal(100, target.Extent.Height);

            content.IsVisible = false;
            root.LayoutManager.ExecuteLayoutPass();

            // The ScrollViewer collapses to nothing, so there must be nothing to scroll and no Auto scrollbar.
            Assert.Equal(0, target.Viewport.Height);
            Assert.Equal(0, target.Extent.Height);
            Assert.False(GetVerticalScrollBar(target).IsVisible);
        }

        [Fact]
        public void Scroll_Does_Not_Jump_When_Viewport_Becomes_Smaller_While_Dragging_ScrollBar_Thumb()
        {
            var content = new TestContent
            {
                MeasureSize = new Size(1000, 10000),
            };

            var target = new ScrollViewer
            {
                Template = new FuncControlTemplate<ScrollViewer>(CreateTemplate),
                Content = content,
            };
            var root = new TestRoot(target);

            root.LayoutManager.ExecuteInitialLayoutPass();

            Assert.Equal(new Size(1000, 10000), target.Extent);
            Assert.Equal(new Size(1000, 1000), target.Viewport);

            // We're working in absolute coordinates (i.e. relative to the root) and clicking on
            // the center of the vertical thumb.
            var thumb = GetVerticalThumb(target);
            var p = GetRootPoint(thumb, thumb.Bounds.Center);

            // Press the mouse button in the center of the thumb.
            _mouse.Down(thumb, position: p);
            root.LayoutManager.ExecuteLayoutPass();

            // Drag the thumb down 300 pixels.
            _mouse.Move(thumb, p += new Vector(0, 300));
            root.LayoutManager.ExecuteLayoutPass();

            Assert.Equal(new Vector(0, 3000), target.Offset);
            Assert.Equal(300, thumb.Bounds.Top);

            // Now the extent changes from 10,000 to 5000.
            content.MeasureSize /= 2;
            content.InvalidateMeasure();
            root.LayoutManager.ExecuteLayoutPass();

            // Due to the extent change, the thumb moves down but the value remains the same.
            Assert.Equal(600, thumb.Bounds.Top);
            Assert.Equal(new Vector(0, 3000), target.Offset);

            // Drag the thumb down another 100 pixels.
            _mouse.Move(thumb, p += new Vector(0, 100));
            root.LayoutManager.ExecuteLayoutPass();

            // The drag should not cause the offset/thumb to jump *up* to the current absolute
            // mouse position, i.e. it should move down in the direction of the drag even if the
            // absolute mouse position is now above the thumb.
            Assert.Equal(700, thumb.Bounds.Top);
            Assert.Equal(new Vector(0, 3500), target.Offset);
        }

        [Fact]
        public void Thumb_Does_Not_Become_Detached_From_Mouse_Position_When_Scrolling_Past_The_Start()
        {
            var content = new TestContent();
            var target = new ScrollViewer
            {
                Template = new FuncControlTemplate<ScrollViewer>(CreateTemplate),
                Content = content,
            };
            var root = new TestRoot(target);

            root.LayoutManager.ExecuteInitialLayoutPass();

            Assert.Equal(new Size(1000, 2000), target.Extent);
            Assert.Equal(new Size(1000, 1000), target.Viewport);

            // We're working in absolute coordinates (i.e. relative to the root) and clicking on
            // the center of the vertical thumb.
            var thumb = GetVerticalThumb(target);
            var p = GetRootPoint(thumb, thumb.Bounds.Center);

            // Press the mouse button in the center of the thumb.
            _mouse.Down(thumb, position: p);
            root.LayoutManager.ExecuteLayoutPass();

            // Drag the thumb down 100 pixels.
            _mouse.Move(thumb, p += new Vector(0, 100));
            root.LayoutManager.ExecuteLayoutPass();

            Assert.Equal(new Vector(0, 200), target.Offset);
            Assert.Equal(100, thumb.Bounds.Top);

            // Drag the thumb up 200 pixels - 100 pixels past the top of the scrollbar.
            _mouse.Move(thumb, p -= new Vector(0, 200));
            root.LayoutManager.ExecuteLayoutPass();

            Assert.Equal(new Vector(0, 0), target.Offset);
            Assert.Equal(0, thumb.Bounds.Top);

            // Drag the thumb back down 200 pixels.
            _mouse.Move(thumb, p += new Vector(0, 200));
            root.LayoutManager.ExecuteLayoutPass();

            // We should now be back in the state after we first scrolled down 100 pixels.
            Assert.Equal(new Vector(0, 200), target.Offset);
            Assert.Equal(100, thumb.Bounds.Top);
        }

        [Fact]
        public void Deferred_Scrolling_Defers_Scrolling_Until_Pointer_Up()
        {
            var content = new TestContent();
            var target = new ScrollViewer
            {
                Template = new FuncControlTemplate<ScrollViewer>(CreateTemplate),
                IsDeferredScrollingEnabled = true,
                Content = content,
            };
            var root = new TestRoot(target);

            root.LayoutManager.ExecuteInitialLayoutPass();

            // We're working in absolute coordinates (i.e. relative to the root) and clicking on
            // the center of the vertical thumb.
            var thumb = GetVerticalThumb(target);
            var p = GetRootPoint(thumb, thumb.Bounds.Center);

            Assert.Equal(Vector.Zero, target.Offset);
            Assert.Equal(0, thumb.Bounds.Top);

            // Press the mouse button in the center of the thumb.
            _mouse.Down(thumb, position: p);
            root.LayoutManager.ExecuteLayoutPass();

            // Drag the thumb down 100 pixels.
            _mouse.Move(thumb, p += new Vector(0, 100));
            root.LayoutManager.ExecuteLayoutPass();

            Assert.Equal(Vector.Zero, target.Offset); // no change to scroll...
            Assert.Equal(100, thumb.Bounds.Top); // ...but the Thumb has moved

            // Release the mouse
            _mouse.Up(thumb, position: p);

            Assert.Equal(new Vector(0, 200), target.Offset);
            Assert.Equal(100, thumb.Bounds.Top);
        }

        [Fact]
        public void BringIntoViewOnFocusChange_Scrolls_Child_Control_Into_View_When_Focused()
        {
            using var app = UnitTestApplication.Start(TestServices.RealFocus);
            var content = new StackPanel
            {
                Children =
                {
                    new Button
                    {
                        Width = 100,
                        Height = 900,
                    },
                    new Button
                    {
                        Width = 100,
                        Height = 900,
                    },
                }
            };

            var target = new ScrollViewer
            {
                Template = new FuncControlTemplate<ScrollViewer>(CreateTemplate),
                Content = content,
            };
            var root = new TestRoot(target);

            root.LayoutManager.ExecuteInitialLayoutPass();

            var button = (Button)content.Children[1];
            button.Focus();

            Assert.Equal(new Vector(0, 800), target.Offset);
        }

        [Fact]
        public void BringIntoViewOnFocusChange_False_Does_Not_Scroll_Child_Control_Into_View_When_Focused()
        {
            var content = new StackPanel
            {
                Children =
                {
                    new Button
                    {
                        Width = 100,
                        Height = 900,
                    },
                    new Button
                    {
                        Width = 100,
                        Height = 900,
                    },
                }
            };

            var target = new ScrollViewer
            {
                Template = new FuncControlTemplate<ScrollViewer>(CreateTemplate),
                Content = content,
            };
            var root = new TestRoot(target);

            root.LayoutManager.ExecuteInitialLayoutPass();

            var button = (Button)content.Children[1];
            button.Focus();

            Assert.Equal(new Vector(0, 0), target.Offset);
        }

        [Fact]
        public void MenuScrollBar_Should_Be_Visible_When_Specified_Visible()
        {
            Converters.MenuScrollingVisibilityConverter converter = Converters.MenuScrollingVisibilityConverter.Instance;
            var args = new List<object?> {ScrollBarVisibility.Visible,400d,1800d,500d};
            var result = converter.Convert(args, typeof(ScrollBarVisibility), "0", System.Globalization.CultureInfo.CurrentCulture);
            Assert.Equal(true, result);
        }

        [Fact]
        public void ScrollBar_Visibility_Should_Invalidate_Measure_And_Arrange()
        {
            var panel = new TestPanel()
            {
                DesiredWidth = 100_000
            };
            var target = new ScrollViewer
            {
                Content = panel,
                Template = new FuncControlTemplate<ScrollViewer>(CreateTemplate),
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            var root = new TestRoot(target);
            root.LayoutManager.ExecuteInitialLayoutPass();
            panel.Reset();

            target.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            root.LayoutManager.ExecuteLayoutPass();
            Assert.Equal(1, panel.MeasureOverrideCalls);
            Assert.Equal(1, panel.ArrangeOverrideCalls);
        }

        [Fact]
        public void Focus_KeyInput_Should_Scroll()
        {
            var panel = new Panel
            {
                Width = 100_000,
                Height = 100_000,
            };
            var target = new ScrollViewer
            {
                Content = panel,
                Template = new FuncControlTemplate<ScrollViewer>(CreateTemplate),
            };
            var root = new TestRoot(target);
            root.LayoutManager.ExecuteInitialLayoutPass();

            // Page down and page up
            KeyDown(target, Key.PageDown);
            Assert.Equal(new(0, target.Viewport.Height), target.Offset);
            KeyDown(target, Key.PageUp);
            Assert.Equal(new(0, 0), target.Offset);

            // Per-line scrolling in all directions with arrow keys
            KeyDown(target, Key.Down);
            Assert.Equal(new(0, target.SmallChange.Height), target.Offset);
            KeyDown(target, Key.Right);
            Assert.Equal(new(target.SmallChange.Width, target.SmallChange.Height), target.Offset);
            KeyDown(target, Key.Up);
            Assert.Equal(new(ScrollViewer.DefaultSmallChange, 0), target.Offset);
            KeyDown(target, Key.Left);
            Assert.Equal(new(0, 0), target.Offset);

            // Scrolling horizontally with a right-to-left flow direction
            target.FlowDirection = FlowDirection.RightToLeft;
            KeyDown(target, Key.Left);
            Assert.Equal(new(target.SmallChange.Width, 0), target.Offset);
            KeyDown(target, Key.Right);
            Assert.Equal(new(0, 0), target.Offset);
        }

        private static void KeyDown(IInputElement target, Key key)
        {
            target.RaiseEvent(new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = key,
            });
        }

        public class TestPanel : Panel
        {
            public int DesiredWidth { get; set; }
            public int MeasureOverrideCalls { get; private set; }
            public int ArrangeOverrideCalls { get; private set; }

            protected override Size MeasureOverride(Size availableSize)
            {
                MeasureOverrideCalls++;
                return new Size(DesiredWidth, 1);
            }

            protected override Size ArrangeOverride(Size finalSize)
            {
                ArrangeOverrideCalls++;
                return base.ArrangeOverride(finalSize);
            }

            public void Reset()
            {
                MeasureOverrideCalls = 0;
                ArrangeOverrideCalls = 0;
            }
        }

        private Point GetRootPoint(Visual control, Point p)
        {
            if (control.GetVisualRoot() is Visual root &&
                control.TransformToVisual(root) is Matrix m)
            {
                return p.Transform(m);
            }

            throw new InvalidOperationException("Could not get the point in root coordinates.");
        }

        internal static Control CreateTemplate(ScrollViewer control, INameScope scope)
        {
            return new Grid
            {
                ColumnDefinitions = new ColumnDefinitions
                {
                    new ColumnDefinition(1, GridUnitType.Star),
                    new ColumnDefinition(GridLength.Auto),
                },
                RowDefinitions = new RowDefinitions
                {
                    new RowDefinition(1, GridUnitType.Star),
                    new RowDefinition(GridLength.Auto),
                },
                Children =
                {
                    new ScrollContentPresenter
                    {
                        Name = "PART_ContentPresenter",
                        [~ScrollContentPresenter.PaddingProperty] = control[~ScrollViewer.PaddingProperty],
                    }.RegisterInNameScope(scope),
                    new ScrollBar
                    {
                        Name = "PART_HorizontalScrollBar",
                        Orientation = Orientation.Horizontal,
                        Template = new FuncControlTemplate<ScrollBar>(CreateScrollBarTemplate),
                        [~ScrollBar.VisibilityProperty] = control[~ScrollViewer.HorizontalScrollBarVisibilityProperty],
                        [Grid.RowProperty] = 1,
                    }.RegisterInNameScope(scope),
                    new ScrollBar
                    {
                        Name = "PART_VerticalScrollBar",
                        Orientation = Orientation.Vertical,
                        Template = new FuncControlTemplate<ScrollBar>(CreateScrollBarTemplate),
                        [~ScrollBar.VisibilityProperty] = control[~ScrollViewer.VerticalScrollBarVisibilityProperty],
                        [Grid.ColumnProperty] = 1,
                    }.RegisterInNameScope(scope),
                },
            };
        }

        private static Control CreateScrollBarTemplate(ScrollBar scrollBar, INameScope scope)
        {
            return new Border
            {
                Child = new Track
                {
                    Name = "track",
                    IsDirectionReversed = true,
                    [!Track.MinimumProperty] = scrollBar[!RangeBase.MinimumProperty],
                    [!Track.MaximumProperty] = scrollBar[!RangeBase.MaximumProperty],
                    [!!Track.ValueProperty] = scrollBar[!!RangeBase.ValueProperty],
                    [!Track.ViewportSizeProperty] = scrollBar[!ScrollBar.ViewportSizeProperty],
                    [!Track.OrientationProperty] = scrollBar[!ScrollBar.OrientationProperty],
                    [!Track.DeferThumbDragProperty] = scrollBar.TemplatedParent![!ScrollViewer.IsDeferredScrollingEnabledProperty],
                    Thumb = new Thumb
                    {
                        Template = new FuncControlTemplate<Thumb>(CreateThumbTemplate),
                    },
                }.RegisterInNameScope(scope),
            };
        }

        private static Control CreateThumbTemplate(Thumb control, INameScope scope)
        {
            return new Border
            {
                Background = Brushes.Gray,
            };
        }

        private static ScrollBar GetVerticalScrollBar(ScrollViewer target)
        {
            return Assert.IsType<ScrollBar>(
                target.GetTemplateDescendants().FirstOrDefault(x => x.Name == "PART_VerticalScrollBar"));
        }

        private Thumb GetVerticalThumb(ScrollViewer target)
        {
            var scrollbar = GetVerticalScrollBar(target);
            var track = Assert.IsType<Track>(
                scrollbar.GetTemplateDescendants().FirstOrDefault(x => x.Name == "track"));
            return Assert.IsType<Thumb>(track.Thumb);
        }

        private static void InitializeScrollViewer(ScrollViewer target)
        {
            target.ApplyTemplate();

            var presenter = (ScrollContentPresenter)target.Presenter!;
            presenter.AttachToScrollViewer();
            presenter.UpdateChild();
        }

        private class TestContent : Control
        {
            public Size MeasureSize { get; set; } = new Size(1000, 2000);

            protected override Size MeasureOverride(Size availableSize)
            {
                return MeasureSize;
            }
        }
    }
}
