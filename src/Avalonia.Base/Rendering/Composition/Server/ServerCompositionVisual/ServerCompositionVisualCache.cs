using System;
using Avalonia.Logging;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Utilities;

namespace Avalonia.Rendering.Composition.Server;

internal class ServerCompositionVisualCache
{
    private readonly ServerCompositionBitmapCache _cacheMode;
    private bool _needsFullReRender;
    private IDrawingContextLayerImpl? _layer;
    private IPlatformRenderInterfaceContext? _layerCreatedWithContext;
    private bool _layerHasTextAntialiasing;
    private PixelSize _desiredLayerSize;
    private double _scaleX, _scaleY;
    private Vector _drawAtOffset;
    private bool _needToFinalizeFrame = true;

    public IDirtyRectCollector DirtyRectCollector { get; private set; } = null!;
    public bool IsDirty => !_dirtyRectTracker.IsEmpty;

    public ServerCompositionVisualCache(ServerCompositionVisual visual, ServerCompositionBitmapCache cacheMode)
    {
        _cacheMode = cacheMode;
        TargetVisual = visual;
        DirtyRectCollector = new DirtyRectCollectorProxy(this);
        MarkForFullReRender();
    }

    public ServerCompositionVisual TargetVisual { get; }
    private ServerCompositor Compositor => TargetVisual.Compositor;
    private double RenderAtScale => _cacheMode.RenderAtScale;
    private bool SnapsToDevicePixels => _cacheMode.SnapsToDevicePixels;
    private bool EnableClearType => _cacheMode.EnableClearType;

    public void FreeResources()
    {
        if (_layer != null)
        {
            // Called while batches are applied, outside a frame: a GPU layer is only freed with the context current
            IDisposable? current = null;
            try
            {
                current = Compositor.RenderInterface.EnsureCurrent();
            }
            catch (Exception ex)
            {
                Logger.TryGet(LogEventLevel.Error, LogArea.Visual)?.Log(TargetVisual,
                    "Unable to make the render interface current to free a bitmap cache layer: {Error}", ex);
            }

            // Still dispose it here on the render thread: an orphaned layer would be released by the finalizer
            using (current)
                _layer.Dispose();
            _layer = null;
        }
        _layerCreatedWithContext = null;
    }

    // Layer space to layer pixels mapping of this bitmap cache layer, same as in DirtyRectCollectorProxy.
    // Usable after the first draw, which sets the offset and the scale.
    public PixelSize LayerPixelSize => _layer?.PixelSize ?? default;

    public DirtyRectSpaceMapping GetDirtyRectSpaceMapping() =>
        new(_drawAtOffset, _scaleX, _scaleY);


    public void InvalidateProperties()
    {
        MarkForFullReRender();
    }
    
    void ResetDirtyRects()
    {
        _needToFinalizeFrame = true;
        _dirtyRectTracker.Initialize(LtrbRect.Infinite);
    }
    
    void MarkForFullReRender()
    {
        _needsFullReRender = true;
        ResetDirtyRects();
    }

    class DirtyRectCollectorProxy(ServerCompositionVisualCache parent) : IDirtyRectCollector
    {
        public void AddRect(LtrbRect rect)
        {
            parent._needToFinalizeFrame = true;

            // scale according to our render transform, since those values come in local space of the visual
            parent._dirtyRectTracker.AddRect(new LtrbRect((rect.Left + parent._drawAtOffset.X) * parent._scaleX,
                (rect.Top + parent._drawAtOffset.Y) * parent._scaleY,
                (rect.Right + parent._drawAtOffset.X) * parent._scaleX,
                (rect.Bottom + parent._drawAtOffset.Y) * parent._scaleY));
        }

        public DirtyRectWorkingSet GetWorkingSet() => new(parent._dirtyRectTracker,
            new DirtyRectSpaceMapping(parent._drawAtOffset, parent._scaleX, parent._scaleY));
    }
    
    private readonly IDirtyRectTracker _dirtyRectTracker = new SingleDirtyRectTracker();

