using System;
using System.IO;
using System.Threading;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Internal;
using Avalonia.Skia.Helpers;
using SkiaSharp;

namespace Avalonia.Skia
{
    /// <summary>
    /// Skia based writeable bitmap.
    /// </summary>
    internal class WriteableBitmapImpl : IWriteableBitmapImpl, IDrawableBitmapImpl
    {
        private static readonly SKBitmapReleaseDelegate s_releaseDelegate = ReleaseProc;
        private SKBitmap _bitmap;
        private SKImage? _image;
        private SKBitmap? _tileSource;
        private WeakReference<GRContext>? _lastFullDrawContext;
        private bool _imageValid;
        private readonly object _lock = new();
        
        /// <summary>
        /// Create a WriteableBitmap from given stream.
        /// </summary>
        /// <param name="stream">Stream containing encoded data.</param>
        public WriteableBitmapImpl(Stream stream)
        {
            using (var skiaStream = new SKManagedStream(stream))
            using (var skData = SKData.Create(skiaStream))
            {
                _bitmap = SKBitmap.Decode(skData);

                if (_bitmap == null)
                {
                    throw new ArgumentException("Unable to load bitmap from provided data");
                }

                PixelSize = new PixelSize(_bitmap.Width, _bitmap.Height);
                Dpi = SkiaPlatform.DefaultDpi;
            }
        }

        public WriteableBitmapImpl(Stream stream, int decodeSize, bool horizontal, BitmapInterpolationMode interpolationMode)
        {
            using (var skStream = new SKManagedStream(stream))
            using (var skData = SKData.Create(skStream))
            using (var codec = SKCodec.Create(skData))
            {
                var info = codec.Info;

                // get the scale that is nearest to what we want (eg: jpg returned 512)
                var supportedScale = codec.GetScaledDimensions(horizontal ? ((float)decodeSize / info.Width) : ((float)decodeSize / info.Height));

                // decode the bitmap at the nearest size
                var nearest = new SKImageInfo(supportedScale.Width, supportedScale.Height);
                var bmp = SKBitmap.Decode(codec, nearest);

                // now scale that to the size that we want
                var realScale = horizontal ? ((double)info.Height / info.Width) : ((double)info.Width / info.Height);

                SKImageInfo desired;


                if (horizontal)
                {
                    desired = new SKImageInfo(decodeSize, (int)(realScale * decodeSize));
                }
                else
                {
                    desired = new SKImageInfo((int)(realScale * decodeSize), decodeSize);
                }

                if (bmp.Width != desired.Width || bmp.Height != desired.Height)
                {
                    var isUpscaling = desired.Width > bmp.Width || desired.Height > bmp.Height;
                    var scaledBmp = bmp.Resize(desired, interpolationMode.ToSKSamplingOptions(isUpscaling));
                    bmp.Dispose();
                    bmp = scaledBmp;
                }

                _bitmap = bmp;

                PixelSize = new PixelSize(bmp.Width, bmp.Height);
                Dpi = SkiaPlatform.DefaultDpi;
            }
        }
        
        /// <summary>
        /// Create new writeable bitmap.
        /// </summary>
        /// <param name="size">The size of the bitmap in device pixels.</param>
        /// <param name="dpi">The DPI of the bitmap.</param>
        /// <param name="format">The pixel format.</param>
        /// <param name="alphaFormat">The alpha format.</param>
        public WriteableBitmapImpl(PixelSize size, Vector dpi, PixelFormat format, AlphaFormat alphaFormat)
        {
            PixelSize = size;
            Dpi = dpi;

            SKColorType colorType = format.ToSkColorType();
            SKAlphaType alphaType = alphaFormat.ToSkAlphaType();

            _bitmap = new SKBitmap();

            var nfo = new SKImageInfo(size.Width, size.Height, colorType, alphaType);
            var blob = new UnmanagedBlob(nfo.BytesSize);

            _bitmap.InstallPixels(nfo, blob.Address, nfo.RowBytes, s_releaseDelegate, blob);

            _bitmap.Erase(SKColor.Empty);
        }

        public Vector Dpi { get; }

        /// <inheritdoc />
        public PixelSize PixelSize { get; }

        public int Version { get; private set; } = 1;

        /// <inheritdoc />
        public void Draw(DrawingContextImpl context, SKRect sourceRect, SKRect destRect, SKSamplingOptions samplingOptions, SKPaint paint)
        {
            // A caller holding a writable framebuffer can draw and then keep writing.
            // Don't reuse or populate either image cache until the write is complete.
            if (Monitor.IsEntered(_lock))
            {
                using var snapshot = GetSnapshot();
                context.Canvas.DrawImage(snapshot, sourceRect, destRect, samplingOptions, paint);
                return;
            }

            lock (_lock)
            {
                if (!_imageValid)
                {
                    _image?.Dispose();
                    _image = null;
                }

                // A raster snapshot alone doesn't mean this GPU has seen the current pixels.
                var gpu = context.Surface != null ? context.GrContext : null;
                var fullSource = sourceRect == SKRect.Create(PixelSize.Width, PixelSize.Height);
                if (gpu != null && fullSource && samplingOptions.Mipmap == SKMipmapMode.None &&
                    !samplingOptions.UseCubic && (_lastFullDrawContext == null ||
                    !_lastFullDrawContext.TryGetTarget(out var previous) || previous != gpu ||
                    _bitmap.ByteCount > gpu.GetResourceCacheLimit()) &&
                    TryDrawClipped(context.Canvas, destRect, samplingOptions, paint))
                    return;

                _image ??= GetSnapshot();
                _imageValid = true;
                context.Canvas.DrawImage(_image, sourceRect, destRect, samplingOptions, paint);
                if (gpu != null && fullSource)
                {
                    if (_lastFullDrawContext == null)
                        _lastFullDrawContext = new WeakReference<GRContext>(gpu);
                    else
                        _lastFullDrawContext.SetTarget(gpu);
                }
            }
        }

