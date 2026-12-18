using System.Collections.Generic;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Utilities;

namespace Avalonia.Rendering.Composition.Drawing;

internal partial class RenderDataDrawingContext
{
    // Immutable copies of the compositor-bound recordings drawn into a snapshot, so a child drawn
    // many times is copied once. Shared with the contexts that copy nested children.
    private Dictionary<CompositionRenderData, IRef<RecordedStream>>? _recordingSnapshots;
    private bool _ownsRecordingSnapshots;

    // Immutable copies of the brushes and pens of the recording being copied, so one used by many draw
    // calls is converted once. Only set while copying a finished recording: a draw callback can change
    // a brush between two draw calls, and each call must capture the value it was made with.
    private Dictionary<object, object>? _resourceSnapshots;

    private IRef<RecordedStream> SnapshotRecording(CompositionRenderData renderData)
    {
        if (_recordingSnapshots == null)
        {
            _recordingSnapshots = new Dictionary<CompositionRenderData, IRef<RecordedStream>>();
            _ownsRecordingSnapshots = true;
        }

        if (_recordingSnapshots.TryGetValue(renderData, out var snapshot))
            return snapshot;

        using var context = new RenderDataDrawingContext(null, RenderDataCapture.Snapshot);
        context._recordingSnapshots = _recordingSnapshots;
        context._resourceSnapshots = new Dictionary<object, object>(ReferenceEqualityComparer.Instance);

        var visitor = new SnapshotVisitor(context);
        renderData.VisitClient<SnapshotVisitor, byte>(ref visitor);

        snapshot = RefCountable.Create(new RecordedStream(context.GetRenderStream()));
        _recordingSnapshots.Add(renderData, snapshot);
        return snapshot;
    }

    private void ReleaseRecordingSnapshots()
    {
        if (_ownsRecordingSnapshots && _recordingSnapshots != null)
        {
            foreach (var snapshot in _recordingSnapshots.Values)
                snapshot.Dispose();
        }

        _recordingSnapshots = null;
        _ownsRecordingSnapshots = false;
    }

    /// <summary>
    /// Copies the client side of a compositor-bound stream into a snapshot context. Brushes and pens
    /// become immutable; bitmaps, glyph runs, custom operations and immutable children are shared
    /// through a reference of their own.
    /// </summary>
    private readonly struct SnapshotVisitor(RenderDataDrawingContext target) : IRenderDataVisitor<byte>
    {
        public bool StopVisiting => false;

        private IPen? Snapshot(IPen? clientPen) => target.CapturePen(clientPen).Client;

        public void OnDrawLine(IPen? serverPen, IPen? clientPen, Point p1, Point p2)
        {
            var pen = Snapshot(clientPen);
            target.Stream.DrawLine(pen, pen, p1, p2);
        }

        public void OnDrawRectangle(IBrush? brush, IPen? serverPen, IPen? clientPen, RoundedRect rect,
            BoxShadows boxShadows)
        {
            var pen = Snapshot(clientPen);
            target.Stream.DrawRectangle(target.CaptureBrush(brush), pen, pen, rect, boxShadows);
        }

        public void OnDrawEllipse(IBrush? brush, IPen? serverPen, IPen? clientPen, Rect rect)
        {
            var pen = Snapshot(clientPen);
            target.Stream.DrawEllipse(target.CaptureBrush(brush), pen, pen, rect);
        }

        public void OnDrawGeometry(IBrush? brush, IPen? serverPen, IPen? clientPen, IGeometryImpl? geometry)
        {
            var pen = Snapshot(clientPen);
            target.Stream.DrawGeometry(target.CaptureBrush(brush), pen, pen, geometry);
        }

        public void OnDrawGlyphRun(IBrush? brush, IRef<IGlyphRunImpl>? glyphRun)
            => target.Stream.DrawGlyphRun(target.CaptureBrush(brush), glyphRun?.Clone());

        public void OnDrawBitmap(IRef<IBitmapImpl>? bitmap, double opacity, Rect sourceRect, Rect destRect)
            => target.Stream.DrawBitmap(bitmap?.Clone(), opacity, sourceRect, destRect);

        public void OnDrawCustom(ICustomDrawOperation? operation)
        {
            // Compositor-bound recordings store every operation as shared; see Custom.
            if (operation != null)
                target.Stream.DrawCustom((SharedDrawOperation)operation);
        }

        public void OnDrawRecording(ServerCompositionRenderData? server, CompositionRenderData? client,
            IRef<RecordedStream>? recorded, Matrix transform)
        {
            if (client != null)
                recorded = target.SnapshotRecording(client);
            if (recorded != null)
                target.Stream.DrawRecording(recorded, transform);
        }

        public byte OnPushClip(RoundedRect clip)
        {
            target.Stream.PushClip(clip);
            return 0;
        }

        public byte OnPushGeometryClip(IGeometryImpl? geometry)
        {
            target.Stream.PushGeometryClip(geometry);
            return 0;
        }

        public byte OnPushOpacity(double opacity)
        {
            target.Stream.PushOpacity(opacity);
            return 0;
        }

        public byte OnPushOpacityMask(IBrush? brush, Rect bounds)
        {
            target.Stream.PushOpacityMask(target.CaptureBrush(brush), bounds);
            return 0;
        }

        public byte OnPushTransform(Matrix matrix)
        {
            target.Stream.PushTransform(matrix);
            return 0;
        }

        public byte OnPushRenderOptions(RenderOptions options)
        {
            target.Stream.PushRenderOptions(options);
            return 0;
        }

        public byte OnPushTextOptions(TextOptions options)
        {
            target.Stream.PushTextOptions(options);
            return 0;
        }

        public byte OnPushEffect(IEffect? effect, Rect bounds)
        {
            target.Stream.PushEffect(effect?.ToImmutable(), bounds);
            return 0;
        }

        public void OnPop(in byte scope) => target.Stream.Pop();
    }
}
