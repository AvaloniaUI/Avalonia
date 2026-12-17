using System.Threading;
using Avalonia.Rendering.SceneGraph;

namespace Avalonia.Rendering.Composition.Drawing;

/// <summary>
/// A recorded custom draw operation that several streams can hold. The operation is disposed once
/// the last of them releases it. Unlike <see cref="Avalonia.Utilities.IRef{T}"/> this has no
/// finalizer, so a stream that is never released does not run user code on the finalizer thread.
/// </summary>
internal sealed class SharedDrawOperation
{
    private int _refCount = 1;

    public SharedDrawOperation(ICustomDrawOperation operation) => Operation = operation;

    public ICustomDrawOperation Operation { get; }

    public SharedDrawOperation AddRef()
    {
        Interlocked.Increment(ref _refCount);
        return this;
    }

    public void Release()
    {
        if (Interlocked.Decrement(ref _refCount) == 0)
            Operation.Dispose();
    }
}
