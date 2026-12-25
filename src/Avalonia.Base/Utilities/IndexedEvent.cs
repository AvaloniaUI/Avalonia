using System;
using System.Collections.Generic;

namespace Avalonia.Utilities;

/// <summary>
/// Identifies event subscribers that can occur in large numbers on a single publisher.
/// </summary>
internal interface IIndexedEventSubscriber
{
}

/// <summary>
/// Stores ordinary event handlers as a delegate and uses indexed storage when a subscriber
/// that requires fast removal is added to an event with many existing subscribers.
/// </summary>
internal struct IndexedEvent<THandler> where THandler : Delegate
{
    private const int PromoteThreshold = 8;
    private const int DemoteThreshold = 4;

    // A single reference keeps the size of the original event backing field.
    private object? _handlers;

    public void Add(THandler? handler)
    {
        if (handler is null)
            return;

        if (_handlers is HandlerList list)
        {
            list.Add(handler);
        }
        else if (_handlers is THandler previous &&
                 // Only opt-in high-fanout subscribers promote, keeping ordinary events on a plain delegate.
                 handler.Target is IIndexedEventSubscriber && HasManyHandlers(previous))
        {
            list = new HandlerList();
            list.Add(previous);
            list.Add(handler);
            _handlers = list;
        }
        else
        {
            _handlers = Delegate.Combine((THandler?)_handlers, handler);
        }
    }

    public void Remove(THandler? handler)
    {
        if (handler is null)
            return;

        if (_handlers is HandlerList list)
        {
            list.Remove(handler);
            if (list.Count <= DemoteThreshold)
                _handlers = Delegate.Combine(list.GetSnapshot());
        }
        else
        {
            _handlers = Delegate.Remove((THandler?)_handlers, handler);
        }
    }

    public readonly object? GetSnapshot() =>
        _handlers is HandlerList list ? list.GetSnapshot() : _handlers;

    private static bool HasManyHandlers(THandler handler)
    {
#if NET9_0_OR_GREATER
        var count = 0;
        foreach (var _ in Delegate.EnumerateInvocationList(handler))
        {
            if (++count == PromoteThreshold)
                return true;
        }

        return false;
#else
        return handler.GetInvocationList().Length >= PromoteThreshold;
#endif
    }

    private sealed class HandlerList
    {
        private readonly LinkedList<Entry> _handlers = new();
        private readonly Dictionary<THandler, LinkedListNode<Entry>> _lastOccurrences = new();
        private THandler[]? _snapshot;

        public int Count => _handlers.Count;

        public void Add(THandler handler)
        {
#if NET9_0_OR_GREATER
            foreach (var item in Delegate.EnumerateInvocationList(handler))
                AddSingle(item);
#else
            foreach (var item in handler.GetInvocationList())
                AddSingle((THandler)item);
#endif
        }

        public void Remove(THandler handler)
        {
#if NET9_0_OR_GREATER
            if (handler.HasSingleTarget)
#else
            if (handler.GetInvocationList().Length == 1)
#endif
            {
                if (!_lastOccurrences.TryGetValue(handler, out var node))
                    return;

                if (node.Value.PreviousOccurrence is { } previous)
                    _lastOccurrences[handler] = previous;
                else
                    _lastOccurrences.Remove(handler);

                _handlers.Remove(node);
                _snapshot = null;
            }
            else
            {
                // Delegate.Remove removes the last matching contiguous subsequence.
                // Multicast removals are uncommon; use the runtime's matching semantics.
                var combined = (THandler)Delegate.Combine(GetSnapshot())!;
                var remaining = (THandler?)Delegate.Remove(combined, handler);

                if (ReferenceEquals(combined, remaining))
                    return;

                _handlers.Clear();
                _lastOccurrences.Clear();
                _snapshot = null;

                if (remaining is not null)
                    Add(remaining);
            }
        }

        public THandler[] GetSnapshot()
        {
            if (_snapshot is null)
            {
                var snapshot = new THandler[_handlers.Count];
                var index = 0;

                foreach (var entry in _handlers)
                    snapshot[index++] = entry.Handler;

                _snapshot = snapshot;
            }

            return _snapshot;
        }

        private void AddSingle(THandler handler)
        {
            _lastOccurrences.TryGetValue(handler, out var previous);
            _lastOccurrences[handler] = _handlers.AddLast(new Entry(handler, previous));
            _snapshot = null;
        }

        private readonly record struct Entry(THandler Handler, LinkedListNode<Entry>? PreviousOccurrence);
    }
}

internal static class IndexedEvent
{
    public static void Raise(this IndexedEvent<EventHandler> source, object sender, EventArgs args)
    {
        var snapshot = source.GetSnapshot();

        if (snapshot is EventHandler handler)
            handler(sender, args);
        else if (snapshot is EventHandler[] handlers)
        {
            foreach (var item in handlers)
                item(sender, args);
        }
    }

    public static void Raise<TArgs>(this IndexedEvent<EventHandler<TArgs>> source, object sender, TArgs args)
    {
        var snapshot = source.GetSnapshot();

        if (snapshot is EventHandler<TArgs> handler)
            handler(sender, args);
        else if (snapshot is EventHandler<TArgs>[] handlers)
        {
            foreach (var item in handlers)
                item(sender, args);
        }
    }
}