    static bool IsCloseReal(double a, double b)
    {
        // Underlying rendering platform is using floats anyway, so we use float epsilon here
        return (Math.Abs((a - b) / ((b == 0.0f) ? 1.0f : b)) < 10.0f * MathUtilities.FloatEpsilon); 
    }
    
    
    bool UpdateRealizationDimensions()
    {
        var targetVisual = TargetVisual;
        if(!(targetVisual is { Root: not null, SubTreeBounds: {} visualBounds }))
            return false;

        // Since the cache relies only on local space bounds, the DPI isn't taken into account (as it's the root
        // transform of the visual tree).  Scale for DPI if needed here.
        var scale = targetVisual.Root.Scaling * RenderAtScale;
        
        
            
        // Caches are not clipped to the window bounds, they use local space bounds,
        // so (especially in combination with RenderScale) a very large intermediate
        // surface could be requested.  Instead of failing in this case, we clamp the 
        // surface to the max texture size, which can cause some pixelation but will 
        // allow the app to render in hardware and still benefit from a cache.
        var maxSize = Compositor.RenderInterface.Value.MaxOffscreenRenderTargetPixelSize
                             ?? new PixelSize(16384, 16384);

        // We round our bounds up to integral values for consistency here, since we need to do so when creating the surface anyway.
        // This also ensures that our content will always be drawn in its entirety in the texture.
        //  Future Consideration:  Note that if we want to use the cache texture for TextureBrush or as input to Effects, we'll
        //          need to be able to toggle this "snap-out" behavior to avoid seams since Effects by default
        //          do NOT snap the size out, they round down to integral bounds.
        var fWidth = visualBounds.Width * scale;
        var uWidth = (int)fWidth;
        // If our width was non-integer, round up.
        if (!IsCloseReal(fWidth, fWidth))
            uWidth++;

        var fHeight = visualBounds.Height * scale;
        var uHeight = (int)fHeight;
        
        // If our height was non-integer, round up.
        if (!IsCloseReal(fHeight, fHeight))
            uHeight++;

        _scaleX = _scaleY = scale;
        if (uWidth > maxSize.Width)
        {
            _scaleX *= (double)maxSize.Width / uWidth;
            uWidth = maxSize.Width;
        }
        
        if(uHeight > maxSize.Height)
        {
            _scaleY *= (double)maxSize.Height / uHeight;
            uHeight = maxSize.Height;
        }

        _drawAtOffset = new Vector(-visualBounds.Left, -visualBounds.Top);

        _desiredLayerSize = new PixelSize(uWidth, uHeight);
        
        return true;
    }
    
    public (int visitedVisuals, int renderedVisuals) Draw(IDrawingContextImpl outerCanvas)
    {
        if (TargetVisual.SubTreeBounds == null)
            return default;
        
        UpdateRealizationDimensions();

        var renderContext = Compositor.RenderInterface.Value;

        // Re-create layer if needed
        if (_layer == null
            || _layerHasTextAntialiasing != EnableClearType
            || _layer.PixelSize != _desiredLayerSize
            || _layerCreatedWithContext != renderContext)
        {
            _layer?.Dispose();
            _layer = null;
            _layerCreatedWithContext = null;

            if (_desiredLayerSize.Width < 1 || _desiredLayerSize.Height < 1)
            {
                ResetDirtyRects();
                return default;
            }
            
            _layer = renderContext.CreateOffscreenRenderTarget(_desiredLayerSize, new Vector(_scaleX, _scaleY),
                EnableClearType);
            _layerHasTextAntialiasing = EnableClearType;
            _layerCreatedWithContext = renderContext;
            _needsFullReRender = true;
        }

        var fullFrameRect = new LtrbRect(0, 0,
            _layer.PixelSize.Width, _layer.PixelSize.Height);

        // Extend the dirty rect area if needed
        if (_needsFullReRender)
        {
            ResetDirtyRects();
            DirtyRectCollector.AddRect(LtrbRect.Infinite);
            // A full redraw of the bitmap cache layer: the snapshots of the retained backdrop visuals inside
            // need a full refresh. Done here to cover every reason for a full redraw.
            TargetVisual.Root?.InvalidateRetainedBackdropInputs(this);
        }

        // Compute the final dirty rect set that accounts for antialiasing effects
        if (_needToFinalizeFrame)
        {
            _dirtyRectTracker.FinalizeFrame(fullFrameRect);
            _needToFinalizeFrame = false;
        }

        var visualLocalBounds = TargetVisual.SubTreeBounds.Value.ToRect();
        (int, int) rv = default;
        // Render to layer if needed
        if (!_dirtyRectTracker.IsEmpty)
        {
            using var ctx = _layer.CreateDrawingContext();
            using (_needsFullReRender ? null : _dirtyRectTracker.BeginDraw(ctx))
            {
                ctx.Clear(Colors.Transparent);
                ctx.Transform = Matrix.CreateTranslation(_drawAtOffset) * Matrix.CreateScale(_scaleX, _scaleY);
                rv = TargetVisual.Render(ctx, _dirtyRectTracker.CombinedRect, _dirtyRectTracker, renderingToBitmapCache: true);
            }
        }
        _needsFullReRender = false;
        
        var originalTransform = outerCanvas.Transform;
        if (SnapsToDevicePixels)
        {
            var worldBounds = visualLocalBounds.TransformToAABB(originalTransform);
            var snapOffsetX = worldBounds.Left - Math.Floor(worldBounds.Left);
            var snapOffsetY = worldBounds.Top - Math.Floor(worldBounds.Top);
            outerCanvas.Transform = originalTransform * Matrix.CreateTranslation(-snapOffsetX, -snapOffsetY);
        }
        
        //TODO: Maybe adjust for that extra pixel added due to rounding?
        outerCanvas.DrawBitmap(_layer, 1, new Rect(0,0, _layer.PixelSize.Width, _layer.PixelSize.Height),
           visualLocalBounds);
        if (SnapsToDevicePixels)
            outerCanvas.Transform = originalTransform;
        
        // Set empty dirty rects for next frame
        ResetDirtyRects();
        return rv;
    }
}