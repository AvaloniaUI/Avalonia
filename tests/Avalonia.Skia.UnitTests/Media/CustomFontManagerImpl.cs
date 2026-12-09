using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using Avalonia.Media;
using Avalonia.Media.Fonts;
using Avalonia.Platform;
using Avalonia.NSkia;

namespace Avalonia.Skia.UnitTests.Media
{
    public class CustomFontManagerImpl : IFontManagerImpl, IDisposable
    {
        private readonly string _defaultFamilyName;
        private readonly string[] _bcp47 = { CultureInfo.CurrentCulture.ThreeLetterISOLanguageName, CultureInfo.CurrentCulture.TwoLetterISOLanguageName };
        private IFontCollection? _systemFonts;

        public CustomFontManagerImpl()
        {
            _defaultFamilyName = FontManager.SystemFontsKey + "#Noto Mono";
        }

        public IFontCollection SystemFonts
        {
            get
            {
                if (_systemFonts is null)
                {
                    var source = new Uri("resm:Avalonia.Skia.UnitTests.Assets?assembly=Avalonia.Skia.UnitTests");

                    _systemFonts = new EmbeddedFontCollection(FontManager.SystemFontsKey, source);
                }

                return _systemFonts;
            }
        }
        public string GetDefaultFontFamilyName()
        {
            return _defaultFamilyName;
        }

        public string[] GetInstalledFontFamilyNames(bool checkForUpdates = false)
        {
            // Directly load from assets to avoid creating the full font collection
            try
            {
                var key = new Uri("resm:Avalonia.Skia.UnitTests.Assets?assembly=Avalonia.Skia.UnitTests");

                var assetLoader = AvaloniaLocator.Current.GetRequiredService<IAssetLoader>();

                var fontAssets = FontFamilyLoader.LoadFontAssets(key);
                var names = new HashSet<string>(StringComparer.InvariantCultureIgnoreCase);

                foreach (var fontAsset in fontAssets)
                {
                    try
                    {
                        using var stream = assetLoader.Open(fontAsset);
                        using var data = SkDataHelper.FromStream(stream);
                        using var sk = SkFontMgr.Default.MakeFromData(data);

                        if (sk != null && SkiaTypeface.GetFamilyName(sk) is { Length: > 0 } skFamilyName)
                        {
                            names.Add(skFamilyName);
                        }
                    }
                    catch
                    {
                        // Ignore faulty assets
                    }
                }

                return names.ToArray();
            }
            catch
            {
                return Array.Empty<string>();
            }
        }

        public bool TryMatchCharacter(int codepoint, FontStyle fontStyle, FontWeight fontWeight, FontStretch fontStretch,
            string? familyName, CultureInfo? culture, out IPlatformTypeface platformTypeface)
        {
            if (SystemFonts.TryMatchCharacter(codepoint, fontStyle, fontWeight, fontStretch, familyName, culture, out var glyphTypeface))
            {
                platformTypeface = Share(glyphTypeface.GlyphTypeface.PlatformTypeface);

                return true;
            }

            var fallback = SkFontMgr.Default.MatchFamilyStyleCharacter(familyName,
                new SkFontStyle((int)fontWeight, (int)fontStretch, (SkFontStyle.Slant)fontStyle), _bcp47, codepoint);

            platformTypeface = new SkiaTypeface(fallback!, FontSimulations.None);

            return true;
        }

        public bool TryCreateGlyphTypeface(string familyName, FontStyle style, FontWeight weight,
            FontStretch stretch, [NotNullWhen(true)] out IPlatformTypeface platformTypeface)
        {
            if (SystemFonts.TryGetGlyphTypeface(familyName, style, weight, stretch, out var glyphTypeface))
            {
                platformTypeface = Share(glyphTypeface.PlatformTypeface);

                return true;
            }

            var skTypeface = SkFontMgr.Default.LegacyMakeTypeface(familyName,
                        new SkFontStyle((int)weight, (int)SkFontStyle.Width.Normal, (SkFontStyle.Slant)style));

            platformTypeface = new SkiaTypeface(skTypeface!, FontSimulations.None);

            return true;
        }

        /// <summary>
        /// The caller owns a returned platform typeface, while the system font collection keeps
        /// owning the typeface of its own glyph typeface, so a face found there is handed out behind
        /// a typeface that does not own the shared SkTypeface. The faces of that collection are loaded
        /// from font files, so the platform applied no simulation to them.
        /// </summary>
        private static IPlatformTypeface Share(IPlatformTypeface platformTypeface)
        {
            var skiaTypeface = (SkiaTypeface)platformTypeface;

            return new SkiaTypeface(skiaTypeface.SKTypeface, skiaTypeface.FontSimulations, FontSimulations.None,
                skiaTypeface.Style, skiaTypeface.Weight, skiaTypeface.Stretch, ownsTypeface: false);
        }

        public bool TryCreateGlyphTypeface(Stream stream, FontSimulations fontSimulations, [NotNullWhen(true)] out IPlatformTypeface platformTypeface)
        {
            using var data = SkDataHelper.FromStream(stream);
            var skTypeface = SkFontMgr.Default.MakeFromData(data);

            platformTypeface = new SkiaTypeface(skTypeface!, fontSimulations);

            return true;
        }

        public void Dispose()
        {
            _systemFonts?.Dispose();
        }

        public bool TryGetFamilyTypefaces(string familyName, [NotNullWhen(true)] out IReadOnlyList<Typeface>? familyTypefaces)
        {
            if (SystemFonts.TryGetFamilyTypefaces(familyName, out familyTypefaces))
            {
                return true;
            }

            using var set = SkFontMgr.Default.MatchFamily(familyName);

            var count = set?.Count() ?? 0;

            if (set is null || count == 0)
            {
                return false;
            }

            var typefaces = new List<Typeface>(count);

            for (var i = 0; i < count; i++)
            {
                var fontStyle = default(SkFontStyle);

                set.GetStyle(i, ref fontStyle, null);

                typefaces.Add(new Typeface(familyName, fontStyle.GetSlant().ToAvalonia(), (FontWeight)fontStyle.GetWeight(), (FontStretch)fontStyle.GetWidth()));
            }

            familyTypefaces = typefaces;

            return true;
        }
    }
}
