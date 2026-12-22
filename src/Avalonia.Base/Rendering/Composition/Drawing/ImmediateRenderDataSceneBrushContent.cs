using System;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Utilities;

namespace Avalonia.Rendering.Composition.Drawing;

internal class ImmediateRenderDataSceneBrushContent : ISceneBrushContent
{
    private RenderDataStream? _stream;
    private IDisposable? _streamOwner;
    private readonly bool _catchCustomOperationErrors;

    public ImmediateRenderDataSceneBrushContent(ITileBrush brush, RenderDataStream stream, Rect? rect,
        bool useScalableRasterization, bool isSnapshot)
    {
        Brush = brush;
        _stream = stream;
        // A snapshot is handed out as a plain immutable brush, which nobody disposes, so a counted
        // reference releases its resources once it is collected. Live content is disposed by
        // whoever draws it, because it can hold render data that only the UI thread may release.
        var owner = new RecordedStream(stream);
        _streamOwner = isSnapshot ? RefCountable.Create(owner) : owner;
        _catchCustomOperationErrors = !isSnapshot;
        UseScalableRasterization = useScalableRasterization;
        Rect = rect ?? ServerCompositionRenderData.ApplyRenderBoundsRounding(
            stream.CalculateBounds(useClientResources: true, Matrix.Identity)) ?? default;
    }

    public ITileBrush Brush { get; }
    public Rect Rect { get; }

    public double Opacity => Brush.Opacity;
    public ITransform? Transform => Brush.Transform;
    public RelativePoint TransformOrigin => Brush.TransformOrigin;
    public ITransform? RelativeTransform => Brush.RelativeTransform;

    public void Dispose()
    {
        _stream = null;
        _streamOwner?.Dispose();
        _streamOwner = null;
    }

    // This content is built and drawn outside the compositor, so it must not depend on a commit.
    private void Render(IDrawingContextImpl context)
    {
        _stream?.Replay(context, useClientResources: true, _catchCustomOperationErrors);
        GC.KeepAlive(this);
    }

    public void Render(IDrawingContextImpl context, Matrix? transform)
    {
        if (transform.HasValue)
        {
            var oldTransform = context.Transform;
            context.Transform = transform.Value * oldTransform;
            Render(context);
            context.Transform = oldTransform;
        }
        else
            Render(context);
    }

    public bool UseScalableRasterization { get; }
}

/// <summary>
/// Wraps scene-brush content for embedding inside an immutable
/// <see cref="Rendering.Composition.DrawingRecording"/>. The wrapped content's
/// <see cref="ISceneBrushContent.Brush"/> is typically the live mutable brush whose
/// properties cannot be read on the render thread, so the tile-brush properties are
/// snapshotted into an <see cref="ImmutableSceneBrush"/> at record time.
/// </summary>
internal sealed class EmbeddedSceneBrushContent : ISceneBrushContent
{
    private readonly ISceneBrushContent _inner;
    private readonly ImmutableSceneBrush _brush;

    public EmbeddedSceneBrushContent(ISceneBrushContent inner)
    {
        _inner = inner;
        _brush = new ImmutableSceneBrush(inner.Brush);
    }

    public ITileBrush Brush => _brush;
    public Rect Rect => _inner.Rect;
    public double Opacity => _brush.Opacity;
    public ITransform? Transform => _brush.Transform;
    public RelativePoint TransformOrigin => _brush.TransformOrigin;
    public ITransform? RelativeTransform => _brush.RelativeTransform;
    public bool UseScalableRasterization => _inner.UseScalableRasterization;
    public void Render(IDrawingContextImpl context, Matrix? transform) => _inner.Render(context, transform);
    public void Dispose() => _inner.Dispose();
}
