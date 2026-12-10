#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using Avalonia.Logging;
using Avalonia.Media;
using Avalonia.Media.Fonts;
using Avalonia.Media.Fonts.Tables;
using Avalonia.Media.Fonts.Tables.Variation;
using Avalonia.Platform;
using Avalonia.NSkia;

namespace Avalonia.Skia
{
    internal class FontManagerImpl : IFontManagerImpl
    {
        private SkFontMgr _skFontManager = SkFontMgr.Default;
        
        public string GetDefaultFontFamilyName()
        {

            return SkiaTypeface.GetFamilyName(SkTypeface.Default);
        }

        public string[] GetInstalledFontFamilyNames(bool checkForUpdates = false)
        {
            if (checkForUpdates)
            {
                _skFontManager = SkFontMgr.CreatePlatform();
            }

            var fontManager = _skFontManager;
            var familyNames = new string[fontManager.CountFamilies()];

            using var familyName = new SkString();

            for (var i = 0; i < familyNames.Length; i++)
            {
                fontManager.GetFamilyName(i, familyName);
                familyNames[i] = familyName.CStr() ?? string.Empty;
            }

            return familyNames;
        }

        [ThreadStatic] private static string[]? t_languageTagBuffer;

        public bool TryMatchCharacter(
            int codepoint,
            FontStyle fontStyle,
            FontWeight fontWeight,
            FontStretch fontStretch,
            string? familyName,
            CultureInfo? culture,
            [NotNullWhen(returnValue: true)] out IPlatformTypeface? platformTypeface)
        {
            if (!TryMatchCharacter(codepoint, fontStyle, fontWeight, fontStretch, familyName, culture, out SkTypeface? skTypeface))
            {
                platformTypeface = null;

                return false;
            }

            return TryCreateMatchedTypeface(skTypeface, fontStyle, fontWeight, fontStretch, out platformTypeface);
        }

        private bool TryMatchCharacter(
            int codepoint,
            FontStyle fontStyle,
            FontWeight fontWeight,
            FontStretch fontStretch,
            string? familyName,
            CultureInfo? culture,
            [NotNullWhen(true)] out SkTypeface? skTypeface)
        {
            SkFontStyle skFontStyle;

            switch (fontWeight)
            {
                case FontWeight.Normal when fontStyle == FontStyle.Normal && fontStretch == FontStretch.Normal:
                    skFontStyle = SkFontStyle.Normal();
                    break;
                case FontWeight.Normal when fontStyle == FontStyle.Italic && fontStretch == FontStretch.Normal:
                    skFontStyle = SkFontStyle.Italic();
                    break;
                case FontWeight.Bold when fontStyle == FontStyle.Normal && fontStretch == FontStretch.Normal:
                    skFontStyle = SkFontStyle.Bold();
                    break;
                case FontWeight.Bold when fontStyle == FontStyle.Italic && fontStretch == FontStretch.Normal:
                    skFontStyle = SkFontStyle.BoldItalic();
                    break;
                default:
                    skFontStyle = new SkFontStyle((int)fontWeight, (int)fontStretch, fontStyle.ToSkSlant());
                    break;
            }

            culture ??= CultureInfo.CurrentUICulture;

            t_languageTagBuffer ??= new string[1];
            t_languageTagBuffer[0] = culture.Name;

            skTypeface = _skFontManager.MatchFamilyStyleCharacter(string.IsNullOrEmpty(familyName) ? null : familyName,
                skFontStyle, t_languageTagBuffer, codepoint);

            return skTypeface != null;
        }

        public bool TryCreateGlyphTypeface(string familyName, FontStyle style, FontWeight weight,
            FontStretch stretch, [NotNullWhen(true)] out IPlatformTypeface? platformTypeface)
        {
            platformTypeface = null;

            var fontStyle = new SkFontStyle((int)weight, (int)stretch, style.ToSkSlant());

            var skTypeface = _skFontManager.MatchFamilyStyle(familyName, fontStyle);

            if (skTypeface is null)
            {
                return false;
            }

            return TryCreateMatchedTypeface(skTypeface, style, weight, stretch, out platformTypeface);
        }

