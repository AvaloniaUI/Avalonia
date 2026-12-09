using Avalonia.Skia.Helpers;
using Avalonia.NSkia;

namespace Avalonia.Skia;

/// <summary>
/// A Skia geometry defined by stroke and fill paths.
/// </summary>
internal sealed class SimpleGeometryImpl(SkPath strokePath, SkPath? fillPath, Rect? bounds = null)
    : GeometryImpl
{
    /// <inheritdoc />
    public override SkPath StrokePath { get; } = CachePathBounds(strokePath);

    /// <inheritdoc />
    public override SkPath? FillPath { get; } = CachePathBounds(fillPath);

    /// <inheritdoc />
    public override Rect Bounds { get; } = bounds ?? SKPathHelper.GetTightBounds(strokePath).ToAvaloniaRect();
}
