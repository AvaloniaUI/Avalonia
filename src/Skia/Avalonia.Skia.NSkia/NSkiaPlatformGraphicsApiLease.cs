using System;
using Avalonia.Metadata;
using Avalonia.Platform;

namespace Avalonia.Skia;

/// <summary>
/// A lease of the platform graphics API under an <see cref="NSkiaLease"/>.
/// </summary>
[Unstable]
public sealed class NSkiaPlatformGraphicsApiLease : IDisposable
{
    private NSkiaLease? _parent;

    internal NSkiaPlatformGraphicsApiLease(NSkiaLease parent, IPlatformGraphicsContext context)
    {
        _parent = parent;
        Context = context;
    }

    /// <summary>
    /// Gets the platform graphics context.
    /// </summary>
    public IPlatformGraphicsContext Context { get; }

    /// <summary>
    /// Returns the graphics API to the canvas.
    /// </summary>
    public void Dispose()
    {
        _parent?.EndPlatformLease();
        _parent = null;
    }
}