        /// <summary>
        /// Wraps a typeface the platform matched like <see cref="CreateMatchedTypeface"/>, and reports no
        /// match when the matched font cannot be read.
        /// </summary>
        /// <remarks>
        /// The platform matches against every installed font file, which the application does not
        /// control, so a file that fails to read is logged and skipped instead of failing the text
        /// layout that asked for it.
        /// </remarks>
        private bool TryCreateMatchedTypeface(SkTypeface skTypeface, FontStyle style, FontWeight weight,
            FontStretch stretch, [NotNullWhen(true)] out IPlatformTypeface? platformTypeface)
        {
            try
            {
                platformTypeface = CreateMatchedTypeface(skTypeface, style, weight, stretch);

                return true;
            }
            catch (Exception ex)
            {
                // The typeface is not disposed: another platform typeface can still be using it.
                Logger.TryGet(LogEventLevel.Error, LogArea.Fonts)?.Log(this,
                    "Could not create a typeface for the font family {FamilyName}: {Exception}",
                    SkiaTypeface.GetFamilyName(skTypeface), ex);

                platformTypeface = null;

                return false;
            }
        }

        /// <summary>
        /// Wraps a typeface the platform matched like <see cref="CreatePlatformTypeface(SkTypeface, FontStyle,
        /// FontWeight, FontStretch)"/>, after replacing a colour font face the platform simulated with the face
        /// of its family as designed.
        /// </summary>
        /// <remarks>
        /// DirectWrite and fontconfig embolden or slant inside the typeface they match, which applies to
        /// every glyph, colour glyphs included. The face as designed takes the simulations when it is
        /// drawn instead, where the renderer decides what they do to colour glyphs.
        /// </remarks>
        private SkiaTypeface CreateMatchedTypeface(SkTypeface skTypeface, FontStyle style, FontWeight weight,
            FontStretch stretch)
        {
            var typeface = CreatePlatformTypeface(skTypeface, style, weight, stretch);

            if (typeface.PlatformSimulations == FontSimulations.None || !SkiaTypeface.IsColorFont(skTypeface) ||
                !TryGetDesignedFaceStyle(skTypeface, typeface.PlatformSimulations, out var designedStyle))
            {
                return typeface;
            }

            var designed = _skFontManager.MatchFamilyStyle(typeface.FamilyName, designedStyle);

            // NSkia hands out the same wrapper for a native typeface it already wraps.
            if (designed is null || ReferenceEquals(designed, skTypeface))
            {
                return typeface;
            }

            typeface.Dispose();

            return CreatePlatformTypeface(designed, style, weight, stretch);
        }

        /// <summary>
        /// Wraps a typeface the platform matched to the requested style, weight and stretch. A bold
        /// or slanted request the matched face cannot satisfy is simulated on that face when it is
        /// drawn, without a copy of the font data.
        /// </summary>
        /// <param name="skTypeface">The typeface the platform matched.</param>
        /// <param name="style">The requested style.</param>
        /// <param name="weight">The requested weight.</param>
        /// <param name="stretch">The requested stretch.</param>
        internal static SkiaTypeface CreatePlatformTypeface(SkTypeface skTypeface, FontStyle style, FontWeight weight,
            FontStretch stretch)
        {
            SkiaTypeface.ReadTableDirectory(skTypeface, out _, out var hasFvar);

            var faceStyle = skTypeface.FontStyle;

            return CreatePlatformTypeface(skTypeface, faceStyle.GetSlant().ToAvalonia(),
                (FontWeight)faceStyle.GetWeight(), (FontStretch)faceStyle.GetWidth(),
                GetPlatformSimulations(skTypeface, faceStyle, hasFvar), style, weight, stretch);
        }

