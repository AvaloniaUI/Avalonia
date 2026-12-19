using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.UnitTests;
using Avalonia.VisualTree;
using Xunit;

namespace Avalonia.Base.UnitTests.Layout
{
    public class LayoutManagerTests : ScopedTestBase
    {
        [Fact]
        public void Measures_And_Arranges_InvalidateMeasured_Control()
        {
            var control = new LayoutTestControl();
            var root = new LayoutTestRoot { Child = control };

            root.LayoutManager.ExecuteInitialLayoutPass();
            control.Measured = control.Arranged = false;

            control.InvalidateMeasure();
            root.LayoutManager.ExecuteLayoutPass();

            Assert.True(control.Measured);
            Assert.True(control.Arranged);
        }

        [Fact]
        public void Doesnt_Measure_And_Arrange_InvalidateMeasured_Control_When_TopLevel_Is_Not_Visible()
        {
            var control = new LayoutTestControl();
            var root = new LayoutTestRoot { Child = control, IsVisible = false };

            root.LayoutManager.ExecuteInitialLayoutPass();
            control.Measured = control.Arranged = false;

            control.InvalidateMeasure();
            root.LayoutManager.ExecuteLayoutPass();

            Assert.False(control.Measured);
            Assert.False(control.Arranged);
        }

        [Fact]
        public void Doesnt_Measure_And_Arrange_InvalidateMeasured_Control_When_Ancestor_Is_Not_Visible()
        {
            var control = new LayoutTestControl();
            var parent = new Decorator { Child = control };
            var root = new LayoutTestRoot { Child = parent };

            root.LayoutManager.ExecuteInitialLayoutPass();
            control.Measured = control.Arranged = false;

            parent.IsVisible = false;
            control.InvalidateMeasure();
            root.LayoutManager.ExecuteLayoutPass();

            Assert.False(control.Measured);
            Assert.False(control.Arranged);
        }

        [Fact]
        public void Lays_Out_Descendents_That_Were_Invalidated_While_Ancestor_Was_Not_Visible()
        {
            // Issue #11076
            var control = new LayoutTestControl();
            var parent = new Decorator { Child = control };
            var grandparent = new Decorator { Child = parent };
            var root = new LayoutTestRoot { Child = grandparent };

            root.LayoutManager.ExecuteInitialLayoutPass();

            grandparent.IsVisible = false;
            control.InvalidateMeasure();
            root.LayoutManager.ExecuteInitialLayoutPass();

            grandparent.IsVisible = true;

            root.LayoutManager.ExecuteLayoutPass();
            
            Assert.True(control.IsMeasureValid);
            Assert.True(control.IsArrangeValid);
        }

        [Fact]
        public void Making_Control_Visible_During_Attachment_Lays_Out_Descendants_Without_Invalidating_Them_While_Detached()
        {
            var host = new Decorator();
            var root = new LayoutTestRoot();
            var layoutManager = new DetachedInvalidationRecordingLayoutManager(root);
            root.LayoutManager = layoutManager;
            root.Child = host;
            root.LayoutManager.ExecuteInitialLayoutPass();

            var descendant = new LayoutTestControl { Width = 10, Height = 10 };
            var child = new LayoutTestControl { Child = descendant };
            var parent = new Decorator
            {
                Child = child,
                IsVisible = false
            };
            parent.AttachedToVisualTree += (_, _) => parent.IsVisible = true;

            host.Child = parent;
            root.LayoutManager.ExecuteLayoutPass();

            Assert.Empty(layoutManager.DetachedInvalidations);
            Assert.True(child.Measured);
            Assert.True(child.Arranged);
            Assert.True(descendant.Measured);
            Assert.True(descendant.Arranged);
            Assert.True(descendant.IsMeasureValid);
            Assert.True(descendant.IsArrangeValid);
            Assert.Equal(new Size(10, 10), descendant.Bounds.Size);
        }

        [Fact]
        public void Arranges_InvalidateArranged_Control()
        {
            var control = new LayoutTestControl();
            var root = new LayoutTestRoot { Child = control };

            root.LayoutManager.ExecuteInitialLayoutPass();
            control.Measured = control.Arranged = false;

            control.InvalidateArrange();
            root.LayoutManager.ExecuteLayoutPass();

            Assert.False(control.Measured);
            Assert.True(control.Arranged);
        }

