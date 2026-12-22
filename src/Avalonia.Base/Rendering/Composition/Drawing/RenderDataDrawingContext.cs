using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Platform;
using Avalonia.Rendering.Composition;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Threading;
using Avalonia.Utilities;

namespace Avalonia.Rendering.Composition.Drawing;

internal partial class RenderDataDrawingContext : DrawingContext
{
    private readonly Compositor? _compositor;
    private readonly RenderDataCapture _capture;
    private RenderDataStream? _stream;
    private CompositionRenderData? _renderData;
    private HashSet<object>? _resourcesHashSet;
    private Dictionary<object, object>? _retainedImages;
    private Stack<PushEntry>? _pushStack;
    private List<DrawingRecording>? _ownedRecordings;
    private HashSet<DrawingRecording>? _ownedRecordingsDedup;
    private static readonly ThreadSafeObjectPool<HashSet<object>> s_hashSetPool = new();
    private static readonly ThreadSafeObjectPool<Stack<PushEntry>> s_pushStackPool = new();

    private struct PushEntry
    {
        public bool Emitted;
        public int PositionBefore;
        public int PositionAfter;
        public int DepthBefore;
        public bool KeepWhenEmpty;
    }

    /// <param name="compositor">The compositor whose server resources the recorded
    /// content binds to, or null for content that only uses immutable resources.</param>
    /// <param name="capture">How captured resources are treated.</param>
    public RenderDataDrawingContext(Compositor? compositor, RenderDataCapture capture = RenderDataCapture.Live)
    {
        _compositor = compositor;
        Debug.Assert(compositor == null || capture != RenderDataCapture.Snapshot);
        _capture = capture;
    }

    private RenderDataStream Stream => _stream ??= new RenderDataStream();

    private CompositionRenderData RenderData => _renderData ??= new CompositionRenderData(_compositor!, Stream);

    private void AddResource(object? resource)
    {
        if (_compositor == null)
            return;

        if (resource == null
            || resource is IImmutableBrush
            || resource is ImmutablePen
            || resource is ImmutableTransform
            || resource is CompositionBrush)
            return;

        if (resource is ICompositionRenderResource renderResource)
        {
            _resourcesHashSet ??= s_hashSetPool.Get();
            if (!_resourcesHashSet.Add(renderResource))
                return;

            renderResource.AddRefOnCompositor(_compositor);
            RenderData.AddResource(renderResource);
            return;
        }

        throw new InvalidOperationException(resource.GetType().FullName + " can not be used with this DrawingContext");
    }

    // Only a compositor-bound recording is drawn, measured and copied on the UI thread, so only it
    // pays for keeping live objects next to their server resources and for shareable custom operations.
    private bool IsBoundRecording => _compositor != null && _capture == RenderDataCapture.Recording;

    private T? ClientResource<T>(T? resource) where T : class => IsBoundRecording ? resource : null;

    // A compositor-bound recording keeps immutable brushes and pens as they are, and an immutable image
    // brush only points at the caller's bitmap. The recording has to outlive that bitmap, so it stores a
    // copy with a reference of its own, one for each brush or pen however often it is used.
    [return: NotNullIfNotNull(nameof(brush))]
    private IBrush? RetainImage(IBrush? brush)
    {
        if (!IsBoundRecording || brush is not (IImmutableBrush and IImageBrush { Source.Bitmap: { } bitmap } image))
            return brush;

        if (_retainedImages?.TryGetValue(brush, out var existing) == true)
            return (IBrush)existing;

        var retained = new RetainedImageBrush(image, bitmap);
        Stream.AddOwned(retained);
        (_retainedImages ??= new(ReferenceEqualityComparer.Instance)).Add(brush, retained);
        return retained;
    }

