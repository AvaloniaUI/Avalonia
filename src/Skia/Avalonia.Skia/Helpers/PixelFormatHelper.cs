using Avalonia.Platform;
using Avalonia.NSkia;
using SkiaSharp;

namespace Avalonia.Skia.Helpers
{
    /// <summary>
    /// Helps with resolving pixel formats to Skia color types.
    /// </summary>
    public static class PixelFormatHelper
    {
        /// <summary>
        /// Resolve given format to Skia color type.
        /// </summary>
        /// <param name="format">Format to resolve.</param>
        /// <returns>Resolved color type.</returns>
        public static SKColorType ResolveColorType(PixelFormat? format)
        {
            var colorType = format?.ToSkColorType() ?? SKImageInfo.PlatformColorType;


            return colorType;
        }

        /// <summary>
        /// Resolve given format to an NSkia color type.
        /// </summary>
        /// <param name="format">Format to resolve.</param>
        /// <returns>Resolved color type.</returns>
        internal static SkColorType ResolveSkColorType(PixelFormat? format) =>
            format?.ToNSkiaColorType() ?? SkImageInfo.N32ColorType;
    }
}