        /// <param name="skTypeface">The typeface the platform matched.</param>
        /// <param name="faceStyle">The style the matched typeface reports.</param>
        /// <param name="faceWeight">The weight the matched typeface reports.</param>
        /// <param name="faceStretch">The stretch the matched typeface reports.</param>
        /// <param name="platformSimulations">The simulations the platform applied inside the matched typeface.</param>
        /// <param name="style">The requested style.</param>
        /// <param name="weight">The requested weight.</param>
        /// <param name="stretch">The requested stretch.</param>
        internal static SkiaTypeface CreatePlatformTypeface(SkTypeface skTypeface, FontStyle faceStyle,
            FontWeight faceWeight, FontStretch faceStretch, FontSimulations platformSimulations, FontStyle style,
            FontWeight weight, FontStretch stretch)
        {
            var fontSimulations = FontSimulations.None;

            // A face the platform already emboldened is not emboldened a second time, while a face
            // designed lighter than the request is, a real Bold face for ExtraBold included.
            if (weight >= FontWeight.SemiBold && faceWeight < weight && (platformSimulations & FontSimulations.Bold) == 0)
            {
                fontSimulations |= FontSimulations.Bold;
            }

            // Any slanted face, italic or oblique, satisfies a slanted request, and so does a face
            // the platform already slanted.
            if (style != FontStyle.Normal && faceStyle == FontStyle.Normal &&
                (platformSimulations & FontSimulations.Oblique) == 0)
            {
                fontSimulations |= FontSimulations.Oblique;
            }

            var allSimulations = fontSimulations | platformSimulations;

            // A simulated face stands for the requested one in what it simulates, so it reports the
            // requested weight or style and a font collection recognizes it as the face it asked for.
            // A designed italic face that answers an oblique request stays italic, and no simulation
            // changes the stretch, so those report the face's own values, the ones its glyph typeface
            // reads from the font file.
            var reportedWeight = (allSimulations & FontSimulations.Bold) != 0 ? weight : faceWeight;
            var reportedStyle = (allSimulations & FontSimulations.Oblique) != 0 ? style : faceStyle;

            return new SkiaTypeface(skTypeface, fontSimulations, platformSimulations, reportedStyle, reportedWeight,
                faceStretch, mayBeNamedInstance: true);
        }

        /// <summary>
        /// Gets the simulations a platform applied inside a typeface it matched, such as a DirectWrite
        /// or fontconfig face that reports Bold or an oblique slant for a font file designed regular
        /// and upright.
        /// </summary>
        /// <remarks>
        /// The CoreText font manager answers with a face as designed and never simulates inside a
        /// typeface. It takes the slant from the face's traits, which can disagree with the OS/2
        /// table, such as Apple Chancery, designed italic without the italic bit, so the comparison
        /// would report a simulation that is not there.
        /// <para>
        /// A DirectWrite face reports the style it was designed with and flags the simulations
        /// DirectWrite applies to it as synthetic, so those are taken as they are. The tables are
        /// still compared for a face that reports the simulated style instead.
        /// </para>
        /// </remarks>
        private static FontSimulations GetPlatformSimulations(SkTypeface skTypeface, SkFontStyle faceStyle,
            bool hasFvar)
        {
            if (OperatingSystem.IsMacOS() || OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst() ||
                OperatingSystem.IsTvOS())
            {
                return FontSimulations.None;
            }

            var syntheticSimulations = FontSimulations.None;

            if (skTypeface.IsSyntheticBold)
            {
                syntheticSimulations |= FontSimulations.Bold;
            }

            if (skTypeface.IsSyntheticOblique)
            {
                syntheticSimulations |= FontSimulations.Oblique;
            }

            var slant = faceStyle.GetSlant();
            var hasSlantAxis = false;

            if (hasFvar)
            {
                // A variable face is never reported as emboldened, so only a slant needs the tables.
                if (slant == SkFontStyle.Slant.Upright)
                {
                    return syntheticSimulations;
                }

                hasSlantAxis = SkiaTypeface.TryGetTableData(skTypeface, FvarTable.Tag, out var fvar) &&
                               FvarTable.TryLoadAxisTags(fvar, out var axisTags) &&
                               (axisTags.Contains(s_slantAxisTag) || axisTags.Contains(s_italicAxisTag));

                if (hasSlantAxis)
                {
                    return syntheticSimulations;
                }
            }

            if (!SkiaTypeface.TryGetTableData(skTypeface, OS2Table.Tag, out var os2) ||
                !OS2Table.TryLoad(os2, out var table))
            {
                return syntheticSimulations;
            }

            return syntheticSimulations | GetPlatformSimulations(faceStyle.GetWeight(), slant, table.WeightClass,
                table.Selection, hasFvar, hasSlantAxis);
        }

        private static readonly OpenTypeTag s_slantAxisTag = OpenTypeTag.Parse("slnt");
        private static readonly OpenTypeTag s_italicAxisTag = OpenTypeTag.Parse("ital");

