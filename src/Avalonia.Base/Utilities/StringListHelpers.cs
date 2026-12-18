using System.Collections.Generic;

namespace Avalonia.Utilities
{
    internal static class StringListHelpers
    {
        /// <summary>
        /// Determines whether a list contains a string, using ordinal comparison.
        /// </summary>
        /// <remarks>
        /// Faster than <see cref="List{T}.Contains"/> and span-based search on short lists, mostly in
        /// ahead-of-time compiled code: those go through shared generic code with a virtual Equals per element.
        /// </remarks>
        public static bool ContainsOrdinal(List<string> list, string value)
        {
            for (var i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i], value))
                    return true;
            }

            return false;
        }
    }
}
