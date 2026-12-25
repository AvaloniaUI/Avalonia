using System;
using Avalonia.Collections;
using Avalonia.LogicalTree;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Engines;

#nullable enable

namespace Avalonia.Benchmarks.Base
{
    /// <summary>
    /// Measures adding and removing the logical children of a plain <see cref="StyledElement"/>, with no visuals
    /// involved, as the number of children grows.
    /// </summary>
    [MemoryDiagnoser]
    [SimpleJob(RunStrategy.Monitoring, launchCount: 1, warmupCount: 2, iterationCount: 7)]
    public class StyledElement_LogicalChildren
    {
        private TestElement _parent = null!;
        private TestElement[] _children = null!;
        private TestElement[] _spares = null!;
        private int[] _removalOrder = null!;

        [Params(1000, 5000, 20000)]
        public int Count { get; set; }

        [IterationSetup(Target = nameof(Add))]
        public void SetupEmpty() => Create(populate: false, ChildOrder.Forward);

        [IterationSetup(Targets = new[] { nameof(RemoveFirstToLast), nameof(RemoveAtFirstToLast), nameof(Clear) })]
        public void SetupForward() => Create(populate: true, ChildOrder.Forward);

        [IterationSetup(Targets = new[] { nameof(RemoveLastToFirst), nameof(RemoveAtLastToFirst) })]
        public void SetupReverse() => Create(populate: true, ChildOrder.Reverse);

        [IterationSetup(Targets = new[] { nameof(RemoveRandom), nameof(AddRemoveMixed) })]
        public void SetupRandom() => Create(populate: true, ChildOrder.Random);

        [Benchmark]
        public void Add()
        {
            var logicalChildren = _parent.Children;

            foreach (var child in _children)
                logicalChildren.Add(child);
        }

        [Benchmark]
        public void RemoveFirstToLast() => RemoveInOrder();

        [Benchmark]
        public void RemoveLastToFirst() => RemoveInOrder();

        [Benchmark]
        public void RemoveRandom() => RemoveInOrder();

        [Benchmark]
        public void RemoveAtFirstToLast()
        {
            var logicalChildren = _parent.Children;

            for (var i = 0; i < _children.Length; ++i)
                logicalChildren.RemoveAt(0);
        }

        [Benchmark]
        public void RemoveAtLastToFirst()
        {
            var logicalChildren = _parent.Children;

            for (var i = _children.Length - 1; i >= 0; --i)
                logicalChildren.RemoveAt(i);
        }

        [Benchmark]
        public void Clear() => _parent.Children.Clear();

        /// <summary>
        /// Removes a random child and appends a new one, once per initial child.
        /// </summary>
        [Benchmark]
        public void AddRemoveMixed()
        {
            var logicalChildren = _parent.Children;

            for (var i = 0; i < _removalOrder.Length; ++i)
            {
                logicalChildren.Remove(_children[_removalOrder[i]]);
                logicalChildren.Add(_spares[i]);
            }
        }

        private void RemoveInOrder()
        {
            var logicalChildren = _parent.Children;

            foreach (var index in _removalOrder)
                logicalChildren.Remove(_children[index]);
        }

        private void Create(bool populate, ChildOrder order)
        {
            _parent = new TestElement();
            _children = new TestElement[Count];
            _spares = new TestElement[Count];

            for (var i = 0; i < Count; ++i)
            {
                _children[i] = new TestElement();
                _spares[i] = new TestElement();
            }

            if (populate)
                _parent.Children.AddRange(_children);

            _removalOrder = ChildOrders.Create(Count, order);
        }

        private class TestElement : StyledElement
        {
            public IAvaloniaList<ILogical> Children => LogicalChildren;
        }
    }

    internal enum ChildOrder
    {
        Forward,
        Reverse,
        Random
    }

    internal static class ChildOrders
    {
        public static int[] Create(int count, ChildOrder order)
        {
            var result = new int[count];

            for (var i = 0; i < count; ++i)
                result[i] = order == ChildOrder.Reverse ? count - 1 - i : i;

            if (order == ChildOrder.Random)
            {
                var random = new Random(42);

                for (var i = count - 1; i > 0; --i)
                {
                    var j = random.Next(i + 1);
                    (result[i], result[j]) = (result[j], result[i]);
                }
            }

            return result;
        }
    }
}
