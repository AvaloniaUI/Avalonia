using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Media.TextFormatting.Unicode;
using Avalonia.Platform;
using HarfBuzzSharp;
using Buffer = HarfBuzzSharp.Buffer;
using GlyphInfo = HarfBuzzSharp.GlyphInfo;

namespace Avalonia.Harfbuzz
{
    public class HarfBuzzTextShaper : ITextShaperImpl
    {
        // A font holds at most 65535 glyphs, so this index is never valid and renders nothing.
        private const ushort InvisibleGlyph = 0xFFFF;

        [ThreadStatic]
        private static Buffer? s_buffer;

        private static readonly ConcurrentDictionary<int, Language> s_cachedLanguage = new();

        public ShapedBuffer ShapeText(ReadOnlyMemory<char> text, TextShaperOptions options)
        {
            var textSpan = text.Span;

            if (text.Length == 0)
                return new ShapedBuffer(text, 0, options.GlyphTypeface, options.FontRenderingEmSize, options.BidiLevel);

            var glyphTypeface = options.GlyphTypeface;

            if (glyphTypeface.TextShaperTypeface is not HarfBuzzTypeface harfBuzzTypeface)
            {
                throw new NotSupportedException("The provided GlyphTypeface is not supported by this text shaper.");
            }

            var fontRenderingEmSize = options.FontRenderingEmSize;
            var bidiLevel = options.BidiLevel;
            var culture = options.Culture;

            var buffer = s_buffer ??= new Buffer();

            buffer.Reset();

            // HarfBuzz needs the surrounding characters to correctly shape the text
            var containingText = GetContainingMemory(text, out var start, out var length).Span;
            buffer.AddUtf16(containingText, start, length);

            MergeBreakPair(buffer);

            buffer.GuessSegmentProperties();

            buffer.Direction = (bidiLevel & 1) == 0 ? Direction.LeftToRight : Direction.RightToLeft;

            var usedCulture = culture ?? CultureInfo.CurrentCulture;

            buffer.Language = s_cachedLanguage.GetOrAdd(
                usedCulture.LCID,
                static (_, culture) => new Language(culture),
                usedCulture);

            var font = harfBuzzTypeface.HBFont;

            font.Shape(buffer, GetFeatures(options));

            // HarfBuzz produces glyphs in visual order for RTL by default: the first glyph
            // in the buffer is the leftmost visual glyph (highest cluster value). LTR output
            // already has clusters in ascending (logical = visual) order. We preserve that
            // order in the ShapedBuffer so downstream rendering/hit-testing can operate on
            // visual-order glyphs without an extra bidi reversal step.

            font.GetScale(out var scaleX, out _);

            var textScale = fontRenderingEmSize / scaleX;

            var bufferLength = buffer.Length;

            var shapedBuffer = new ShapedBuffer(text, bufferLength, glyphTypeface, fontRenderingEmSize, bidiLevel);

            var glyphInfos = buffer.GetGlyphInfoSpan();

            var glyphPositions = buffer.GetGlyphPositionSpan();

            for (var i = 0; i < bufferLength; i++)
            {
                var sourceInfo = glyphInfos[i];

                var glyphIndex = (ushort)sourceInfo.Codepoint;

                var originalCluster = (int)sourceInfo.Cluster;
                var glyphCluster = originalCluster - start;

                var glyphAdvance = GetGlyphAdvance(glyphPositions, i, textScale) + options.LetterSpacing;

                var glyphOffset = GetGlyphOffset(glyphPositions, i, textScale);

                if (originalCluster < containingText.Length && containingText[originalCluster] == '\t')
                {
                    // Without a space glyph this yields the missing glyph, which only provides the advance.
                    var hasSpaceGlyph = glyphTypeface.CharacterToGlyphMap.TryGetGlyph(' ', out glyphIndex);

                    if(options.IncrementalTabWidth > 0)
                    {
                        glyphAdvance = options.IncrementalTabWidth;
                    }
                    else
                    {
                        glyphTypeface.TryGetHorizontalGlyphAdvance(glyphIndex, out var advance);

                        glyphAdvance = 4 * advance * textScale;
                    }

                    if (!hasSpaceGlyph)
                    {
                        glyphIndex = InvisibleGlyph;
                    }
                }

                shapedBuffer[i] = new Media.TextFormatting.GlyphInfo(glyphIndex, glyphCluster, glyphAdvance, glyphOffset);
            }

            return shapedBuffer;
        }


        public ITextShaperTypeface CreateTypeface(GlyphTypeface glyphTypeface)
        {
            return new HarfBuzzTypeface(glyphTypeface);
        }

        private static void MergeBreakPair(Buffer buffer)
        {
            var length = buffer.Length;

            if (length == 0) return;

            var glyphInfos = buffer.GetGlyphInfoSpan();

            var second = glyphInfos[length - 1];

            if (!new Codepoint(second.Codepoint).IsBreakChar)
            {
                return;
            }

            if (length > 1 && glyphInfos[length - 2].Codepoint == '\r' && second.Codepoint == '\n')
            {
                var first = glyphInfos[length - 2];

                first.Codepoint = '\u200C';
                second.Codepoint = '\u200C';
                second.Cluster = first.Cluster;

                unsafe
                {
                    fixed (GlyphInfo* p = &glyphInfos[length - 2])
                    {
                        *p = first;
                    }

                    fixed (GlyphInfo* p = &glyphInfos[length - 1])
                    {
                        *p = second;
                    }
                }
            }
            else
            {
                second.Codepoint = '\u200C';

                unsafe
                {
                    fixed (GlyphInfo* p = &glyphInfos[length - 1])
                    {
                        *p = second;
                    }
                }
            }
        }

        private static Vector GetGlyphOffset(ReadOnlySpan<GlyphPosition> glyphPositions, int index, double textScale)
        {
            var position = glyphPositions[index];

            var offsetX = position.XOffset * textScale;

            var offsetY = -position.YOffset * textScale;

            return new Vector(offsetX, offsetY);
        }

        private static double GetGlyphAdvance(ReadOnlySpan<GlyphPosition> glyphPositions, int index, double textScale)
        {
            // Depends on direction of layout
            // glyphPositions[index].YAdvance * textScale;
            return glyphPositions[index].XAdvance * textScale;
        }

        private static ReadOnlyMemory<char> GetContainingMemory(ReadOnlyMemory<char> memory, out int start, out int length)
        {
            if (MemoryMarshal.TryGetString(memory, out var containingString, out start, out length))
            {
                return containingString.AsMemory();
            }

            if (MemoryMarshal.TryGetArray(memory, out var segment))
            {
                start = segment.Offset;
                length = segment.Count;
                return segment.Array.AsMemory();
            }

            if (MemoryMarshal.TryGetMemoryManager(memory, out MemoryManager<char>? memoryManager, out start, out length))
            {
                return memoryManager.Memory;
            }

            // should never happen
            throw new InvalidOperationException("Memory not backed by string, array or manager");
        }

        private static Feature[] GetFeatures(TextShaperOptions options)
        {
            if (options.FontFeatures is null || options.FontFeatures.Count == 0)
            {
                return Array.Empty<Feature>();
            }

            var features = new Feature[options.FontFeatures.Count];

            for (var i = 0; i < options.FontFeatures.Count; i++)
            {
                var fontFeature = options.FontFeatures[i];

                features[i] = new Feature(
                    Tag.Parse(fontFeature.Tag),
                    (uint)fontFeature.Value,
                    (uint)fontFeature.Start,
                    (uint)fontFeature.End);
            }

            return features;
        }
    }
}
