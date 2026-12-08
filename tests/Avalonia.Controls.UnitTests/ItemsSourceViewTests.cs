using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Text;
using Avalonia.Collections;
using Avalonia.Diagnostics;
using Avalonia.UnitTests;
using Xunit;

namespace Avalonia.Controls.UnitTests
{
    public class ItemsSourceViewTests : ScopedTestBase
    {
        [Fact]
        public void Only_Subscribes_To_Source_CollectionChanged_When_CollectionChanged_Subscribed()
        {
            var source = new AvaloniaList<string>();
            var target = ItemsSourceView.GetOrCreate(source);
            var debug = (INotifyCollectionChangedDebug)source;

            Assert.Null(debug.GetCollectionChangedSubscribers());

            void Handler(object? sender, NotifyCollectionChangedEventArgs e) { }
            target.CollectionChanged += Handler;

            var subscribers = debug.GetCollectionChangedSubscribers();
            Assert.NotNull(subscribers);
            Assert.Equal(1, subscribers.Length);

            target.CollectionChanged -= Handler;

            Assert.Null(debug.GetCollectionChangedSubscribers());
        }

        [Fact]
        public void Cannot_Create_ItemsSourceView_With_Collection_That_Implements_INCC_But_Not_List()
        {
            var source = new InvalidCollection();
            Assert.Throws<ArgumentException>(() => ItemsSourceView.GetOrCreate(source));
        }

        [Fact]
        public void Reassigning_Source_Unsubscribes_From_Previous_Source()
        {
            var source = new AvaloniaList<string>();
            var target = new ReassignableItemsSourceView(source);
            var debug = (INotifyCollectionChangedDebug)source;

            target.CollectionChanged += (s, e) => { };

            var subscribers = debug.GetCollectionChangedSubscribers();
            Assert.NotNull(subscribers);
            Assert.Equal(1, subscribers.Length);

            target.SetSource(new string[0]);

            Assert.Null(debug.GetCollectionChangedSubscribers());
        }

        [Fact]
        public void Reassigning_Source_Subscribes_To_New_Source()
        {
            var source = new AvaloniaList<string>();
            var target = new ReassignableItemsSourceView(new string[0]);
            var debug = (INotifyCollectionChangedDebug)source;

            target.CollectionChanged += (s, e) => { };
            target.SetSource(source);

            var subscribers = debug.GetCollectionChangedSubscribers();
            Assert.NotNull(subscribers);
            Assert.Equal(1, subscribers.Length);
        }

        [Fact]
        public void IsCollectionChanging_Stays_True_After_Reentrant_Change()
        {
            var source = new AvaloniaList<string> { "foo" };
            var target = ItemsSourceView.GetOrCreate(source);
            var reentered = false;
            bool? isChangingAfterReentrantChange = null;

            target.CollectionChanged += (s, e) =>
            {
                if (reentered)
                    return;

                reentered = true;
                source.Add("baz");
                isChangingAfterReentrantChange = target.IsCollectionChanging;
            };

            source.Add("bar");

            Assert.True(isChangingAfterReentrantChange);
            Assert.False(target.IsCollectionChanging);
        }

        private class InvalidCollection : INotifyCollectionChanged, IEnumerable<string>
        {
            public event NotifyCollectionChangedEventHandler? CollectionChanged { add { } remove { } }

            public IEnumerator<string> GetEnumerator()
            {
                yield break;
            }

            IEnumerator IEnumerable.GetEnumerator()
            {
                yield break;
            }
        }

        private class ReassignableItemsSourceView : ItemsSourceView
        {
            public ReassignableItemsSourceView(IEnumerable source)
                : base(source)
            {
            }

            public new void SetSource(IEnumerable source) => base.SetSource(source);
        }
    }
}
