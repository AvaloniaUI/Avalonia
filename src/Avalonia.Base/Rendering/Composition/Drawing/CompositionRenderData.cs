using System;
using System.Threading;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.Composition.Server;
using Avalonia.Rendering.Composition.Transport;
using Avalonia.Threading;
using Avalonia.Utilities;

namespace Avalonia.Rendering.Composition.Drawing;

/// <summary>
/// Adapts a <see cref="CompositionRenderData"/> to <see cref="ICompositionRenderResource"/>
/// so a parent CompositionRenderData can manage the nested one's lifecycle via its _resources list.
/// The nested data releases its content on the UI thread, whichever thread drops the last reference.
/// </summary>
internal class CompositionRenderDataResourceRef : ICompositionRenderResource
{
    private readonly CompositionRenderData _renderData;

    public CompositionRenderDataResourceRef(CompositionRenderData renderData) => _renderData = renderData;

    public void AddRefOnCompositor(Compositor c) => _renderData.AddRef();

    public void ReleaseOnCompositor(Compositor c) => _renderData.Dispose();
}

internal class CompositionRenderData : ICompositorSerializable, IDisposable
{
    private readonly Compositor _compositor;
    private readonly RenderDataStream _stream;
    private PooledInlineList<ICompositionRenderResource> _resources;
    private bool _itemsSent;
    private int _refCount = 1;
    private RecordingCycleGuard _renderGuard;
    private RecordingCycleGuard _snapshotGuard;

    public CompositionRenderData(Compositor compositor, RenderDataStream stream)
    {
        _compositor = compositor;
        _stream = stream;
        Server = new ServerCompositionRenderData(compositor.Server);
    }

    /// <summary>
    /// Creates render data over an empty stream. Used for empty recordings, which
    /// still need a server twin so consumers (e.g. a recording visual) can
    /// serialize a reference to them.
    /// </summary>
    public CompositionRenderData(Compositor compositor)
        : this(compositor, new RenderDataStream())
    {
    }

    public ServerCompositionRenderData Server { get; }

    /// <summary>
    /// How many levels of recordings are nested in this data.
    /// </summary>
    public int NestingDepth => _stream.NestingDepth;

    public void AddResource(ICompositionRenderResource resource) => _resources.Add(resource);

    /// <summary>
    /// Takes a reference to the content. Can be called on any thread, because a recording that only
    /// uses immutable resources can be read on any thread.
    /// </summary>
    public void AddRef()
    {
        var count = Volatile.Read(ref _refCount);
        while (true)
        {
            // The content of data without references is gone or about to be released.
            if (count == 0)
                throw new ObjectDisposedException(nameof(CompositionRenderData));

            var previous = Interlocked.CompareExchange(ref _refCount, count + 1, count);
            if (previous == count)
                return;
            count = previous;
        }
    }

    public void Dispose()
    {
        if (Interlocked.Decrement(ref _refCount) > 0)
            return;

        // The compositor and the live resources can only be used on the UI thread.
        if (_compositor.Dispatcher.CheckAccess())
            Release();
        else
            _compositor.Dispatcher.Post(Release, DispatcherPriority.Send);
    }

    private void Release()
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

    /// <summary>
    /// The recorded bounds as seen from the UI thread. Resolved through the live
    /// client resources, so the result is valid synchronously after recording,
    /// before any commit populated the server resource shadows.
    /// </summary>
    public Rect? Bounds => GetBounds(Matrix.Identity);

    /// <summary>
    /// Bounds with <paramref name="transform"/> applied per recorded top-level
    /// item before the union, which keeps rotated and skewed bounds tighter than
    /// transforming <see cref="Bounds"/> once.
    /// </summary>
    public Rect? GetBounds(Matrix transform)
        => ServerCompositionRenderData.ApplyRenderBoundsRounding(CalculateBounds(transform));

    /// <summary>
    /// The same as <see cref="GetBounds"/> without rounding, for content that embeds this data.
    /// </summary>
    public Rect? CalculateBounds(Matrix transform)
        => _stream.CalculateBounds(useClientResources: true, transform);

    /// <summary>
    /// Draws the recorded content immediately on the UI thread, using the live client resources.
    /// Values animated on the render thread are drawn as last set here.
    /// </summary>
    /// <param name="context">The context to draw into.</param>
    /// <param name="catchCustomOperationErrors">See <see cref="RenderDataStream.Replay"/>.</param>
    public void Render(IDrawingContextImpl context, bool catchCustomOperationErrors)
    {
        // A cycle needs a live brush, which only the UI thread can use. Other threads can draw the same
        // content at the same time, so they neither set nor check the mark.
        if (!_compositor.Dispatcher.CheckAccess())
        {
            _stream.Replay(context, useClientResources: true, catchCustomOperationErrors);
            return;
        }

        if (!_renderGuard.TryEnter(this))
            return;

        try
        {
            _stream.Replay(context, useClientResources: true, catchCustomOperationErrors);
        }
        finally
        {
            _renderGuard.Exit();
        }
    }

    /// <summary>
    /// Walks the recorded operations on the UI thread with their live client resources.
    /// </summary>
    public void VisitClient<TVisitor, TScope>(ref TVisitor visitor)
        where TVisitor : struct, IRenderDataVisitor<TScope>
        where TScope : unmanaged
        => _stream.Visit<TVisitor, TScope>(ref visitor, useClientResources: true);

    /// <summary>
    /// Walks the recorded operations with their live client resources to copy them. Visits nothing
    /// if the copy arrives at this data again through a brush.
    /// </summary>
    public void VisitForSnapshot<TVisitor, TScope>(ref TVisitor visitor)
        where TVisitor : struct, IRenderDataVisitor<TScope>
        where TScope : unmanaged
    {
        // See Render.
        if (!_compositor.Dispatcher.CheckAccess())
        {
            VisitClient<TVisitor, TScope>(ref visitor);
            return;
        }

        if (!_snapshotGuard.TryEnter(this))
            return;

        try
        {
            VisitClient<TVisitor, TScope>(ref visitor);
        }
        finally
        {
            _snapshotGuard.Exit();
        }
    }

    public bool HitTest(Point pt) => _stream.HitTest(pt);

    public IntersectionResult HitTest(Geometry geometry) => _stream.HitTest(geometry);
}
