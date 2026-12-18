#nullable enable
using System;
using System.Linq;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.UnitTests;
using BenchmarkDotNet.Attributes;

namespace Avalonia.Benchmarks.Themes;

/// <summary>
/// A Fluent-themed form with buttons, text boxes, check boxes and a list box.
/// Measures property changes that most controls in the tree don't handle.
/// </summary>
[MemoryDiagnoser]
public class FluentForm : IDisposable
{
    private readonly IDisposable _app;
    private readonly TestRoot _root;
    private readonly object _dataContext1 = new();
    private readonly object _dataContext2 = new();
    private bool _toggle;

    public FluentForm()
    {
        _app = UnitTestApplication.Start(TestServices.StyledWindow.With(theme: () =>
        {
            AssetLoader.RegisterResUriParsers();
            return new Styles { new Avalonia.Themes.Fluent.FluentTheme() };
        }));

        var panel = new StackPanel();

        for (var i = 0; i < 20; i++)
            panel.Children.Add(new Button { Content = "Button " + i, HorizontalAlignment = HorizontalAlignment.Stretch });
        for (var i = 0; i < 5; i++)
            panel.Children.Add(new TextBox { Text = "Text " + i });
        for (var i = 0; i < 5; i++)
            panel.Children.Add(new CheckBox { Content = "Check " + i });

        panel.Children.Add(new ListBox
        {
            ItemsSource = Enumerable.Range(0, 20).Select(x => "Item " + x).ToList(),
            Height = 300
        });

        _root = new TestRoot(true, panel)
        {
            Renderer = new NullRenderer(),
            ClientSize = new Size(800, 1200)
        };

        _root.LayoutManager.ExecuteInitialLayoutPass();
        Dispatcher.UIThread.RunJobs(DispatcherPriority.Loaded);
    }

    /// <summary>
    /// Resizes the root and runs a layout pass, which changes the bounds of most controls.
    /// </summary>
    [Benchmark, MethodImpl(MethodImplOptions.NoInlining)]
    public void Resize_Layout()
    {
        _toggle = !_toggle;
        _root.ClientSize = new Size(_toggle ? 700 : 800, 1200);
        _root.InvalidateMeasure();
        _root.LayoutManager.ExecuteLayoutPass();
    }

    [Benchmark, MethodImpl(MethodImplOptions.NoInlining)]
    public void Change_FontSize()
    {
        _toggle = !_toggle;
        _root.SetValue(TextElement.FontSizeProperty, _toggle ? 15.0 : 14.0);
    }

    [Benchmark, MethodImpl(MethodImplOptions.NoInlining)]
    public void Change_DataContext()
    {
        _toggle = !_toggle;
        _root.DataContext = _toggle ? _dataContext1 : _dataContext2;
    }

    [GlobalCleanup]
    public void Dispose() => _app.Dispose();
}
