#nullable enable
using System;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Data;
using Avalonia.Media;
using Avalonia.UnitTests;
using BenchmarkDotNet.Attributes;

namespace Avalonia.Benchmarks.Data;

/// <summary>
/// 200 rows of text blocks bound to their row's data context.
/// Measures property changes on bound controls that don't affect the bindings.
/// </summary>
[MemoryDiagnoser]
public class BoundControls : IDisposable
{
    private readonly IDisposable _app;
    private readonly TestRoot _root;
    private bool _toggle;

    public BoundControls()
    {
        _app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

        var panel = new StackPanel();

        for (var i = 0; i < 200; i++)
        {
            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,*"),
                DataContext = new Item { Name = "Item " + i, Value = i }
            };

            var name = new TextBlock();
            name.Bind(TextBlock.TextProperty, new Binding(nameof(Item.Name)));
            var value = new TextBlock();
            value.Bind(TextBlock.TextProperty, new Binding(nameof(Item.Value)));
            Grid.SetColumn(value, 1);

            row.Children.Add(name);
            row.Children.Add(value);
            panel.Children.Add(row);
        }

        _root = new TestRoot
        {
            Child = panel,
            Renderer = new NullRenderer(),
            ClientSize = new Size(800, 5000)
        };

        _root.LayoutManager.ExecuteInitialLayoutPass();
    }

    /// <summary>
    /// Resizes the root and runs a layout pass, which changes the bounds of every text block.
    /// </summary>
    [Benchmark, MethodImpl(MethodImplOptions.NoInlining)]
    public void Resize_Layout()
    {
        _toggle = !_toggle;
        _root.ClientSize = new Size(_toggle ? 700 : 800, 5000);
        _root.InvalidateMeasure();
        _root.LayoutManager.ExecuteLayoutPass();
    }

    [Benchmark, MethodImpl(MethodImplOptions.NoInlining)]
    public void Change_Foreground()
    {
        _toggle = !_toggle;
        _root.SetValue(TextElement.ForegroundProperty, _toggle ? Brushes.Red : Brushes.Blue);
    }

    [GlobalCleanup]
    public void Dispose() => _app.Dispose();

    private class Item
    {
        public string? Name { get; set; }
        public int Value { get; set; }
    }
}
