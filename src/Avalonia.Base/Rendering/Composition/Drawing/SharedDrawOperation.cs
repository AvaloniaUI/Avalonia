using System.Threading;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Utilities;

namespace Avalonia.Rendering.Composition.Drawing;

/// <summary>
/// Lets several streams hold one recorded custom draw operation, and several threads replay it.
/// Each holder disposes it once, and the last one disposes the operation itself. The operation is
/// rendered by one thread at a time.
/// </summary>
internal sealed class SharedDrawOperation : ICustomDrawOperation
{
    private readonly object _renderLock = new();
    private int _refCount = 1;

    public SharedDrawOperation(ICustomDrawOperation operation) => Operation = operation;

    public ICustomDrawOperation Operation { get; }

    public Rect Bounds => Operation.Bounds;

    public bool HitTest(Point p) => Operation.HitTest(p);

    public IntersectionResult HitTest(Geometry geometry) => Operation.HitTest(geometry);

    public void Render(ImmediateDrawingContext context)
    {
        // The render thread replays the recordings that the UI thread draws immediately, and an
        // operation can keep state that it changes while rendering.
        if (!Monitor.TryEnter(_renderLock))
        {
            // Without this the UI thread could dispatch messages, and draw, while it waits.
            using var noPump = NonPumpingLockHelper.Use();
            Monitor.Enter(_renderLock);
        }

        try
        {
            Operation.Render(context);
        }
        finally
        {
            Monitor.Exit(_renderLock);
        }
    }

    public bool Equals(ICustomDrawOperation? other) => ReferenceEquals(this, other);

    public SharedDrawOperation AddRef()
    {
        Interlocked.Increment(ref _refCount);
        return this;
    }

    public void Dispose()
    {
        if (Interlocked.Decrement(ref _refCount) == 0)
            Operation.Dispose();
    }
}
