using System;
using Avalonia.Platform;
using Avalonia.NSkia;
using Avalonia.NSkia.Gpu.Ganesh;

namespace Avalonia.Skia;

/// <summary>
/// Gives direct access to the NSkia canvas of a drawing context.
/// </summary>
internal interface INSkiaApiLeaseFeature
{
    /// <summary>
    /// Leases the canvas. Dispose the lease before drawing with the drawing context again.
    /// </summary>
    INSkiaApiLease Lease();
}

/// <summary>
/// A lease of the NSkia canvas of a drawing context.
/// </summary>
internal interface INSkiaApiLease : IDisposable
{
    /// <summary>
    /// The canvas the drawing context draws to.
    /// </summary>
    SkCanvas SkCanvas { get; }

    /// <summary>
    /// The GPU context of the canvas, or null when the canvas is not GPU-backed.
    /// </summary>
    GrDirectContext? GrContext { get; }

    /// <summary>
    /// The surface of the canvas, or null when the canvas has no surface.
    /// </summary>
    SkSurface? SkSurface { get; }

    /// <summary>
    /// The opacity the drawing context currently applies.
    /// </summary>
    double CurrentOpacity { get; }

    /// <summary>
    /// Leases the platform graphics API, or returns null when the canvas is not GPU-backed.
    /// </summary>
    INSkiaPlatformGraphicsApiLease? TryLeasePlatformGraphicsApi();
}

/// <summary>
/// A lease of the platform graphics API under an <see cref="INSkiaApiLease"/>.
/// </summary>
internal interface INSkiaPlatformGraphicsApiLease : IDisposable
{
    /// <summary>
    /// The platform graphics context.
    /// </summary>
    IPlatformGraphicsContext Context { get; }
}