    [return: NotNullIfNotNull(nameof(pen))]
    private IPen? RetainImage(IPen? pen)
    {
        if (!IsBoundRecording || pen is not ImmutablePen { Brush: { } brush } immutable)
            return pen;

        if (_retainedImages?.TryGetValue(pen, out var existing) == true)
            return (IPen)existing;

        var retainedBrush = RetainImage(brush);
        if (ReferenceEquals(retainedBrush, brush))
            return pen;

        var retained = WithBrush(immutable, (IImmutableBrush)retainedBrush);
        _retainedImages!.Add(pen, retained);
        return retained;
    }

    private static ImmutablePen WithBrush(ImmutablePen pen, IImmutableBrush brush) =>
        new(brush, pen.Thickness, (ImmutableDashStyle?)pen.DashStyle, pen.LineCap, pen.LineJoin, pen.MiterLimit);

    /// <summary>
    /// Captures a brush for the recorded stream. Compositor-bound contexts register the
    /// brush as a composition resource and store its server-side counterpart. Contexts
    /// building immutable content snapshot the brush (see <see cref="SnapshotBrush"/>)
    /// so the content stays valid and thread-safe when replayed on the render thread.
    /// Live contexts without a compositor capture the brush as-is.
    /// </summary>
    private IBrush? CaptureBrush(IBrush? brush)
    {
        if (brush == null)
            return null;

        if (_compositor != null)
        {
            AddResource(brush);
            return brush.GetServer(_compositor);
        }

        if (_capture == RenderDataCapture.Live)
            return brush;

        return CaptureBrushSnapshot(brush);
    }

    private IImmutableBrush CaptureBrushSnapshot(IBrush brush)
    {
        if (_resourceSnapshots != null && _resourceSnapshots.TryGetValue(brush, out var existing))
            return (IImmutableBrush)existing;

        var snapshot = SnapshotBrush(brush);
        if (!ReferenceEquals(snapshot, brush))
        {
            // A snapshot made here exists for this content alone, so the stream owns it.
            if (snapshot is IDisposable owned)
                Stream.AddOwned(owned);
            _resourceSnapshots?.Add(brush, snapshot);
        }

        return snapshot;
    }

    /// <summary>
    /// Captures a pen, returning the client-side instance (used for synchronous bounds
    /// and hit-test queries) and the server-side instance (used at replay). For
    /// immutable recordings both are the same immutable snapshot.
    /// </summary>
    private (IPen? Client, IPen? Server) CapturePen(IPen? pen)
    {
        if (pen == null)
            return (null, null);

        if (_compositor != null)
        {
            AddResource(pen);
            return (pen, pen.GetServer(_compositor));
        }

        if (_capture == RenderDataCapture.Live)
            return (pen, pen);

        if (_resourceSnapshots != null && _resourceSnapshots.TryGetValue(pen, out var existing))
            return ((IPen)existing, (IPen)existing);

        var snapshot = SnapshotPen(pen);
        if (!ReferenceEquals(snapshot, pen))
            _resourceSnapshots?.Add(pen, snapshot);
        return (snapshot, snapshot);
    }

    /// <summary>
    /// Snapshots a brush for capture into immutable content.
    /// Image brushes are copied together with a reference to their bitmap, so the content
    /// outlives the <see cref="Media.Imaging.Bitmap"/> it was recorded with.
    /// Other immutable brushes pass through; everything else converts via
    /// <see cref="BrushExtensions.ToImmutable(IBrush)"/> (mutable brushes are cloned;
    /// scene brushes are resolved to their current content), so no
    /// <see cref="AvaloniaObject"/> is touched at replay time. Throws for brushes
    /// that cannot be made immutable.
    /// </summary>
    private IImmutableBrush SnapshotBrush(IBrush brush)
    {
        switch (brush)
        {
            case ImmediateRenderDataSceneBrushContent:
                // Declared immutable like all scene-brush content, but it draws live resources.
                throw new InvalidOperationException(
                    "Content returned by ISceneBrush.CreateContent() is only valid for immediate drawing. " +
                    "Draw with the scene brush itself, or with the result of its ToImmutable().");
            case IImageBrush { Source.Bitmap: { } bitmap } image:
                return new RetainedImageBrush(image, bitmap);
            case IImmutableBrush immutable:
                return immutable;
            case IMutableBrush:
                return brush.ToImmutable();
            case CompositionBrush composition when _capture == RenderDataCapture.Snapshot:
                return composition.ToImmutable();
            case CompositionBrush:
                throw new InvalidOperationException(
                    brush.GetType() + " is compositor-bound and cannot be captured by an immutable " +
                    "DrawingRecording. Use DrawingRecording.Create(Compositor, Action<DrawingContext>) instead.");
            default:
                throw new InvalidOperationException(
                    brush.GetType() + " cannot be captured by an immutable DrawingRecording or brush snapshot. " +
                    "Use an immutable brush.");
        }
    }

