using System;
using Avalonia.Platform;
using Avalonia.NSkia;
using SkiaSharp;

namespace Avalonia.Skia;

partial class DrawingContextImpl
{
    private sealed class SkiaSharpLeaseFeature : ISkiaSharpApiLeaseFeature
    {
        private readonly DrawingContextImpl _context;

        public SkiaSharpLeaseFeature(DrawingContextImpl context)
        {
            _context = context;
        }

        public ISkiaSharpApiLease Lease()
        {
            _context.CheckLease();

            try
            {
                return new SkiaSharpApiLease(_context);
            }
            catch (Exception e) when (e is DllNotFoundException or TypeInitializationException
                                          or EntryPointNotFoundException)
            {
                throw new InvalidOperationException(
                    "The SkiaSharp lease needs SkiaSharp's native library. " +
                    "Reference the SkiaSharp.NativeAssets package of the platform.", e);
            }
        }
    }

    /// <summary>
    /// A SkiaSharp surface over the clip bounds of the drawing context. When the lease is disposed, the surface
    /// is drawn into the drawing context.
    /// </summary>
    private sealed class SkiaSharpApiLease : ISkiaSharpApiLease
    {
        private readonly DrawingContextImpl _context;
        private readonly SkIRect _bounds;
        private readonly SkiaSharpGpuInterop.Drawing? _gpuDrawing;
        private readonly SKSurface _surface;
        private bool _platformLeased;
        private bool _isDisposed;

        public SkiaSharpApiLease(DrawingContextImpl context)
        {
            _context = context;
            _bounds = context.Canvas.GetDeviceClipBounds();

            var size = new PixelSize(Math.Max(1, _bounds.Right - _bounds.Left),
                Math.Max(1, _bounds.Bottom - _bounds.Top));

            // A recording canvas has no surface; it plays back after the shared texture is drawn to again.
            if (context._grContext is { } grContext && context.Surface != null &&
                context._gpu?.SkiaSharpInterop is { } interop)
            {
                _gpuDrawing = interop.BeginDrawing(grContext, size);
            }

            _surface = _gpuDrawing?.Surface
                       ?? SKSurface.Create(new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888,
                           SKAlphaType.Premul))
                       ?? throw new InvalidOperationException("Unable to create a SkiaSharp surface");

            var canvas = _surface.Canvas;
            canvas.Clear(SKColors.Transparent);
            canvas.SetMatrix(ToSkiaSharpMatrix(context.Canvas.TotalMatrix, _bounds.Left, _bounds.Top));

            context._leased = true;
        }

        private T CheckLease<T>(T value)
        {
            if (_platformLeased)
                throw new InvalidOperationException("The underlying graphics API is currently leased");
            return value;
        }

        public SKCanvas SkCanvas => CheckLease(_surface.Canvas);

        public GRContext? GrContext => _gpuDrawing?.Context;

        public SKSurface? SkSurface => CheckLease(_surface);

        public double CurrentOpacity => CheckLease(_context._currentOpacity);

        public ISkiaSharpPlatformGraphicsApiLease? TryLeasePlatformGraphicsApi()
        {
            CheckLease(this);

            if (_context._gpu?.PlatformGraphicsContext is { } platformContext)
                return new PlatformApiLease(this, platformContext);

            return null;
        }

        public void Dispose()
        {
            if (_isDisposed)
                return;

            _isDisposed = true;

            try
            {
                if (_bounds.Right > _bounds.Left && _bounds.Bottom > _bounds.Top)
                {
                    using var image = _gpuDrawing != null ? _gpuDrawing.End() : CopyPixels();

                    if (image != null)
                    {
                        var canvas = _context.Canvas;
                        canvas.Save();
                        canvas.ResetMatrix();
                        canvas.DrawImage(image, _bounds.Left, _bounds.Top);
                        canvas.Restore();
                    }
                }
            }
            finally
            {
                if (_gpuDrawing != null)
                    _gpuDrawing.Dispose();
                else
                    _surface.Dispose();

                _context._leased = false;
            }
        }

        private SkImage? CopyPixels()
        {
            using var pixmap = _surface.PeekPixels();

            if (pixmap == null)
                return null;

            var info = new SkImageInfo(pixmap.Width, pixmap.Height, SkColorType.RGBA_8888, SkAlphaType.Premul);

            return SkImages.RasterFromPixmapCopy(new SkPixmap(info, pixmap.GetPixels(), (nuint)pixmap.RowBytes));
        }

        private static SKMatrix ToSkiaSharpMatrix(SkMatrix m, int offsetX, int offsetY) =>
            new(m[0] - offsetX * m[6], m[1] - offsetX * m[7], m[2] - offsetX * m[8],
                m[3] - offsetY * m[6], m[4] - offsetY * m[7], m[5] - offsetY * m[8],
                m[6], m[7], m[8]);

        private sealed class PlatformApiLease : ISkiaSharpPlatformGraphicsApiLease
        {
            private readonly SkiaSharpApiLease _parent;

            public PlatformApiLease(SkiaSharpApiLease parent, IPlatformGraphicsContext context)
            {
                _parent = parent;
                _parent._surface.Flush(true);
                _parent._context._grContext?.FlushAndSubmit();
                Context = context;
                _parent._platformLeased = true;
            }

            public IPlatformGraphicsContext Context { get; }

            public void Dispose()
            {
                _parent._platformLeased = false;
                _parent.GrContext?.ResetContext();
                _parent._context._grContext?.ResetContext();
            }
        }
    }
}
