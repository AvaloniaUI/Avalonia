using System;
using System.Collections.Generic;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.NSkia;

namespace Avalonia.Skia;

partial class DrawingContextImpl
{

    public void PushEffect(Rect? effectClipRect, IEffect effect)
    {
        CheckLease();
        using var filter = CreateEffect(effect);
        var paint = SKPaintCache.Shared.Get();
        paint.ImageFilter = filter;
        if (effectClipRect.HasValue)
            Canvas.SaveLayer(effectClipRect.Value.ToSkRect(), paint);
        else
            Canvas.SaveLayer(null, paint);
        _intermediateLayerDepth++;
        SKPaintCache.Shared.ReturnReset(paint);
    }

    public void PopEffect()
    {
        CheckLease();
        RestoreCanvas();
        _intermediateLayerDepth--;
    }

    SkImageFilter? CreateEffect(IEffect effect)
    {
        if (effect is IBlurEffect blur)
        {
            if (blur.Radius <= 0)
                return null;
            var sigma = SkBlurRadiusToSigma(blur.Radius);
            return SkImageFilters.Blur(sigma, sigma, null);
        }

        if (effect is IDropShadowEffect drop)
        {
            var sigma = drop.BlurRadius > 0 ? SkBlurRadiusToSigma(drop.BlurRadius) : 0;
            var alpha = drop.Color.A * drop.Opacity;
            if (!_useOpacitySaveLayer)
                alpha *= _currentOpacity;
            var color = SkColor.FromArgb((byte)Math.Max(0, Math.Min(255, alpha)), drop.Color.R, drop.Color.G, drop.Color.B);

            return SkImageFilters.DropShadow((float)drop.OffsetX, (float)drop.OffsetY, sigma, sigma, color, null);
        }

        return null;
    }

    // A backdrop effect reads the backdrop only inside the backdrop bounds: the input is cropped to them, and a
    // blur sees the content mirrored at the edges (same as CSS backdrop-filter and WinRT). The current opacity
    // is not part of the filter: the callers apply it when they draw the result.
    static SkImageFilter? CreateBackdropEffect(IEffect effect, in SkRect bounds)
    {
        if (effect is IBlurEffect blur)
        {
            if (blur.Radius <= 0)
                return null;
            var sigma = SkBlurRadiusToSigma(blur.Radius);
            using var cropRect = new SkImageFilters.CropRect(bounds);
            return SkImageFilters.Blur(sigma, sigma, SkTileMode.Mirror, null, cropRect);
        }

        if (effect is IDropShadowEffect drop)
        {
            var sigma = drop.BlurRadius > 0 ? SkBlurRadiusToSigma(drop.BlurRadius) : 0;
            var alpha = (byte)Math.Max(0, Math.Min(255, drop.Color.A * drop.Opacity));
            var color = SkColor.FromArgb(alpha, drop.Color.R, drop.Color.G, drop.Color.B);
            using var cropRect = new SkImageFilters.CropRect(bounds);
            using var cropped = SkImageFilters.Offset(0, 0, null, cropRect);
            return SkImageFilters.DropShadow((float)drop.OffsetX, (float)drop.OffsetY, sigma, sigma, color,
                cropped);
        }

        return null;
    }

    public bool SupportsBackdrop => Surface != null;

    // The retained path reads Surface, which is always the layer's own surface. While an intermediate layer
    // (effect, opacity mask, PushLayer, opacity) is open, drawing goes to that intermediate layer, so Surface does
    // not have the backdrop. Plain clip and transform saves do not open one.
    public bool IsBackdropSamplingSafe => Surface != null && _intermediateLayerDepth == 0;

    public IDrawingContextBackdropSnapshotImpl CreateBackdropSnapshot(PixelSize size)
    {
        CheckLease();
        return CreateRenderTarget(size, true, false);
    }