        /// <summary>
        /// Gets the simulations a platform applied inside a typeface from what the typeface reports
        /// and what its font file declares.
        /// </summary>
        /// <param name="reportedWeight">The weight the typeface reports.</param>
        /// <param name="reportedSlant">The slant the typeface reports.</param>
        /// <param name="weightClass">The usWeightClass of the OS/2 table.</param>
        /// <param name="fsSelection">The fsSelection flags of the OS/2 table.</param>
        /// <param name="isVariable">Whether the font has an fvar table.</param>
        /// <param name="hasSlantAxis">Whether the fvar table declares a slnt or ital axis.</param>
        internal static FontSimulations GetPlatformSimulations(int reportedWeight, SkFontStyle.Slant reportedSlant,
            int weightClass, OS2Table.FontSelectionFlags fsSelection, bool isVariable, bool hasSlantAxis)
        {
            // Some fonts store the weight class on the legacy 1-9 scale.
            if (weightClass is > 0 and < 10)
            {
                weightClass *= 100;
            }

            var platformSimulations = FontSimulations.None;

            // The OS/2 table of a variable font describes its default instance only, while the
            // platform reports the weight of the instance it applied, so that weight is real.
            if (!isVariable && reportedWeight >= (int)FontWeight.SemiBold &&
                weightClass < (int)FontWeight.SemiBold && (fsSelection & OS2Table.FontSelectionFlags.BOLD) == 0)
            {
                platformSimulations |= FontSimulations.Bold;
            }

            // A slant or italic axis makes the reported slant an instance too. Without one the
            // platform slants the face itself, as DirectWrite does for the oblique faces it lists.
            if (reportedSlant != SkFontStyle.Slant.Upright && !(isVariable && hasSlantAxis) &&
                (fsSelection & (OS2Table.FontSelectionFlags.ITALIC | OS2Table.FontSelectionFlags.OBLIQUE)) == 0)
            {
                platformSimulations |= FontSimulations.Oblique;
            }

            return platformSimulations;
        }

        /// <summary>
        /// Gets the style of the face as designed that a typeface the platform simulated stands for: the
        /// regular weight in place of a simulated bold and upright in place of a simulated slant, with
        /// the weight, slant and width the platform did not simulate kept as the typeface reports them.
        /// </summary>
        /// <param name="skTypeface">The typeface the platform matched.</param>
        /// <param name="platformSimulations">The simulations the platform applied inside <paramref name="skTypeface"/>.</param>
        /// <param name="designedStyle">The style to request the face as designed with.</param>
        /// <returns><c>false</c> when the platform simulated nothing, so the typeface is the face as designed.</returns>
        internal static bool TryGetDesignedFaceStyle(SkTypeface skTypeface, FontSimulations platformSimulations,
            out SkFontStyle designedStyle)
        {
            if (platformSimulations == FontSimulations.None)
            {
                designedStyle = SkFontStyle.Normal();

                return false;
            }

            var faceStyle = skTypeface.FontStyle;
            var weight = (platformSimulations & FontSimulations.Bold) != 0 ?
                (int)SkFontStyle.Weight.Normal :
                faceStyle.GetWeight();
            var slant = (platformSimulations & FontSimulations.Oblique) != 0 ?
                SkFontStyle.Slant.Upright :
                faceStyle.GetSlant();

            designedStyle = new SkFontStyle(weight, faceStyle.GetWidth(), slant);

            return true;
        }

        public bool TryCreateGlyphTypeface(Stream stream, FontSimulations fontSimulations, [NotNullWhen(true)] out IPlatformTypeface? platformTypeface)
        {
            SkTypeface? skTypeface;

            // The font data is copied into native memory and the stream is disposed.
            using (stream)
            using (var data = SkDataHelper.FromStream(stream))
            {
                skTypeface = SkFontMgr.Default.MakeFromData(data);
            }

            if (skTypeface != null)
            {
                platformTypeface = new SkiaTypeface(skTypeface, fontSimulations);

                return true;
            }

            platformTypeface = null;

            return false;
        }

        public bool TryGetFamilyTypefaces(string familyName, [NotNullWhen(true)] out IReadOnlyList<Typeface>? familyTypefaces)
        {
            familyTypefaces = null;

            using var set = _skFontManager.MatchFamily(familyName);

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
