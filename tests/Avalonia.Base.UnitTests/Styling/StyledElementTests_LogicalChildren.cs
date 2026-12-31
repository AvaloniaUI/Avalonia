using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Styling;
using Avalonia.UnitTests;
using Xunit;

namespace Avalonia.Base.UnitTests.Styling
{
    public class StyledElementTests_LogicalChildren : ScopedTestBase
    {
        public enum RemovalOrder
        {
            FirstToLast,
            LastToFirst,
            Random
        }

        [Theory]
        [InlineData(RemovalOrder.FirstToLast)]
        [InlineData(RemovalOrder.LastToFirst)]
        [InlineData(RemovalOrder.Random)]
        public void Removing_Children_One_At_A_Time_Preserves_Order_And_Reports_Each_Index(RemovalOrder order)
        {
            var parent = new TestElement();
            var children = CreateChildren(parent, 120);
            var toRemove = new List<TestElement>(children);
            var changes = new List<NotifyCollectionChangedEventArgs>();

            if (order == RemovalOrder.LastToFirst)
                toRemove.Reverse();
            else if (order == RemovalOrder.Random)
                Shuffle(toRemove, new Random(5));

            parent.Children.CollectionChanged += (_, e) => changes.Add(e);

            foreach (var child in toRemove)
            {
                var index = children.IndexOf(child);

                changes.Clear();
                Assert.True(parent.Children.Remove(child));
                children.RemoveAt(index);

                var e = Assert.Single(changes);
                Assert.Equal(NotifyCollectionChangedAction.Remove, e.Action);
                Assert.Equal(index, e.OldStartingIndex);
                Assert.Same(child, Assert.Single(e.OldItems!.Cast<object>()));

                Assert.Equal(children, parent.Children);
                Assert.Equal(children, GetInheritanceChildren(parent));
                Assert.Null(child.Parent);
                Assert.Null(child.InheritanceParent);
            }

            Assert.Empty(parent.Children);
        }

        [Fact]
        public void Inherited_Value_Reaches_The_Remaining_Children_In_Order_After_Removals()
        {
            var parent = new TestElement();
            var children = CreateChildren(parent, 30);
            var notified = new List<TestElement>();

            for (var i = children.Count - 1; i >= 0; --i)
            {
                if (i % 3 == 0)
                {
                    parent.Children.Remove(children[i]);
                    children.RemoveAt(i);
                }
            }

            foreach (var child in children)
                child.DataContextChanged += (s, _) => notified.Add((TestElement)s!);

            parent.DataContext = "foo";

            Assert.Equal(children, notified);
        }

        [Fact]
        public void Clear_Detaches_Every_Child_With_One_Notification()
        {
            var parent = new TestElement();
            var children = CreateChildren(parent, 50);
            var changes = new List<NotifyCollectionChangedEventArgs>();
            var notified = 0;

            parent.Children.CollectionChanged += (_, e) => changes.Add(e);
            parent.Children.Clear();

            foreach (var child in children)
                child.DataContextChanged += (_, _) => ++notified;

            parent.DataContext = "foo";

            var e = Assert.Single(changes);
            Assert.Equal(NotifyCollectionChangedAction.Remove, e.Action);
            Assert.Equal(0, e.OldStartingIndex);
            Assert.Equal(children, e.OldItems!.Cast<TestElement>());
            Assert.Empty(parent.Children);
            Assert.Empty(GetInheritanceChildren(parent));
            Assert.All(children, x => Assert.Null(x.Parent));
            Assert.All(children, x => Assert.Null(x.InheritanceParent));
            Assert.Equal(0, notified);
        }

        [Fact]
        public void Children_Can_Be_Added_Again_After_Clear()
        {
            var parent = new TestElement();
            var children = CreateChildren(parent, 20);

            parent.Children.Clear();
            children.Reverse();
            parent.Children.AddRange(children);

            Assert.Equal(children, parent.Children);
            Assert.Equal(children, GetInheritanceChildren(parent));
            Assert.All(children, x => Assert.Same(parent, x.Parent));
        }

        [Fact]
        public void Moving_Children_Between_Two_Parents_Keeps_Both_In_Order()
        {
            var first = new TestElement { DataContext = "first" };
            var second = new TestElement { DataContext = "second" };
            var children = CreateChildren(first, 40);
            var moved = children.Where((_, i) => i % 4 != 0).ToList();
            var kept = children.Where((_, i) => i % 4 == 0).ToList();

            Shuffle(moved, new Random(11));

            foreach (var child in moved)
            {
                first.Children.Remove(child);
                second.Children.Add(child);
            }

            Assert.Equal(kept, first.Children);
            Assert.Equal(kept, GetInheritanceChildren(first));
            Assert.Equal(moved, second.Children);
            Assert.Equal(moved, GetInheritanceChildren(second));
            Assert.All(kept, x => Assert.Equal("first", x.DataContext));
            Assert.All(moved, x => Assert.Equal("second", x.DataContext));
            Assert.All(moved, x => Assert.Same(second, x.Parent));
        }

        [Fact]
        public void Removing_A_Child_Twice_Or_One_Never_Added_Changes_Nothing()
        {
            var parent = new TestElement();
            var children = CreateChildren(parent, 5);
            var stranger = new TestElement();
            var removed = children[2];
            var changes = 0;

            Assert.True(parent.Children.Remove(removed));
            children.RemoveAt(2);

            parent.Children.CollectionChanged += (_, _) => ++changes;

            Assert.False(parent.Children.Remove(removed));
            Assert.False(parent.Children.Remove(stranger));

            Assert.Equal(0, changes);
            Assert.Equal(children, parent.Children);
            Assert.Equal(children, GetInheritanceChildren(parent));
            Assert.Null(stranger.Parent);
        }

