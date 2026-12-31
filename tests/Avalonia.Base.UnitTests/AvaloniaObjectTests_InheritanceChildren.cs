using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.UnitTests;
using Xunit;

namespace Avalonia.Base.UnitTests
{
    public class AvaloniaObjectTests_InheritanceChildren : ScopedTestBase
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
        public void Propagation_Order_Is_Preserved_After_Removals(RemovalOrder order)
        {
            var parent = new Node();
            var children = CreateChildren(parent, 200);
            var toRemove = children.Where((_, i) => i % 3 != 1).ToList();

            if (order == RemovalOrder.LastToFirst)
                toRemove.Reverse();
            else if (order == RemovalOrder.Random)
                Shuffle(toRemove, new Random(1));

            foreach (var child in toRemove)
                child.Parent = null;

            var notified = TrackNotifications(children);

            parent.SetValue(Node.ValueProperty, "changed");

            Assert.Equal(children.Where((_, i) => i % 3 == 1), notified);
            Assert.All(toRemove, x => Assert.Equal("default", x.GetValue(Node.ValueProperty)));
        }

        [Fact]
        public void Removing_All_Children_Then_Adding_Again_Propagates_In_Add_Order()
        {
            var parent = new Node();
            var children = CreateChildren(parent, 50);

            foreach (var child in children)
                child.Parent = null;

            for (var i = children.Count - 1; i >= 0; --i)
                children[i].Parent = parent;

            var notified = TrackNotifications(children);

            parent.SetValue(Node.ValueProperty, "changed");

            Assert.Equal(Enumerable.Reverse(children), notified);
        }

        [Fact]
        public void Child_Removing_Itself_During_Propagation_Does_Not_Skip_Siblings()
        {
            var parent = new Node();
            var children = CreateChildren(parent, 5);
            var notified = TrackNotifications(children);

            OnChanged(children[1], () => children[1].Parent = null);

            parent.SetValue(Node.ValueProperty, "changed");

            Assert.Equal(children, notified);
            Assert.Equal("default", children[1].GetValue(Node.ValueProperty));
        }

        [Fact]
        public void Removing_Earlier_Sibling_During_Propagation_Does_Not_Skip_Siblings()
        {
            var parent = new Node();
            var children = CreateChildren(parent, 5);
            var notified = TrackNotifications(children);

            OnChanged(children[2], () => children[0].Parent = null);

            parent.SetValue(Node.ValueProperty, "changed");

            Assert.Equal(children, notified);
        }

        [Fact]
        public void Removing_Later_Sibling_During_Propagation_Does_Not_Notify_It()
        {
            var parent = new Node();
            var children = CreateChildren(parent, 5);
            var notified = TrackNotifications(children);

            OnChanged(children[1], () => children[3].Parent = null);

            parent.SetValue(Node.ValueProperty, "changed");

            Assert.Equal(new[] { children[0], children[1], children[2], children[4] }, notified);
            Assert.Equal("default", children[3].GetValue(Node.ValueProperty));
        }

        [Fact]
        public void Removing_All_Children_During_Propagation_Stops_Propagation()
        {
            var parent = new Node();
            var children = CreateChildren(parent, 40);
            var notified = TrackNotifications(children);

            OnChanged(children[0], () =>
            {
                foreach (var child in children)
                    child.Parent = null;
            });

            parent.SetValue(Node.ValueProperty, "changed");

            Assert.Equal(new[] { children[0] }, notified);
        }

        [Fact]
        public void Removing_Many_Siblings_During_Propagation_Notifies_The_Remaining_In_Order()
        {
            var parent = new Node();
            var children = CreateChildren(parent, 100);
            var notified = TrackNotifications(children);

            // Removes enough children to make the parent reorganize its storage mid-propagation.
            OnChanged(children[10], () =>
            {
                for (var i = 0; i < children.Count; ++i)
                {
                    if (i % 10 != 5)
                        children[i].Parent = null;
                }
            });

            parent.SetValue(Node.ValueProperty, "changed");

            var expected = children.Take(11).Concat(children.Skip(11).Where((_, i) => (i + 11) % 10 == 5));
            Assert.Equal(expected, notified);
        }

