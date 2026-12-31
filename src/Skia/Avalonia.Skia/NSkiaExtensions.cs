using System;
using System.Diagnostics.CodeAnalysis;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.NSkia;

namespace Avalonia.Skia
{
    internal static class NSkiaExtensions
    {
        private static readonly SkSamplingOptions s_nearest =
            new() { Filter = SkFilterMode.Nearest, Mipmap = SkMipmapMode.None };
        private static readonly SkSamplingOptions s_linear =
            new() { Filter = SkFilterMode.Linear, Mipmap = SkMipmapMode.None };
        private static readonly SkSamplingOptions s_linearMipmap =
            new() { Filter = SkFilterMode.Linear, Mipmap = SkMipmapMode.Linear };
        private static readonly SkSamplingOptions s_mitchell =
            new() { UseCubic = true, Cubic = new SkCubicResampler { B = 1 / 3f, C = 1 / 3f } };

        public static SkSamplingOptions ToSkSamplingOptions(this BitmapInterpolationMode interpolationMode)
            => ToSkSamplingOptions(interpolationMode, true);

        internal static SkSamplingOptions ToSkSamplingOptions(this BitmapInterpolationMode interpolationMode, bool isUpscaling)
        {
            return interpolationMode switch
            {
                BitmapInterpolationMode.None => s_nearest,
                BitmapInterpolationMode.Unspecified or BitmapInterpolationMode.LowQuality => s_linear,
                BitmapInterpolationMode.MediumQuality => s_linearMipmap,
                BitmapInterpolationMode.HighQuality => isUpscaling ? s_mitchell : s_linearMipmap,
                _ => throw new ArgumentOutOfRangeException(nameof(interpolationMode), interpolationMode, null)
            };
        }

        public static SkBlendMode ToSkBlendMode(this BitmapBlendingMode blendingMode)
        {
            return blendingMode switch
            {
                BitmapBlendingMode.Unspecified => SkBlendMode.SrcOver,
                BitmapBlendingMode.SourceOver => SkBlendMode.SrcOver,
                BitmapBlendingMode.Source => SkBlendMode.Src,
                BitmapBlendingMode.SourceIn => SkBlendMode.SrcIn,
                BitmapBlendingMode.SourceOut => SkBlendMode.SrcOut,
                BitmapBlendingMode.SourceAtop => SkBlendMode.SrcATop,
                BitmapBlendingMode.Destination => SkBlendMode.Dst,
                BitmapBlendingMode.DestinationIn => SkBlendMode.DstIn,
                BitmapBlendingMode.DestinationOut => SkBlendMode.DstOut,
                BitmapBlendingMode.DestinationOver => SkBlendMode.DstOver,
                BitmapBlendingMode.DestinationAtop => SkBlendMode.DstATop,
                BitmapBlendingMode.Xor => SkBlendMode.Xor,
                BitmapBlendingMode.Plus => SkBlendMode.Plus,
                BitmapBlendingMode.Screen => SkBlendMode.Screen,
                BitmapBlendingMode.Overlay => SkBlendMode.Overlay,
                BitmapBlendingMode.Darken => SkBlendMode.Darken,
                BitmapBlendingMode.Lighten => SkBlendMode.Lighten,
                BitmapBlendingMode.ColorDodge => SkBlendMode.ColorDodge,
                BitmapBlendingMode.ColorBurn => SkBlendMode.ColorBurn,
                BitmapBlendingMode.HardLight => SkBlendMode.HardLight,
                BitmapBlendingMode.SoftLight => SkBlendMode.SoftLight,
                BitmapBlendingMode.Difference => SkBlendMode.Difference,
                BitmapBlendingMode.Exclusion => SkBlendMode.Exclusion,
                BitmapBlendingMode.Multiply => SkBlendMode.Multiply,
                BitmapBlendingMode.Hue => SkBlendMode.Hue,
                BitmapBlendingMode.Saturation => SkBlendMode.Saturation,
                BitmapBlendingMode.Color => SkBlendMode.Color,
                BitmapBlendingMode.Luminosity => SkBlendMode.Luminosity,
                _ => throw new ArgumentOutOfRangeException(nameof(blendingMode), blendingMode, null)
            };
        }

        public static SkPoint ToSkPoint(this Point p)
        {
            return new SkPoint { X = (float)p.X, Y = (float)p.Y };
        }

        public static SkPoint ToSkPoint(this Vector p)
        {
            return new SkPoint { X = (float)p.X, Y = (float)p.Y };
        }

        public static SkRect ToSkRect(this Rect r)
        {
            return new SkRect { Left = (float)r.X, Top = (float)r.Y, Right = (float)r.Right, Bottom = (float)r.Bottom };
        }

        internal static SkRect ToSkRect(this LtrbRect r)
        {
            return new SkRect { Left = (float)r.Left, Top = (float)r.Top, Right = (float)r.Right, Bottom = (float)r.Bottom };
        }

