using System;
using System.Buffers;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Platform;
using Avalonia.NSkia;

namespace Avalonia.Skia
{
    internal class GlyphRunImpl : IGlyphRunImpl
    {
        private readonly SkiaTypeface _glyphTypefaceImpl;
        private readonly ushort[] _glyphIndices;
        private readonly SkPoint[] _glyphPositions;

        // A two level cache optimized for single-entry read. Uses TextOptions as a key.
        private readonly TwoLevelCache<TextOptions, SkTextBlob> _textBlobCache =
            new TwoLevelCache<TextOptions, SkTextBlob>(secondarySize: 3, evictionAction: b => b?.Dispose());

        public GlyphRunImpl(GlyphTypeface glyphTypeface, double fontRenderingEmSize,
            IReadOnlyList<GlyphInfo> glyphInfos, Point baselineOrigin)
        {
            if (glyphTypeface == null)
            {
                throw new ArgumentNullException(nameof(glyphTypeface));
            }

            if (glyphInfos == null)
            {
                throw new ArgumentNullException(nameof(glyphInfos));
            }

            _glyphTypefaceImpl = (SkiaTypeface)glyphTypeface.PlatformTypeface;
            FontRenderingEmSize = fontRenderingEmSize;

            var count = glyphInfos.Count;
            _glyphIndices = new ushort[count];
            _glyphPositions = new SkPoint[count];

            // GetBounds needs _glyphIndices populated before the per-glyph
            // bounds can be fetched, so this walk has to come first. It does no
            // other work — positions and runBounds are built together in the
            // fused walk below, using a single currentX accumulator.
            //
            // ShapedBuffer maintains a contiguous ushort span over the run's
            // glyph IDs; copy it once instead of walking per glyph. Falls back
            // to per-glyph when the caller constructed a GlyphRun directly from
            // raw GlyphInfo records (custom rendering, glyph palettes).
            if (glyphInfos is Media.TextFormatting.ShapedBuffer shapedBuffer)
            {
                shapedBuffer.GlyphIndices.CopyTo(_glyphIndices);
            }
            else
            {
                for (int i = 0; i < count; i++)
                {
                    _glyphIndices[i] = glyphInfos[i].GlyphIndex;
                }
            }

            // Ideally the requested edging should be passed to the glyph run.
            // Currently the edging is computed dynamically inside the drawing context, so we can't know it in advance.
            // But the bounds depends on the edging: for now, always use SubpixelAntialias so we have consistent values.
            // The resulting bounds may be shifted by 1px on some fonts:
            // "F" text with Inter size 14 has a 0px left bound with SubpixelAntialias but 1px with Antialias.
            var defaultTextOptions = default(TextOptions) with
            {
                TextRenderingMode = TextRenderingMode.SubpixelAntialias,
                TextHintingMode = TextHintingMode.Strong,
                BaselinePixelAlignment = BaselinePixelAlignment.Unaligned
            };

            using var font = CreateFont(defaultTextOptions);

            var glyphBounds = ArrayPool<SkRect>.Shared.Rent(count);

            try
            {
                font.GetBounds(_glyphIndices, glyphBounds.AsSpan(0, count), null);

                // build _glyphPositions and union runBounds in a
                // single pass. Replaces the previous two separate walks (each
                // maintaining its own currentX) each glyphInfo is read once,
                // and one accumulator covers both outputs.
                var currentX = 0.0;
                var runBounds = new Rect();

                for (int i = 0; i < count; i++)
                {
                    var glyphInfo = glyphInfos[i];
                    var offset = glyphInfo.GlyphOffset;
                    var gBounds = glyphBounds[i];

                    _glyphPositions[i] = new SkPoint { X = (float)(currentX + offset.X), Y = (float)offset.Y };

                    runBounds = runBounds.Union(new Rect(currentX + gBounds.Left, gBounds.Top,
                        gBounds.Right - gBounds.Left, gBounds.Bottom - gBounds.Top));

                    currentX += glyphInfo.GlyphAdvance;
                }

                BaselineOrigin = baselineOrigin;
                Bounds = runBounds.Translate(new Vector(baselineOrigin.X, baselineOrigin.Y));
            }
            finally
            {
                ArrayPool<SkRect>.Shared.Return(glyphBounds);
            }
        }