        [Fact]
        public void Child_Added_During_Propagation_Has_New_Value_And_Is_Not_Notified_Twice()
        {
            var parent = new Node();
            var children = CreateChildren(parent, 5);
            var added = new Node();
            var addedNotifications = 0;

            added.PropertyChanged += (_, e) =>
            {
                if (e.Property == Node.ValueProperty)
                    ++addedNotifications;
            };

            var notified = TrackNotifications(children);

            OnChanged(children[1], () => added.Parent = parent);

            parent.SetValue(Node.ValueProperty, "changed");

            Assert.Equal(children, notified);
            Assert.Equal("changed", added.GetValue(Node.ValueProperty));
            Assert.Equal(1, addedNotifications);
        }

        [Fact]
        public void Child_Moved_To_Another_Parent_During_Propagation_Takes_The_New_Parents_Value()
        {
            var parent = new Node();
            var otherParent = new Node();
            var children = CreateChildren(parent, 5);

            otherParent.SetValue(Node.ValueProperty, "other");
            OnChanged(children[1], () => children[3].Parent = otherParent);

            parent.SetValue(Node.ValueProperty, "changed");

            Assert.Equal("other", children[3].GetValue(Node.ValueProperty));
            Assert.Equal("changed", children[4].GetValue(Node.ValueProperty));

            var notified = TrackNotifications(children, "again");
            parent.SetValue(Node.ValueProperty, "again");

            Assert.Equal(new[] { children[0], children[1], children[2], children[4] }, notified);
        }

        [Fact]
        public void Reparenting_Between_Two_Parents_Keeps_Each_Parents_Order()
        {
            var first = new Node();
            var second = new Node();
            var children = CreateChildren(first, 20);

            // Odd children move to the second parent, last one first.
            for (var i = children.Count - 1; i >= 0; --i)
            {
                if (i % 2 == 1)
                {
                    children[i].Parent = null;
                    children[i].Parent = second;
                }
            }

            var notifiedByFirst = TrackNotifications(children, "first");
            var notifiedBySecond = TrackNotifications(children, "second");

            first.SetValue(Node.ValueProperty, "first");
            second.SetValue(Node.ValueProperty, "second");

            Assert.Equal(children.Where((_, i) => i % 2 == 0), notifiedByFirst);
            Assert.Equal(children.Where((_, i) => i % 2 == 1).Reverse(), notifiedBySecond);
        }

        [Fact]
        public void Random_Adds_And_Removes_Across_Many_Parents_Match_A_List_Model()
        {
            const int ParentCount = 8;
            const int ChildCount = 300;

            var random = new Random(12345);
            var parents = Enumerable.Range(0, ParentCount).Select(_ => new Node()).ToList();
            var model = parents.Select(_ => new List<Node>()).ToList();
            var children = Enumerable.Range(0, ChildCount).Select(_ => new Node()).ToList();
            var owner = new Dictionary<Node, int>();

            for (var step = 0; step < 6000; ++step)
            {
                var child = children[random.Next(ChildCount)];

                if (owner.Remove(child, out var current))
                {
                    child.Parent = null;
                    model[current].Remove(child);
                    Assert.Equal(model[current], GetChildren(parents[current]));
                }

                // Leaves the child detached one time in three, so that parents shrink as well as grow.
                if (random.Next(3) != 0)
                {
                    var target = random.Next(ParentCount);
                    child.Parent = parents[target];
                    model[target].Add(child);
                    owner[child] = target;
                    Assert.Equal(model[target], GetChildren(parents[target]));
                }

                if (step % 250 == 249)
                {
                    for (var p = 0; p < ParentCount; ++p)
                    {
                        var value = $"step{step}parent{p}";
                        var notified = TrackNotifications(children, value);

                        parents[p].SetValue(Node.ValueProperty, value);

                        Assert.Equal(model[p], notified);
                    }
                }
            }
        }