        public static SkIRect ToSkIRect(this PixelRect r)
        {
            return new SkIRect { Left = r.X, Top = r.Y, Right = r.Right, Bottom = r.Bottom };
        }

        internal static SkIRect ToSkIRect(this LtrbPixelRect r)
        {
            return new SkIRect { Left = r.Left, Top = r.Top, Right = r.Right, Bottom = r.Bottom };
        }

        public static SkRRect ToSkRRect(this RoundedRect r)
        {
            var rc = r.Rect.ToSkRect();
            ReadOnlySpan<SkPoint> radii = stackalloc SkPoint[4]
            {
                r.RadiiTopLeft.ToSkPoint(), r.RadiiTopRight.ToSkPoint(),
                r.RadiiBottomRight.ToSkPoint(), r.RadiiBottomLeft.ToSkPoint(),
            };

            return SkRRect.MakeRectRadii(rc, radii);
        }

        public static Rect ToAvaloniaRect(this SkRect r)
        {
            return new Rect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
        }

        public static PixelRect ToAvaloniaPixelRect(this SkIRect r)
        {
            return new PixelRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
        }

        internal static LtrbPixelRect ToAvaloniaLtrbPixelRect(this SkIRect r)
        {
            return new LtrbPixelRect(r.Left, r.Top, r.Right, r.Bottom);
        }

        public static SkMatrix ToSkMatrix(this Matrix m)
        {
            return SkMatrix.MakeAll(
                (float)m.M11, (float)m.M21, (float)m.M31,
                (float)m.M12, (float)m.M22, (float)m.M32,
                (float)m.M13, (float)m.M23, (float)m.M33);
        }

        public static SkM44 ToSkM44(this Matrix m)
        {
            // Column-major: column 0 holds M11, M12, 0, M13.
            ReadOnlySpan<float> columns = stackalloc float[16]
            {
                (float)m.M11, (float)m.M12, 0, (float)m.M13,
                (float)m.M21, (float)m.M22, 0, (float)m.M23,
                0, 0, 1, 0,
                (float)m.M31, (float)m.M32, 0, (float)m.M33
            };

            return SkM44.ColMajor(columns);
        }

        internal static Matrix ToAvaloniaMatrix(this SkMatrix m)
        {
            Span<float> v = stackalloc float[9];
            m.Get9(v);
            return new(
                v[SkMatrix.MScaleX], v[SkMatrix.MSkewY], v[SkMatrix.MPersp0],
                v[SkMatrix.MSkewX], v[SkMatrix.MScaleY], v[SkMatrix.MPersp1],
                v[SkMatrix.MTransX], v[SkMatrix.MTransY], v[SkMatrix.MPersp2]);
        }

        internal static Matrix ToAvaloniaMatrix(this SkM44 m)
        {
            Span<float> c = stackalloc float[16];
            m.GetColMajor(ref c[0]);
            return new(
                c[0], c[1], c[3],
                c[4], c[5], c[7],
                c[12], c[13], c[15]);
        }

        public static SkColor ToSkColor(this Color c)
        {
            return SkColor.FromArgb(c.A, c.R, c.G, c.B);
        }

        public static SkColorType ToNSkiaColorType(this PixelFormat fmt)
        {
            if (fmt == PixelFormat.Rgb565)
                return SkColorType.RGB_565;
            if (fmt == PixelFormat.Bgra8888)
                return SkColorType.BGRA_8888;
            if (fmt == PixelFormat.Rgba8888)
                return SkColorType.RGBA_8888;
            if (fmt == PixelFormat.Rgb32)
                return SkColorType.RGB_888x;
            throw new ArgumentException("Unknown pixel format: " + fmt);
        }

        public static PixelFormat? ToAvalonia(this SkColorType colorType)
        {
            if (colorType == SkColorType.RGB_565)
                return PixelFormats.Rgb565;
            if (colorType == SkColorType.BGRA_8888)
                return PixelFormats.Bgra8888;
            if (colorType == SkColorType.RGBA_8888)
                return PixelFormats.Rgba8888;
            if (colorType == SkColorType.RGB_888x)
                return PixelFormats.Rgb32;
            return null;
        }

        public static PixelFormat ToPixelFormat(this SkColorType fmt)
        {
            if (fmt == SkColorType.RGB_565)
                return PixelFormat.Rgb565;
            if (fmt == SkColorType.BGRA_8888)
                return PixelFormat.Bgra8888;
            if (fmt == SkColorType.RGBA_8888)
                return PixelFormat.Rgba8888;
            throw new ArgumentException("Unknown pixel format: " + fmt);
        }

        public static SkAlphaType ToNSkiaAlphaType(this AlphaFormat fmt)
        {
            return fmt switch
            {
                AlphaFormat.Premul => SkAlphaType.Premul,
                AlphaFormat.Unpremul => SkAlphaType.Unpremul,
                AlphaFormat.Opaque => SkAlphaType.Opaque,
                _ => throw new ArgumentException($"Unknown alpha format: {fmt}")
            };
        }