        [Fact]
        public void Measures_Parent_Of_Newly_Added_Control()
        {
            var control = new LayoutTestControl();
            var root = new LayoutTestRoot();

            root.LayoutManager.ExecuteInitialLayoutPass();
            root.Child = control;
            root.Measured = root.Arranged = false;

            root.LayoutManager.ExecuteLayoutPass();

            Assert.True(root.Measured);
            Assert.True(root.Arranged);
            Assert.True(control.Measured);
            Assert.True(control.Arranged);
        }

        [Fact]
        public void Measures_In_Correct_Order()
        {
            LayoutTestControl control1;
            LayoutTestControl control2;
            var root = new LayoutTestRoot
            {
                Child = control1 = new LayoutTestControl
                {
                    Child = control2 = new LayoutTestControl(),
                }
            };

            var order = new List<Layoutable>();
            Size MeasureOverride(Layoutable control, Size size)
            {
                order.Add(control);
                return new Size(10, 10);
            }

            root.DoMeasureOverride = MeasureOverride;
            control1.DoMeasureOverride = MeasureOverride;
            control2.DoMeasureOverride = MeasureOverride;
            root.LayoutManager.ExecuteInitialLayoutPass();

            control2.InvalidateMeasure();
            control1.InvalidateMeasure();
            root.InvalidateMeasure();

            order.Clear();
            root.LayoutManager.ExecuteLayoutPass();

            Assert.Equal(new Layoutable[] { root, control1, control2 }, order);
        }

        [Fact]
        public void Measures_Root_And_Grandparent_In_Correct_Order()
        {
            LayoutTestControl control1;
            LayoutTestControl control2;
            var root = new LayoutTestRoot
            {
                Child = control1 = new LayoutTestControl
                {
                    Child = control2 = new LayoutTestControl(),
                }
            };

            var order = new List<Layoutable>();
            Size MeasureOverride(Layoutable control, Size size)
            {
                order.Add(control);
                return new Size(10, 10);
            }

            root.DoMeasureOverride = MeasureOverride;
            control1.DoMeasureOverride = MeasureOverride;
            control2.DoMeasureOverride = MeasureOverride;
            root.LayoutManager.ExecuteInitialLayoutPass();

            control2.InvalidateMeasure();
            root.InvalidateMeasure();

            order.Clear();
            root.LayoutManager.ExecuteLayoutPass();

            Assert.Equal(new Layoutable[] { root, control2 }, order);
        }

        [Fact]
        public void Doesnt_Measure_Non_Invalidated_Root()
        {
            var control = new LayoutTestControl();
            var root = new LayoutTestRoot { Child = control };

            root.LayoutManager.ExecuteInitialLayoutPass();
            root.Measured = root.Arranged = false;
            control.Measured = control.Arranged = false;

            control.InvalidateMeasure();
            root.LayoutManager.ExecuteLayoutPass();

            Assert.False(root.Measured);
            Assert.False(root.Arranged);
            Assert.True(control.Measured);
            Assert.True(control.Arranged);
        }

        [Fact]
        public void Doesnt_Measure_Removed_Control()
        {
            var control = new LayoutTestControl();
            var root = new LayoutTestRoot { Child = control };

            root.LayoutManager.ExecuteInitialLayoutPass();
            control.Measured = control.Arranged = false;

            control.InvalidateMeasure();
            root.Child = null;
            root.LayoutManager.ExecuteLayoutPass();

            Assert.False(control.Measured);
            Assert.False(control.Arranged);
        }

        [Fact]
        public void Measures_Root_With_Infinity()
        {
            var root = new LayoutTestRoot();
            var availableSize = default(Size);
            
            root.DoMeasureOverride = (_, s) =>
            {
                availableSize = s;
                return new Size(100, 100);
            };

            root.LayoutManager.ExecuteInitialLayoutPass();

            Assert.Equal(Size.Infinity, availableSize);
        }

        [Fact]
        public void Arranges_Root_With_DesiredSize()
        {
            var root = new LayoutTestRoot
            {
                Width = 100,
                Height = 100,
            };

            var arrangeSize = default(Size);

            root.DoArrangeOverride = (_, s) =>
            {
                arrangeSize = s;
                return s;
            };

            root.LayoutManager.ExecuteInitialLayoutPass();
            Assert.Equal(new Size(100, 100), arrangeSize);

            root.Width = 120;

            root.LayoutManager.ExecuteLayoutPass();
            Assert.Equal(new Size(120, 100), arrangeSize);
        }

