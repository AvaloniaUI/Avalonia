using System;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Utilities;

namespace Avalonia.Rendering.Composition.Drawing;

/// <summary>
/// A counted reference to the content of a <see cref="DrawingRecording"/>, held while the content
/// is read. Reading calls into custom draw operations, which can dispose the recording, and a
/// recording that nothing else references can be finalized before the read has ended.
/// </summary>
internal readonly struct RecordingContent : IDisposable
{
    private readonly IRef<RecordedStream>? _stream;
    private readonly CompositionRenderData? _renderData;

    public RecordingContent(IRef<RecordedStream> stream) => _stream = stream.Clone();

    public RecordingContent(CompositionRenderData renderData)
    {
        renderData.AddRef();
        _renderData = renderData;
    }

    private RenderDataStream Stream => _stream!.Item.Stream;

    public void Replay(IDrawingContextImpl context, bool catchCustomOperationErrors)
    {
        if (_renderData != null)
            _renderData.Render(context, catchCustomOperationErrors);
        else
            Stream.Replay(context, catchCustomOperationErrors: catchCustomOperationErrors);
    }

    public Rect? GetBounds(Matrix transform) => _renderData != null
        ? _renderData.GetBounds(transform)
        : ServerCompositionRenderData.ApplyRenderBoundsRounding(
            Stream.CalculateBounds(useClientResources: false, transform));

    public bool HitTest(Point point) => _renderData?.HitTest(point) ?? Stream.HitTest(point);

    public IntersectionResult HitTest(Geometry geometry) =>
        _renderData?.HitTest(geometry) ?? Stream.HitTest(geometry);

    public void Dispose()
    {
        _stream?.Dispose();
        _renderData?.Dispose();
    }
}
