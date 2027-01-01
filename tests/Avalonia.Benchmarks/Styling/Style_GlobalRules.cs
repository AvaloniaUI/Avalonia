using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.UnitTests;
using BenchmarkDotNet.Attributes;

#nullable enable

namespace Avalonia.Benchmarks.Styling;

/// <summary>
/// About 120 root-level rules with type, class, descendant, child, :nth-child and :not selectors,
/// matched against rows of classed Borders.
/// </summary>
[MemoryDiagnoser]
public class Style_GlobalRules
{
    private const int ClassCount = 40;
    private const string HotClass = "hot";
    private const string RowClass = "row";
    private const int ToggleRows = 20;
    private const int ToggleColumns = 25;
    private const int AttachRows = 5;
    private const int AttachColumns = 20;

    private static readonly IBrush[] s_palette =
    [
        Brushes.SteelBlue, Brushes.IndianRed, Brushes.SeaGreen, Brushes.Goldenrod,
        Brushes.MediumPurple, Brushes.Teal, Brushes.Coral,
    ];

    private readonly List<Border> _leaves = new(ToggleRows * ToggleColumns);
    private readonly Panel _container = new();
    private TestRoot _root = null!;
    private bool _hot;
    private int _iteration;

    [GlobalSetup]
    public void Setup()
    {
        var rows = CreateRows(ToggleRows, ToggleColumns, 0, _leaves);
        _root = new TestRoot { Renderer = new NullRenderer() };
        _root.Styles.Add(CreateRules());
        _root.Child = new Panel { Children = { rows, _container } };

        var probe = _leaves[1];
        probe.Classes.Set(HotClass, true);
        if (probe.Background is null || Math.Abs(probe.Opacity - 0.6) > 1e-9 || !ReferenceEquals(probe.BorderBrush, Brushes.Black))
            throw new InvalidOperationException("The global rules were not applied.");
        probe.Classes.Set(HotClass, false);
    }

    /// <summary>Toggles the "hot" class on 500 Borders. One operation is one class change.</summary>
    [Benchmark(OperationsPerInvoke = ToggleRows * ToggleColumns)]
    public void Toggle_Class()
    {
        _hot = !_hot;
        foreach (var leaf in _leaves)
            leaf.Classes.Set(HotClass, _hot);
    }

    /// <summary>Creates, attaches and detaches a 5×20 subtree. One operation is one control.</summary>
    [Benchmark(OperationsPerInvoke = AttachRows * (AttachColumns + 1) + 1)]
    public void Attach_Detach_Subtree()
    {
        var subtree = CreateRows(AttachRows, AttachColumns, _iteration++, null);
        _container.Children.Add(subtree);
        _container.Children.Remove(subtree);
    }

    private static Styles CreateRules()
    {
        // An alternating-row rule, overridden by the :not(.hot) rules below while a Border isn't hot.
        var styles = new Styles
        {
            new Style(x => x.OfType<StackPanel>().Class(RowClass).Child().OfType<Border>().NthChild(2, 0))
            {
                Setters = { new Setter(Border.BorderBrushProperty, Brushes.Black) },
            },
        };
        for (var k = 0; k < ClassCount; k++)
        {
            var cls = ClassName(k);
            var brush = s_palette[k % s_palette.Length];

            styles.Add(new Style(x => x.OfType<Border>().Class(cls))
            {
                Setters = { new Setter(Border.BackgroundProperty, brush) },
            });
            styles.Add(new Style(x => x.OfType<StackPanel>().Class(RowClass).Descendant().OfType<Border>().Class(cls).Class(HotClass))
            {
                Setters = { new Setter(Visual.OpacityProperty, 0.6) },
            });
            styles.Add(new Style(x => x.OfType<Border>().Class(cls).Not(y => y.Class(HotClass)))
            {
                Setters = { new Setter(Border.BorderBrushProperty, brush) },
            });
        }
        return styles;
    }

    private static string ClassName(int index) => "c" + (index % ClassCount);

    private static StackPanel CreateRows(int rows, int columns, int classOffset, List<Border>? leaves)
    {
        var root = new StackPanel();
        for (var r = 0; r < rows; r++)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Classes.Add(RowClass);
            for (var c = 0; c < columns; c++)
            {
                var leaf = new Border { Width = 18, Height = 18, Margin = new Thickness(1), BorderThickness = new Thickness(1) };
                leaf.Classes.Add(ClassName(classOffset + r * columns + c));
                leaves?.Add(leaf);
                row.Children.Add(leaf);
            }
            root.Children.Add(row);
        }
        return root;
    }
}
