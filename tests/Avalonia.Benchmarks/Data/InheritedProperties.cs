using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.UnitTests;
using BenchmarkDotNet.Attributes;

namespace Avalonia.Benchmarks.Data;

[MemoryDiagnoser]
public class InheritedProperties
{
    private readonly TestRoot _root;
    private readonly TestRoot _borderRoot;
    private readonly List<Control> _controls = new();

    public InheritedProperties()
    {
        var panel = new StackPanel();

        _root = new TestRoot
        {
            Child = panel,
            Renderer = new NullRenderer()
        };

        _controls.Add(panel);
        _controls = ControlHierarchyCreator.CreateChildren(_controls, panel, 3, 5, 5);

        _root.LayoutManager.ExecuteInitialLayoutPass();

        _borderRoot = new TestRoot { Child = CreateBorderTree(), Renderer = new NullRenderer() };
        _borderRoot.LayoutManager.ExecuteInitialLayoutPass();
    }
    
    [Benchmark, MethodImpl(MethodImplOptions.NoInlining)]
    public void ChangeDataContext()
    {
        TestDataContext[] dataContexts = [new(), new(), new()];
            
        for (int i = 0; i < 100; i++)
        {
            for (int j = 0; j < dataContexts.Length; j++)
            {
                _root.DataContext = dataContexts[j];
            }
        }
    }

    /// <summary>
    /// Changes an inherited property that no class handles, over templated controls,
    /// so the template bindings of every template see the change.
    /// </summary>
    [Benchmark, MethodImpl(MethodImplOptions.NoInlining)]
    public void ChangeInheritedProperty_TemplatedTree()
    {
        for (var i = 0; i < 100; i++)
            _root.SetValue(LevelProperty, (double)i);
    }

    /// <summary>
    /// Changes an inherited property that no class handles, over about 2,100 controls without templates,
    /// so the cost is propagation and the OnPropertyChanged overrides.
    /// </summary>
    [Benchmark, MethodImpl(MethodImplOptions.NoInlining)]
    public void ChangeInheritedProperty_BorderTree()
    {
        for (var i = 0; i < 100; i++)
            _borderRoot.SetValue(LevelProperty, (double)i);
    }

    private static StackPanel CreateBorderTree()
    {
        var root = new StackPanel();
        for (var g = 0; g < 10; g++)
        {
            var group = new StackPanel();
            for (var s = 0; s < 10; s++)
            {
                var subGroup = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal };

                // A local value stops propagation below every 7th subgroup.
                if ((g * 10 + s) % 7 == 0)
                    subGroup.SetValue(LevelProperty, -2d);

                for (var l = 0; l < 10; l++)
                    subGroup.Children.Add(new Border { Width = 4, Height = 4, Child = new Border() });
                group.Children.Add(subGroup);
            }
            root.Children.Add(group);
        }
        return root;
    }

    public class TestDataContext;

    private static readonly AttachedProperty<double> LevelProperty =
        AvaloniaProperty.RegisterAttached<InheritedProperties, Control, double>("Level", -1, inherits: true);
}
