using System;

namespace Avalonia.PropertyStore
{
    /// <summary>
    /// The per-property change observers of an <see cref="AvaloniaObject"/>.
    /// </summary>
    internal sealed class PropertyChangedObserverList
    {
        private Entry[] _entries = new Entry[4];
        private int _count;
        private int _notifying;

        public int Count => _count;

        public void Add(AvaloniaProperty property, IPropertyChangedObserver observer)
        {
            // Appending never disturbs a running notification: it only reads the entries below its own count.
            if (_count == _entries.Length)
                Array.Resize(ref _entries, _count * 2);

            _entries[_count++] = new Entry(property.Id, observer);
        }

        public void Remove(AvaloniaProperty property, IPropertyChangedObserver observer)
        {
            var entries = _entries;

            for (var i = _count - 1; i >= 0; --i)
            {
                if (ReferenceEquals(entries[i].Observer, observer) && entries[i].PropertyId == property.Id)
                {
                    // A running notification keeps iterating the array it started with.
                    if (_notifying > 0)
                        _entries = entries = (Entry[])entries.Clone();

                    --_count;
                    Array.Copy(entries, i + 1, entries, i, _count - i);
                    entries[_count] = default;
                    return;
                }
            }
        }

        /// <summary>
        /// Notifies the observers of <paramref name="property"/>, as they were when the call started.
        /// </summary>
        public void Notify(AvaloniaObject sender, AvaloniaProperty property, AvaloniaPropertyChangedEventArgs e)
        {
            var entries = _entries;
            var count = _count;
            var notifying = false;
            var propertyId = property.Id;

            for (var i = 0; i < count; ++i)
            {
                if (entries[i].PropertyId != propertyId)
                    continue;

                if (!notifying)
                {
                    // If an observer throws, the counter stays raised. That only costs a copy on later removals.
                    notifying = true;
                    ++_notifying;
                }

                entries[i].Observer.OnPropertyChanged(sender, e);
            }

            if (notifying)
                --_notifying;
        }

        public void CopyObserversTo(Delegate[] array, int index)
        {
            for (var i = 0; i < _count; ++i)
                array[index + i] = new Action<AvaloniaObject, AvaloniaPropertyChangedEventArgs>(_entries[i].Observer.OnPropertyChanged);
        }

        private readonly struct Entry
        {
            public Entry(int propertyId, IPropertyChangedObserver observer)
            {
                PropertyId = propertyId;
                Observer = observer;
            }

            // Direct properties with added owners are separate instances that share an ID.
            public readonly int PropertyId;
            public readonly IPropertyChangedObserver Observer;
        }
    }
}
