using System;
using System.Collections.Generic;
using Avalonia.Collections.Pooled;
using Avalonia.Utilities;

namespace Avalonia.Rendering.Composition.Drawing;

internal struct RenderDataResources : IDisposable
{
    public const int NullHandle = -1;

    private PooledList<object?>? _resources;

    // Client-side counterparts of server resources, aligned with _resources by handle and grown only
    // as far as the last resource that has one. Never serialized, so the render thread cannot reach
    // the live objects in here.
    private PooledList<object?>? _clientResources;
    private Dictionary<object, int>? _internMap;

    public int Count => _resources?.Count ?? 0;

    // Recording path: dedupes by reference equality so a resource reused across many draws gets one slot.
    public int Intern(object? resource)
    {
        if (resource is null)
            return NullHandle;

        _resources ??= new PooledList<object?>();
        _internMap ??= new Dictionary<object, int>(ReferenceEqualityComparer.Instance);

        if (_internMap.TryGetValue(resource, out var handle))
            return handle;

        handle = _resources.Count;
        _resources.Add(resource);
        _internMap.Add(resource, handle);
        return handle;
    }

    // Interns a server resource together with the live object it mirrors. The server resource holds
    // default values until the render thread applies a commit, so UI-thread readers use the client one.
    public int Intern(object? resource, object? client)
    {
        var handle = Intern(resource);
        if (handle == NullHandle || client is null || ReferenceEquals(resource, client))
            return handle;

        _clientResources ??= new PooledList<object?>();
        while (_clientResources.Count <= handle)
            _clientResources.Add(null);
        _clientResources[handle] = client;
        return handle;
    }

    // Takes this table's own reference to a shared resource, once per distinct resource, so the
    // resource stays alive for as long as this table does even after its creator releases it.
    public int InternShared<T>(IRef<T> reference) where T : class
        => InternAs(reference.Item, reference, static r => r.Clone());

    // Stores what create returns, calling it only for the first use of the key.
    public int InternAs<TState>(object key, TState state, Func<TState, object> create)
    {
        _resources ??= new PooledList<object?>();
        _internMap ??= new Dictionary<object, int>(ReferenceEqualityComparer.Instance);

        if (_internMap.TryGetValue(key, out var handle))
            return handle;

        handle = _resources.Count;
        _resources.Add(create(state));
        _internMap.Add(key, handle);
        return handle;
    }

    // Deserialize path: appends without deduping since the wire format is already deduped.
    public int AppendDeserialized(object? resource)
    {
        if (resource is null)
            return NullHandle;

        _resources ??= new PooledList<object?>();
        var handle = _resources.Count;
        _resources.Add(resource);
        return handle;
    }

    public object? this[int handle] => handle == NullHandle ? null : _resources![handle];

    /// <summary>
    /// Gets the client-side counterpart of a resource, or the resource itself when it has none.
    /// </summary>
    public object? GetClient(int handle)
        => handle != NullHandle && _clientResources is { } clients && handle < clients.Count && clients[handle] is { } client
            ? client
            : this[handle];

    public void Dispose()
    {
        _clientResources?.Dispose();
        _clientResources = null;
        _resources?.Dispose();
        _resources = null;
        _internMap = null;
    }
}