    /// <summary>
    /// Snapshots a pen for capture into immutable content, with the same rules for its
    /// brush as <see cref="SnapshotBrush"/>.
    /// </summary>
    private IPen SnapshotPen(IPen pen)
    {
        switch (pen)
        {
            case ImmutablePen immutable:
                if (immutable.Brush is not { } immutableBrush)
                    return immutable;
                // Throws for a brush that is not safe to keep.
                var snapshot = CaptureBrushSnapshot(immutableBrush);
                return ReferenceEquals(snapshot, immutableBrush)
                    ? immutable
                    : WithBrush(immutable, snapshot);
            case Pen:
                return new ImmutablePen(pen.Brush is { } brush ? CaptureBrushSnapshot(brush) : null, pen.Thickness,
                    pen.DashStyle?.ToImmutable(), pen.LineCap, pen.LineJoin, pen.MiterLimit);
            default:
                throw new InvalidOperationException(
                    pen.GetType() + " cannot be captured by an immutable DrawingRecording or brush snapshot. " +
                    "Use ImmutablePen.");
        }
    }

    private void PushedScope(int positionBefore, bool keepWhenEmpty = false) =>
        (_pushStack ??= s_pushStackPool.Get()).Push(new PushEntry
        {
            Emitted = true,
            PositionBefore = positionBefore,
            PositionAfter = Stream.OpcodeLength,
            DepthBefore = Stream.Depth - 1,
            KeepWhenEmpty = keepWhenEmpty
        });

    private void PushedNoOpScope() =>
        (_pushStack ??= s_pushStackPool.Get()).Push(new PushEntry { Emitted = false });

    private void PopCore()
    {
        // Finishing the content closes the scopes the caller left open, and disposing the
        // context asks for the same scopes to be popped again.
        if (_pushStack is not { Count: > 0 })
            return;

        var entry = _pushStack.Pop();
        if (!entry.Emitted)
            return;

        // Empty push/pop pairs are erased from the stream - except scopes that
        // produce output even without children (e.g. an effect layer painting
        // from a source-generating filter), which set KeepWhenEmpty.
        if (!entry.KeepWhenEmpty && Stream.OpcodeLength == entry.PositionAfter)
            Stream.Rewind(entry.PositionBefore, entry.DepthBefore);
        else
            Stream.Pop();
    }

    protected override void DrawLineCore(IPen? pen, Point p1, Point p2)
    {
        if (pen == null)
            return;
        pen = RetainImage(pen);
        var (clientPen, serverPen) = CapturePen(pen);
        Stream.DrawLine(serverPen, clientPen, p1, p2);
    }

    protected override void DrawGeometryCore(IBrush? brush, IPen? pen, IGeometryImpl geometry)
    {
        if (brush == null && pen == null)
            return;
        brush = RetainImage(brush);
        pen = RetainImage(pen);
        var serverBrush = CaptureBrush(brush);
        var (clientPen, serverPen) = CapturePen(pen);
        Stream.DrawGeometry(serverBrush, serverPen, clientPen, geometry,
            clientBrush: ClientResource(brush));
    }

