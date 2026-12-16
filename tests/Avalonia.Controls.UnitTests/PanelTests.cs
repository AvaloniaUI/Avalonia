using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Rendering;
using Avalonia.UnitTests;
using Avalonia.VisualTree;
using Moq;
using Xunit;

namespace Avalonia.Controls.UnitTests
{
    public class PanelTests : ScopedTestBase
    {
        [Fact]
        public void Adding_Control_To_Panel_Should_Set_Child_Controls_Parent()
        {
            var panel = new Panel();
            var child = new Control();

            panel.Children.Add(child);

            Assert.Same(child.Parent, panel);
            Assert.Same(child.GetLogicalParent(), panel);
            Assert.Same(child.GetVisualParent(), panel);
        }

        [Fact]
        public void Removing_Control_From_Panel_Should_Clear_Child_Controls_Parent()
        {
            var panel = new Panel();
            var child = new Control();

            panel.Children.Add(child);
            panel.Children.Remove(child);

            Assert.Null(child.Parent);
            Assert.Null(child.GetLogicalParent());
            Assert.Null(child.GetVisualParent());
        }

        [Fact]
        public void Clearing_Panel_Children_Should_Clear_Child_Controls_Parent()
        {
            var panel = new Panel();
            var child1 = new Control();
            var child2 = new Control();

            panel.Children.Add(child1);
            panel.Children.Add(child2);
            panel.Children.Clear();

            Assert.Null(child1.Parent);
            Assert.Null(child1.GetLogicalParent());
            Assert.Null(child1.GetVisualParent());
            Assert.Null(child2.Parent);
            Assert.Null(child2.GetLogicalParent());
            Assert.Null(child2.GetVisualParent());
        }

        [Fact]
        public void Replacing_Panel_Children_Should_Clear_And_Set_Control_Parent()
        {
            var panel = new Panel();
            var child1 = new Control();
            var child2 = new Control();

            panel.Children.Add(child1);
            panel.Children[0] = child2;

            Assert.Null(child1.Parent);
            Assert.Null(child1.GetLogicalParent());
            Assert.Null(child1.GetVisualParent());
            Assert.Same(child2.Parent, panel);
            Assert.Same(child2.GetLogicalParent(), panel);
            Assert.Same(child2.GetVisualParent(), panel);
        }

        [Fact]
        public void Child_Control_Should_Appear_In_Panel_Logical_And_Visual_Children()
        {
            var panel = new Panel();
            var child = new Control();

            panel.Children.Add(child);

            Assert.Equal(new[] { child }, panel.Children);
            Assert.Equal(new[] { child }, panel.GetLogicalChildren());
            Assert.Equal(new[] { child }, panel.GetVisualChildren());
        }

        [Fact]
        public void Removing_Child_Control_Should_Remove_From_Panel_Logical_And_Visual_Children()
        {
            var panel = new Panel();
            var child = new Control();

            panel.Children.Add(child);
            panel.Children.Remove(child);

            Assert.Equal(new Control[0], panel.Children);
            Assert.Empty(panel.GetLogicalChildren());
            Assert.Empty(panel.GetVisualChildren());
        }

        [Fact]
        public void Moving_Panel_Children_Should_Reoder_Logical_And_Visual_Children()
        {
            var panel = new Panel();
            var child1 = new Control();
            var child2 = new Control();

            panel.Children.Add(child1);
            panel.Children.Add(child2);
            panel.Children.Move(1, 0);

            Assert.Equal(new[] { child2, child1 }, panel.GetLogicalChildren());
            Assert.Equal(new[] { child2, child1 }, panel.GetVisualChildren());
        }
        
        [Fact]
        public void Adding_Null_Child_Should_Throw()
        {
            var panel = new Panel();
            Assert.Throws<ArgumentNullException>(() => panel.Children.Add(null!));
        }

