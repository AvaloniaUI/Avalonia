using System.Threading;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;

namespace Avalonia.Rendering.Composition.Drawing;

/// <summary>
/// Lets several streams hold one recorded custom draw operation. Each holder disposes it once, and
/// the last one disposes the operation itself.
/// </summary>
internal sealed class SharedDrawOperation : ICustomDrawOperation
{
    private int _refCount = 1;

    public SharedDrawOperation(ICustomDrawOperation operation) => Operation = operation;

    public ICustomDrawOperation Operation { get; }

    public Rect Bounds => Operation.Bounds;

    public bool HitTest(Point p) => Operation.HitTest(p);

    public IntersectionResult HitTest(Geometry geometry) => Operation.HitTest(geometry);

    public void Render(ImmediateDrawingContext context) => Operation.Render(context);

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