        internal SkiaTypeface Typeface => _glyphTypefaceImpl;

        internal ReadOnlySpan<ushort> GlyphIndices => _glyphIndices;

        internal ReadOnlySpan<SkPoint> GlyphPositions => _glyphPositions;

        public double FontRenderingEmSize { get; }

        public Point BaselineOrigin { get; }

        public Rect Bounds { get; }

        public SkTextBlob GetTextBlob(TextOptions textOptions, RenderOptions renderOptions)
        {
            if (textOptions.TextRenderingMode == TextRenderingMode.Unspecified)
            {
                textOptions = textOptions with
                {
                    TextRenderingMode = renderOptions.EdgeMode == EdgeMode.Aliased ? TextRenderingMode.Alias : TextRenderingMode.SubpixelAntialias
                };
            }

            // A static local function, so that a cache hit allocates neither a closure nor a delegate.
            return _textBlobCache.GetOrAdd(textOptions, Create, this);

            static SkTextBlob Create(TextOptions textOptions, GlyphRunImpl self) => self.CreateTextBlob(textOptions);
        }

        private SkTextBlob CreateTextBlob(TextOptions textOptions)
        {
            using var font = CreateFont(textOptions);

            return SkTextBlob.MakeFromPosGlyphs(_glyphIndices, _glyphPositions, font)!;
        }

        private SkFont CreateFont(TextOptions textOptions)
        {
            // Determine edging from TextRenderingMode
            var edging = textOptions.TextRenderingMode switch
            {
                TextRenderingMode.Alias => SkFont.Edging.Alias,
                TextRenderingMode.Antialias => SkFont.Edging.AntiAlias,
                TextRenderingMode.SubpixelAntialias => SkFont.Edging.SubpixelAntiAlias,
                _ => SkFont.Edging.SubpixelAntiAlias
            };

            // Determine hinting
            var hinting = textOptions.TextHintingMode switch
            {
                TextHintingMode.None => SkFontHinting.None,
                TextHintingMode.Light => SkFontHinting.Slight,
                TextHintingMode.Strong => SkFontHinting.Full,
                _ => SkFontHinting.Full,
            };

            // Force auto-hinting for "Slight" mode (prefer autohinter over bytecode hints), otherwise default.
            var forceAutoHinting = textOptions.TextHintingMode == TextHintingMode.Light;

            // Subpixel rendering enabled when edging is not alias.
            var subpixel = edging != SkFont.Edging.Alias;

            // Baseline snap defaults to true unless explicitly disabled.
            var baselineSnap = textOptions.BaselinePixelAlignment != BaselinePixelAlignment.Unaligned;

            var font = _glyphTypefaceImpl.CreateSKFont((float)FontRenderingEmSize);

            font.ForceAutoHinting = forceAutoHinting;
            font.Hinting = hinting;
            font.Subpixel = subpixel;
            font.SetEdging(edging);
            font.BaselineSnap = baselineSnap;

            return font;
        }

        public void Dispose()
        {
            _textBlobCache.ClearAndDispose();
        }

        public IReadOnlyList<float> GetIntersections(float lowerLimit, float upperLimit)
        {
            var textBlob = GetTextBlob(default, default);

            ReadOnlySpan<float> bounds = stackalloc float[] { lowerLimit, upperLimit };

            // A null destination only counts the intercepts.
            var count = textBlob.GetIntercepts(bounds, ref Unsafe.NullRef<float>());

            if (count == 0)
            {
                return Array.Empty<float>();
            }

            var intercepts = new float[count];

            textBlob.GetIntercepts(bounds, ref intercepts[0]);

            return intercepts;
        }
    }
}
