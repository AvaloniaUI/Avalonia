using System;
using System.Collections.Generic;
using Avalonia.Metadata;

namespace Avalonia.OpenGL;

[Obsolete("Not provided by any platform, use OpenGlCompositionInterop.TryCreateCompatibleGlContextAsync")]
public interface IPlatformGraphicsOpenGlContextFactory
{
    IGlContext CreateContext(IEnumerable<GlVersion>? versions);
}

// TODO13: Remove suffix and the old interface
[PrivateApi]
public interface IPlatformGraphicsOpenGlContextFactory2
{
    /// <summary>
    /// Creates a context for the first of <paramref name="versions"/> that can be satisfied.
    /// </summary>
    /// <param name="versions">The OpenGL(ES) versions in order of preference, null for the platform default.</param>
    /// <param name="deviceLuid">
    /// The LUID of the GPU the context has to run on, null if unknown. Contexts on other GPUs are skipped.
    /// </param>
    /// <returns>The created context or null when none of the versions could be satisfied.</returns>
    IGlContext? TryCreateContext(IEnumerable<GlVersion>? versions, byte[]? deviceLuid);
}
