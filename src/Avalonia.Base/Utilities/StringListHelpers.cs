using System.Collections.Generic;

namespace Avalonia.Utilities
{
    internal static class StringListHelpers
    {
        /// <summary>
        /// Determines whether a list contains a string, using ordinal comparison.
        /// </summary>
        /// <remarks>
        /// Faster than <see cref="List{T}.Contains"/> in ReadyToRun and NativeAOT code, which run it as shared generic code.
        /// </remarks>
        public static bool ContainsOrdinal(List<string> list, string value)
        {
            for (var i = 0; i < list.Count; i++)
            {
                if (list[i] == value)
                    return true;
            }

            return false;
        }
    }
}