        private bool TryDrawClipped(SKCanvas canvas, SKRect destination, SKSamplingOptions sampling, SKPaint paint)
        {
            // Only use a raster subset when the device and source pixel coordinates coincide.
            var clip = canvas.DeviceClipBounds;
            if (clip.IsEmpty || clip.Width >= PixelSize.Width / 4 || clip.Height >= PixelSize.Height / 4)
                return false;

            var m = canvas.TotalMatrix;
            if (m.SkewX != 0 || m.SkewY != 0 || m.ScaleX <= 0 || m.ScaleY <= 0 ||
                m.Persp0 != 0 || m.Persp1 != 0 || m.Persp2 != 1 ||
                m.MapRect(destination) != SKRect.Create(PixelSize.Width, PixelSize.Height))
                return false;

            // Keep the linear filter's neighbours. The view shares the locked bitmap's pixels and stride.
            clip.Inflate(1, 1);
            clip.Intersect(SKRectI.Create(PixelSize.Width, PixelSize.Height));
            var dst = new SKRect(destination.Left + clip.Left / m.ScaleX, destination.Top + clip.Top / m.ScaleY,
                destination.Left + clip.Right / m.ScaleX, destination.Top + clip.Bottom / m.ScaleY);
            // Large translations can round away individual pixels even if the full bounds match.
            if (m.MapRect(dst) != (SKRect)clip)
                return false;

            // Ganesh keys cached tiles by pixel ref generation and subset bounds. Keep a
            // read-only view until the next write; FromBitmap would copy a mutable subset.
            if (_tileSource == null)
            {
                var source = new SKBitmap();
                if (!source.InstallPixels(_bitmap.Info, _bitmap.GetPixels(), _bitmap.RowBytes))
                {
                    source.Dispose();
                    return false;
                }
                source.SetImmutable();
                _tileSource = source;
            }

            using var subset = new SKBitmap();
            if (!_tileSource.ExtractSubset(subset, clip))
                return false;
            using var image = SKImage.FromBitmap(subset);
            if (image == null)
                return false;

            canvas.DrawImage(image, dst, sampling, paint);
            return true;
        }

        /// <inheritdoc />
        public virtual void Dispose()
        {
            lock (_lock)
            {
                _image?.Dispose();
                _image = null;
                _tileSource?.Dispose();
                _tileSource = null;
                _bitmap.Dispose();
                _bitmap = null!;
            }
        }

        public void Save(Stream stream, BitmapEncoderOptions options)
        {
            using var image = GetSnapshot();

            ImageSavingHelper.SaveImage(image, stream, options);
        }
        
        public PixelFormat? Format => _bitmap.ColorType.ToAvalonia();

        public AlphaFormat? AlphaFormat => _bitmap.AlphaType.ToAlphaFormat();

        /// <inheritdoc />
        public ILockedFramebuffer Lock() => new BitmapFramebuffer(this, _bitmap);

        /// <summary>
        /// Get snapshot as image.
        /// </summary>
        /// <returns>Image snapshot.</returns>
        public SKImage GetSnapshot()
        {
            lock (_lock)
                return SKImage.FromPixels(_bitmap.Info, _bitmap.GetPixels(), _bitmap.RowBytes);
        }

        /// <summary>
        /// Release given unmanaged blob.
        /// </summary>
        /// <param name="address">Blob address.</param>
        /// <param name="ctx">Blob.</param>
        private static void ReleaseProc(IntPtr address, object ctx)
        {
            ((UnmanagedBlob)ctx).Dispose();
        }

        /// <summary>
        /// Framebuffer for bitmap.
        /// </summary>
        private class BitmapFramebuffer : ILockedFramebuffer
        {
            private WriteableBitmapImpl _parent;
            private SKBitmap _bitmap;

            /// <summary>
            /// Create framebuffer from given bitmap.
            /// </summary>
            /// <param name="parent">Parent bitmap impl.</param>
            /// <param name="bitmap">Bitmap.</param>
            public BitmapFramebuffer(WriteableBitmapImpl parent, SKBitmap bitmap)
            {
                _parent = parent;
                _bitmap = bitmap;
                Monitor.Enter(parent._lock);
                parent._tileSource?.Dispose();
                parent._tileSource = null;
                parent._lastFullDrawContext?.SetTarget(null!);
            }

            /// <inheritdoc />
            public void Dispose()
            {
                _bitmap.NotifyPixelsChanged();
                _parent.Version++;
                _parent._imageValid = false;
                Monitor.Exit(_parent._lock);
                _bitmap = null!;
                _parent = null!;
            }
            
            /// <inheritdoc />
            public IntPtr Address => _bitmap.GetPixels();

            /// <inheritdoc />
            public PixelSize Size => new PixelSize(_bitmap.Width, _bitmap.Height);

            /// <inheritdoc />
            public int RowBytes => _bitmap.RowBytes;

            /// <inheritdoc />
            public Vector Dpi => _parent.Dpi;
            /// <inheritdoc />
            public PixelFormat Format => _bitmap.ColorType.ToPixelFormat();

            public AlphaFormat AlphaFormat => _bitmap.AlphaType.ToAlphaFormat();
        }
    }
}