        [Fact]
        public void Invalidating_Child_Remeasures_Parent()
        {
            Border border;
            StackPanel panel;

            var root = new LayoutTestRoot
            {
                Child = panel = new StackPanel
                {
                    Children =
                    {
                        (border = new Border())
                    }
                }
            };

            root.LayoutManager.ExecuteInitialLayoutPass();
            Assert.Equal(new Size(0, 0), root.DesiredSize);

            border.Width = 100;
            border.Height = 100;

            root.LayoutManager.ExecuteLayoutPass();
            Assert.Equal(new Size(100, 100), panel.DesiredSize);
        }

        [Fact]
        public void LayoutManager_Should_Prevent_Infinite_Loop_On_Measure()
        {
            var control = new LayoutTestControl();
            var root = new LayoutTestRoot { Child = control };

            root.LayoutManager.ExecuteInitialLayoutPass();
            control.Measured = false;

            int cnt = 0;
            int maxcnt = 100;
            control.DoMeasureOverride = (l, s) =>
            {
                //emulate a problem in the logic of a control that triggers
                //invalidate measure during measure
                //it can lead to an infinite loop in layoutmanager
                if (++cnt < maxcnt)
                {
                    control.InvalidateMeasure();
                }

                return new Size(100, 100);
            };

            control.InvalidateMeasure();

            root.LayoutManager.ExecuteLayoutPass();

            Assert.True(cnt < 100);
        }

        [Fact]
        public void LayoutManager_Should_Prevent_Infinite_Loop_On_Arrange()
        {
            var control = new LayoutTestControl();
            var root = new LayoutTestRoot { Child = control };

            root.LayoutManager.ExecuteInitialLayoutPass();
            control.Arranged = false;

            int cnt = 0;
            int maxcnt = 100;
            control.DoArrangeOverride = (l, s) =>
            {
                //emulate a problem in the logic of a control that triggers
                //invalidate measure during arrange
                //it can lead to infinity loop in layoutmanager
                if (++cnt < maxcnt)
                {
                    control.InvalidateArrange();
                }

                return new Size(100, 100);
            };

            control.InvalidateArrange();

            root.LayoutManager.ExecuteLayoutPass();

            Assert.True(cnt < 100);
        }

        [Fact]
        public void LayoutManager_Should_Properly_Arrange_Visuals_Even_When_There_Are_Issues_With_Previous_Arranged()
        {
            var nonArrageableTargets = Enumerable.Range(1, 10).Select(_ => new LayoutTestControl()).ToArray();
            var targets = Enumerable.Range(1, 10).Select(_ => new LayoutTestControl()).ToArray();

            StackPanel panel;

            var root = new LayoutTestRoot
            {
                Child = panel = new StackPanel()
            };

            panel.Children.AddRange(nonArrageableTargets);
            panel.Children.AddRange(targets);

            root.LayoutManager.ExecuteInitialLayoutPass();

            foreach (var c in panel.Children.OfType<LayoutTestControl>())
            {
                c.Measured = c.Arranged = false;
                c.InvalidateMeasure();
            }

            foreach (var c in nonArrageableTargets)
            {
                c.DoArrangeOverride = (l, s) =>
                {
                    //emulate a problem in the logic of a control that triggers
                    //invalidate measure during arrange
                    c.InvalidateMeasure();
                    return new Size(100, 100);
                };
            }

            root.LayoutManager.ExecuteLayoutPass();

            //although nonArrageableTargets has rubbish logic and can't be measured/arranged properly
            //layoutmanager should process properly other visuals
            Assert.All(targets, c => Assert.True(c.Arranged));
        }


