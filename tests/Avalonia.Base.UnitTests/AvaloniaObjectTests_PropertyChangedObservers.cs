using System;
using System.Collections.Generic;
using Avalonia.Data;
using Avalonia.Diagnostics;
using Avalonia.PropertyStore;
using Avalonia.UnitTests;
using Xunit;

namespace Avalonia.Base.UnitTests
{
    public class AvaloniaObjectTests_PropertyChangedObservers : ScopedTestBase
    {
        [Fact]
        public void Observer_Is_Called_Only_For_Its_Property()
        {
            var target = new Class1();
            var observer = new Observer();

            target.AddPropertyChangedObserver(Class1.FooProperty, observer);
            target.SetValue(Class1.BarProperty, "bar");
            target.SetValue(Class1.FooProperty, "foo");

            Assert.Equal(new[] { "foo" }, observer.Values);
        }

        [Fact]
        public void Observer_Is_Called_For_Direct_Property_With_Added_Owner()
        {
            var target = new Class2();
            var observer = new Observer();

            target.AddPropertyChangedObserver(Class1.DirectProperty, observer);
            target.Direct = "foo";
            target.RemovePropertyChangedObserver(Class1.DirectProperty, observer);
            target.Direct = "bar";

            Assert.Equal(new[] { "foo" }, observer.Values);
        }

        [Fact]
        public void Observer_Is_Called_Before_PropertyChanged_Handlers()
        {
            var target = new Class1();
            var order = new List<string>();
            var observer = new Observer { Callback = () => order.Add("observer") };

            target.PropertyChanged += (_, _) => order.Add("event");
            target.AddPropertyChangedObserver(Class1.FooProperty, observer);
            target.SetValue(Class1.FooProperty, "foo");

            Assert.Equal(new[] { "observer", "event" }, order);
        }

        [Fact]
        public void Observer_Removed_During_Notification_Is_Still_Called_For_It()
        {
            var target = new Class1();
            var second = new Observer();
            var first = new Observer
            {
                Callback = () => target.RemovePropertyChangedObserver(Class1.FooProperty, second)
            };

            target.AddPropertyChangedObserver(Class1.FooProperty, first);
            target.AddPropertyChangedObserver(Class1.FooProperty, second);
            target.SetValue(Class1.FooProperty, "foo");
            target.SetValue(Class1.FooProperty, "bar");

            Assert.Equal(new[] { "foo" }, second.Values);
        }

        [Fact]
        public void Observer_Added_During_Notification_Is_Called_From_The_Next_One()
        {
            var target = new Class1();
            var second = new Observer();
            var added = false;
            var first = new Observer();

            first.Callback = () =>
            {
                if (!added)
                    target.AddPropertyChangedObserver(Class1.FooProperty, second);
                added = true;
            };

            target.AddPropertyChangedObserver(Class1.FooProperty, first);
            target.SetValue(Class1.FooProperty, "foo");
            target.SetValue(Class1.FooProperty, "bar");

            Assert.Equal(new[] { "bar" }, second.Values);
        }

        [Fact]
        public void Observer_Removed_In_Nested_Notification_Is_Still_Called_For_Outer_One()
        {
            var target = new Class1();
            var second = new Observer();
            var first = new Observer();

            first.Callback = () =>
            {
                if (target.GetValue(Class1.FooProperty) == "foo")
                    target.SetValue(Class1.FooProperty, "nested");
                else
                    target.RemovePropertyChangedObserver(Class1.FooProperty, second);
            };

            target.AddPropertyChangedObserver(Class1.FooProperty, first);
            target.AddPropertyChangedObserver(Class1.FooProperty, second);
            target.SetValue(Class1.FooProperty, "foo");

            Assert.Equal(new[] { "nested", "foo" }, second.Values);
        }

        [Fact]
        public void Observers_Are_Listed_As_PropertyChanged_Subscribers()
        {
            var target = new Class1();
            var observer = new Observer();

            target.AddPropertyChangedObserver(Class1.FooProperty, observer);

            var subscriber = Assert.Single(((IAvaloniaObjectDebug)target).GetPropertyChangedSubscribers()!);
            Assert.Same(observer, subscriber.Target);

            target.RemovePropertyChangedObserver(Class1.FooProperty, observer);

            Assert.Null(((IAvaloniaObjectDebug)target).GetPropertyChangedSubscribers());
        }

        [Fact]
        public void TemplateBinding_Removes_Its_Observers_When_Disposed()
        {
            var parent = new StyledElement { DataContext = "foo" };
            var target = new StyledElement { TemplatedParent = parent };

            var subscription = target.Bind(StyledElement.DataContextProperty, new TemplateBinding(StyledElement.DataContextProperty));

            Assert.Equal("foo", target.DataContext);
            Assert.NotNull(((IAvaloniaObjectDebug)parent).GetPropertyChangedSubscribers());
            Assert.NotNull(((IAvaloniaObjectDebug)target).GetPropertyChangedSubscribers());

            subscription.Dispose();

            Assert.Null(((IAvaloniaObjectDebug)parent).GetPropertyChangedSubscribers());
            Assert.Null(((IAvaloniaObjectDebug)target).GetPropertyChangedSubscribers());
        }

        [Fact]
        public void GetObservable_Variants_Remove_Their_Observers_When_Disposed()
        {
            var target = new Class1();

            var subscriptions = new[]
            {
                target.GetObservable(Class1.FooProperty).Subscribe(_ => { }),
                target.GetBindingObservable(Class1.FooProperty).Subscribe(_ => { }),
                target.GetPropertyChangedObservable(Class1.FooProperty).Subscribe(_ => { }),
            };

            Assert.Equal(3, ((IAvaloniaObjectDebug)target).GetPropertyChangedSubscribers()!.Length);

            foreach (var subscription in subscriptions)
                subscription.Dispose();

            Assert.Null(((IAvaloniaObjectDebug)target).GetPropertyChangedSubscribers());
        }

        private class Class1 : AvaloniaObject
        {
            public static readonly StyledProperty<string> FooProperty =
                AvaloniaProperty.Register<Class1, string>("Foo", "foodefault");

            public static readonly StyledProperty<string> BarProperty =
                AvaloniaProperty.Register<Class1, string>("Bar", "bardefault");

            public static readonly DirectProperty<Class1, string?> DirectProperty =
                AvaloniaProperty.RegisterDirect<Class1, string?>("Direct", o => null);
        }

        private class Class2 : AvaloniaObject
        {
            public static readonly DirectProperty<Class2, string?> DirectProperty =
                Class1.DirectProperty.AddOwner<Class2>(o => o.Direct);

            private string? _direct;

            public string? Direct
            {
                get => _direct;
                set => SetAndRaise(DirectProperty, ref _direct, value);
            }
        }

        private class Observer : IPropertyChangedObserver
        {
            public List<object?> Values { get; } = new();
            public Action? Callback { get; set; }

            public void OnPropertyChanged(AvaloniaObject sender, AvaloniaPropertyChangedEventArgs e)
            {
                Values.Add(e.NewValue);
                Callback?.Invoke();
            }
        }
    }
}
