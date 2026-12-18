using System;
using Avalonia.Threading;
using BenchmarkDotNet.Attributes;

#nullable enable

namespace Avalonia.Benchmarks.Threading;

[MemoryDiagnoser]
public class DispatcherPost
{
    private const int BatchSize = 1000;

    private static readonly DispatcherPriority[] s_priorities =
        [DispatcherPriority.Normal, DispatcherPriority.Input, DispatcherPriority.Background];

    private readonly Action _work;
    private int _counter;

    public DispatcherPost() => _work = () => _counter++;

    /// <summary>
    /// Posts jobs at mixed priorities and drains them through the dispatcher loop,
    /// including its background-job path. One operation is one job.
    /// </summary>
    [Benchmark(OperationsPerInvoke = BatchSize)]
    public void Post_Mixed_Priorities()
    {
        var dispatcher = Dispatcher.UIThread;
        for (var i = 0; i < BatchSize; i++)
            dispatcher.Post(_work, s_priorities[i % s_priorities.Length]);

        var frame = new DispatcherFrame();
        dispatcher.Post(() => frame.Continue = false, DispatcherPriority.Background);
        dispatcher.PushFrame(frame);
    }
}