        [Fact]
        public void Removing_A_Child_That_Belongs_To_Another_Parent_Leaves_That_Parent_Alone()
        {
            var owner = new TestElement { DataContext = "owner" };
            var other = new TestElement { DataContext = "other" };
            var child = new TestElement();

            owner.Children.Add(child);

            // A logical child keeps its first parent when a second element lists it as well.
            other.Children.Add(child);
            other.Children.Remove(child);

            Assert.Same(owner, child.Parent);
            Assert.Same(owner, child.InheritanceParent);
            Assert.Equal(new[] { child }, GetInheritanceChildren(owner));
            Assert.Empty(GetInheritanceChildren(other));
            Assert.Equal("owner", child.DataContext);
        }

        [Fact]
        public void Child_Can_Remove_A_Sibling_While_DataContext_Propagates()
        {
            var parent = new TestElement();
            var children = CreateChildren(parent, 6);
            var notified = new List<TestElement>();

            foreach (var child in children)
                child.DataContextChanged += (s, _) => notified.Add((TestElement)s!);

            children[1].DataContextChanged += (_, _) =>
            {
                parent.Children.Remove(children[0]);
                parent.Children.Remove(children[4]);
            };

            parent.DataContext = "foo";

            // The removed children see a second change, back to no data context, as they leave the parent.
            Assert.Equal(
                new[] { children[0], children[1], children[0], children[2], children[3], children[5] },
                notified.Where(x => x != children[4]));
            Assert.Null(children[0].DataContext);
            Assert.Null(children[4].DataContext);
            Assert.Equal("foo", children[5].DataContext);
            Assert.Equal(new[] { children[1], children[2], children[3], children[5] }, parent.Children);
        }

        [Fact]
        public void Adding_Styles_Restyles_The_Children_Left_After_Removals()
        {
            var root = new TestRoot();
            var panel = new StackPanel();
            var children = Enumerable.Range(0, 30).Select(_ => new Border()).ToList();

            root.Child = panel;
            panel.Children.AddRange(children);

            var removed = children.Where((_, i) => i % 2 == 0).ToList();

            foreach (var child in removed)
            {
                panel.Children.Remove(child);
                children.Remove(child);
            }

            root.Styles.Add(new Style(x => x.OfType<Border>())
            {
                Setters = { new Setter(Border.TagProperty, "styled") },
            });

            foreach (var child in children.Concat(removed))
                child.ApplyStyling();

            Assert.All(children, x => Assert.Equal("styled", x.Tag));
            Assert.All(removed, x => Assert.Null(x.Tag));
        }

        [Fact]
        public void Random_Adds_And_Removes_Match_A_List_Model()
        {
            var random = new Random(2024);
            var parent = new TestElement { DataContext = "context" };
            var logicalModel = new List<TestElement>();
            var inheritanceModel = new List<TestElement>();
            var detached = new List<TestElement>();

            for (var step = 0; step < 5000; ++step)
            {
                var action = random.Next(10);

                if (logicalModel.Count == 0 || action < 4)
                {
                    TestElement child;

                    if (detached.Count > 0 && random.Next(2) == 0)
                    {
                        child = detached[^1];
                        detached.RemoveAt(detached.Count - 1);
                    }
                    else
                    {
                        child = new TestElement();
                    }

                    var index = random.Next(logicalModel.Count + 1);
                    parent.Children.Insert(index, child);
                    logicalModel.Insert(index, child);
                    inheritanceModel.Add(child);
                }
                else if (action < 8)
                {
                    var child = logicalModel[random.Next(logicalModel.Count)];
                    Assert.True(parent.Children.Remove(child));
                    logicalModel.Remove(child);
                    inheritanceModel.Remove(child);
                    detached.Add(child);
                }
                else if (action < 9)
                {
                    var index = random.Next(logicalModel.Count);
                    var count = random.Next(1, Math.Min(6, logicalModel.Count - index) + 1);
                    var range = logicalModel.GetRange(index, count);
                    parent.Children.RemoveRange(index, count);
                    logicalModel.RemoveRange(index, count);
                    inheritanceModel.RemoveAll(range.Contains);
                    detached.AddRange(range);
                }
                else if (random.Next(25) == 0)
                {
                    detached.AddRange(logicalModel);
                    parent.Children.Clear();
                    logicalModel.Clear();
                    inheritanceModel.Clear();
                }

                Assert.Equal(logicalModel, parent.Children);
                Assert.Equal(inheritanceModel, GetInheritanceChildren(parent));
            }

            Assert.All(logicalModel, x => Assert.Equal("context", x.DataContext));
            Assert.All(detached, x => Assert.Null(x.DataContext));
        }

        private static List<TestElement> CreateChildren(TestElement parent, int count)
        {
            var result = new List<TestElement>(count);

            for (var i = 0; i < count; ++i)
                result.Add(new TestElement());

            parent.Children.AddRange(result);
            return result;
        }

        private static List<AvaloniaObject> GetInheritanceChildren(AvaloniaObject parent)
        {
            var result = new List<AvaloniaObject>();

            foreach (var child in parent.GetInheritanceChildren())
                result.Add(child);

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

        private class TestElement : StyledElement
        {
            public IAvaloniaList<ILogical> Children => LogicalChildren;
        }
    }
}
