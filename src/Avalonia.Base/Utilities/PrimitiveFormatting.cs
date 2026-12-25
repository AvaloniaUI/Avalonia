using System;

namespace Avalonia.Utilities
{
    /// <summary>
    /// Shared <see cref="IFormattable"/> logic for primitive types.
    /// </summary>
    internal static class PrimitiveFormatting
    {
        /// <summary>
        /// Returns whether the format is null, empty or "G".
        /// </summary>
        public static bool IsGeneralFormat(string? format) => format is null or "" or "G" or "g";

        /// <summary>
        /// Throws unless the format is null, empty or "G".
        /// </summary>
        public static void EnsureGeneralFormat(string? format)
        {
            if (!IsGeneralFormat(format))
            {
                throw new FormatException($"Format string '{format}' is not supported.");
            }
        }

        /// <summary>
        /// Gets the list separator.
        /// </summary>
        public static string GetSeparator(IFormatProvider formatProvider) =>
            SpanStringTokenizer.GetSeparatorFromFormatProvider(formatProvider) == ';' ? ";" : ",";

        /// <summary>
        /// Gets the list separator followed by a space.
        /// </summary>
        public static string GetSpacedSeparator(IFormatProvider formatProvider) =>
            SpanStringTokenizer.GetSeparatorFromFormatProvider(formatProvider) == ';' ? "; " : ", ";
    }
}
