using Avalonia.Platform;
using Avalonia.Skia.Helpers;
using Avalonia.NSkia;

namespace Avalonia.Skia
{
    /// <summary>
    /// A Skia implementation of a <see cref="ITransformedGeometryImpl"/>.
    /// </summary>
    internal class TransformedGeometryImpl : GeometryImpl, ITransformedGeometryImpl
    {
        /// <summary>
        ///  Initializes a new instance of the <see cref="TransformedGeometryImpl"/> class.
        /// </summary>
        /// <param name="source">Source geometry.</param>
        /// <param name="transform">Transform of new geometry.</param>
        public TransformedGeometryImpl(GeometryImpl source, Matrix transform)
        {
            SourceGeometry = source;
            Transform = transform;
            var matrix = transform.ToSkMatrix();

            var transformedPath = StrokePath = CachePathBounds(source.StrokePath?.MakeTransform(matrix));

            Bounds = transformedPath is null ? default : SKPathHelper.GetTightBounds(transformedPath).ToAvaloniaRect();

            if (ReferenceEquals(source.StrokePath, source.FillPath))
                FillPath = transformedPath;
            else if (source.FillPath != null)
                FillPath = CachePathBounds(source.FillPath.MakeTransform(matrix));
        }

        /// <inheritdoc />
        public override SkPath? StrokePath { get; }

        /// <inheritdoc />
        public override SkPath? FillPath { get; }

        /// <inheritdoc />
        public IGeometryImpl SourceGeometry { get; }

        /// <inheritdoc />
        public Matrix Transform { get; }

        /// <inheritdoc />
        public override Rect Bounds { get; }
    }
}
