using System;
using Avalonia.Media;
using Avalonia.Rendering.Composition.Server;
using Avalonia.Rendering.Composition.Transport;
using Avalonia.Utilities;

namespace Avalonia.Rendering.Composition.Drawing;

internal class CompositionRenderData : ICompositorSerializable, IDisposable
{
    private readonly Compositor _compositor;
    private readonly RenderDataStream _stream;
    private PooledInlineList<ICompositionRenderResource> _resources;
    private bool _itemsSent;
    private bool _hasClientGeometries;

    public CompositionRenderData(Compositor compositor, RenderDataStream stream)
    {
        _compositor = compositor;
        _stream = stream;
        Server = new ServerCompositionRenderData(compositor.Server);
    }

    public ServerCompositionRenderData Server { get; }

    public void AddResource(ICompositionRenderResource resource) => _resources.Add(resource);

    public void Dispose()
    {
        if (!_itemsSent)
            _stream.DisposeResources();

        foreach (var r in _resources)
            r.ReleaseOnCompositor(_compositor);
        _resources.Dispose();

        _stream.Dispose();
        _itemsSent = false;

        _compositor.DisposeOnNextBatch(Server);
    }

    public SimpleServerObject TryGetServer(Compositor c) => Server;

    public void SerializeChanges(Compositor c, BatchStreamWriter writer)
    {
        _stream.SerializeTo(writer);
        _itemsSent = true;
    }

    public bool HitTest(Point pt)
    {
        EnsureClientGeometries();
        return _stream.HitTest(pt);
    }

    public IntersectionResult HitTest(Geometry geometry)
    {
        EnsureClientGeometries();
        return _stream.HitTest(geometry);
    }

    // The stream refers to the server geometries, which get their shape when the render thread applies the commit.
    // Hit testing runs on the UI thread and can't wait for that, so it uses the geometries that were drawn.
    private void EnsureClientGeometries()
    {
        if (_hasClientGeometries)
            return;
        _hasClientGeometries = true;

        foreach (var resource in _resources)
            if (resource is Geometry geometry)
                _stream.SetClientGeometry(geometry.GetServer(_compositor)!, geometry);
    }
}
