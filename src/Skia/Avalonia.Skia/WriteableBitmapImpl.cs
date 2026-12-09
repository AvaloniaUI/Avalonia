using System;
using System.IO;
using System.Threading;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Internal;
using Avalonia.Skia.Helpers;
using Avalonia.NSkia;

namespace Avalonia.Skia
{
    /// <summary>
    /// Skia based writeable bitmap.
    /// </summary>
    internal class WriteableBitmapImpl : IWriteableBitmapImpl, IDrawableBitmapImpl
    {
        private static readonly Action<object, IntPtr> s_releaseDelegate = ReleaseProc;
        private SkBitmap _bitmap;
        private SkImage? _image;
        private bool _imageValid;
        private readonly object _lock = new();
        
        /// <summary>
        /// Create a WriteableBitmap from given stream.
        /// </summary>
        /// <param name="stream">Stream containing encoded data.</param>
        public WriteableBitmapImpl(Stream stream)
        {
            using (var skData = SkDataHelper.FromStream(stream))
            {
                _bitmap = NSkiaExtensions.DecodeBitmap(skData)
                    ?? throw new ArgumentException("Unable to load bitmap from provided data");

                PixelSize = new PixelSize(_bitmap.Width, _bitmap.Height);
                Dpi = SkiaPlatform.DefaultDpi;
            }
        }

        public WriteableBitmapImpl(Stream stream, int decodeSize, bool horizontal, BitmapInterpolationMode interpolationMode)
        {
            using (var skData = SkDataHelper.FromStream(stream))
            using (var codec = SkCodec.MakeFromData(skData))
            {
                if (codec == null)
                    throw new ArgumentException("Unable to load bitmap from provided data");

                var info = codec.Info;

                // get the scale that is nearest to what we want (eg: jpg returned 512)
                var supportedScale = codec.GetScaledDimensions(horizontal ? ((float)decodeSize / info.Width) : ((float)decodeSize / info.Height));

                // decode the bitmap at the nearest size
                var nearest = new SkImageInfo(supportedScale.Width, supportedScale.Height, SkImageInfo.N32ColorType, SkAlphaType.Premul);
                var bmp = NSkiaExtensions.DecodeBitmap(codec, nearest)
                    ?? throw new ArgumentException("Unable to load bitmap from provided data");

                // now scale that to the size that we want
                var realScale = horizontal ? ((double)info.Height / info.Width) : ((double)info.Width / info.Height);

                SkImageInfo desired;


                if (horizontal)
                {
                    desired = new SkImageInfo(decodeSize, (int)(realScale * decodeSize), SkImageInfo.N32ColorType, SkAlphaType.Premul);
                }
                else
                {
                    desired = new SkImageInfo((int)(realScale * decodeSize), decodeSize, SkImageInfo.N32ColorType, SkAlphaType.Premul);
                }

                if (bmp.Width != desired.Width || bmp.Height != desired.Height)
                {
                    var isUpscaling = desired.Width > bmp.Width || desired.Height > bmp.Height;
                    var scaledBmp = NSkiaExtensions.ScaleBitmap(bmp, desired, interpolationMode.ToSkSamplingOptions(isUpscaling));
                    bmp.Dispose();
                    bmp = scaledBmp ?? throw new ArgumentException("Unable to load bitmap from provided data");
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

            SkColorType colorType = format.ToNSkiaColorType();
            SkAlphaType alphaType = alphaFormat.ToNSkiaAlphaType();

            _bitmap = new SkBitmap();

            var nfo = new SkImageInfo(size.Width, size.Height, colorType, alphaType);
            var blob = new UnmanagedBlob((int)nfo.MinRowBytes * nfo.Height);

            _bitmap.InstallPixels(nfo, blob.Address, nfo.MinRowBytes, (object)blob, s_releaseDelegate);

            _bitmap.EraseColor(default(SkColor));
        }

        public Vector Dpi { get; }

        /// <inheritdoc />
        public PixelSize PixelSize { get; }

        public int Version { get; private set; } = 1;

        /// <inheritdoc />
        public void Draw(DrawingContextImpl context, SkRect sourceRect, SkRect destRect, SkSamplingOptions samplingOptions, SkPaint paint)
        {
            lock (_lock)
            {
                if (_image == null || !_imageValid)
                {
                    _image?.Dispose();
                    _image = null;
                    // NOTE: this does a snapshot of the bitmap. If SkCanvas is not GPU-backed we might want to avoid
                    // that by force-sharing the pixel data with SkBitmap, but that would require manual pixel
                    // buffer management
                    _image = GetSnapshot();
                    _imageValid = true;
                }
                context.Canvas.DrawImageRect(_image, sourceRect, destRect, samplingOptions, paint, SkCanvas.SrcRectConstraint.Fast);
            }
        }

        /// <inheritdoc />
        public virtual void Dispose()
        {
            lock (_lock)
            {
                _image?.Dispose();
                _image = null;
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
        public unsafe SkImage GetSnapshot()
        {
            lock (_lock)
                return SkImages.RasterFromPixmap(new SkPixmap(_bitmap.Info, _bitmap.Pixels, _bitmap.RowBytes), null, 0)
                    ?? throw new InvalidOperationException("Unable to create an image from the bitmap pixels");
        }

        /// <summary>
        /// Release given unmanaged blob.
        /// </summary>
        /// <param name="ctx">Blob.</param>
        /// <param name="address">Blob address.</param>
        private static void ReleaseProc(object ctx, IntPtr address)
        {
            ((UnmanagedBlob)ctx).Dispose();
        }

        /// <summary>
        /// Framebuffer for bitmap.
        /// </summary>
        private class BitmapFramebuffer : ILockedFramebuffer
        {
            private WriteableBitmapImpl _parent;
            private SkBitmap _bitmap;

            /// <summary>
            /// Create framebuffer from given bitmap.
            /// </summary>
            /// <param name="parent">Parent bitmap impl.</param>
            /// <param name="bitmap">Bitmap.</param>
            public BitmapFramebuffer(WriteableBitmapImpl parent, SkBitmap bitmap)
            {
                _parent = parent;
                _bitmap = bitmap;
                Monitor.Enter(parent._lock);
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
            public IntPtr Address => _bitmap.Pixels;

            /// <inheritdoc />
            public PixelSize Size => new PixelSize(_bitmap.Width, _bitmap.Height);

            /// <inheritdoc />
            public int RowBytes => (int)_bitmap.RowBytes;

            /// <inheritdoc />
            public Vector Dpi => _parent.Dpi;
            /// <inheritdoc />
            public PixelFormat Format => _bitmap.ColorType.ToPixelFormat();

            public AlphaFormat AlphaFormat => _bitmap.AlphaType.ToAlphaFormat();
        }
    }
}
