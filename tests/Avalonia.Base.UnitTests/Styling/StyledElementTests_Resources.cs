using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Styling;
using Avalonia.UnitTests;
using Avalonia.Utilities;
using Xunit;

namespace Avalonia.Base.UnitTests.Styling
{
    public class StyledElementTests_Resources : ScopedTestBase
    {
        [Fact]
        public void FindResource_Should_Find_Control_Resource()
        {
            var target = new StyledElement
            {
                Resources =
                {
                    { "foo", "foo-value" },
                }
            };

            Assert.Equal("foo-value", target.FindResource("foo"));
        }

        [Fact]
        public void FindResource_Should_Find_Control_Resource_In_Parent()
        {
            Control target;

            var root = new Decorator
            {
                Resources =
                {
                    { "foo", "foo-value" },
                },
                Child = target = new Control(),
            };

            Assert.Equal("foo-value", target.FindResource("foo"));
        }

        [Fact]
        public void FindResource_Should_Find_Application_Resource()
        {
            Control target;

            var app = new Application
            {
                Resources =
                {
                    { "foo", "foo-value" },
                },
            };

            var root = new TestRoot
            {
                Child = target = new Control(),
                StylingParent = app,
            };

            Assert.Equal("foo-value", target.FindResource("foo"));
        }

        [Fact]
        public void FindResource_Should_Find_Style_Resource()
        {
            var target = new StyledElement
            {
                Styles =
                {
                    new Style
                    {
                        Resources =
                        {
                            { "foo", "foo-value" },
                        }
                    }
                },
                Resources =
                {
                    { "bar", "bar-value" },
                },
            };

            Assert.Equal("foo-value", target.FindResource("foo"));
        }

        [Fact]
        public void FindResource_Should_Find_Styles_Resource()
        {
            var target = new StyledElement
            {
                Styles =
                {
                    new Styles
                    {
                        Resources =
                        {
                            { "foo", "foo-value" },
                        }
                    }
                },
                Resources =
                {
                    { "bar", "bar-value" },
                },
            };

            Assert.Equal("foo-value", target.FindResource("foo"));
        }

        [Fact]
        public void FindResource_Should_Find_Application_Style_Resource()
        {
            Control target;

            var app = new Application
            {
                Styles =
                {
                    new Style
                    {
                        Resources =
                        {
                            { "foo", "foo-value" },
                        },
                    }
                },
                Resources =
                {
                    { "bar", "bar-value" },
                },
            };

            var root = new TestRoot
            {
                Child = target = new Control(),
                StylingParent = app,
            };

            Assert.Equal("foo-value", target.FindResource("foo"));
        }

        [Fact]
        public void Adding_Resource_Should_Call_Raise_ResourceChanged_On_Logical_Children()
        {
            Border child;

            var target = new ContentControl
            {
                Content = child = new Border(),
                Template = ContentControlTemplate(),
            };

            var raisedOnTarget = false;
            var raisedOnChild = false;

            target.Measure(Size.Infinity);
            target.ResourcesChanged += (_, __) => raisedOnTarget = true;
            child.ResourcesChanged += (_, __) => raisedOnChild = true;

            target.Resources.Add("foo", "bar");

            Assert.True(raisedOnTarget);
            Assert.True(raisedOnChild);
        }

        [Fact]
        public void Adding_Resource_To_Styles_Should_Raise_ResourceChanged()
        {
            var target = new Decorator();
            var raised = false;

            target.ResourcesChanged += (_, __) => raised = true;
            target.Styles.Resources.Add("foo", "bar");

            Assert.True(raised);
        }

        [Fact]
        public void Adding_Resource_To_Nested_Style_Should_Raise_ResourceChanged()
        {
            Style style;
            var target = new StyledElement
            {
                Styles =
                {
                    (style = new Style()),
                }
            };

            var raised = false;

            target.ResourcesChanged += (_, __) => raised = true;
            style.Resources.Add("foo", "bar");

            Assert.True(raised);
        }