    public void DrawVolatileBackdropEffect(Rect bounds, IEffect effect)
    {
        CheckLease();
        // A SaveLayer with a backdrop filter starts with the filtered canvas contents (read through any open
        // intermediate layers). Restoring it right away draws that result back. A null filter (e.g. a zero blur
        // radius) gives an empty one, which draws nothing.
        // The SaveLayer bounds are only a size hint. Without the clip, filter output outside of them (e.g. a
        // drop-shadow offset) would be drawn, unlike CSS backdrop-filter, which clips to the border box.
        // The visual's content is drawn after the restore, so the clip does not apply to it.
        // TODO: For a rotated visual that is partly outside of the layer, SaveLayer reads transparent pixels
        // outside of the layer, and the retained path reads repeated edge pixels. This needs the backdrop tile
        // mode of SaveLayer, or pixels that are read from a surface of our own.
        var skBounds = bounds.ToSkRect();
        using var filter = CreateBackdropEffect(effect, skBounds);
        var paint = SKPaintCache.Shared.Get();
        // Applied when the SaveLayer is restored.
        paint.Color = SkColor.FromArgb((byte)(255 * _currentOpacity), 255, 255, 255);
        var savedCount = Canvas.Save();
        Canvas.ClipRect(skBounds, doAntiAlias: true);
        Canvas.SaveLayer(skBounds, paint, filter, (SkCanvas.SaveLayerFlagsSet)0);
        SKPaintCache.Shared.ReturnReset(paint);
        // Restores the SaveLayer, which draws the filtered backdrop, and the clip.
        Canvas.RestoreToCount(savedCount);
    }

    public void DrawRetainedBackdropEffect(IDrawingContextBackdropSnapshotImpl snapshot, PixelRect snapshotBounds,
        IReadOnlyList<PixelRect> dirtyRects, IEffect effect, Rect bounds)
    {
        CheckLease();
        // The snapshot is always one that CreateBackdropSnapshot returned.
        if (Surface is not { } surface || snapshot is not SurfaceRenderTarget skiaSnapshot)
            return;

        // Layer pixel position of the snapshot's pixel (0,0).
        var origin = snapshotBounds.Position;

        // Refresh: copy the dirty rects from the layer's surface into the snapshot. Src blend replaces the old
        // snapshot pixels, also where the layer is not opaque.
        if (dirtyRects.Count > 0)
        {
            var snapshotCanvas = skiaSnapshot.Surface.Canvas;
            var srcPaint = SKPaintCache.Shared.Get();
            srcPaint.SetBlendMode(SkBlendMode.Src);
            var saved = snapshotCanvas.Save();
            snapshotCanvas.ResetMatrix();
            try
            {
                foreach (var dirty in dirtyRects)
                {
                    if (dirty.Width < 1 || dirty.Height < 1)
                        continue;
                    snapshotCanvas.Save();
                    float left = dirty.X - origin.X, top = dirty.Y - origin.Y;
                    snapshotCanvas.ClipRect(new SkRect
                    {
                        Left = left, Top = top, Right = left + dirty.Width, Bottom = top + dirty.Height
                    });
                    surface.Draw(snapshotCanvas, -origin.X, -origin.Y, srcPaint);
                    snapshotCanvas.Restore();
                }
            }
            finally
            {
                snapshotCanvas.RestoreToCount(saved);
                SKPaintCache.Shared.ReturnReset(srcPaint);
            }
        }

        // Draw the snapshot through the effect, clipped to the backdrop bounds. The shader matrix maps snapshot
        // pixels into the current coordinate space, so the snapshot stays aligned to layer pixels under any
        // transform, and only the clip follows the transform.
        using var image = skiaSnapshot.SnapshotImage();
        if (!(Transform * Matrix.CreateTranslation(-origin.X, -origin.Y)).TryInvert(out var localMatrix))
            return;

        var skBounds = bounds.ToSkRect();
        using var filter = CreateBackdropEffect(effect, skBounds); // null filter: plain copy
        // The snapshot ends where the layer ends. The bounds end there too, except for a rotated visual that is
        // partly outside of the layer. That one sees the edge pixels of the layer repeated, as in Chrome.
        using var shader = SkShaders.Image(
            image, SkTileMode.Clamp, SkTileMode.Clamp, default(SkSamplingOptions), localMatrix.ToSkMatrix());

        var paint = SKPaintCache.Shared.Get();
        var savedCount = Canvas.Save();
        try
        {
            // Filter output outside of the bounds (e.g. a drop-shadow offset) is not drawn, same as in the
            // volatile path.
            Canvas.ClipRect(skBounds, doAntiAlias: true);
            paint.Shader = shader;
            paint.ImageFilter = filter;
            paint.Color = SkColor.FromArgb((byte)(255 * _currentOpacity), 255, 255, 255);
            Canvas.DrawRect(skBounds, paint);
        }
        finally
        {
            Canvas.RestoreToCount(savedCount);
            SKPaintCache.Shared.ReturnReset(paint);
        }
    }
}