        [Fact]
        public void Adding_Control_To_Items_Host_Panel_Should_Not_Affect_Logical_Children()
        {
            var child = new Control();
            var realParent = new ContentControl { Content = child };
            var panel = new Panel { IsItemsHost = true };

            panel.Children.Add(child);

            Assert.Empty(panel.LogicalChildren);
            Assert.Same(child.Parent, realParent);
            Assert.Same(child.GetLogicalParent(), realParent);
            Assert.Same(child.GetVisualParent(), panel);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        public void Removing_Children_One_At_A_Time_Should_Keep_Logical_And_Visual_Children_In_Order(int order)
        {
            var panel = new Panel();
            var children = Enumerable.Range(0, 60).Select(_ => new Control()).ToList();
            var toRemove = new List<Control>(children);

            panel.Children.AddRange(children);

            if (order == 1)
                toRemove.Reverse();
            else if (order == 2)
                Shuffle(toRemove, new Random(3));

            foreach (var child in toRemove)
            {
                panel.Children.Remove(child);
                children.Remove(child);

                Assert.Equal(children, panel.Children);
                Assert.Equal(children, panel.GetLogicalChildren());
                Assert.Equal(children, panel.GetVisualChildren());
                Assert.Null(child.Parent);
                Assert.Null(child.GetVisualParent());
            }
        }

        [Fact]
        public void Removing_Child_Should_Raise_One_Remove_With_Its_Index_On_Logical_And_Visual_Children()
        {
            var panel = new Panel();
            var children = Enumerable.Range(0, 5).Select(_ => new Control()).ToList();
            panel.Children.AddRange(children);

            var logical = TrackChanges(panel.LogicalChildren);
            var visual = TrackChanges(panel.VisualChildren);

            panel.Children.Remove(children[3]);

            var e = Assert.Single(logical);
            Assert.Equal(NotifyCollectionChangedAction.Remove, e.Action);
            Assert.Equal(3, e.OldStartingIndex);
            Assert.Equal(new[] { children[3] }, e.OldItems!.Cast<Control>());

            e = Assert.Single(visual);
            Assert.Equal(NotifyCollectionChangedAction.Remove, e.Action);
            Assert.Equal(3, e.OldStartingIndex);
            Assert.Equal(new[] { children[3] }, e.OldItems!.Cast<Control>());
        }

        [Fact]
        public void Removing_Range_Should_Raise_One_Remove_With_The_Range_On_Logical_And_Visual_Children()
        {
            var panel = new Panel();
            var children = Enumerable.Range(0, 6).Select(_ => new Control()).ToList();
            panel.Children.AddRange(children);

            var logical = TrackChanges(panel.LogicalChildren);
            var visual = TrackChanges(panel.VisualChildren);

            panel.Children.RemoveRange(1, 3);

            foreach (var e in new[] { Assert.Single(logical), Assert.Single(visual) })
            {
                Assert.Equal(NotifyCollectionChangedAction.Remove, e.Action);
                Assert.Equal(1, e.OldStartingIndex);
                Assert.Equal(children.Skip(1).Take(3), e.OldItems!.Cast<Control>());
            }

            Assert.Equal(new[] { children[0], children[4], children[5] }, panel.GetLogicalChildren());
            Assert.Equal(new[] { children[0], children[4], children[5] }, panel.GetVisualChildren());
        }

        [Fact]
        public void Clearing_Children_Should_Raise_One_Remove_With_All_Children_On_Logical_And_Visual_Children()
        {
            var panel = new Panel();
            var children = Enumerable.Range(0, 6).Select(_ => new Control()).ToList();
            panel.Children.AddRange(children);

            var logical = TrackChanges(panel.LogicalChildren);
            var visual = TrackChanges(panel.VisualChildren);

            panel.Children.Clear();

            foreach (var e in new[] { Assert.Single(logical), Assert.Single(visual) })
            {
                Assert.Equal(NotifyCollectionChangedAction.Remove, e.Action);
                Assert.Equal(0, e.OldStartingIndex);
                Assert.Equal(children, e.OldItems!.Cast<Control>());
            }

            Assert.Empty(panel.GetLogicalChildren());
            Assert.Empty(panel.GetVisualChildren());
        }

        [Fact]
        public void Removing_Child_Should_Remove_The_Right_Element_When_Panel_Has_Other_Logical_And_Visual_Children()
        {
            var panel = new PanelWithExtraChildren();
            var children = Enumerable.Range(0, 4).Select(_ => new Control()).ToList();
            panel.Children.AddRange(children);
            panel.InsertExtraFirst();

            panel.Children.Remove(children[0]);
            panel.Children.RemoveRange(1, 2);

            Assert.Equal(new[] { children[1] }, panel.Children);
            Assert.Equal(new Control[] { panel.Extra, children[1] }, panel.GetLogicalChildren());
            Assert.Equal(new Control[] { panel.Extra, children[1] }, panel.GetVisualChildren());
            Assert.Same(panel, panel.Extra.Parent);
            Assert.Null(children[0].Parent);
            Assert.Null(children[2].GetVisualParent());
            Assert.Null(children[3].Parent);
        }

        [Fact]
        public void Random_Changes_To_Children_Should_Match_A_List_Model()
        {
            var random = new Random(99);
            var panel = new Panel();
            var root = new TestRoot { Child = panel };
            var model = new List<Control>();

            for (var step = 0; step < 3000; ++step)
            {
                var action = random.Next(10);

                if (model.Count == 0 || action < 4)
                {
                    var child = new Control();
                    var index = random.Next(model.Count + 1);
                    panel.Children.Insert(index, child);
                    model.Insert(index, child);
                }
                else if (action < 7)
                {
                    var child = model[random.Next(model.Count)];
                    Assert.True(panel.Children.Remove(child));
                    model.Remove(child);
                    Assert.Null(child.Parent);
                    Assert.False(((ILogical)child).IsAttachedToLogicalTree);
                }
                else if (action < 8)
                {
                    var index = random.Next(model.Count);
                    var count = random.Next(1, Math.Min(5, model.Count - index) + 1);
                    panel.Children.RemoveRange(index, count);
                    model.RemoveRange(index, count);
                }
                else if (action < 9)
                {
                    var from = random.Next(model.Count);
                    var to = random.Next(model.Count);
                    var child = model[from];
                    panel.Children.Move(from, to);
                    model.RemoveAt(from);
                    model.Insert(to, child);
                }
                else if (random.Next(20) == 0)
                {
                    panel.Children.Clear();
                    model.Clear();
                }

                Assert.Equal(model, panel.Children);
                Assert.Equal(model, panel.GetLogicalChildren());
                Assert.Equal(model, panel.GetVisualChildren());
            }

            Assert.All(model, x => Assert.Same(panel, x.Parent));
            Assert.All(model, x => Assert.Same(root, ((ILogical)x).GetLogicalAncestors().Last()));
        }

        private static List<NotifyCollectionChangedEventArgs> TrackChanges(object collection)
        {
            var result = new List<NotifyCollectionChangedEventArgs>();
            ((INotifyCollectionChanged)collection).CollectionChanged += (_, e) => result.Add(e);
            return result;
        }

        private static void Shuffle<T>(List<T> list, Random random)
        {
            for (var i = list.Count - 1; i > 0; --i)
            {
                var j = random.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }

        private class PanelWithExtraChildren : Panel
        {
            public Control Extra { get; } = new Control();

            public void InsertExtraFirst()
            {
                LogicalChildren.Insert(0, Extra);
                VisualChildren.Insert(0, Extra);
            }
        }
    }
}
