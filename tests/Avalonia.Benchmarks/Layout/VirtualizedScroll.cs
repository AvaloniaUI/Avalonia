using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.UnitTests;
using BenchmarkDotNet.Attributes;

#nullable enable

namespace Avalonia.Benchmarks.Layout;

/// <summary>
/// An ItemsControl with a VirtualizingStackPanel over 10,000 items, scrolled by a bit more than
/// 7 rows per step with a layout pass, so containers are recycled, rebound and measured.
/// </summary>
[MemoryDiagnoser]
public class VirtualizedScroll
{
    private const int ItemCount = 10_000;
    private const double ItemHeight = 24;
    private const double Step = 173;

    private static readonly IBrush[] s_brushes =
        [Brushes.SteelBlue, Brushes.IndianRed, Brushes.SeaGreen, Brushes.Goldenrod, Brushes.MediumPurple];

    private static readonly RowItem[] s_items = Enumerable.Range(0, ItemCount)
        .Select(i => new RowItem(40 + (i * 37) % 400, s_brushes[i % s_brushes.Length]))
        .ToArray();

    private ScrollViewer _scrollViewer = null!;
    private double _direction = 1;

    [GlobalSetup]
    public void Setup()
    {
        var itemsControl = new ItemsControl
        {
            ItemsSource = s_items,
            ItemsPanel = new FuncTemplate<Panel?>(() => new VirtualizingStackPanel()),
            ItemTemplate = new FuncDataTemplate<RowItem>((_, _) => CreateItem(), supportsRecycling: true),
            Template = new FuncControlTemplate<ItemsControl>((_, scope) =>
            {
                _scrollViewer = new ScrollViewer
                {
                    Name = "PART_ScrollViewer",
                    Template = new FuncControlTemplate<ScrollViewer>((_, svScope) =>
                        new ScrollContentPresenter { Name = "PART_ScrollContentPresenter" }.RegisterInNameScope(svScope)),
                    Content = new ItemsPresenter
                    {
                        Name = "PART_ItemsPresenter",
                        [~ItemsPresenter.ItemsPanelProperty] = new TemplateBinding(ItemsControl.ItemsPanelProperty),
                    }.RegisterInNameScope(scope),
                };
                return _scrollViewer.RegisterInNameScope(scope);
            }),
        };

        var root = new TestRoot { Renderer = new NullRenderer(), ClientSize = new Size(1280, 720), Child = itemsControl };
        root.LayoutManager.ExecuteInitialLayoutPass();
    }

    /// <summary>One operation is one scroll step and its layout pass.</summary>
    [Benchmark]
    public void Scroll_Step()
    {
        var scrollViewer = _scrollViewer;
        var max = scrollViewer.Extent.Height - scrollViewer.Viewport.Height;
        var y = scrollViewer.Offset.Y + _direction * Step;
        if (y >= max)
        {
            y = max;
            _direction = -1;
        }
        else if (y <= 0)
        {
            y = 0;
            _direction = 1;
        }
        scrollViewer.Offset = new Vector(0, y);
        scrollViewer.UpdateLayout();
    }

    private static Control CreateItem()
    {
        var bar = new Border
        {
            Height = 12,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var row = new Border
        {
            Height = ItemHeight,
            Padding = new Thickness(8, 0),
            BorderBrush = Brushes.LightGray,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = bar,
        };
        row.DataContextChanged += (_, _) =>
        {
            if (row.DataContext is RowItem item)
            {
                bar.Width = item.Width;
                bar.Background = item.Brush;
            }
        };
        return row;
    }

    private sealed record RowItem(double Width, IBrush Brush);
}
