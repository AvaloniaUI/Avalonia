using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using Avalonia.Media;
using Avalonia.Media.Fonts;
using Avalonia.Media.Fonts.Tables;
using Avalonia.Media.Fonts.Tables.Variation;
using Avalonia.NSkia;

namespace Avalonia.Skia
{
    internal class SkiaTypeface : IPlatformTypeface, IPlatformTypefaceSimulator, IPlatformVariableInstance
    {
        private readonly FontSimulations _platformSimulations;
        private readonly bool _ownsTypeface;
        private string? _familyName;

        public SkiaTypeface(SkTypeface typeface, FontSimulations fontSimulations)
            : this(typeface ?? throw new ArgumentNullException(nameof(typeface)), fontSimulations, typeface.FontStyle)
        {
        }

        private SkiaTypeface(SkTypeface typeface, FontSimulations fontSimulations, SkFontStyle fontStyle)
            : this(typeface, fontSimulations, FontSimulations.None, fontStyle.GetSlant().ToAvalonia(),
                (FontWeight)fontStyle.GetWeight(), (FontStretch)fontStyle.GetWidth())
        {
        }

        /// <summary>
        /// Creates a typeface that reports the given style, weight and stretch.
        /// </summary>
        /// <param name="typeface">The Skia typeface.</param>
        /// <param name="fontSimulations">The simulations applied when the typeface is drawn.</param>
        /// <param name="platformSimulations">
        /// The simulations the platform already applied inside <paramref name="typeface"/>. They are
        /// reported in <see cref="FontSimulations"/> but never applied a second time.
        /// </param>
        /// <param name="style">The reported style.</param>
        /// <param name="weight">The reported weight.</param>
        /// <param name="stretch">The reported stretch.</param>
        /// <param name="ownsTypeface">
        /// Whether disposing this instance disposes <paramref name="typeface"/>. A simulated variant
        /// shares the typeface of its source and leaves it to the source.
        /// </param>
        /// <param name="mayBeNamedInstance">
        /// Whether the platform matched the typeface and may have applied a named instance of a
        /// variable font inside it.
        /// </param>
        public SkiaTypeface(SkTypeface typeface, FontSimulations fontSimulations, FontSimulations platformSimulations,
            FontStyle style, FontWeight weight, FontStretch stretch, bool ownsTypeface = true,
            bool mayBeNamedInstance = false)
        {
            SKTypeface = typeface ?? throw new ArgumentNullException(nameof(typeface));
            FontSimulations = fontSimulations | platformSimulations;
            _platformSimulations = platformSimulations;
            _ownsTypeface = ownsTypeface;
            Weight = weight;
            Style = style;
            Stretch = stretch;
            MayBeNamedInstance = mayBeNamedInstance;
        }

        public SkTypeface SKTypeface { get; }

        public FontSimulations FontSimulations { get; }

        public string FamilyName => _familyName ??= GetFamilyName(SKTypeface);

        public FontWeight Weight { get; }

        public FontStyle Style { get; }

        public FontStretch Stretch { get; }

        /// <summary>
        /// Gets the simulations the platform applied inside <see cref="SKTypeface"/>.
        /// </summary>
        internal FontSimulations PlatformSimulations => _platformSimulations;

        public bool MayBeNamedInstance { get; }

        public FontWeight InstanceWeight => (FontWeight)SKTypeface.FontStyle.GetWeight();

        public FontStretch InstanceStretch => (FontStretch)SKTypeface.FontStyle.GetWidth();

        public bool TryGetNamedInstanceIndex(out int instanceIndex)
        {
            instanceIndex = -1;

            // FreeType, which Skia's fontconfig font manager draws with, carries a named instance
            // in the high 16 bits of the face index, one-based. DirectWrite always reports 0, and
            // CoreText builds a whole font file to answer, so neither is asked.
            if (OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() || OperatingSystem.IsIOS() ||
                OperatingSystem.IsMacCatalyst() || OperatingSystem.IsTvOS())
            {
                return false;
            }

            var ttcIndex = 0;
            using var stream = SKTypeface.OpenStream(ref ttcIndex);

            if (stream is null || ttcIndex >> 16 == 0)
            {
                return false;
            }

            instanceIndex = (ttcIndex >> 16) - 1;

            return true;
        }

        public bool TryGetGlyphAdvances(ReadOnlySpan<ushort> glyphIndices, Span<float> advances)
        {
            var unitsPerEm = SKTypeface.UnitsPerEm;

            if (unitsPerEm <= 0)
            {
                return false;
            }

            // Measured at one unit per pixel, unhinted, so the widths are the design advances of
            // the instance the platform draws.
            using var font = new SkFont(SKTypeface, unitsPerEm)
            {
                LinearMetrics = true, Subpixel = true, Hinting = SkFontHinting.None
            };

            font.GetWidths(glyphIndices, advances);

            return true;
        }