        [Theory]
        [InlineData(RemovalOrder.FirstToLast)]
        [InlineData(RemovalOrder.LastToFirst)]
        [InlineData(RemovalOrder.Random)]
        public void Removing_Children_Keeps_The_Walked_Slots_Proportional_To_The_Children_Left(RemovalOrder order)
        {
            var parent = new Node();
            var children = CreateChildren(parent, 1000);
            var remaining = new List<Node>(children);
            var toRemove = new List<Node>(children);

            if (order == RemovalOrder.LastToFirst)
                toRemove.Reverse();
            else if (order == RemovalOrder.Random)
                Shuffle(toRemove, new Random(7));

            foreach (var child in toRemove)
            {
                child.Parent = null;
                remaining.Remove(child);

                var collection = parent.InheritanceChildren!;
                var count = remaining.Count;

                Assert.Equal(count, collection.Count);
                Assert.True(
                    collection.SlotCount <= Math.Max(count * 2, count + 7),
                    $"{collection.SlotCount} slots are walked for {count} children.");
            }

            Assert.Equal(0, parent.InheritanceChildren!.SlotCount);
            Assert.False(parent.HasInheritanceChildren);
        }

        [Fact]
        public void Removing_Children_Last_To_First_Leaves_No_Cleared_Slots()
        {
            var parent = new Node();
            var children = CreateChildren(parent, 100);
            var capacity = parent.InheritanceChildren!.Capacity;

            for (var i = children.Count - 1; i >= 0; --i)
            {
                children[i].Parent = null;
                Assert.Equal(i, parent.InheritanceChildren.SlotCount);
            }

            Assert.Equal(capacity, parent.InheritanceChildren.Capacity);
        }

        [Fact]
        public void Replacing_A_Single_Child_Repeatedly_Does_Not_Grow_The_Storage()
        {
            var parent = new Node();
            var child = new Node { Parent = parent };
            var capacity = parent.InheritanceChildren!.Capacity;

            for (var i = 0; i < 1000; ++i)
            {
                child.Parent = null;
                child = new Node { Parent = parent };
            }

            Assert.Equal(1, parent.InheritanceChildren.SlotCount);
            Assert.Equal(capacity, parent.InheritanceChildren.Capacity);
        }

        [Fact]
        public void Adding_At_The_End_While_Removing_From_The_Start_Does_Not_Grow_The_Storage()
        {
            var parent = new Node();
            var queue = new Queue<Node>(CreateChildren(parent, 10));

            for (var i = 0; i < 10000; ++i)
            {
                queue.Dequeue().Parent = null;
                queue.Enqueue(new Node { Parent = parent });

                Assert.True(parent.InheritanceChildren!.Capacity <= 40);
            }

            Assert.Equal(queue, GetChildren(parent));
        }

        [Fact]
        public void Children_Of_An_Object_That_Never_Had_Any_Enumerate_As_Empty()
        {
            var target = new Node();

            Assert.False(target.HasInheritanceChildren);
            Assert.Empty(GetChildren(target));
        }

        private static List<AvaloniaObject> GetChildren(AvaloniaObject parent)
        {
            var result = new List<AvaloniaObject>();

            foreach (var child in parent.GetInheritanceChildren())
                result.Add(child);

            return result;
        }

        private static List<Node> CreateChildren(Node parent, int count)
        {
            var result = new List<Node>(count);

            for (var i = 0; i < count; ++i)
                result.Add(new Node { Parent = parent });

            return result;
        }

        /// <summary>
        /// Records, in order, the nodes on which the inherited value changes to <paramref name="value"/>.
        /// </summary>
        private static List<Node> TrackNotifications(IEnumerable<Node> nodes, string value = "changed")
        {
            var result = new List<Node>();

            foreach (var node in nodes)
            {
                node.PropertyChanged += (_, e) =>
                {
                    if (e.Property == Node.ValueProperty && (string?)e.NewValue == value)
                        result.Add(node);
                };
            }

            return result;
        }

        private static void OnChanged(Node node, Action action)
        {
            node.PropertyChanged += (_, e) =>
            {
                if (e.Property == Node.ValueProperty && (string?)e.NewValue == "changed")
                    action();
            };
        }

        private static void Shuffle<T>(List<T> list, Random random)
        {
            for (var i = list.Count - 1; i > 0; --i)
            {
                var j = random.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }

        private class Node : AvaloniaObject
        {
            public static readonly StyledProperty<string> ValueProperty =
                AvaloniaProperty.Register<Node, string>("Value", "default", inherits: true);

            public Node? Parent
            {
                get => (Node?)InheritanceParent;
                set => InheritanceParent = value;
            }
        }
    }
}
