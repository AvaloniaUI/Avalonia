using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.Utilities;
using Avalonia.Skia.Helpers;
using Avalonia.Utilities;
using Avalonia.NSkia;
using Avalonia.NSkia.Gpu.Ganesh;
using ISceneBrush = Avalonia.Media.ISceneBrush;

namespace Avalonia.Skia
{
    /// <summary>
    /// Skia based drawing context.
    /// </summary>
    internal partial class DrawingContextImpl : IDrawingContextImpl,
        IDrawingContextWithAcrylicLikeSupport,
        IDrawingContextImplWithEffects,
        IDrawingContextImplWithBackdropSupport
    {
        private IDisposable?[]? _disposables;
        // TODO: Get rid of this value, it's currently used to calculate intermediate sizes for tile brushes
        // but does so ignoring the current transform
        private readonly Vector _intermediateSurfaceDpi;
        private readonly Stack<(SkMatrix matrix, PaintWrapper paint)> _maskStack = new();
        private readonly Stack<double> _opacityStack = new();
        private readonly Stack<RenderOptions> _renderOptionsStack = new();
        private readonly Stack<TextOptions> _textOptionsStack = new();
        private readonly Matrix? _postTransform;
        private double _currentOpacity = 1.0f;
        private readonly bool _disableSubpixelTextRendering;
        private Matrix? _currentTransform;
        private bool _disposed;
        private GrDirectContext? _grContext;
        public GrDirectContext? GrContext => _grContext;
        private readonly ISkiaGpu? _gpu;
        private readonly SkPaint _strokePaint = SKPaintCache.Shared.Get();
        private readonly SkPaint _fillPaint = SKPaintCache.Shared.Get();
        private readonly SkPaint _boxShadowPaint = SKPaintCache.Shared.Get();
        private static SkShader? s_acrylicNoiseShader;
        private const int MaxStackGradientStops = 32;
        private readonly INSkiaGpuRenderSession? _session;
        private bool _leased;
        private bool _useOpacitySaveLayer;
        // Number of open intermediate layers (effect, opacity mask, PushLayer, opacity). Plain clip and
        // transform saves are not counted. See IsBackdropSamplingSafe.
        private int _intermediateLayerDepth;

        /// <summary>
        /// Context create info.
        /// </summary>
        public struct CreateInfo
        {
            /// <summary>
            /// Canvas to draw to.
            /// </summary>
            public SkCanvas? Canvas;

            /// <summary>
            /// Surface to draw to.
            /// </summary>
            public SkSurface? Surface;

            /// <summary>
            /// Makes DPI to be applied as a hidden matrix transform
            /// </summary>
            public bool ScaleDrawingToDpi;
            
            /// <summary>
            /// Dpi for intermediate surfaces
            /// </summary>
            public Vector Dpi;

            /// <summary>
            /// Render text without subpixel antialiasing.
            /// </summary>
            public bool DisableSubpixelTextRendering;

            /// <summary>
            /// GPU-accelerated context (optional)
            /// </summary>
            public GrDirectContext? GrContext;

            /// <summary>
            /// Skia GPU provider context (optional)
            /// </summary>
            public ISkiaGpu? Gpu;

            public INSkiaGpuRenderSession? CurrentSession;
        }

        private class SkiaLeaseFeature : INSkiaApiLeaseFeature
        {
            private readonly DrawingContextImpl _context;

            public SkiaLeaseFeature(DrawingContextImpl context)
            {
                _context = context;
            }

            public INSkiaApiLease Lease()
            {
                _context.CheckLease();
                return new ApiLease(_context);
            }

            private class ApiLease : INSkiaApiLease
            {
                private readonly DrawingContextImpl _context;
                private readonly SkMatrix _revertTransform;
                private bool _isDisposed;
                private bool _leased;

                public ApiLease(DrawingContextImpl context)
                {
                    _revertTransform = context.Canvas.TotalMatrix;
                    _context = context;
                    _context._leased = true;
                }

                void CheckLease()
                {
                    if (_leased)
                        throw new InvalidOperationException("The underlying graphics API is currently leased");
                }

                T CheckLease<T>(T rv)
                {
                    CheckLease();
                    return rv;
                }

                public SkCanvas SkCanvas => CheckLease(_context.Canvas);
                // GrContext is accessible during the lease since one might want to wrap native resources
                // Into Skia ones
                public GrDirectContext? GrContext => _context.GrContext;
                public SkSurface? SkSurface => CheckLease(_context.Surface);
                public double CurrentOpacity => CheckLease(_context._currentOpacity);


                public void Dispose()
                {
                    if (!_isDisposed)
                    {
                        _context.Canvas.SetMatrix(_revertTransform);
                        _context._leased = false;
                        _isDisposed = true;
                    }
                }

                class PlatformApiLease : INSkiaPlatformGraphicsApiLease
                {
                    private readonly ApiLease _parent;

                    public PlatformApiLease(ApiLease parent, IPlatformGraphicsContext context)
                    {
                        _parent = parent;
                        _parent.GrContext?.FlushAndSubmit();
                        Context = context;
                        _parent._leased = true;
                    }
                    
                    public void Dispose()
                    {
                        _parent._leased = false;
                        _parent.GrContext?.ResetContext();
                    }

                    public IPlatformGraphicsContext Context { get; }
                }
                
                public INSkiaPlatformGraphicsApiLease? TryLeasePlatformGraphicsApi()
                {
                    CheckLease();
                    if (_context._gpu?.PlatformGraphicsContext is { } context)
                        return new PlatformApiLease(this, context);
                    return null;
                }
            }
        }
        
        /// <summary>
        /// Create new drawing context.
        /// </summary>
        /// <param name="createInfo">Create info.</param>
        /// <param name="disposables">Array of elements to dispose after drawing has finished.</param>
        public DrawingContextImpl(CreateInfo createInfo, params IDisposable?[]? disposables)
        {
            Canvas = createInfo.Canvas ?? createInfo.Surface?.Canvas
                ?? throw new ArgumentException("Invalid create info - no Canvas provided", nameof(createInfo));

            _intermediateSurfaceDpi = createInfo.Dpi;
            _disposables = disposables;
            _disableSubpixelTextRendering = createInfo.DisableSubpixelTextRendering;
            _grContext = createInfo.GrContext;
            _gpu = createInfo.Gpu;
            if (_grContext != null)
                Monitor.Enter(_grContext);
            Surface = createInfo.Surface;

            _session = createInfo.CurrentSession;

            
            if (createInfo.ScaleDrawingToDpi && !createInfo.Dpi.NearlyEquals(SkiaPlatform.DefaultDpi))
            {
                _postTransform =
                    Matrix.CreateScale(createInfo.Dpi.X / SkiaPlatform.DefaultDpi.X,
                        createInfo.Dpi.Y / SkiaPlatform.DefaultDpi.Y);
            }

            Transform = Matrix.Identity;

            var options = AvaloniaLocator.Current.GetService<SkiaOptions>();

            if(options != null)
            {
                _useOpacitySaveLayer = options.UseOpacitySaveLayer;
            }
        }
        
        /// <summary>
        /// Skia canvas.
        /// </summary>
        public SkCanvas Canvas { get; }
        public SkSurface? Surface { get; }

        public RenderOptions RenderOptions { get; set; }
        public TextOptions TextOptions { get; set; }

        private void CheckLease()
        {
            if (_leased)
                throw new InvalidOperationException("The underlying graphics API is currently leased");
        }
        
        /// <inheritdoc />
        public void Clear(Color color)
        {
            CheckLease();
            Canvas.Clear(color.ToSkColor());
        }

        /// <inheritdoc />
        public void DrawBitmap(IBitmapImpl source, double opacity, Rect sourceRect, Rect destRect)
        {
            CheckLease();
            var drawableImage = (IDrawableBitmapImpl)source;
            var s = sourceRect.ToSkRect();
            var d = destRect.ToSkRect();
            var isUpscaling = d.Right - d.Left > s.Right - s.Left || d.Bottom - d.Top > s.Bottom - s.Top;

            var paint = SKPaintCache.Shared.Get();
            var samplingOptions = RenderOptions.BitmapInterpolationMode.ToSkSamplingOptions(isUpscaling);

            paint.Color = SkColor.FromArgb((byte)(255 * opacity * _currentOpacity), 255, 255, 255);
            paint.SetBlendMode(RenderOptions.BitmapBlendingMode.ToSkBlendMode());
            paint.AntiAlias = RenderOptions.EdgeMode != EdgeMode.Aliased;

            drawableImage.Draw(this, s, d, samplingOptions, paint);
            SKPaintCache.Shared.ReturnReset(paint);
        }

        /// <inheritdoc />
        public void DrawBitmap(IBitmapImpl source, IBrush opacityMask, Rect opacityMaskRect, Rect destRect)
        {
            CheckLease();
            PushOpacityMask(opacityMask, opacityMaskRect);
            DrawBitmap(source, 1, new Rect(0, 0, source.PixelSize.Width, source.PixelSize.Height), destRect);
            PopOpacityMask();
        }

        /// <inheritdoc />
        public void DrawLine(IPen? pen, Point p1, Point p2)
        {
            CheckLease();

            if (pen is not null
                && TryCreatePaint(_strokePaint, pen, new Rect(p1, p2).Normalize()) is { } stroke)
            {
                using (stroke)
                {
                    Canvas.DrawLine((float)p1.X, (float)p1.Y, (float)p2.X, (float)p2.Y, stroke.Paint);
                }
            }
        }

        /// <inheritdoc />
        public void DrawGeometry(IBrush? brush, IPen? pen, IGeometryImpl geometry)
        {
            CheckLease();
            var impl = (GeometryImpl) geometry;
            var rect = geometry.Bounds;

            if (brush is not null && impl.FillPath != null)
            {
                using (var fill = CreatePaint(_fillPaint, brush, rect))
                {
                    Canvas.DrawPath(impl.FillPath, fill.Paint);
                }
            }

            if (pen is not null
                && impl.StrokePath != null
                && TryCreatePaint(_strokePaint, pen, rect.Inflate(new Thickness(pen.Thickness / 2))) is { } stroke)
            {
                using (stroke)
                {
                    Canvas.DrawPath(impl.StrokePath, stroke.Paint);
                }
            }
        }

        private static float SkBlurRadiusToSigma(double radius) {
            if (radius <= 0)
                return 0.0f;
            return 0.288675f * (float)radius + 0.5f;
        }
        
        private struct BoxShadowFilter : IDisposable
        {
            public readonly SkPaint Paint;
            private readonly SkImageFilter? _filter;
            public readonly SkClipOp ClipOperation;

            private BoxShadowFilter(SkPaint paint, SkImageFilter? filter, SkClipOp clipOperation)
            {
                Paint = paint;
                _filter = filter;
                ClipOperation = clipOperation;
            }

            public static BoxShadowFilter Create(SkPaint paint, BoxShadow shadow, double opacity)
            {
                var ac = shadow.Color;

                var filter = SkImageFilters.Blur(SkBlurRadiusToSigma(shadow.Blur), SkBlurRadiusToSigma(shadow.Blur), null);
                var color = SkColor.FromArgb((byte)(ac.A * opacity), ac.R, ac.G, ac.B);

                paint.Reset();
                paint.AntiAlias = true;
                paint.Color = color;
                paint.ImageFilter = filter;

                var clipOperation = shadow.IsInset ? SkClipOp.Intersect : SkClipOp.Difference;

                return new BoxShadowFilter(paint, filter, clipOperation);
            }

            public void Dispose()
            {
                Paint?.Reset();
                _filter?.Dispose();
            }
        }

        // Managed rect math: SkRect's own methods are native calls.
        private static SkRect InflateRect(in SkRect rect, float dx, float dy) => new()
        {
            Left = rect.Left - dx, Top = rect.Top - dy, Right = rect.Right + dx, Bottom = rect.Bottom + dy
        };

        private static SkRRect CreateRoundRect(in SkRect rect, in RoundedRect roundedRect)
        {
            Span<SkPoint> radii = stackalloc SkPoint[4]
            {
                roundedRect.RadiiTopLeft.ToSkPoint(), roundedRect.RadiiTopRight.ToSkPoint(),
                roundedRect.RadiiBottomRight.ToSkPoint(), roundedRect.RadiiBottomLeft.ToSkPoint(),
            };
            var roundRect = default(SkRRect);
            roundRect.SetRectRadii(rect, radii);
            return roundRect;
        }

        private static SkRect AreaCastingShadowInHole(
            SkRect hole_rect,
            float shadow_blur,
            float shadow_spread,
            float offsetX, float offsetY)
        {
            // Adapted from Chromium
            var bounds = InflateRect(hole_rect, shadow_blur, shadow_blur);

            if (shadow_spread < 0)
                bounds = InflateRect(bounds, -shadow_spread, -shadow_spread);

            return new SkRect
            {
                Left = Math.Min(bounds.Left, bounds.Left - offsetX),
                Top = Math.Min(bounds.Top, bounds.Top - offsetY),
                Right = Math.Max(bounds.Right, bounds.Right - offsetX),
                Bottom = Math.Max(bounds.Bottom, bounds.Bottom - offsetY)
            };
        }

        /// <inheritdoc />
        public void DrawRectangle(IExperimentalAcrylicMaterial? material, RoundedRect rect)
        {
            if (rect.Rect.Height <= 0 || rect.Rect.Width <= 0)
                return;
            CheckLease();

            var rc = rect.Rect.ToSkRect();

            if (material != null)
            {
                using (var paint = CreateAcrylicPaint(_fillPaint, material))
                {
                    if (rect.IsRounded)
                    {
                        Canvas.DrawRRect(CreateRoundRect(rc, rect), paint.Paint);
                    }
                    else
                    {
                        Canvas.DrawRect(rc, paint.Paint);
                    }

                }
            }
        }

        /// <inheritdoc />
        public void DrawRectangle(IBrush? brush, IPen? pen, RoundedRect rect, BoxShadows boxShadows = default)
        {
            if (rect.Rect.Height <= 0 || rect.Rect.Width <= 0)
                return;
            CheckLease();
            // Arbitrary chosen values
            // On OSX Skia breaks OpenGL context when asked to draw, e. g. (0, 0, 623, 6666600) rect
            if (rect.Rect.Height > 8192 || rect.Rect.Width > 8192)
                boxShadows = default;

            var rc = rect.Rect.ToSkRect();
            var isRounded = rect.IsRounded;
            var needRoundRect = rect.IsRounded || (boxShadows.HasInsetShadows);
            var skRoundRect = default(SkRRect);
            if (needRoundRect)
            {
                skRoundRect = CreateRoundRect(rc, rect);
            }

            foreach (var boxShadow in boxShadows)
            {
                if (boxShadow != default && !boxShadow.IsInset)
                {
                    using (var shadow = BoxShadowFilter.Create(_boxShadowPaint, boxShadow, _currentOpacity))
                    {
                        var spread = (float)boxShadow.Spread;
                        if (boxShadow.IsInset)
                            spread = -spread;

                        Canvas.Save();
                        if (isRounded)
                        {
                            var shadowRect = skRoundRect;
                            if (spread != 0)
                                shadowRect.Outset(spread, spread);
                            Canvas.ClipRRect(skRoundRect,
                                shadow.ClipOperation, true);

                            var oldTransform = Transform;
                            Transform = oldTransform * Matrix.CreateTranslation(boxShadow.OffsetX, boxShadow.OffsetY);
                            Canvas.DrawRRect(shadowRect, shadow.Paint);
                            Transform = oldTransform;
                        }
                        else
                        {
                            var shadowRect = rc;
                            if (spread != 0)
                                shadowRect = InflateRect(shadowRect, spread, spread);
                            Canvas.ClipRect(rc, shadow.ClipOperation);
                            var oldTransform = Transform;
                            Transform = oldTransform * Matrix.CreateTranslation(boxShadow.OffsetX, boxShadow.OffsetY);
                            Canvas.DrawRect(shadowRect, shadow.Paint);
                            Transform = oldTransform;
                        }

                        RestoreCanvas();
                    }
                }
            }

            if (brush != null)
            {
                using (var fill = CreatePaint(_fillPaint, brush, rect.Rect))
                {
                    if (isRounded)
                    {
                        Canvas.DrawRRect(skRoundRect, fill.Paint);
                    }
                    else
                    {
                        Canvas.DrawRect(rc, fill.Paint);
                    }
                }
            }

            foreach (var boxShadow in boxShadows)
            {
                if (boxShadow != default && boxShadow.IsInset)
                {
                    using (var shadow = BoxShadowFilter.Create(_boxShadowPaint, boxShadow, _currentOpacity))
                    {
                        var spread = (float)boxShadow.Spread;
                        var offsetX = (float)boxShadow.OffsetX;
                        var offsetY = (float)boxShadow.OffsetY;
                        var outerRect = AreaCastingShadowInHole(rc, (float)boxShadow.Blur, spread, offsetX, offsetY);

                        Canvas.Save();
                        var shadowRect = skRoundRect;
                        if (spread != 0)
                            shadowRect.Inset(spread, spread);
                        Canvas.ClipRRect(skRoundRect,
                            shadow.ClipOperation, true);

                        var oldTransform = Transform;
                        Transform = oldTransform * Matrix.CreateTranslation(boxShadow.OffsetX, boxShadow.OffsetY);
                        var outerRRect = SkRRect.MakeRect(outerRect);
                        Canvas.DrawDRRect(outerRRect, shadowRect, shadow.Paint);
                        Transform = oldTransform;
                        RestoreCanvas();
                    }
                }
            }

            if (pen is not null
                && TryCreatePaint(_strokePaint, pen, rect.Rect.Inflate(new Thickness(pen.Thickness / 2))) is { } stroke)
            {
                using (stroke)
                {
                    if (isRounded)
                    {
                        Canvas.DrawRRect(skRoundRect, stroke.Paint);
                    }
                    else
                    {
                        Canvas.DrawRect(rc, stroke.Paint);
                    }
                }
            }
        }

        /// <inheritdoc />
        public void DrawRegion(IBrush? brush, IPen? pen, IPlatformRenderInterfaceRegion region)
        {
            var r = (SkiaRegionImpl)region;
            if(r.IsEmpty)
                return;
            CheckLease();
            
            if (brush != null)
            {
                using (var fill = CreatePaint(_fillPaint, brush, r.Bounds.ToRectUnscaled()))
                {
                    Canvas.DrawRegion(r.Region, fill.Paint);
                }
            }

            if (pen is not null
                && TryCreatePaint(_strokePaint, pen, r.Bounds.ToRectUnscaled().Inflate(new Thickness(pen.Thickness / 2))) is { } stroke)
            {
                using (stroke)
                {
                    Canvas.DrawRegion(r.Region, stroke.Paint);
                }
            }
        }

        /// <inheritdoc />
        public void DrawEllipse(IBrush? brush, IPen? pen, Rect rect)
        {
            if (rect.Height <= 0 || rect.Width <= 0)
                return;
            CheckLease();
            
            var rc = rect.ToSkRect();

            if (brush != null)
            {
                using (var fill = CreatePaint(_fillPaint, brush, rect))
                {
                    Canvas.DrawOval(rc, fill.Paint);
                }
            }

            if (pen is not null
                && TryCreatePaint(_strokePaint, pen, rect.Inflate(new Thickness(pen.Thickness / 2))) is { } stroke)
            {
                using (stroke)
                {
                    Canvas.DrawOval(rc, stroke.Paint);
                }
            }
        }
       
        /// <inheritdoc />
        public void DrawGlyphRun(IBrush? foreground, IGlyphRunImpl glyphRun)
        {
            CheckLease();

            if (foreground is null)
            {
                return;
            }

            using (var paintWrapper = CreatePaint(_fillPaint, foreground, glyphRun.Bounds))
            {
                var glyphRunImpl = (GlyphRunImpl)glyphRun;

                // Determine effective TextOptions for text rendering. Start with current pushed TextOptions.
                var effectiveTextOptions = TextOptions;

                // If subpixel rendering is disabled globally, map subpixel modes to grayscale.
                if (_disableSubpixelTextRendering)
                {
                    var mode = effectiveTextOptions.TextRenderingMode;

                    if (mode == TextRenderingMode.SubpixelAntialias ||
                        (mode == TextRenderingMode.Unspecified && (RenderOptions.EdgeMode == EdgeMode.Antialias || RenderOptions.EdgeMode == EdgeMode.Unspecified)))
                    {
                        effectiveTextOptions = effectiveTextOptions with { TextRenderingMode = TextRenderingMode.Antialias };
                    }
                }

                var renderOptions = RenderOptions;

                // If TextRenderingMode is unspecified in TextOptions, use the one from RenderOptions.
#pragma warning disable CS0618
                if (effectiveTextOptions.TextRenderingMode == TextRenderingMode.Unspecified && renderOptions.TextRenderingMode != TextRenderingMode.Unspecified)
                {
                    effectiveTextOptions = effectiveTextOptions with { TextRenderingMode = renderOptions.TextRenderingMode };
                }
#pragma warning restore CS0618

                var textBlob = glyphRunImpl.GetTextBlob(effectiveTextOptions, RenderOptions);

                Canvas.DrawTextBlob(textBlob, (float)glyphRun.BaselineOrigin.X,
                    (float)glyphRun.BaselineOrigin.Y, paintWrapper.Paint);
            }
        }

        /// <inheritdoc />
        public IDrawingContextLayerImpl CreateLayer(PixelSize size)
        {
            CheckLease();
            return CreateRenderTarget(size, true, false);
        }

        /// <inheritdoc />
        public void PushClip(Rect clip)
        {
            CheckLease();
            Canvas.Save();
            Canvas.ClipRect(clip.ToSkRect());
        }

        public void PushClip(RoundedRect clip)
        {
            CheckLease();
            Canvas.Save();

            // Get the rounded rectangle
            var rc = clip.Rect.ToSkRect();
            var roundRect = CreateRoundRect(rc, clip);

            Canvas.ClipRRect(roundRect, doAntiAlias: true);
        }

        public void PushClip(IPlatformRenderInterfaceRegion region)
        {
            var r = ((SkiaRegionImpl)region).Region;
            CheckLease();
            Canvas.Save();
            Canvas.ClipRegion(r);
        }

        private void RestoreCanvas()
        {
            _currentTransform = null;
            Canvas.Restore();
        }
        
        /// <inheritdoc />
        public void PopClip()
        {
            CheckLease();
            RestoreCanvas();
        }

        public void PushLayer(Rect bounds)
        {
            CheckLease();
            Canvas.SaveLayer(bounds.ToSkRect(), null);
            _intermediateLayerDepth++;
        }

        public void PopLayer()
        {
            CheckLease();
            RestoreCanvas();
            _intermediateLayerDepth--;
        }

        /// <inheritdoc />
        public void PushOpacity(double opacity, Rect? bounds)
        {
            CheckLease();

            _opacityStack.Push(_currentOpacity);

            var useOpacitySaveLayer = _useOpacitySaveLayer || RenderOptions.RequiresFullOpacityHandling == true;

            if (useOpacitySaveLayer)
            {
                opacity = _currentOpacity * opacity; //Take current multiplied opacity

                _currentOpacity = 1; //Opacity is applied via layering

                if (bounds.HasValue)
                {
                    var rect = bounds.Value.ToSkRect();
                    Canvas.SaveLayerAlphaf(rect, (float)opacity);
                }
                else
                {
                    Canvas.SaveLayerAlphaf(null, (float)opacity);
                }

                _intermediateLayerDepth++;
            }
            else
            {
                _currentOpacity *= opacity;
            }
        }

        /// <inheritdoc />
        public void PopOpacity()
        {
            CheckLease();

            var useOpacitySaveLayer = _useOpacitySaveLayer || RenderOptions.RequiresFullOpacityHandling == true;

            if (useOpacitySaveLayer)
            {
                RestoreCanvas();
                _intermediateLayerDepth--;
            }

            _currentOpacity = _opacityStack.Pop();
        }

        /// <inheritdoc />
        public void PushRenderOptions(RenderOptions renderOptions)
        {
            CheckLease();

            _renderOptionsStack.Push(RenderOptions);

            RenderOptions = RenderOptions.MergeWith(renderOptions);
        }

        public void PushTextOptions(TextOptions textOptions)
        {
            CheckLease();

            _textOptionsStack.Push(TextOptions);

            TextOptions = TextOptions.MergeWith(textOptions);
        }

        public void PopRenderOptions()
        {
            RenderOptions = _renderOptionsStack.Pop();
        }

        public void PopTextOptions()
        {
            TextOptions = _textOptionsStack.Pop();
        }

        /// <inheritdoc />
        public virtual void Dispose()
        {
            if(_disposed)
                return;
            CheckLease();
            try
            {
                // Return leased paints.
                SKPaintCache.Shared.ReturnReset(_strokePaint);
                SKPaintCache.Shared.ReturnReset(_fillPaint);
                SKPaintCache.Shared.ReturnReset(_boxShadowPaint);

                if (_grContext != null)
                {
                    Monitor.Exit(_grContext);
                    _grContext = null;
                }

                if (_disposables != null)
                {
                    foreach (var disposable in _disposables)
                        disposable?.Dispose();
                    _disposables = null;
                }
            }
            finally
            {
                _disposed = true;
            }
        }

        /// <inheritdoc />
        public void PushGeometryClip(IGeometryImpl clip)
        {
            CheckLease();
            Canvas.Save();
            Canvas.ClipPath(((GeometryImpl)clip).FillPath!, SkClipOp.Intersect, true);
        }

        /// <inheritdoc />
        public void PopGeometryClip()
        {
            CheckLease();
            RestoreCanvas();
        }

        /// <inheritdoc />
        public void PushOpacityMask(IBrush mask, Rect bounds)
        {
            CheckLease();

            Canvas.SaveLayer(bounds.ToSkRect(), null);
            _intermediateLayerDepth++;

            // Mask paints are a plain color or shader, so DstIn applies the mask straight to the layer.
            // The content of the layer gets the multiply opacity when it is drawn. The mask must not apply it a
            // second time.
            var contentOpacity = _currentOpacity;
            _currentOpacity = 1;
            PaintWrapper maskPaint;
            try
            {
                maskPaint = CreatePaint(SKPaintCache.Shared.Get(), mask, bounds);
            }
            finally
            {
                _currentOpacity = contentOpacity;
            }

            maskPaint.Paint.SetBlendMode(SkBlendMode.DstIn);
            _maskStack.Push((Canvas.TotalMatrix, maskPaint));
        }

        /// <inheritdoc />
        public void PopOpacityMask()
        {
            CheckLease();

            var (transform, paintWrapper) = _maskStack.Pop();
            Canvas.SetMatrix(transform);
            using (paintWrapper)
            {
                Canvas.DrawPaint(paintWrapper.Paint);
            }
            // Return the paint wrapper's paint less the reset since the paint is already reset in the Dispose method above.
            SKPaintCache.Shared.Return(paintWrapper.Paint);

            RestoreCanvas();
            _intermediateLayerDepth--;
        }

        /// <inheritdoc />
        public Matrix Transform
        {
            // There is a Canvas.TotalMatrix (non 4x4 overload), but internally it still uses 4x4 matrix.
            // We want to avoid SkM44 -> SkMatrix -> Matrix conversion by directly going SkM44 -> Matrix.
            get { return _currentTransform ??= Canvas.LocalToDevice.ToAvaloniaMatrix(); }
            set
            {
                CheckLease();
                if (_currentTransform == value)
                    return;

                _currentTransform = value;

                var transform = value;

                if (_postTransform.HasValue)
                {
                    transform *= _postTransform.Value;
                }

                // Canvas.SetMatrix internally uses 4x4 matrix, even with SkMatrix(3x3) overload.
                // We want to avoid Matrix -> SkMatrix -> SkM44 conversion by directly going Matrix -> SkM44.
                Canvas.SetMatrix(transform.ToSkM44());
            }
        }

        public object? GetFeature(Type t)
        {
            if (t == typeof(IPartialPresentationFeature))
                return (_session as INSkiaGpuRenderSessionWithPartialPresentation)?.PartialPresentation;
            if (t == typeof(INSkiaApiLeaseFeature))
                return new SkiaLeaseFeature(this);
            if (t == typeof(ISkiaSharpApiLeaseFeature))
                return new SkiaSharpLeaseFeature(this);
            if (t == typeof(ISkiaTextureLeaseFeature))
                return new TextureLeaseFeature(this);
            return null;
        }

        /// <summary>
        /// The relative transform of a brush conjugated into target space: the
        /// unit square maps onto <paramref name="targetRect"/>, the matrix acts
        /// inside that space, before the absolute brush transform.
        /// </summary>
        private static Matrix? GetRelativeTransform(IBrush brush, Rect targetRect)
        {
            if (brush.RelativeTransform is not { } relativeTransform
                || targetRect.Width <= 0 || targetRect.Height <= 0)
            {
                return null;
            }

            var matrix = relativeTransform.Value;
            if (matrix.IsIdentity)
                return null;

            return Matrix.CreateTranslation(-targetRect.X, -targetRect.Y)
                   * Matrix.CreateScale(1 / targetRect.Width, 1 / targetRect.Height)
                   * matrix
                   * Matrix.CreateScale(targetRect.Width, targetRect.Height)
                   * Matrix.CreateTranslation(targetRect.X, targetRect.Y);
        }

        /// <summary>
        /// Configure paint wrapper for using gradient brush.
        /// </summary>
        /// <param name="paintWrapper">Paint wrapper.</param>
        /// <param name="targetRect">Target rect.</param>
        /// <param name="gradientBrush">Gradient brush.</param>
        private static void ConfigureGradientBrush(ref PaintWrapper paintWrapper, Rect targetRect, IGradientBrush gradientBrush)
        {
            var tileMode = gradientBrush.SpreadMethod.ToSkTileMode();
            var gradientStops = gradientBrush.GradientStops;
            var stopCount = gradientStops.Count;
            Span<SkColor4f> stopColors = stopCount <= MaxStackGradientStops
                ? stackalloc SkColor4f[stopCount]
                : new SkColor4f[stopCount];
            Span<float> stopOffsets = stopCount <= MaxStackGradientStops
                ? stackalloc float[stopCount]
                : new float[stopCount];
            for (var i = 0; i < stopCount; i++)
            {
                var stop = gradientStops[i];
                stopColors[i] = stop.Color.ToSkColor().ToColor4f();
                stopOffsets[i] = (float)stop.Offset;
            }

            var interpolation = default(SkGradient.Interpolation);

            switch (gradientBrush)
            {
                case ILinearGradientBrush linearGradient:
                    {
                        var start = linearGradient.StartPoint.ToPixels(targetRect).ToSkPoint();
                        var end = linearGradient.EndPoint.ToPixels(targetRect).ToSkPoint();

                        var transform = GetRelativeTransform(linearGradient, targetRect);
                        if (linearGradient.Transform is { } absoluteTransform)
                        {
                            var transformOrigin = linearGradient.TransformOrigin.ToPixels(targetRect);
                            var offset = Matrix.CreateTranslation(transformOrigin);
                            var absolute = (-offset) * absoluteTransform.Value * (offset);
                            transform = transform.HasValue ? transform.Value * absolute : absolute;
                        }

                        var localMatrix = transform.HasValue ? transform.Value.ToSkMatrix() : (SkMatrix?)null;

                        // would be nice to cache these shaders possibly?
                        using (var shader = SkShaders.LinearGradient(start, end, stopColors, stopOffsets, tileMode,
                                   null, interpolation, localMatrix))
                        {
                            paintWrapper.Paint.Shader = shader;
                        }

                        break;
                    }
                case IRadialGradientBrush radialGradient:
                    {
                        var centerPoint = radialGradient.Center.ToPixels(targetRect);
                        var center = centerPoint.ToSkPoint();

                        var radiusX = (radialGradient.RadiusX.ToValue(targetRect.Width));
                        var radiusY = (radialGradient.RadiusY.ToValue(targetRect.Height));

                        var originPoint = radialGradient.GradientOrigin.ToPixels(targetRect);

                        Matrix? transform = null;

                        if (radiusX != radiusY)
                            transform =
                                Matrix.CreateTranslation(-centerPoint)
                                * Matrix.CreateScale(1, radiusY / radiusX)
                                * Matrix.CreateTranslation(centerPoint);

                        if (GetRelativeTransform(radialGradient, targetRect) is { } relative)
                            transform = transform.HasValue ? transform * relative : relative;

                        if (radialGradient.Transform != null)
                        {
                            var transformOrigin = radialGradient.TransformOrigin.ToPixels(targetRect);
                            var offset = Matrix.CreateTranslation(transformOrigin);
                            var brushTransform = (-offset) * radialGradient.Transform.Value * (offset);
                            transform = transform.HasValue ? transform * brushTransform : brushTransform;
                        }

                        var localMatrix = transform.HasValue ? transform.Value.ToSkMatrix() : (SkMatrix?)null;

                        if (originPoint.Equals(centerPoint))
                        {
                            // when the origin is the same as the center the Skia RadialGradient acts the same as D2D
                            using (var shader = SkShaders.RadialGradient(in center, (float)radiusX, stopColors,
                                       stopOffsets, tileMode, null, in interpolation, localMatrix))
                            {
                                paintWrapper.Paint.Shader = shader;
                            }
                        }
                        else
                        {
                            // when the origin is different to the center use a two point ConicalGradient to match the behaviour of D2D
                            if (radiusX != radiusY)
                                // Adjust the origin point for radiusX/Y transformation by reversing it
                                originPoint = originPoint.WithY(
                                    (originPoint.Y - centerPoint.Y) * radiusX / radiusY + centerPoint.Y);

                            var origin = originPoint.ToSkPoint();

                            // Skia leaves the area that no gradient circle reaches unpainted, which only
                            // happens when the origin is outside the circle. Everywhere else the gradient
                            // covers the whole area, and a backdrop would show through its transparent parts.
                            var originOffsetX = originPoint.X - centerPoint.X;
                            var originOffsetY = originPoint.Y - centerPoint.Y;
                            var originIsOutside =
                                originOffsetX * originOffsetX + originOffsetY * originOffsetY >= radiusX * radiusX;

                            var endOffset = stopOffsets[stopOffsets.Length - 1];

                            var start = origin;
                            var radiusStart = 0f;
                            var end = center;
                            var radiusEnd = (float)radiusX;
                            var reverse = (centerPoint.X != originPoint.X  || centerPoint.Y != originPoint.Y) && endOffset == 1;

                            if (reverse)
                            {
                                // reverse the order of the stops to match D2D
                                (start, radiusStart, end, radiusEnd) = (end, radiusEnd, start, radiusStart);

                                var count = stopOffsets.Length;

                                stopColors.Reverse();

                                // and then reverse the reference point of the stops
                                for (var i = 0; i < count; i++)
                                {
                                    var offset = radialGradient.GradientStops[i].Offset;

                                    offset = 1 - offset;

                                    if (MathUtilities.IsZero(offset))
                                    {
                                        offset = 0;
                                    }

                                    var reversedIndex = count - 1 - i;

                                    stopOffsets[reversedIndex] = (float)offset;
                                }
                            }

                            using (var gradient = SkShaders.TwoPointConicalGradient(in start, radiusStart, in end,
                                       radiusEnd, stopColors, stopOffsets, tileMode, null, in interpolation, localMatrix))
                            {
                                if (originIsOutside)
                                {
                                    // Fill that unpainted area with the colour the gradient clamps to, like D2D does.
                                    using var clampColor = SkShaders.Color(stopColors[0], null);
                                    using var shader = SkShaders.Blend(SkBlendMode.SrcOver, clampColor, gradient);
                                    paintWrapper.Paint.Shader = shader;
                                }
                                else
                                {
                                    paintWrapper.Paint.Shader = gradient;
                                }
                            }
                        }

                        break;
                    }
                case IConicGradientBrush conicGradient:
                    {
                        var center = conicGradient.Center.ToPixels(targetRect).ToSkPoint();

                        // Skia's default is that angle 0 is from the right hand side of the center point
                        // but we are matching CSS where the vertical point above the center is 0.
                        var angle = (float)(conicGradient.Angle - 90);
                        var rotation = SkMatrix.RotateDeg(angle, center);

                        var transform = GetRelativeTransform(conicGradient, targetRect);
                        if (conicGradient.Transform is { } absoluteTransform)
                        {
                            var transformOrigin = conicGradient.TransformOrigin.ToPixels(targetRect);
                            var offset = Matrix.CreateTranslation(transformOrigin);
                            var absolute = (-offset) * absoluteTransform.Value * (offset);
                            transform = transform.HasValue ? transform.Value * absolute : absolute;
                        }

                        if (transform.HasValue)
                            rotation.PostConcat(transform.Value.ToSkMatrix());

                        using (var shader = SkShaders.SweepGradient(in center, stopColors, stopOffsets,
                                   SkTileMode.Clamp, null, in interpolation, rotation))
                        {
                            paintWrapper.Paint.Shader = shader;
                        }

                        break;
                    }
            }
        }

        /// <summary>
        /// Configure paint wrapper for using tile brush.
        /// </summary>
        /// <param name="paintWrapper">Paint wrapper.</param>
        /// <param name="targetBox">Target bounding box.</param>
        /// <param name="tileBrush">Tile brush to use.</param>
        /// <param name="tileBrushImage">Tile brush image.</param>
        private void ConfigureTileBrush(ref PaintWrapper paintWrapper, Rect targetBox, ITileBrush tileBrush, IDrawableBitmapImpl tileBrushImage)
        {
            var calc = new TileBrushCalculator(tileBrush, tileBrushImage.PixelSize.ToSizeWithDpi(_intermediateSurfaceDpi), targetBox.Size);
            var intermediate = CreateRenderTarget(
                PixelSize.FromSizeWithDpi(calc.IntermediateSize, _intermediateSurfaceDpi), false, true);

            paintWrapper.AddDisposable(intermediate);

            using (var context = intermediate.CreateDrawingContext())
            {
                var sourceRect = new Rect(tileBrushImage.PixelSize.ToSizeWithDpi(96));
                var targetRect = new Rect(tileBrushImage.PixelSize.ToSizeWithDpi(_intermediateSurfaceDpi));

                context.Clear(Colors.Transparent);
                context.PushClip(calc.IntermediateClip);
                context.PushRenderOptions(RenderOptions);
                
                context.Transform = calc.IntermediateTransform;
                
                context.DrawBitmap(
                    tileBrushImage,
                    1,
                    sourceRect,
                    targetRect);

                context.PopRenderOptions();
                context.PopClip();
            }

            var tileTransform =
                tileBrush.TileMode != TileMode.None
                    ? SkMatrix.Translate(-(float)calc.DestinationRect.X, -(float)calc.DestinationRect.Y)
                    : SkMatrix.I();

            SkTileMode tileX =
                tileBrush.TileMode == TileMode.None
                    ? SkTileMode.Decal
                    : tileBrush.TileMode == TileMode.FlipX || tileBrush.TileMode == TileMode.FlipXY
                        ? SkTileMode.Mirror
                        : SkTileMode.Repeat;

            SkTileMode tileY =
                tileBrush.TileMode == TileMode.None
                    ? SkTileMode.Decal
                    : tileBrush.TileMode == TileMode.FlipY || tileBrush.TileMode == TileMode.FlipXY
                        ? SkTileMode.Mirror
                        : SkTileMode.Repeat;


            var image = intermediate.SnapshotImage();
            paintWrapper.AddDisposable(image);

            var paintTransform = SkMatrix.Concat(
                tileTransform,
                SkMatrix.Scale((float)(96.0 / _intermediateSurfaceDpi.X), (float)(96.0 / _intermediateSurfaceDpi.Y)));

            if (tileBrush.DestinationRect.Unit == RelativeUnit.Relative)
                paintTransform.PreConcat(SkMatrix.Translate((float)targetBox.X, (float)targetBox.Y));

            // Both brush transforms act on the tile once it sits in target space, the relative one
            // first.
            if (GetRelativeTransform(tileBrush, targetBox) is { } relativeTransform)
                paintTransform.PostConcat(relativeTransform.ToSkMatrix());

            if (tileBrush.Transform is { })
            {
                var origin = tileBrush.TransformOrigin.ToPixels(targetBox);
                var offset = Matrix.CreateTranslation(origin);
                var transform = (-offset) * tileBrush.Transform.Value * (offset);

                paintTransform.PostConcat(transform.ToSkMatrix());
            }

            using (var shader = image.MakeShader(tileX, tileY, default(SkSamplingOptions), paintTransform))
            {
                paintWrapper.Paint.Shader = shader;
            }
        }

        private void ConfigureSceneBrushContent(ref PaintWrapper paintWrapper, ISceneBrushContent content,
            Rect targetRect)
        {
            if(content.UseScalableRasterization)
                ConfigureSceneBrushContentWithPicture(ref paintWrapper, content, targetRect);
            else
                ConfigureSceneBrushContentWithSurface(ref paintWrapper, content, targetRect);
        }
        
        private void ConfigureSceneBrushContentWithSurface(ref PaintWrapper paintWrapper, ISceneBrushContent content,
            Rect targetRect)
        {
            var rect = content.Rect;
            var intermediateSize = rect.Size;

            if (intermediateSize.Width >= 1 && intermediateSize.Height >= 1)
            {
                using var intermediate = CreateRenderTarget(
                    PixelSize.FromSizeWithDpi(intermediateSize, _intermediateSurfaceDpi), false, true);

                using (var ctx = intermediate.CreateDrawingContext())
                {
                    ctx.PushRenderOptions(RenderOptions);
                    ctx.Clear(Colors.Transparent);
                    content.Render(ctx, rect.TopLeft == default ? null : Matrix.CreateTranslation(-rect.X, -rect.Y));
                    ctx.PopRenderOptions();
                }

                ConfigureTileBrush(ref paintWrapper, targetRect, content.Brush, intermediate);
            }
        }
        
        private void ConfigureSceneBrushContentWithPicture(ref PaintWrapper paintWrapper, ISceneBrushContent content,
            Rect targetRect)
        {
            // To understand what happens here, read
            // https://learn.microsoft.com/en-us/dotnet/api/system.windows.media.tilebrush
            // and the rest of the docs
            
            // Avalonia follows WPF and WPF's brushes completely ignore whatever layout bounds visuals have, 
            // and instead are using content bounds, e. g.
            // ╔════════════════════════════════════╗  <--- target control
            // ║                                    ║       layout bounds
            // ║  ╔═════╗───────────┐ <--- content  ║
            // ║  ║     ║<- content │      bounds   ║
            // ║  ╚═════╝        ╔══╗               ║
            // ║  │  ^ content   ╚══╝               ║
            // ║  │ ╔═════╗content^ │               ║
            // ║  └─╚═════╝─────────┘               ║
            // ║                                    ║
            // ╚════════════════════════════════════╝
            //
            // Source Rect (aka ViewBox) is relative to the content bounds, not to the visual/drawing
            
            var contentRect = content.Rect;
            var sourceRect = content.Brush.SourceRect.ToPixels(contentRect);
            
            // Early escape
            if (contentRect.Size.Width <= 0 || contentRect.Size.Height <= 0
                || sourceRect.Size.Width <= 0 || sourceRect.Size.Height <= 0)
            {
                paintWrapper.Paint.Color = default;
                return;
            }
            
            // We are moving the render area to make the top-left corner of the SourceRect (ViewBox) to be at (0,0)
            // of the tile
            var contentRenderTransform = Matrix.CreateTranslation(-sourceRect.X, -sourceRect.Y);
            
            // DestinationRect (aka Viewport) is specified relative to the target rect
            var destinationRect = content.Brush.DestinationRect.ToPixels(targetRect);
            
            // Tile size matches the destination rect size
            var tileSize = destinationRect.Size;
            
            // Apply transforms to stretch content to match the tile
            if (sourceRect.Size != tileSize)
            {
                // Stretch the content rect to match the tile size
                var scale = content.Brush.Stretch.CalculateScaling(tileSize, sourceRect.Size);

                // And move the resulting rect according to alignment rules
                var alignmentTranslate = TileBrushCalculator.CalculateTranslate(
                    content.Brush.AlignmentX,
                    content.Brush.AlignmentY, sourceRect.Size * scale, tileSize);

                contentRenderTransform = contentRenderTransform * Matrix.CreateScale(scale) *
                                         Matrix.CreateTranslation(alignmentTranslate);
            }
            
            // Pre-rasterize the tile into SkPicture
            using var pictureTarget = new PictureRenderTarget(_gpu, _grContext, _intermediateSurfaceDpi);
            using (var ctx = pictureTarget.CreateDrawingContext(tileSize, false))
            {
                ctx.PushRenderOptions(RenderOptions);
                content.Render(ctx, contentRenderTransform);
                ctx.PopRenderOptions();
            }
            using var tile = pictureTarget.GetPicture();
            
            // If there is no BrushTransform and destinationRect is at (0,0) we don't need any transforms
            Matrix shaderTransform = Matrix.Identity;

            // Apply destinationRect position
            if (destinationRect.Position != default)
                shaderTransform = Matrix.CreateTranslation(destinationRect.X, destinationRect.Y);

            // Apply Brush.RelativeTransform and Brush.Transform to SkShader, in that order
            if (GetRelativeTransform(content, targetRect) is { } relativeTransform)
                shaderTransform *= relativeTransform;

            if (content.Transform != null)
            {
                
                var transformOrigin = content.TransformOrigin.ToPixels(targetRect);
                var offset = Matrix.CreateTranslation(transformOrigin);
                shaderTransform *= (-offset) * content.Transform.Value * (offset);
            }
            
            // Create shader
            var (tileX, tileY) = GetTileModes(content.Brush.TileMode);
            var cullRect = tile.CullRect;
            var tileRect = new SkRect
            {
                Right = cullRect.Right - cullRect.Left, Bottom = cullRect.Bottom - cullRect.Top
            };
            using(var shader = tile.MakeShader(tileX, tileY, SkFilterMode.Nearest, shaderTransform.ToSkMatrix(),
                      tileRect))
            {
                paintWrapper.Paint.Shader = shader;
            }
        }

        (SkTileMode x, SkTileMode y) GetTileModes(TileMode mode)
        {
            return (
                mode == TileMode.None
                    ? SkTileMode.Decal
                    : mode == TileMode.FlipX || mode == TileMode.FlipXY
                        ? SkTileMode.Mirror
                        : SkTileMode.Repeat,


                mode == TileMode.None
                    ? SkTileMode.Decal
                    : mode == TileMode.FlipY || mode == TileMode.FlipXY
                        ? SkTileMode.Mirror
                        : SkTileMode.Repeat);
        }

        private static SkColorFilter? CreateAlphaColorFilter(double opacity)
        {
            if (opacity > 1)
                opacity = 1;
            var c = new byte[256];
            var a = new byte[256];
            for (var i = 0; i < 256; i++)
            {
                c[i] = (byte)i;
                a[i] = (byte)(i * opacity);
            }

            return SkColorFilters.TableARGB(a, c, c, c);
        }

        private static byte Blend(byte leftColor, byte leftAlpha, byte rightColor, byte rightAlpha)
        {
            var ca = leftColor / 255d;
            var aa = leftAlpha / 255d;
            var cb = rightColor / 255d;
            var ab = rightAlpha / 255d;
            var r = (ca * aa + cb * ab * (1 - aa)) / (aa + ab * (1 - aa));
            return (byte)(r * 255);
        }

        private static SkShader? CreateAcrylicNoiseShader(double noiseOpacity)
        {
            using var stream = typeof(DrawingContextImpl).Assembly.GetManifestResourceStream("Avalonia.Skia.Assets.NoiseAsset_256X256_PNG.png")
                ?? throw new InvalidOperationException("Acrylic noise asset not found");
            using var data = SkDataHelper.FromStream(stream);
            using var codec = SkCodec.MakeFromData(data)
                ?? throw new InvalidOperationException("Unable to decode the acrylic noise asset");

            var info = codec.Info;
            if (info.AlphaType == SkAlphaType.Unpremul)
                info = info.WithAlphaType(SkAlphaType.Premul);
            info = info.WithColorSpace(null);

            using var bitmap = new SkBitmap();
            if (!bitmap.TryAllocPixels(info))
                throw new InvalidOperationException("Unable to allocate the acrylic noise bitmap");
            var result = codec.GetPixels(info, bitmap.Pixels, bitmap.RowBytes);
            if (result is not (SkCodec.Result.Success or SkCodec.Result.IncompleteInput))
                throw new InvalidOperationException("Unable to decode the acrylic noise asset: " + result);

            using var bitmapShader = bitmap.MakeShader(SkTileMode.Repeat, SkTileMode.Repeat, default(SkSamplingOptions));
            using var alphaFilter = CreateAlphaColorFilter(noiseOpacity);
            return bitmapShader?.MakeWithColorFilter(alphaFilter);
        }

        internal PaintWrapper CreateAcrylicPaint (SkPaint paint, IExperimentalAcrylicMaterial material)
        {
            var paintWrapper = new PaintWrapper(paint);

            paint.AntiAlias = true;

            var tintOpacity =
                material.BackgroundSource == AcrylicBackgroundSource.Digger ?
                material.TintOpacity : 1;

            const double noiseOpcity = 0.0225;

            var tint = material.TintColor.ToSkColor();

            s_acrylicNoiseShader ??= CreateAcrylicNoiseShader(noiseOpcity);

            using (var backdrop = SkShaders.Color(material.MaterialColor.ToSkColor()))
            using (var tintShader = SkShaders.Color(tint))
            using (var effectiveTint = SkShaders.Blend(SkBlendMode.SrcOver, backdrop, tintShader))
            using (var compose = SkShaders.Blend(SkBlendMode.SrcOver, effectiveTint, s_acrylicNoiseShader))
            {
                paint.Shader = compose;

                if (material.BackgroundSource == AcrylicBackgroundSource.Digger)
                {
                    paint.SetBlendMode(SkBlendMode.Src);
                }

                return paintWrapper;
            }
        }

        /// <summary>
        /// Creates paint wrapper for given brush.
        /// </summary>
        /// <param name="paint">The paint to wrap.</param>
        /// <param name="brush">Source brush.</param>
        /// <param name="targetRect">Target rect.</param>
        /// <returns>Paint wrapper for given brush.</returns>
        internal PaintWrapper CreatePaint(SkPaint paint, IBrush brush, Rect targetRect)
        {
            var paintWrapper = new PaintWrapper(paint);

            paint.AntiAlias = RenderOptions.EdgeMode != EdgeMode.Aliased;

            double opacity = brush.Opacity * (_useOpacitySaveLayer ? 1 :_currentOpacity);

            if (brush is ISolidColorBrush solid)
            {
                var color = solid.Color;
                paint.Color = SkColor.FromArgb((byte) (color.A * opacity), color.R, color.G, color.B);

                return paintWrapper;
            }

            paint.Color = SkColor.FromArgb((byte) (255 * opacity), 255, 255, 255);

            if (brush is IGradientBrush gradient)
            {
                ConfigureGradientBrush(ref paintWrapper, targetRect, gradient);

                return paintWrapper;
            }

            var tileBrush = brush as ITileBrush;
            var tileBrushImage = default(IDrawableBitmapImpl);

            if (brush is ISceneBrush sceneBrush)
            {
                using (var content = sceneBrush.CreateContent())
                {
                    if (content != null)
                    {
                        ConfigureSceneBrushContent(ref paintWrapper, content, targetRect);
                        return paintWrapper;
                    }
                    else
                        paint.Color = default;
                }
            }
            else if (brush is ISceneBrushContent sceneBrushContent)
            {
                ConfigureSceneBrushContent(ref paintWrapper, sceneBrushContent, targetRect);
                return paintWrapper;
            }
            else
            {
                tileBrushImage = (tileBrush as IImageBrush)?.Source?.GetBitmap() as IDrawableBitmapImpl;
            }

            if (tileBrush != null && tileBrushImage != null)
            {
                ConfigureTileBrush(ref paintWrapper, targetRect, tileBrush, tileBrushImage);
            }
            else
            {
                paint.Color = SkColor.FromArgb(0, 255, 255, 255);
            }

            return paintWrapper;
        }

        /// <summary>
        /// Creates paint wrapper for given pen.
        /// </summary>
        /// <param name="paint">The paint to wrap.</param>
        /// <param name="pen">Source pen.</param>
        /// <param name="targetRect">Target rect.</param>
        /// <returns></returns>
        private PaintWrapper? TryCreatePaint(SkPaint paint, IPen pen, Rect targetRect)
        {
            // In Skia 0 thickness means - use hairline rendering
            // and for us it means - there is nothing rendered.
            if (pen.Brush is not { } brush || pen.Thickness == 0d)
            {
                return null;
            }

            var rv = CreatePaint(paint, brush, targetRect);

            paint.SetStroke(true);
            paint.StrokeWidth = (float) pen.Thickness;

            // Need to modify dashes due to Skia modifying their lengths
            // https://docs.microsoft.com/en-us/xamarin/xamarin-forms/user-interface/graphics/skiasharp/paths/dots
            // TODO: Still something is off, dashes are now present, but don't look the same as D2D ones.

            paint.StrokeCap = pen.LineCap.ToSkStrokeCap();
            paint.StrokeJoin = pen.LineJoin.ToSkStrokeJoin();

            paint.StrokeMiter = (float) pen.MiterLimit;

            if (DrawingContextHelper.TryCreateSkDashEffect(pen, out var dashEffect))
            {
                paint.PathEffect = dashEffect;
                rv.AddDisposable(dashEffect);
            }

            return rv;
        }

        /// <summary>
        /// Create new render target compatible with this drawing context.
        /// </summary>
        /// <param name="pixelSize">The size of the render target.</param>
        /// <param name="isLayer">Whether the render target is being created for a layer.</param>
        /// <param name="useScaledDrawing">Auto-scales to DPI</param>
        /// <param name="format">Pixel format.</param>
        /// <returns></returns>
        private SurfaceRenderTarget CreateRenderTarget(PixelSize pixelSize, bool isLayer, bool useScaledDrawing, PixelFormat? format = null)
        {
            var createInfo = new SurfaceRenderTarget.CreateInfo
            {
                Width = pixelSize.Width,
                Height = pixelSize.Height,
                Dpi = _intermediateSurfaceDpi,
                Format = format,
                DisableTextLcdRendering = isLayer ? _disableSubpixelTextRendering : true,
                GrContext = _grContext,
                Gpu = _gpu,
                Session = _session,
                DisableManualFbo = !isLayer,
                UseScaledDrawing = useScaledDrawing
            };

            return new SurfaceRenderTarget(createInfo);
        }        

        /// <summary>
        /// Skia cached paint state.
        /// </summary>
        private readonly struct PaintState : IDisposable
        {
            private readonly SkColor _color;
            private readonly SkShader _shader;
            private readonly SkPaint _paint;

            public PaintState(SkPaint paint, SkColor color, SkShader shader)
            {
                _paint = paint;
                _color = color;
                _shader = shader;
            }

            /// <inheritdoc />
            public void Dispose()
            {
                _paint.Color = _color;
                _paint.Shader = _shader;
            }
        }

        /// <summary>
        /// Skia paint wrapper.
        /// </summary>
        internal struct PaintWrapper : IDisposable
        {
            //We are saving memory allocations there
            public readonly SkPaint Paint;

            private IDisposable? _disposable1;
            private IDisposable? _disposable2;
            private IDisposable? _disposable3;

            public PaintWrapper(SkPaint paint)
            {
                Paint = paint;

                _disposable1 = null;
                _disposable2 = null;
                _disposable3 = null;
            }

            /// <summary>
            /// Add new disposable to a wrapper.
            /// </summary>
            /// <param name="disposable">Disposable to add.</param>
            public void AddDisposable(IDisposable disposable)
            {
                if (_disposable1 == null)
                {
                    _disposable1 = disposable;
                }
                else if (_disposable2 == null)
                {
                    _disposable2 = disposable;
                }
                else if (_disposable3 == null)
                {
                    _disposable3 = disposable;
                }
                else
                {
                    Debug.Assert(false);

                    // ReSharper disable once HeuristicUnreachableCode
                    throw new InvalidOperationException(
                        "PaintWrapper disposable object limit reached. You need to add extra struct fields to support more disposables.");
                }
            }
            
            /// <inheritdoc />
            public void Dispose()
            {
                Paint?.Reset();
                _disposable1?.Dispose();
                _disposable2?.Dispose();
                _disposable3?.Dispose();
            }
        }
    }
}