        [Theory]
        [InlineData("Application.ResourcesChanged", false)]
        [InlineData("Application.ResourcesChanged", true)]
        [InlineData("Application.ActualThemeVariantChanged", false)]
        [InlineData("Application.ActualThemeVariantChanged", true)]
        [InlineData("StyledElement.ResourcesChanged", false)]
        [InlineData("StyledElement.ResourcesChanged", true)]
        [InlineData("StyledElement.ActualThemeVariantChanged", false)]
        [InlineData("StyledElement.ActualThemeVariantChanged", true)]
        [InlineData("Style.OwnerChanged", false)]
        [InlineData("Style.OwnerChanged", true)]
        [InlineData("Styles.OwnerChanged", false)]
        [InlineData("Styles.OwnerChanged", true)]
        [InlineData("ResourceProvider.OwnerChanged", false)]
        [InlineData("ResourceProvider.OwnerChanged", true)]
        public void Resource_Events_Preserve_Delegate_And_Reentrancy_Semantics(string eventName, bool indexed)
        {
            switch (eventName)
            {
                case "Application.ResourcesChanged":
                    TestResourcesChanged(new Application(), indexed);
                    break;
                case "Application.ActualThemeVariantChanged":
                    TestActualThemeVariantChanged(new Application(), indexed);
                    break;
                case "StyledElement.ResourcesChanged":
                    TestResourcesChanged(new StyledElement(), indexed);
                    break;
                case "StyledElement.ActualThemeVariantChanged":
                    TestActualThemeVariantChanged(new StyledElement(), indexed);
                    break;
                case "Style.OwnerChanged":
                    TestOwnerChanged(new Style(), indexed);
                    break;
                case "Styles.OwnerChanged":
                    TestOwnerChanged(new Styles(), indexed);
                    break;
                case "ResourceProvider.OwnerChanged":
                    TestOwnerChanged(new ResourceDictionary(), indexed);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(eventName));
            }
        }

        private static void TestResourcesChanged(IResourceHost host, bool indexed)
        {
            TestEvent<EventHandler<ResourcesChangedEventArgs>>(
                handler => host.ResourcesChanged += handler,
                handler => host.ResourcesChanged -= handler,
                () => host.NotifyHostedResourcesChanged(ResourcesChangedEventArgs.Create()),
                callback => callback.OnResourcesChanged,
                indexed);
        }

        private static void TestActualThemeVariantChanged(IThemeVariantHost host, bool indexed)
        {
            TestEvent<EventHandler>(
                handler => host.ActualThemeVariantChanged += handler,
                handler => host.ActualThemeVariantChanged -= handler,
                () => ((AvaloniaObject)host).SetValue(ThemeVariant.ActualThemeVariantProperty,
                    host.ActualThemeVariant == ThemeVariant.Light ? ThemeVariant.Dark : ThemeVariant.Light),
                callback => callback.OnChanged,
                indexed);
        }

        private static void TestOwnerChanged(IResourceProvider provider, bool indexed)
        {
            var owner = new StyledElement();

            TestEvent<EventHandler>(
                handler => provider.OwnerChanged += handler,
                handler => provider.OwnerChanged -= handler,
                () =>
                {
                    if (provider.Owner is null)
                        provider.AddOwner(owner);
                    else
                        provider.RemoveOwner(owner);
                },
                callback => callback.OnChanged,
                indexed);
        }

        private static void TestEvent<THandler>(
            Action<THandler> subscribe,
            Action<THandler> unsubscribe,
            Action raise,
            Func<EventCallback, THandler> toHandler,
            bool indexed)
            where THandler : Delegate
        {
            var calls = new List<string>();
            var paddingCalls = 0;
            var padding = toHandler(new IndexedEventCallback(() => paddingCalls++));

            if (indexed)
            {
                for (var i = 0; i < 16; i++)
                    subscribe(padding);
            }

            var other = toHandler(new EventCallback(() => calls.Add("other")));
            var survivorCallback = new EventCallback(() => calls.Add("survivor"));
            var survivor = toHandler(survivorCallback);
            var added = toHandler(new EventCallback(() => calls.Add("added")));
            THandler first = null!;

            Action onFirst = () =>
            {
                calls.Add("first");
                unsubscribe(first);
                unsubscribe(other);
                subscribe(added);
            };

            first = toHandler(new EventCallback(onFirst));
            subscribe(first);
            subscribe(other);
            subscribe(survivor);
            subscribe(survivor);

            raise();
            Assert.Equal(new[] { "first", "other", "survivor", "survivor" }, calls);

            calls.Clear();
            raise();
            Assert.Equal(new[] { "survivor", "survivor", "added" }, calls);

            unsubscribe(toHandler(survivorCallback));
            calls.Clear();
            raise();
            Assert.Equal(new[] { "survivor", "added" }, calls);

            unsubscribe(survivor);
            unsubscribe(added);
            calls.Clear();
            raise();
            Assert.Empty(calls);

            var anchor = toHandler(new EventCallback(() => calls.Add("anchor")));
            var pair = (THandler)Delegate.Combine(other, survivor);
            subscribe(anchor);
            subscribe(pair);
            subscribe(other);
            subscribe(pair);
            unsubscribe(pair);
            calls.Clear();
            raise();
            Assert.Equal(new[] { "anchor", "other", "survivor", "other" }, calls);

            unsubscribe(other);
            calls.Clear();
            raise();
            Assert.Equal(new[] { "anchor", "other", "survivor" }, calls);

            unsubscribe(pair);
            unsubscribe(anchor);

            if (indexed)
            {
                for (var i = 0; i < 16; i++)
                    unsubscribe(padding);
            }

            Assert.Equal(indexed ? 16 * 6 : 0, paddingCalls);
            calls.Clear();
            raise();
            Assert.Empty(calls);
            Assert.Equal(indexed ? 16 * 6 : 0, paddingCalls);
        }

