using System;
using System.Runtime.CompilerServices;
using Avalonia.Data;
using Avalonia.Data.Core;
using Avalonia.PropertyStore;
using Avalonia.UnitTests;
using Moq;
using Xunit;

namespace Avalonia.Base.UnitTests.PropertyStore;

public class IValueEntryTests : ScopedTestBase
{
    [Fact]
    public void TryGetValue_Returns_False_When_Untyped_Entry_Returns_UnsetValue_For_String()
    {
        var entry = CreateUnsetEntry(TestObject.TextProperty);

        Assert.False(IValueEntry.TryGetValue<string>(entry, out var value));
        Assert.Null(value);
    }

    [Fact]
    public void TryGetValue_Returns_False_When_Untyped_Entry_Returns_UnsetValue_For_Int()
    {
        var entry = CreateUnsetEntry(TestObject.NumberProperty);

        Assert.False(IValueEntry.TryGetValue<int>(entry, out var value));
        Assert.Equal(0, value);
    }

    [Fact]
    public void TryGetValue_Returns_False_When_Untyped_Entry_Returns_UnsetValue_For_Object()
    {
        var entry = CreateUnsetEntry(StyledElement.DataContextProperty);

        Assert.False(IValueEntry.TryGetValue<object>(entry, out var value));
        Assert.Null(value);
    }

    [Fact]
    public void Styled_Property_Uses_Default_When_Untyped_Entry_Returns_UnsetValue()
    {
        var target = new TestObject();
        target.SetValue(TestObject.TextProperty, "style", BindingPriority.Style);
        var frame = new ImmediateValueFrame(BindingPriority.Template);
        frame.AddBinding(CreateUnsetEntry(TestObject.TextProperty));

        target.GetValueStore().AddFrame(frame);

        Assert.Equal("default", target.GetValue(TestObject.TextProperty));
        Assert.Equal(BindingPriority.Template, target.GetDiagnosticInternal(TestObject.TextProperty).Priority);
    }

    [Fact]
    public void Direct_Property_Uses_Unset_Value_When_Untyped_Entry_Returns_UnsetValue()
    {
        var target = new TestObject { Number = 42 };
        var entry = CreateUnsetEntry(TestObject.NumberProperty);

        TestObject.NumberProperty.RouteSetDirectValueUnchecked(target, entry);

        Assert.Equal(-1, target.Number);
    }

    [Fact]
    public void TryGetValue_Returns_False_When_TemplateBinding_Target_Is_Collected()
    {
        var templatedParent = new TestObject();
        templatedParent.SetValue(TestObject.TextProperty, "initial");
        var changedCount = 0;
        var (entry, target) = CreateTemplateBinding(templatedParent, () => changedCount++);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.False(target.TryGetTarget(out _));

        templatedParent.SetValue(TestObject.TextProperty, "updated");

        Assert.Equal(1, changedCount);
        Assert.True(entry.HasValue());
        Assert.Same(AvaloniaProperty.UnsetValue, entry.GetValue());
        Assert.False(IValueEntry.TryGetValue<string>(entry, out var value));
        Assert.Null(value);
        GC.KeepAlive(templatedParent);
    }

    private static IValueEntry CreateUnsetEntry(AvaloniaProperty property) =>
        Mock.Of<IValueEntry>(e => e.Property == property &&
            e.HasValue() && e.GetValue() == AvaloniaProperty.UnsetValue);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (IValueEntry, WeakReference<TestObject>) CreateTemplateBinding(
        TestObject templatedParent,
        Action onChanged)
    {
        var target = new TestObject { TemplatedParent = templatedParent };
        var binding = new TemplateBinding(TestObject.TextProperty);
        var expression = (TemplateBindingExpression)binding.CreateInstance(target, TestObject.TextProperty, null);
        var sink = new Mock<IBindingExpressionSink>();
        sink.Setup(s => s.OnChanged(expression, It.IsAny<bool>(), It.IsAny<bool>()))
            .Callback(() => onChanged());

        // A ValueStore sink would keep the target alive.
        expression.Attach(sink.Object, null, target, TestObject.TextProperty, BindingPriority.Template);
        expression.Start(produceValue: false);
        Assert.Equal("initial", expression.GetValue());

        return (expression, new(target));
    }

    private class TestObject : StyledElement
    {
        public static readonly StyledProperty<string> TextProperty =
            AvaloniaProperty.Register<TestObject, string>("Text", "default");

        public static readonly DirectProperty<TestObject, int> NumberProperty =
            AvaloniaProperty.RegisterDirect<TestObject, int>(nameof(Number), o => o.Number,
                (o, v) => o.Number = v, unsetValue: -1);

        private int _number;

        public int Number
        {
            get => _number;
            set => SetAndRaise(NumberProperty, ref _number, value);
        }
    }
}