        public static AlphaFormat ToAlphaFormat(this SkAlphaType fmt)
        {
            return fmt switch
            {
                SkAlphaType.Premul => AlphaFormat.Premul,
                SkAlphaType.Unpremul => AlphaFormat.Unpremul,
                SkAlphaType.Opaque => AlphaFormat.Opaque,
                _ => throw new ArgumentException($"Unknown alpha format: {fmt}")
            };
        }

        public static SkTileMode ToSkTileMode(this GradientSpreadMethod m)
        {
            switch (m)
            {
                default:
                case GradientSpreadMethod.Pad:
                    return SkTileMode.Clamp;
                case GradientSpreadMethod.Reflect:
                    return SkTileMode.Mirror;
                case GradientSpreadMethod.Repeat:
                    return SkTileMode.Repeat;
            }
        }

        public static SkTextUtils.Align ToSkTextAlign(this TextAlignment a)
        {
            switch (a)
            {
                default:
                case TextAlignment.Left:
                    return SkTextUtils.Align.Left;
                case TextAlignment.Center:
                    return SkTextUtils.Align.Center;
                case TextAlignment.Right:
                    return SkTextUtils.Align.Right;
            }
        }

        public static SkPaint.Cap ToSkStrokeCap(this PenLineCap cap)
        {
            return cap switch
            {
                PenLineCap.Round => SkPaint.Cap.Round,
                PenLineCap.Square => SkPaint.Cap.Square,
                _ => SkPaint.Cap.Butt
            };
        }

        public static SkPaint.Join ToSkStrokeJoin(this PenLineJoin join)
        {
            return join switch
            {
                PenLineJoin.Bevel => SkPaint.Join.Bevel,
                PenLineJoin.Round => SkPaint.Join.Round,
                _ => SkPaint.Join.Miter
            };
        }

        public static TextAlignment ToAvalonia(this SkTextUtils.Align a)
        {
            switch (a)
            {
                default:
                case SkTextUtils.Align.Left:
                    return TextAlignment.Left;
                case SkTextUtils.Align.Center:
                    return TextAlignment.Center;
                case SkTextUtils.Align.Right:
                    return TextAlignment.Right;
            }
        }

        public static FontStyle ToAvalonia(this SkFontStyle.Slant slant)
        {
            return slant switch
            {
                SkFontStyle.Slant.Upright => FontStyle.Normal,
                SkFontStyle.Slant.Italic => FontStyle.Italic,
                SkFontStyle.Slant.Oblique => FontStyle.Oblique,
                _ => throw new ArgumentOutOfRangeException(nameof(slant), slant, null)
            };
        }

        public static SkFontStyle.Slant ToSkSlant(this FontStyle style)
        {
            return style switch
            {
                FontStyle.Normal => SkFontStyle.Slant.Upright,
                FontStyle.Italic => SkFontStyle.Slant.Italic,
                FontStyle.Oblique => SkFontStyle.Slant.Oblique,
                _ => throw new ArgumentOutOfRangeException(nameof(style), style, null)
            };
        }

        [return: NotNullIfNotNull(nameof(src))]
        public static SkPath? Clone(this SkPath? src)
        {
            return src?.Clone();
        }

        /// <summary>
        /// Decodes encoded image data into a premultiplied bitmap without a color space.
        /// </summary>
        internal static SkBitmap? DecodeBitmap(SkData data)
        {
            using var codec = SkCodec.MakeFromData(data);
            if (codec == null)
                return null;

            var info = codec.Info;
            if (info.AlphaType == SkAlphaType.Unpremul)
                info = info.WithAlphaType(SkAlphaType.Premul);

            return DecodeBitmap(codec, info.WithColorSpace(null));
        }

        /// <summary>
        /// Decodes the image of a codec into a new bitmap of the given info.
        /// </summary>
        internal static SkBitmap? DecodeBitmap(SkCodec codec, SkImageInfo info)
        {
            var bitmap = new SkBitmap();
            if (!bitmap.TryAllocPixels(info))
            {
                bitmap.Dispose();
                return null;
            }

            var result = codec.GetPixels(info, bitmap.Pixels, info.MinRowBytes);
            if (result is not (SkCodec.Result.Success or SkCodec.Result.IncompleteInput))
            {
                bitmap.Dispose();
                return null;
            }

            return bitmap;
        }

        /// <summary>
        /// Scales a bitmap into a new bitmap of the given info.
        /// </summary>
        internal static SkBitmap? ScaleBitmap(SkBitmap source, SkImageInfo info, SkSamplingOptions sampling)
        {
            if (info.IsEmpty)
                return null;

            var destination = new SkBitmap();
            if (destination.TryAllocPixels(info)
                && source.PeekPixels(out var sourcePixels)
                && destination.PeekPixels(out var destinationPixels)
                && sourcePixels.ScalePixels(destinationPixels, sampling))
            {
                return destination;
            }

            destination.Dispose();
            return null;
        }
    }
}
