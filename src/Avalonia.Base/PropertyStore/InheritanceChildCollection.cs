using System;
using System.Diagnostics;

namespace Avalonia.PropertyStore
{
    /// <summary>
    /// Holds the inheritance children of an <see cref="AvaloniaObject"/> in the order they were added, with
    /// constant-time add and remove.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each child records its slot in <see cref="AvaloniaObject.InheritanceChildIndex"/>, so removing it needs no
    /// search. A removed slot is cleared and left in place rather than closed, which keeps the slots of the other
    /// children valid; the cleared slots are dropped by copying the remaining children to a new array once they
    /// outnumber them.
    /// </para>
    /// <para>
    /// An array is never reordered once handed out: an enumeration in progress keeps reading the array it started
    /// with, so children may be added or removed while their parent is notifying them.
    /// </para>
    /// </remarks>
    internal sealed class InheritanceChildCollection
    {
        private const int DefaultCapacity = 4;

        // Fewer cleared slots than this are not worth a copy; an enumeration skips them cheaply.
        private const int MinClearedSlotsToCompact = 8;

        private AvaloniaObject?[] _slots = new AvaloniaObject?[DefaultCapacity];
        private int _slotCount;
        private int _count;

        /// <summary>
        /// Gets the number of children.
        /// </summary>
        public int Count => _count;

        /// <summary>
        /// Gets the number of slots an enumeration walks: the children plus the cleared slots between them.
        /// </summary>
        internal int SlotCount => _slotCount;

        /// <summary>
        /// Gets the number of slots allocated.
        /// </summary>
        internal int Capacity => _slots.Length;

        public void Add(AvaloniaObject child)
        {
            if (_slotCount == _slots.Length)
                Reallocate(Math.Max(DefaultCapacity, _count * 2));

            child.InheritanceChildIndex = _slotCount;
            _slots[_slotCount++] = child;
            ++_count;
        }

        public void Remove(AvaloniaObject child)
        {
            var index = child.InheritanceChildIndex;

            if ((uint)index >= (uint)_slotCount || _slots[index] != child)
            {
                Debug.Fail("The object is not an inheritance child of this parent.");
                return;
            }

            _slots[index] = null;
            --_count;

            if (index == _slotCount - 1)
            {
                // Releases the cleared slots at the end, so that removing in reverse order or replacing a single
                // child never accumulates any.
                do
                {
                    --_slotCount;
                }
                while (_slotCount > 0 && _slots[_slotCount - 1] is null);
            }
            else
            {
                var cleared = _slotCount - _count;

                if (cleared >= MinClearedSlotsToCompact && cleared > _count)
                    Reallocate(Math.Max(DefaultCapacity, _count));
            }
        }

        /// <summary>
        /// Enumerates the children of <paramref name="owner"/>, the object this collection belongs to.
        /// </summary>
        public Enumerator GetEnumerator(AvaloniaObject owner) => new(owner, _slots, _slotCount);

        /// <summary>
        /// Copies the children to a new array, dropping the cleared slots.
        /// </summary>
        private void Reallocate(int capacity)
        {
            var slots = new AvaloniaObject?[capacity];
            var count = 0;

            for (var i = 0; i < _slotCount; ++i)
            {
                if (_slots[i] is { } child)
                {
                    child.InheritanceChildIndex = count;
                    slots[count++] = child;
                }
            }

            Debug.Assert(count == _count);

            _slots = slots;
            _slotCount = count;
        }

        /// <summary>
        /// Enumerates the children present when the enumeration started, in the order they were added.
        /// </summary>
        /// <remarks>
        /// A child removed from the parent during the enumeration is not returned if it has not been reached yet.
        /// A child added during the enumeration is not guaranteed to be returned.
        /// </remarks>
        public struct Enumerator
        {
            private readonly AvaloniaObject? _owner;
            private readonly AvaloniaObject?[]? _slots;
            private readonly int _slotCount;
            private int _index;

            internal Enumerator(AvaloniaObject owner, AvaloniaObject?[] slots, int slotCount)
            {
                _owner = owner;
                _slots = slots;
                _slotCount = slotCount;
                _index = -1;
            }

            public readonly AvaloniaObject Current => _slots![_index]!;

            public readonly Enumerator GetEnumerator() => this;

            public bool MoveNext()
            {
                var slots = _slots;

                while (++_index < _slotCount)
                {
                    // The array is no longer updated once the collection has moved to a new one, so a child
                    // removed since then is still in it: the parent check filters those out.
                    if (slots![_index] is { } child && child.InheritanceParent == _owner)
                        return true;
                }

                return false;
            }
        }
    }
}
