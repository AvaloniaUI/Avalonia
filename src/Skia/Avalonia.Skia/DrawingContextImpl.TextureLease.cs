using System;
using Avalonia.Platform;
using Avalonia.NSkia;

namespace Avalonia.Skia;

partial class DrawingContextImpl
{
    private sealed class TextureLeaseFeature(DrawingContextImpl context) : ISkiaTextureLeaseFeature
    {
        public ISkiaTextureLease Lease() => Lease(true);

        public ISkiaTextureLease LeaseMemory() => Lease(false);

        private TextureLease Lease(bool useGpu)
        {
            context.CheckLease();
            return new TextureLease(context, useGpu);
        }
    }

    private sealed class TextureLease : ISkiaTextureLease
    {
        private readonly DrawingContextImpl _context;
        private readonly SkIRect _bounds;
        private readonly SkiaTextureInterop.Drawing? _gpuDrawing;
        private readonly SkSurface? _surface;
        private readonly SkiaTexture _texture;
        private bool _present;
        private bool _isDisposed;

        public TextureLease(DrawingContextImpl context, bool useGpu)
        {
            _context = context;
            _bounds = context.Canvas.GetDeviceClipBounds();

            var size = new PixelSize(Math.Max(1, _bounds.Right - _bounds.Left),
                Math.Max(1, _bounds.Bottom - _bounds.Top));

            // A recording canvas has no surface; it plays back after the shared texture is drawn to again.
            if (useGpu && context._grContext is { } grContext && context.Surface != null &&
                context._gpu?.TextureInterop is { } interop)
            {
                _gpuDrawing = interop.BeginDrawing(grContext, size);
            }

            if (_gpuDrawing != null)
            {
                _texture = _gpuDrawing.Texture;
            }
            else
            {
                _surface = SkSurfaces.Raster(new SkImageInfo(size.Width, size.Height, SkColorType.RGBA_8888,
                               SkAlphaType.Premul))
                           ?? throw new InvalidOperationException("Unable to create a surface");

                if (!_surface.PeekPixels(out var pixmap))
                    throw new InvalidOperationException("Unable to access the pixels of a surface");

                _texture = new SkiaMemoryTexture(size, pixmap.Address, (int)pixmap.RowBytes);
            }

            Transform = context.Canvas.TotalMatrix.ToAvaloniaMatrix() *
                        Matrix.CreateTranslation(-_bounds.Left, -_bounds.Top);
            context._leased = true;
        }

        private T CheckDisposed<T>(T value)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            return value;
        }

        public SkiaTexture Texture => CheckDisposed(_texture);

        public Matrix Transform { get; }

        public double CurrentOpacity => _context._currentOpacity;

        public IPlatformGraphicsContext? PlatformGraphicsContext => _context._gpu?.PlatformGraphicsContext;

        public T GetOrCreateDeviceState<T>(Func<IPlatformGraphicsContext, T> create)
            where T : class, ISkiaDeviceState
        {
            CheckDisposed(this);

            if (_context._gpu is not { TextureInterop: { } interop, PlatformGraphicsContext: { } platformContext })
                throw new InvalidOperationException("The drawing context has no GPU device");

            return interop.GetOrCreateState(platformContext, create);
        }

        public void Present() => CheckDisposed(this)._present = true;

        public void Dispose()
        {
            if (_isDisposed)
                return;

            _isDisposed = true;

            try
            {
                _gpuDrawing?.End();

                if (_present && _bounds.Right > _bounds.Left && _bounds.Bottom > _bounds.Top)
                {
                    using var image = _gpuDrawing != null ? _gpuDrawing.ToImage() : _surface!.MakeImageSnapshot();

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
                _surface?.Dispose();
                _context._leased = false;
            }
        }
    }
}
