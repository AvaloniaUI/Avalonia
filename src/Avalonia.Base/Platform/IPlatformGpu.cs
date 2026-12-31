using System;
using Avalonia.Metadata;

namespace Avalonia.Platform;

[Unstable]
public interface IPlatformGraphics
{
    bool UsesSharedContext { get; }
    IPlatformGraphicsContext CreateContext();
    IPlatformGraphicsContext GetSharedContext();
}

[Unstable]
public interface IPlatformGraphicsWithFeatures : IPlatformGraphics, IOptionalFeatureProvider
{
    
}

[Unstable]
public interface IPlatformGraphicsReadyStateFeature
{
    bool IsReady { get; }
    bool UsesContexts { get; }
}

internal interface IPlatformGraphicsContextIdleFeature
{
    TimeSpan IdleTimeout { get; }

    // Runs on the thread pool without a current context. Implementations must tolerate
    // device loss and serialize with disposal, including callbacks arriving after disposal.
    void OnAllTargetsIdle();
}

[Unstable]
public interface IPlatformGraphicsContext : IDisposable, IOptionalFeatureProvider
{
    bool IsLost { get; }
    IDisposable EnsureCurrent();
}

public class PlatformGraphicsContextLostException : Exception
{
    
}