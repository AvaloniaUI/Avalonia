using System;
using System.Collections.Generic;
using Avalonia.Data;
using Avalonia.Styling;
using Avalonia.UnitTests;
using Xunit;

namespace Avalonia.Base.UnitTests.Data;

public class PushBindingTests : ScopedTestBase
{
    private sealed class TestObject : StyledElement
    {
        public static readonly StyledProperty<string?> LabelProperty =
            AvaloniaProperty.Register<TestObject, string?>(nameof(Label), defaultBindingMode: BindingMode.TwoWay);

        public string? Label
        {
            get => GetValue(LabelProperty);
            set => SetValue(LabelProperty, value);
        }
    }

    private sealed class ManualPushSource : IPushBindingTwoWaySource
    {
        private readonly List<IPushBindingTarget> _targets = new();
        public int SubscribeCount { get; private set; }
        public int DisposeCount { get; private set; }
        public string? CurrentValue { get; set; }
        public object? LastWrittenValue { get; private set; }

        public ManualPushSource(string? initial) => CurrentValue = initial;

        public IDisposable Subscribe(IPushBindingTarget target)
        {
            SubscribeCount++;
            _targets.Add(target);
            target.PushValue(CurrentValue);
            return new Subscription(this, target);
        }

        public void Push(object? value)
        {
            CurrentValue = value as string;
            for (var i = 0; i < _targets.Count; i++)
                _targets[i].PushValue(value);
        }

        public bool WriteValueToSource(AvaloniaObject target, object? value)
        {
            LastWrittenValue = value;
            CurrentValue = value as string;
            return true;
        }

        private sealed class Subscription(ManualPushSource owner, IPushBindingTarget target) : IDisposable
        {
            private bool _disposed;
            public void Dispose()
            {
                if (_disposed)
                    return;
                _disposed = true;
                owner.DisposeCount++;
                owner._targets.Remove(target);
            }
        }
    }

    [Fact]
    public void Bind_Pushes_Initial_And_Subsequent_Values_And_Disposes_Cleanly()
    {
        var source = new ManualPushSource("Initial");
        var target = new TestObject();

        var sub = target.Bind(TestObject.LabelProperty, new PushBinding(source));

        Assert.Equal("Initial", target.Label);
        Assert.Equal(1, source.SubscribeCount);

        source.Push("Updated");
        Assert.Equal("Updated", target.Label);

        source.Push(BindingOperations.DoNothing);
        Assert.Equal("Updated", target.Label);

        source.Push(AvaloniaProperty.UnsetValue);
        Assert.Null(target.Label);

        sub.Dispose();
        Assert.Equal(1, source.DisposeCount);

        source.Push("AfterDispose");
        Assert.Null(target.Label);
    }

    [Fact]
    public void Setter_In_Style_Activates_Pushes_And_Deactivates_Cleanly()
    {
        var source = new ManualPushSource("ActiveValue");
        var target = new TestObject();
        var style = new Style(x => x.OfType<TestObject>().Class("hot"))
        {
            Setters =
            {
                new Setter(TestObject.LabelProperty, new PushBinding(source))
            }
        };

        target.Styles.Add(style);
        target.ApplyStyling();

        Assert.Null(target.Label);
        Assert.Equal(0, source.SubscribeCount);

        target.Classes.Add("hot");
        Assert.Equal("ActiveValue", target.Label);
        Assert.Equal(1, source.SubscribeCount);

        source.Push("LiveUpdate");
        Assert.Equal("LiveUpdate", target.Label);

        target.Classes.Remove("hot");
        Assert.Null(target.Label);
        Assert.Equal(1, source.DisposeCount);
    }

    [Fact]
    public void Delegate_Constructor_Works_And_Exposes_Target_Metadata()
    {
        var target = new TestObject();
        AvaloniaObject? seenTarget = null;
        AvaloniaProperty? seenProperty = null;
        Type? seenType = null;

        using var sub = target.Bind(TestObject.LabelProperty, new PushBinding(t =>
        {
            seenTarget = t.Target;
            seenProperty = t.TargetProperty;
            seenType = t.TargetType;
            t.PushValue("FromDelegate");
            return null;
        }));

        Assert.Same(target, seenTarget);
        Assert.Same(TestObject.LabelProperty, seenProperty);
        Assert.Equal(typeof(string), seenType);
        Assert.Equal("FromDelegate", target.Label);
    }

    [Fact]
    public void TwoWay_Source_Receives_Target_Writes()
    {
        var source = new ManualPushSource("Initial");
        var target = new TestObject();

        using var sub = target.Bind(TestObject.LabelProperty, new PushBinding(source));
        Assert.Equal("Initial", target.Label);

        target.SetCurrentValue(TestObject.LabelProperty, "EditedByTarget");
        Assert.Equal("EditedByTarget", source.LastWrittenValue);
        Assert.Equal("EditedByTarget", source.CurrentValue);
    }
}
