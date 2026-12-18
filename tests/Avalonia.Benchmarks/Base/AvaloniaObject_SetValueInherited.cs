using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

#nullable enable

namespace Avalonia.Benchmarks.Base
{
    /// <summary>
    /// Measures propagating a change of an inherited property through a tree of about 10000 objects, for trees
    /// of different widths.
    /// </summary>
    [MemoryDiagnoser]
    public class AvaloniaObject_SetValueInherited
    {
        private TestClass _root = null!;
        private int _value;

        public AvaloniaObject_SetValueInherited()
        {
            RuntimeHelpers.RunClassConstructor(typeof(TestClass).TypeHandle);
        }

        [Params(2, 10, 100)]
        public int ChildrenPerObject { get; set; }

        [GlobalSetup]
        public void Setup()
        {
            var depth = 1;

            for (var count = ChildrenPerObject; count < 10000; count *= ChildrenPerObject)
                ++depth;

            _root = new TestClass();
            AddChildren(_root, depth);
        }

        [Benchmark]
        public void SetInheritedValue()
        {
            _root.SetValue(TestClass.ValueProperty, ++_value);
        }

        private void AddChildren(TestClass parent, int depth)
        {
            for (var i = 0; i < ChildrenPerObject; ++i)
            {
                var child = new TestClass();
                child.SetParent(parent);

                if (depth > 1)
                    AddChildren(child, depth - 1);
            }
        }

        private class TestClass : AvaloniaObject
        {
            public static readonly StyledProperty<int> ValueProperty =
                AvaloniaProperty.Register<TestClass, int>("Value", inherits: true);

            public void SetParent(TestClass parent) => InheritanceParent = parent;
        }
    }
}