        public SkFont CreateSKFont(float size)
        {
            var appliedSimulations = FontSimulations & ~_platformSimulations;

            return new(SKTypeface, size, 1.0f, (appliedSimulations & FontSimulations.Oblique) != 0 ? -0.3f : 0.0f)
            {
                LinearMetrics = true,
                Embolden = (appliedSimulations & FontSimulations.Bold) != 0
            };
        }

        public bool TryCreateSimulatedTypeface(FontSimulations fontSimulations, FontStyle style, FontWeight weight,
            FontStretch stretch, [NotNullWhen(true)] out IPlatformTypeface? typeface)
        {
            // The platform's own simulations are part of the Skia typeface, so a variant without one
            // of them cannot be drawn from it.
            if ((_platformSimulations & ~fontSimulations) != 0)
            {
                typeface = null;

                return false;
            }

            typeface = new SkiaTypeface(SKTypeface, fontSimulations & ~_platformSimulations, _platformSimulations,
                style, weight, stretch, ownsTypeface: false, MayBeNamedInstance);

            return true;
        }

        public bool TryGetTable(OpenTypeTag tag, out ReadOnlyMemory<byte> table)
        {
            table = default;

            if (TryGetTableData(SKTypeface, tag, out var data))
            {
                table = data;

                return true;
            }

            return false;
        }

        public bool TryGetStream([NotNullWhen(true)] out Stream? stream)
        {
            try
            {
                var ttcIndex = 0;
                using var asset = SKTypeface.OpenStream(ref ttcIndex)!;
                var buffer = new byte[checked((int)asset.Length)];

                asset.Read(buffer);

                stream = new MemoryStream(buffer);

                return true;
            }
            catch
            {
                stream = null;

                return false;
            }
        }

        /// <summary>
        /// Gets whether a typeface has a colour glyph table: COLR layers, sbix or CBDT bitmaps, or SVG
        /// documents. Only the table directory is read, since a bitmap table of a colour emoji font is
        /// large.
        /// </summary>
        /// <remarks>
        /// A colour font face is simulated like any other face, since most such faces also have outline
        /// glyphs. Whether a simulation reaches its colour glyphs is up to the renderer that draws them.
        /// </remarks>
        internal static bool IsColorFont(SkTypeface typeface)
        {
            ReadTableDirectory(typeface, out var isColorFont, out _);

            return isColorFont;
        }

        /// <summary>
        /// Reads the table directory of a typeface once for whether it is a colour font face, as
        /// <see cref="IsColorFont"/> decides it, and whether it has an fvar table.
        /// </summary>
        /// <remarks>
        /// A face that is not an SFNT font, such as a Type 1 or bitmap font a fontconfig match can
        /// return, has no table directory and reports neither.
        /// </remarks>
        internal static void ReadTableDirectory(SkTypeface typeface, out bool isColorFont, out bool hasFvar)
        {
            isColorFont = false;
            hasFvar = false;

            var count = typeface.CountTables();

            if (count <= 0)
            {
                return;
            }

            Span<uint> tags = count <= 64 ? stackalloc uint[count] : new uint[count];

            if (typeface.ReadTableTags(tags) == 0)
            {
                return;
            }

            foreach (var tag in tags)
            {
                if (ColorGlyphTables.Contains(tag))
                {
                    isColorFont = true;
                }
                else if (tag == FvarTable.Tag)
                {
                    hasFvar = true;
                }
            }
        }

        /// <summary>
        /// Gets the family name of a typeface.
        /// </summary>
        internal static string GetFamilyName(SkTypeface typeface)
        {
            using var name = new SkString();

            typeface.GetFamilyName(name);

            return name.CStr() ?? string.Empty;
        }

        /// <summary>
        /// Copies a table of a typeface.
        /// </summary>
        /// <returns><c>false</c> when the typeface has no such table.</returns>
        internal static unsafe bool TryGetTableData(SkTypeface typeface, uint tag, [NotNullWhen(true)] out byte[]? data)
        {
            var size = typeface.GetTableSize(tag);
            var buffer = new byte[checked((int)size)];

            fixed (byte* p = buffer)
            {
                if (typeface.GetTableData(tag, 0, size, (nint)p) == 0)
                {
                    data = null;

                    return false;
                }
            }

            data = buffer;

            return true;
        }

        public void Dispose()
        {
            if (_ownsTypeface)
            {
                SKTypeface.Dispose();
            }
        }
    }
}
