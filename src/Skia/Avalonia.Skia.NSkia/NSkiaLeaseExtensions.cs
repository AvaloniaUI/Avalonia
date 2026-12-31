using System;
using Avalonia.Metadata;
using Avalonia.Platform;

namespace Avalonia.Skia;

/// <summary>
/// Gives access to a drawing context with the NSkia version of the application.
/// </summary>
[Unstable]
public static class NSkiaLeaseExtensions
{
    /// <summary>
    /// Leases an NSkia canvas over the clip bounds of a drawing context, or returns null when the drawing context is
    /// not drawn with Skia. Dispose the lease before drawing with the drawing context again.
    /// </summary>
    /// <param name="context">
    /// The drawing context, such as the <see cref="Media.ImmediateDrawingContext"/> of a custom draw operation.
    /// </param>
    public static NSkiaLease? TryLeaseNSkia(this IOptionalFeatureProvider context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return context.TryGetFeature(typeof(ISkiaTextureLeaseFeature)) is ISkiaTextureLeaseFeature feature
            ? NSkiaLease.Create(feature)
            : null;
    }
}
