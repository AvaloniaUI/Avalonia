using System;
using Avalonia.NSkia;

namespace Avalonia.Skia
{
    /// <summary>
    /// Creates <see cref="SkRRect"/> values. <see cref="SkRRect"/> is a value type, so nothing is pooled and
    /// returning a rounded rectangle does nothing.
    /// </summary>
    internal class SKRoundRectCache
    {
        /// <summary>
        /// Shared instance.
        /// </summary>
        public static readonly SKRoundRectCache Shared = new();

        /// <summary>
        /// Gets an empty rounded rectangle.
        /// </summary>
        public SkRRect Get() => default;

        /// <summary>
        /// Gets a rounded rectangle with the passed rectangle and radii.
        /// </summary>
        /// <param name="rectangle">Rectangle of the rounded rectangle.</param>
        /// <param name="roundedRect">Rounded rectangle to copy the radii from.</param>
        /// <returns>Configured rounded rectangle</returns>
        public SkRRect GetAndSetRadii(in SkRect rectangle, in RoundedRect roundedRect)
        {
            Span<SkPoint> radii = stackalloc SkPoint[4];

            radii[0].X = (float)roundedRect.RadiiTopLeft.X;
            radii[0].Y = (float)roundedRect.RadiiTopLeft.Y;
            radii[1].X = (float)roundedRect.RadiiTopRight.X;
            radii[1].Y = (float)roundedRect.RadiiTopRight.Y;
            radii[2].X = (float)roundedRect.RadiiBottomRight.X;
            radii[2].Y = (float)roundedRect.RadiiBottomRight.Y;
            radii[3].X = (float)roundedRect.RadiiBottomLeft.X;
            radii[3].Y = (float)roundedRect.RadiiBottomLeft.Y;

            return SkRRect.MakeRectRadii(rectangle, radii);
        }

        /// <summary>
        /// Gets a rounded rectangle with the passed rectangle and radii.
        /// </summary>
        /// <param name="rectangle">Rectangle of the rounded rectangle.</param>
        /// <param name="radii">Radii of the upper-left, upper-right, lower-right and lower-left corners.</param>
        /// <returns>Configured rounded rectangle</returns>
        public SkRRect GetAndSetRadii(in SkRect rectangle, ReadOnlySpan<SkPoint> radii)
            => SkRRect.MakeRectRadii(rectangle, radii);

        /// <summary>
        /// Returns a rounded rectangle. Does nothing.
        /// </summary>
        public void Return(in SkRRect rect)
        {
        }

        /// <summary>
        /// Returns a rounded rectangle. Does nothing.
        /// </summary>
        public void ReturnReset(in SkRRect rect)
        {
        }

        /// <summary>
        /// Clears the cache. Does nothing.
        /// </summary>
        public void Clear()
        {
        }
    }
}
