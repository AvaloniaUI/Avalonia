using Avalonia.Benchmarks.Base;
using Avalonia.Controls;
using Avalonia.UnitTests;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Engines;

#nullable enable

namespace Avalonia.Benchmarks.Layout
{
    /// <summary>
    /// Measures adding and removing the children of a rooted <see cref="Panel"/> as the number of children grows.
    /// </summary>
    [MemoryDiagnoser]
    [SimpleJob(RunStrategy.Monitoring, launchCount: 1, warmupCount: 2, iterationCount: 7)]
    public class Panel_Children
    {
        private Panel _panel = null!;
        private Control[] _children = null!;
        private Control[] _spares = null!;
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
            var children = _panel.Children;

            foreach (var child in _children)
                children.Add(child);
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
            var children = _panel.Children;

            for (var i = 0; i < _children.Length; ++i)
                children.RemoveAt(0);
        }

        [Benchmark]
        public void RemoveAtLastToFirst()
        {
            var children = _panel.Children;

            for (var i = _children.Length - 1; i >= 0; --i)
                children.RemoveAt(i);
        }

        [Benchmark]
        public void Clear() => _panel.Children.Clear();

        /// <summary>
        /// Removes a random child and appends a new one, once per initial child.
        /// </summary>
        [Benchmark]
        public void AddRemoveMixed()
        {
            var children = _panel.Children;

            for (var i = 0; i < _removalOrder.Length; ++i)
            {
                children.Remove(_children[_removalOrder[i]]);
                children.Add(_spares[i]);
            }
        }

        private void RemoveInOrder()
        {
            var children = _panel.Children;

            foreach (var index in _removalOrder)
                children.Remove(_children[index]);
        }

        private void Create(bool populate, ChildOrder order)
        {
            _panel = new Panel();
            _children = new Control[Count];
            _spares = new Control[Count];

            for (var i = 0; i < Count; ++i)
            {
                _children[i] = new Control();
                _spares[i] = new Control();
            }

            _ = new TestRoot { Child = _panel, Renderer = new NullRenderer() };

            if (populate)
                _panel.Children.AddRange(_children);

            _removalOrder = ChildOrders.Create(Count, order);
        }
    }
}