        [Fact]
        public void LayoutManager_Should_Recover_From_Infinite_Loop_On_Measure()
        {
            // Test for issue #3041.
            var control = new LayoutTestControl();
            var root = new LayoutTestRoot { Child = control };

            root.LayoutManager.ExecuteInitialLayoutPass();
            control.Measured = false;

            control.DoMeasureOverride = (l, s) =>
            {
                control.InvalidateMeasure();
                return new Size(100, 100);
            };

            control.InvalidateMeasure();
            root.LayoutManager.ExecuteLayoutPass();

            // This is the important part: running a second layout pass in which we exceed the maximum
            // retries causes LayoutQueue<T>.Info.Count to exceed _maxEnqueueCountPerLoop.
            root.LayoutManager.ExecuteLayoutPass();

            control.Measured = false;
            control.DoMeasureOverride = null;

            root.LayoutManager.ExecuteLayoutPass();

            Assert.True(control.Measured);
            Assert.True(control.IsMeasureValid);
        }

        [Fact]
        public void Calling_ExecuteLayoutPass_From_ExecuteInitialLayoutPass_Does_Not_Break_Measure()
        {
            // Test for issue #3550.
            var control = new LayoutTestControl();
            var root = new LayoutTestRoot { Child = control };
            var count = 0;

            root.LayoutManager.ExecuteInitialLayoutPass();
            control.Measured = false;

            control.DoMeasureOverride = (l, s) =>
            {
                if (count++ == 0)
                {
                    control.InvalidateMeasure();
                    root.LayoutManager.ExecuteLayoutPass();
                    return new Size(100, 100);
                }
                else
                {
                    return new Size(200, 200);
                }
            };

            root.InvalidateMeasure();
            control.InvalidateMeasure();
            root.LayoutManager.ExecuteInitialLayoutPass();

            Assert.Equal(new Size(200, 200), control.Bounds.Size);
            Assert.Equal(new Size(200, 200), control.DesiredSize);
        }
        
        [Fact]
        public void LayoutManager_Execute_Layout_Pass_Should_Clear_Queued_LayoutPasses()
        {
            var control = new LayoutTestControl();
            var root = new LayoutTestRoot { Child = control };

            int layoutCount = 0;
            root.LayoutUpdated += (_, _) => layoutCount++;

            root.LayoutManager.InvalidateArrange(control);
            root.LayoutManager.ExecuteInitialLayoutPass();
            
            Dispatcher.UIThread.RunJobs(DispatcherPriority.Render, TestContext.Current.CancellationToken);
            
            Assert.Equal(1, layoutCount);
        }

        [Fact]
        public void Child_Can_Invalidate_Parent_Measure_During_Arrange()
        {
            // Issue #11015.
            //
            // - Child invalidates parent measure in arrange pass
            // - Parent is added to measure & arrange queues
            // - Arrange pass dequeues parent
            // - Measure is not valid so parent is not arranged
            // - Parent is measured
            // - Parent has been dequeued from arrange queue so no arrange is performed
            var child = new LayoutTestControl();
            var parent = new LayoutTestControl { Child = child };
            var root = new LayoutTestRoot { Child = parent };

            root.LayoutManager.ExecuteInitialLayoutPass();

            child.DoArrangeOverride = (_, s) =>
            {
                parent.InvalidateMeasure();
                return s;
            };

            child.InvalidateMeasure();
            parent.InvalidateMeasure();

            root.LayoutManager.ExecuteLayoutPass();

            Assert.True(child.IsMeasureValid);
            Assert.True(child.IsArrangeValid);
            Assert.True(parent.IsMeasureValid);
            Assert.True(parent.IsArrangeValid);
        }

        [Fact]
        public void Grandparent_Can_Invalidate_Root_Measure_During_Arrange()
        {
            // Issue #11161.
            var child = new LayoutTestControl();
            var parent = new LayoutTestControl { Child = child };
            var grandparent = new LayoutTestControl { Child = parent };
            var root = new LayoutTestRoot { Child = grandparent };

            root.LayoutManager.ExecuteInitialLayoutPass();

            grandparent.DoArrangeOverride = (_, s) =>
            {
                root.InvalidateMeasure();
                return s;
            };
            grandparent.CallBaseArrange = true;

            child.InvalidateMeasure();
            grandparent.InvalidateMeasure();

            root.LayoutManager.ExecuteLayoutPass();

            Assert.True(child.IsMeasureValid);
            Assert.True(child.IsArrangeValid);
            Assert.True(parent.IsMeasureValid);
            Assert.True(parent.IsArrangeValid);
            Assert.True(grandparent.IsMeasureValid);
            Assert.True(grandparent.IsArrangeValid);
            Assert.True(root.IsMeasureValid);
            Assert.True(root.IsArrangeValid);
        }