        [Fact]
        public void IndexedEvent_Promotes_And_Demotes_Across_Thresholds()
        {
            IndexedEvent<EventHandler> ev = default;
            var ordinary = new EventHandler[9];
            for (var i = 0; i < ordinary.Length; i++)
                ordinary[i] = new EventCallback(() => { }).OnChanged;

            foreach (var h in ordinary)
                ev.Add(h);

            // Ordinary subscribers alone stay on a delegate.
            Assert.IsAssignableFrom<EventHandler>(ev.GetSnapshot());

            var indexed = new EventHandler(new IndexedEventCallback(() => { }).OnChanged);
            ev.Add(indexed);

            // Adding an indexed subscriber above the threshold promotes to indexed storage.
            Assert.IsType<EventHandler[]>(ev.GetSnapshot());

            ev.Remove(indexed);
            for (var i = 0; i < 5; i++)
                ev.Remove(ordinary[i]);

            // Remaining 4 subscribers demote back to a delegate.
            Assert.IsAssignableFrom<EventHandler>(ev.GetSnapshot());

            for (var i = 5; i < ordinary.Length; i++)
                ev.Remove(ordinary[i]);

            Assert.Null(ev.GetSnapshot());
        }

        [Fact]
        public void IndexedEvent_Nested_Raise_Across_Demotion_Uses_Original_Snapshot()
        {
            IndexedEvent<EventHandler> ev = default;
            var calls = new List<string>();
            var removable = new EventHandler[8];
            for (var i = 0; i < removable.Length; i++)
            {
                var label = $"pad{i}";
                removable[i] = new EventHandler(new IndexedEventCallback(() => calls.Add(label)).OnChanged);
            }

            var demoted = false;
            var survivor = new EventHandler(new IndexedEventCallback(() => calls.Add("survivor")).OnChanged);
            EventHandler trigger = null!;
            trigger = new EventHandler(new IndexedEventCallback(() =>
            {
                calls.Add("trigger");
                if (!demoted)
                {
                    demoted = true;
                    foreach (var h in removable)
                        ev.Remove(h);
                    ev.Raise(this, EventArgs.Empty);
                }
            }).OnChanged);

            ev.Add(trigger);
            foreach (var h in removable)
                ev.Add(h);
            ev.Add(survivor);

            Assert.IsType<EventHandler[]>(ev.GetSnapshot());

            ev.Raise(this, EventArgs.Empty);

            Assert.IsAssignableFrom<EventHandler>(ev.GetSnapshot());
            Assert.Equal(
                new[] { "trigger", "trigger", "survivor", "pad0", "pad1", "pad2", "pad3", "pad4", "pad5", "pad6", "pad7", "survivor" },
                calls);

            calls.Clear();
            ev.Raise(this, EventArgs.Empty);
            Assert.Equal(new[] { "trigger", "survivor" }, calls);
        }

        private class EventCallback(Action callback)
        {
            public void OnChanged(object? sender, EventArgs e) => callback();
            public void OnResourcesChanged(object? sender, ResourcesChangedEventArgs e) => callback();
        }

        private sealed class IndexedEventCallback(Action callback) : EventCallback(callback), IIndexedEventSubscriber
        {
        }

        private static IControlTemplate ContentControlTemplate()
        {
            return new FuncControlTemplate<ContentControl>((x, scope) =>
                new ContentPresenter
                {
                    Name = "PART_ContentPresenter",
                    [!ContentPresenter.ContentProperty] = x[!ContentControl.ContentProperty],
                }.RegisterInNameScope(scope));
        }
    }
}