    protected override void DrawGeometryCore(IBrush? brush, IPen? pen, Geometry geometry)
    {
        if (brush is null && pen is null)
            return;

        brush = RetainImage(brush);
        pen = RetainImage(pen);
        var serverBrush = CaptureBrush(brush);
        var (clientPen, serverPen) = CapturePen(pen);
        AddResource(geometry);

        // Null-compositor contexts resolve the geometry's current platform impl,
        // which is an immutable snapshot; later geometry mutations don't reach
        // the recorded content.
        Stream.DrawGeometry(serverBrush, serverPen, clientPen, geometry.GetServer(_compositor),
            ClientResource(geometry), ClientResource(brush));
    }

    protected override void DrawRectangleCore(IBrush? brush, IPen? pen, RoundedRect rrect, BoxShadows boxShadows = default)
    {
        if (rrect.IsEmpty())
            return;
        if (brush == null && pen == null && boxShadows == default)
            return;
        brush = RetainImage(brush);
        pen = RetainImage(pen);
        var serverBrush = CaptureBrush(brush);
        var (clientPen, serverPen) = CapturePen(pen);
        Stream.DrawRectangle(serverBrush, serverPen, clientPen, rrect, boxShadows,
            ClientResource(brush));
    }

    protected override void DrawEllipseCore(IBrush? brush, IPen? pen, Rect rect)
    {
        if (rect.IsEmpty())
            return;
        if (brush == null && pen == null)
            return;
        brush = RetainImage(brush);
        pen = RetainImage(pen);
        var serverBrush = CaptureBrush(brush);
        var (clientPen, serverPen) = CapturePen(pen);
        Stream.DrawEllipse(serverBrush, serverPen, clientPen, rect, ClientResource(brush));
    }

    public override void Custom(ICustomDrawOperation custom)
        => Stream.DrawCustom(custom, shared: _capture != RenderDataCapture.Live);

    public override void DrawGlyphRun(IBrush? foreground, GlyphRun? glyphRun)
    {
        if (foreground == null || glyphRun == null)
            return;
        foreground = RetainImage(foreground);
        Stream.DrawGlyphRun(CaptureBrush(foreground), glyphRun.PlatformImpl.Clone(),
            ClientResource(foreground));
    }

    internal override void DrawBitmap(IRef<IBitmapImpl>? source, double opacity, Rect sourceRect, Rect destRect)
    {
        if (source == null || sourceRect.IsEmpty() || destRect.IsEmpty())
            return;
        Stream.DrawBitmap(source.Clone(), opacity, sourceRect, destRect);
    }

    internal override void RegisterOwnedRecording(DrawingRecording recording)
    {
        // Ownership is honored only when this context builds a DrawingRecording
        // (per the DrawingRecordingOwnership contract). The shared visual-content
        // recorder and scene-brush contents leave disposal to the caller.
        if (_capture != RenderDataCapture.Recording)
            return;
        _ownedRecordingsDedup ??= new();
        if (!_ownedRecordingsDedup.Add(recording))
            return;
        (_ownedRecordings ??= new()).Add(recording);
    }

    /// <summary>
    /// Returns (and clears) the list of <see cref="DrawingRecordingOwnership.Owned"/>
    /// child recordings registered during this context's lifetime, for transfer to
    /// the resulting <see cref="DrawingRecording"/>.
    /// </summary>
    public IReadOnlyList<DrawingRecording>? TakeOwnedRecordings()
    {
        var list = _ownedRecordings;
        _ownedRecordings = null;
        _ownedRecordingsDedup?.Clear();
        _ownedRecordingsDedup = null;
        return list;
    }

