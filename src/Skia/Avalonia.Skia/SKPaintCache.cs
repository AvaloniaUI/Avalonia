using System.Collections.Concurrent;
using Avalonia.NSkia;

namespace Avalonia.Skia
{
    /// <summary>
    /// Cache for SkPaints.
    /// </summary>
    internal class SKPaintCache : SKCacheBase<SkPaint, SKPaintCache>
    {
        /// <summary>
        /// Returns a SkPaint and resets it for reuse later.
        /// </summary>
        /// <remarks>
        /// Do not use the paint further.
        /// Do not return the same paint multiple times as that will break the cache.
        /// Uses SkPaint.Reset() for reuse later.
        /// </remarks>
        /// <param name="paint">Paint to reset.</param>
        public void ReturnReset(SkPaint paint)
        {
            paint.Reset();
            Cache.Add(paint);
        }
    }
}
