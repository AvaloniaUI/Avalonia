using System;
using System.IO;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Skia.Helpers;
using Avalonia.NSkia;

namespace Avalonia.Skia
{
    /// <summary>
    /// Immutable Skia bitmap.
    /// </summary>
    internal class ImmutableBitmap : IDrawableBitmapImpl, IReadableBitmapImpl
    {
        private readonly SkImage _image;
        private readonly SkBitmap? _bitmap;
        private readonly Action? _customImageDispose = null;

        /// <summary>
        /// Create immutable bitmap from given stream.
        /// </summary>
        /// <param name="stream">Stream containing encoded data.</param>
        public ImmutableBitmap(Stream stream)
        {
            using (var data = SkDataHelper.FromStream(stream))
                _bitmap = NSkiaExtensions.DecodeBitmap(data);
            
            if (_bitmap == null)
                throw new ArgumentException("Unable to load bitmap from provided data");

            _bitmap.SetImmutable();
            _image = SkImages.RasterFromBitmap(_bitmap)
                ?? throw new ArgumentException("Unable to load bitmap from provided data");

            PixelSize = new PixelSize(_image.Width, _image.Height);

            // TODO: Skia doesn't have an API for DPI.
            Dpi = new Vector(96, 96);
        }

        public ImmutableBitmap(SkImage image, Action? customImageDispose = null)
        {
            _image = image;
            _customImageDispose = customImageDispose;
            PixelSize = new PixelSize(image.Width, image.Height);
            Dpi = new Vector(96, 96);
        }

        public ImmutableBitmap(ImmutableBitmap src, PixelSize destinationSize, BitmapInterpolationMode interpolationMode)
        {
            var isUpscaling = destinationSize.Width > src.PixelSize.Width || destinationSize.Height > src.PixelSize.Height;
            SkImageInfo info = new SkImageInfo(destinationSize.Width, destinationSize.Height, SkColorType.BGRA_8888, SkAlphaType.Premul);
            _bitmap = new SkBitmap();
            if (!_bitmap.TryAllocPixels(info))
            {
                _bitmap.Dispose();
                throw new Exception("Unable to allocate pixels for the bitmap.");
            }
            _bitmap.PeekPixels(out var pixmap);
            src._image.ScalePixels(pixmap, interpolationMode.ToSkSamplingOptions(isUpscaling));
            _bitmap.SetImmutable();
            _image = SkImages.RasterFromBitmap(_bitmap)
                ?? throw new ArgumentException("Unable to create bitmap from provided data");

            PixelSize = new PixelSize(_image.Width, _image.Height);

            // TODO: Skia doesn't have an API for DPI.
            Dpi = new Vector(96, 96);
        }

        public ImmutableBitmap(Stream stream, int decodeSize, bool horizontal, BitmapInterpolationMode interpolationMode)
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
                _bitmap = NSkiaExtensions.DecodeBitmap(codec, nearest);

                if (_bitmap == null)
                    throw new ArgumentException("Unable to load bitmap from provided data");
                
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

                if (_bitmap.Width != desired.Width || _bitmap.Height != desired.Height)
                {
                    var isUpscaling = desired.Width > _bitmap.Width || desired.Height > _bitmap.Height;
                    var scaledBmp = NSkiaExtensions.ScaleBitmap(_bitmap, desired, interpolationMode.ToSkSamplingOptions(isUpscaling));
                    _bitmap.Dispose();
                    _bitmap = scaledBmp ?? throw new ArgumentException("Unable to load bitmap from provided data");
                }

                _bitmap.SetImmutable();

                _image = SkImages.RasterFromBitmap(_bitmap)
                    ?? throw new ArgumentException("Unable to load bitmap from provided data");

                PixelSize = new PixelSize(_image.Width, _image.Height);

                // TODO: Skia doesn't have an API for DPI.
                Dpi = new Vector(96, 96);
            }
        }

        /// <summary>
        /// Create immutable bitmap from given pixel data copy.
        /// </summary>
        /// <param name="size">Size of the bitmap.</param>
        /// <param name="dpi">DPI of the bitmap.</param>
        /// <param name="stride">Stride of data pixels.</param>
        /// <param name="format">Format of data pixels.</param>
        /// <param name="alphaFormat">Alpha format of data pixels.</param>
        /// <param name="data">Data pixels.</param>
        public ImmutableBitmap(PixelSize size, Vector dpi, int stride, PixelFormat format, AlphaFormat alphaFormat, IntPtr data)
        {
            var info = new SkImageInfo(size.Width, size.Height, format.ToNSkiaColorType(), alphaFormat.ToNSkiaAlphaType());

            _bitmap = new SkBitmap();
            if (!_bitmap.TryAllocPixels(info))
            {
                _bitmap.Dispose();
                throw new ArgumentException("Unable to create bitmap from provided data");
            }

            // Our CopyPixels is 6-15x  faster than SkBitmap copies, which internally spin up an
            // SkCanvas and draw the source bitmap by assigning it as a shader on an SkPaint
            var rowBytes = (int)_bitmap.RowBytes;
            Bitmap.CopyPixelsCore(new PixelRect(size), data, stride, format, _bitmap.Pixels,
                rowBytes * size.Height, rowBytes);

            _bitmap.SetImmutable();
            var image = SkImages.RasterFromBitmap(_bitmap);

            if (image == null)
            {
                _bitmap.Dispose();
                throw new ArgumentException("Unable to create bitmap from provided data");
            }

            _image = image;

            PixelSize = size;
            Dpi = dpi;
        }

        internal SkImage Image => _image;

        public Vector Dpi { get; }
        public PixelSize PixelSize { get; }

        public int Version { get; } = 1;

        /// <inheritdoc />
        public void Dispose()
        {
            if (_customImageDispose != null)
                _customImageDispose();
            else
                _image.Dispose();
            _bitmap?.Dispose();
        }

        public void Save(Stream stream, BitmapEncoderOptions options)
        {
            ImageSavingHelper.SaveImage(_image, stream, options);
        }

        /// <inheritdoc />
        public void Draw(DrawingContextImpl context, SkRect sourceRect, SkRect destRect, SkSamplingOptions samplingOptions, SkPaint paint)
        {
            context.Canvas.DrawImageRect(_image, sourceRect, destRect, samplingOptions, paint, SkCanvas.SrcRectConstraint.Fast);
        }

        public PixelFormat? Format => _bitmap?.ColorType.ToAvalonia();

        public AlphaFormat? AlphaFormat => _bitmap?.AlphaType.ToAlphaFormat();

        public ILockedFramebuffer Lock()
        {
            if (_bitmap is null)
                throw new NotSupportedException("A bitmap is needed for locking");

            if (_bitmap.ColorType.ToAvalonia() is not { } format)
                throw new NotSupportedException($"Unsupported format {_bitmap.ColorType}");

            var alphaFormat = _bitmap.AlphaType.ToAlphaFormat();

            return new LockedFramebuffer(_bitmap.Pixels, PixelSize, (int)_bitmap.RowBytes, Dpi, format, alphaFormat, null);
        }
    }
}