        [Fact]
        public void GreatGrandparent_Can_Invalidate_Grandparent_Measure_During_Arrange()
        {
            // Issue #7706 (second part: scrollbar gets stuck)
            var child = new LayoutTestControl();
            var parent = new LayoutTestControl { Child = child };
            var grandparent = new LayoutTestControl { Child = parent };
            var greatGrandparent = new LayoutTestControl { Child = grandparent };
            var root = new LayoutTestRoot { Child = greatGrandparent };

            root.LayoutManager.ExecuteInitialLayoutPass();

            greatGrandparent.DoArrangeOverride = (_, s) =>
            {
                grandparent.InvalidateMeasure();
                return s;
            };

            child.InvalidateArrange();
            greatGrandparent.InvalidateArrange();

            root.LayoutManager.ExecuteLayoutPass();

            Assert.True(child.IsMeasureValid);
            Assert.True(child.IsArrangeValid);
            Assert.True(parent.IsMeasureValid);
            Assert.True(parent.IsArrangeValid);
            Assert.True(greatGrandparent.IsMeasureValid);
            Assert.True(greatGrandparent.IsArrangeValid);
            Assert.True(root.IsMeasureValid);
            Assert.True(root.IsArrangeValid);
        }

        [Fact]
        public void Control_Can_Move_To_Another_Root_While_Its_Arrange_Is_Deferred()
        {
            // Issue #22476
            var child = new LayoutTestControl();
            var parent = new LayoutTestControl { Child = child };
            var grandparent = new LayoutTestControl { Child = parent };
            var mover = new LayoutTestControl();
            var root = new LayoutTestRoot { Child = new StackPanel { Children = { grandparent, mover } } };
            var otherRoot = new LayoutTestRoot();

            root.LayoutManager.ExecuteInitialLayoutPass();
            otherRoot.LayoutManager.ExecuteInitialLayoutPass();

            grandparent.DoArrangeOverride = (_, s) =>
            {
                parent.InvalidateMeasure();
                return s;
            };

            mover.DoArrangeOverride = (_, s) =>
            {
                parent.Child = null;
                otherRoot.Child = child;
                return s;
            };

            child.InvalidateArrange();
            grandparent.InvalidateArrange();
            mover.InvalidateArrange();

            root.LayoutManager.ExecuteLayoutPass();

            Assert.Same(otherRoot, child.GetVisualRoot());
        }

        /// <summary>
        /// A layout manager that records invalidation requests made for controls
        /// that are detached from the visual tree, and ignores those requests.
        /// </summary>
        private sealed class DetachedInvalidationRecordingLayoutManager(ILayoutRoot owner) : LayoutManager(owner)
        {
            public List<Layoutable> DetachedInvalidations { get; } = [];

            public override void InvalidateMeasure(Layoutable control)
            {
                if (control.IsAttachedToVisualTree)
                    base.InvalidateMeasure(control);
                else
                    DetachedInvalidations.Add(control);
            }

            public override void InvalidateArrange(Layoutable control)
            {
                if (control.IsAttachedToVisualTree)
                    base.InvalidateArrange(control);
                else
                    DetachedInvalidations.Add(control);
            }
        }

        [Theory]
        [InlineData(double.NaN)]
        [InlineData(100)]
        public void Arranges_Grown_Child_When_Ancestor_Is_Remeasured_With_Unchanged_Arrange_Rect(double parentWidth)
        {
            // Issue #22970
            var childWidth = 20.0;
            var availableSize = new Size(200, 200);
            var child = new LayoutTestControl { DoMeasureOverride = (_, _) => new Size(childWidth, 10) };
            var parent = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Width = parentWidth,
                Children = { child }
            };
            var ancestor = new LayoutTestControl
            {
                Child = parent,
                DoMeasureOverride = (_, _) =>
                {
                    parent.Measure(availableSize);
                    return new Size(200, 200);
                }
            };
            var root = new LayoutTestRoot { Child = ancestor };

            root.LayoutManager.ExecuteInitialLayoutPass();

            childWidth = 50;
            availableSize = new Size(200, 150);
            child.InvalidateMeasure();
            ancestor.InvalidateMeasure();
            root.LayoutManager.ExecuteLayoutPass();

            Assert.Equal(50, child.Bounds.Width);
        }
    }
}