    internal override void DrawRecordingCore(DrawingRecording recording, Matrix transform)
    {
        if (_capture == RenderDataCapture.Recording && recording.NestingDepth >= RenderDataStream.MaxNestingDepth)
            throw new InvalidOperationException(
                $"DrawingRecordings cannot be nested more than {RenderDataStream.MaxNestingDepth} levels deep. " +
                "To add to a drawing step by step, keep a list of recordings and draw them one after another.");

        if (recording.IsCompositorBound)
        {
            var renderData = recording.RenderData!;
            if (_compositor != null && recording.Compositor != _compositor)
                throw new InvalidOperationException(
                    "Cannot draw a compositor-bound DrawingRecording into a context belonging to a different compositor.");

            if (_compositor == null)
            {
                if (_capture == RenderDataCapture.Recording)
                    throw new InvalidOperationException(
                        "An immutable DrawingRecording cannot reference a compositor-bound DrawingRecording: " +
                        "it would neither retain nor track the compositor-bound content. " +
                        "Use DrawingRecording.Create(Compositor, ...) for the enclosing recording instead.");

                if (_capture == RenderDataCapture.Snapshot)
                {
                    Stream.DrawRecording(SnapshotRecording(renderData), transform);
                    return;
                }

                // Live content draws the recording's client side, so the server side is not needed.
                renderData.AddRef();
                Stream.AddOwned(renderData);
                Stream.DrawRecording(renderData.Server, renderData, transform);
                return;
            }

            recording.EnsureRegisteredForSerialization();
            AddResource(new CompositionRenderDataResourceRef(renderData));
            Stream.DrawRecording(renderData.Server, renderData, transform);
        }
        else
        {
            Stream.DrawRecording(recording.StreamRef!, transform);
        }
    }

    protected override void PushClipCore(RoundedRect rect)
    {
        var before = Stream.OpcodeLength;
        Stream.PushClip(rect);
        PushedScope(before);
    }

    protected override void PushClipCore(Rect rect)
    {
        var before = Stream.OpcodeLength;
        Stream.PushClip(new RoundedRect(rect));
        PushedScope(before);
    }

    protected override void PushGeometryClipCore(Geometry? clip)
    {
        if (clip == null)
        {
            PushedNoOpScope();
            return;
        }

        AddResource(clip);
        var before = Stream.OpcodeLength;
        Stream.PushGeometryClip(clip.GetServer(_compositor), ClientResource(clip));
        PushedScope(before);
    }

    protected override void PushOpacityCore(double opacity)
    {
        if (opacity == 1)
        {
            PushedNoOpScope();
            return;
        }

        var before = Stream.OpcodeLength;
        Stream.PushOpacity(opacity);
        PushedScope(before);
    }

    protected override void PushOpacityMaskCore(IBrush? mask, Rect bounds)
    {
        if (mask == null)
        {
            PushedNoOpScope();
            return;
        }

        mask = RetainImage(mask);
        var before = Stream.OpcodeLength;
        Stream.PushOpacityMask(CaptureBrush(mask), bounds, ClientResource(mask));
        PushedScope(before);
    }

    protected override void PushTransformCore(Matrix matrix)
    {
        if (matrix.IsIdentity)
        {
            PushedNoOpScope();
            return;
        }

        var before = Stream.OpcodeLength;
        Stream.PushTransform(matrix);
        PushedScope(before);
    }

    protected override void PushRenderOptionsCore(RenderOptions renderOptions)
    {
        var before = Stream.OpcodeLength;
        Stream.PushRenderOptions(renderOptions);
        PushedScope(before);
    }

    protected override void PushTextOptionsCore(TextOptions textOptions)
    {
        var before = Stream.OpcodeLength;
        Stream.PushTextOptions(textOptions);
        PushedScope(before);
    }

    protected override void PushEffectCore(IEffect effect, Rect bounds)
    {
        var before = Stream.OpcodeLength;
        Stream.PushEffect(effect.ToImmutable(), bounds.Inflate(effect.GetEffectOutputPadding()));
        PushedScope(before);
    }

    protected override void PopClipCore() => PopCore();

    protected override void PopGeometryClipCore() => PopCore();

    protected override void PopOpacityCore() => PopCore();

    protected override void PopOpacityMaskCore() => PopCore();

