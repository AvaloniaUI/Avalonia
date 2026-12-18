using System;
using System.Collections.Generic;

namespace Avalonia.Utilities
{
    internal static class StringListHelpers
    {
        /// <summary>
        /// Determines whether a list contains a string, using ordinal comparison.
        /// </summary>
        /// <remarks>
        /// About twice as fast as <see cref="List{T}.Contains"/> in ahead-of-time compiled code, which runs it as shared generic code.
        /// </remarks>
        public static bool ContainsOrdinal(List<string> list, string value)
        {
            for (var i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i], value, StringComparison.Ordinal))
                    return true;
            }

            return false;
        }
    }
}