    protected override void PopTransformCore() => PopCore();

    protected override void PopRenderOptionsCore() => PopCore();

    protected override void PopTextOptionsCore() => PopCore();

    protected override void PopEffectCore() => PopCore();

    private void FlushStack()
    {
        while (_pushStack is { Count: > 0 })
            PopCore();
    }

    public CompositionRenderData? GetRenderResults()
    {
        var rv = GetRenderResultsCore();
        if (rv != null)
            _compositor!.RegisterForSerialization(rv);
        return rv;
    }

    /// <summary>
    /// Finalizes the recorded content without registering it for serialization.
    /// Used by compositor-bound <see cref="DrawingRecording"/>s, which register
    /// lazily on first use so unused recordings never allocate server resources.
    /// </summary>
    internal CompositionRenderData? GetRenderResultsWithoutRegistration()
    {
        return GetRenderResultsCore();
    }

    private CompositionRenderData? GetRenderResultsCore()
    {
        Debug.Assert(_compositor != null);
        FlushStack();

        var rv = _renderData;
        if (rv == null)
        {
            if (_stream is { OpcodeLength: > 0 })
                rv = new CompositionRenderData(_compositor!, _stream);
            else
            {
                DiscardStream();
                return null;
            }
        }

        _renderData = null;
        _stream = null;
        _resourcesHashSet?.Clear();

        return rv;
    }

    /// <summary>
    /// Transfers the recorded stream out of the context for an immutable
    /// <see cref="DrawingRecording"/>. Always returns a stream, possibly empty,
    /// so recordings have a non-null replayable payload.
    /// </summary>
    public RenderDataStream GetRenderStream()
    {
        Debug.Assert(_compositor == null);
        Debug.Assert(_renderData == null);
        FlushStack();

        var stream = _stream ?? new RenderDataStream();
        _stream = null;
        return stream;
    }

    public ImmediateRenderDataSceneBrushContent? GetImmediateSceneBrushContent(ITileBrush brush, Rect? rect, bool useScalableRasterization)
    {
        Debug.Assert(_compositor == null);
        Debug.Assert(_renderData == null);
        FlushStack();

        if (_stream is not { OpcodeLength: > 0 })
        {
            DiscardStream();
            return null;
        }

        var stream = _stream;
        _stream = null;
        // Live content is only ever drawn immediately. A snapshot can also be drawn by the
        // compositor, which has to see the exceptions itself.
        return new ImmediateRenderDataSceneBrushContent(brush, stream, rect, useScalableRasterization,
            isSnapshot: _capture == RenderDataCapture.Snapshot);
    }

    // A stream this context never handed off is still solely its own, so the resources it took
    // are released here, not left to the finalizer. Without opcodes it can still hold some, from
    // push scopes that were erased because nothing was drawn inside them.
    private void DiscardStream()
    {
        _stream?.DisposeResources();
        _stream?.Dispose();
        _stream = null;
    }

    public void Reset()
    {
        if (_renderData != null)
        {
            _renderData.Dispose();
            _renderData = null;
        }
        else
            DiscardStream();

        // Ownership of these children was transferred by DrawRecording(..., Owned).
        // If they are still here the discarded work never reached a DrawingRecording
        // (e.g. the record delegate threw), so disposing them is this context's job.
        if (_ownedRecordings != null)
        {
            foreach (var owned in _ownedRecordings)
                owned.Dispose();
            _ownedRecordings = null;
        }
        _ownedRecordingsDedup?.Clear();

        _stream = null;
        _pushStack?.Clear();
        _resourcesHashSet?.Clear();
        _retainedImages = null;
        ReleaseRecordingSnapshots();
    }

    protected override void DisposeCore()
    {
        Reset();
        if (_resourcesHashSet != null)
            s_hashSetPool.ReturnAndSetNull(ref _resourcesHashSet);
        if (_pushStack != null)
            s_pushStackPool.ReturnAndSetNull(ref _pushStack);
    }
}
