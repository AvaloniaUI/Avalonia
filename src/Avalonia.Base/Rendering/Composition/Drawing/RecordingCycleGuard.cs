using Avalonia.Logging;

namespace Avalonia.Rendering.Composition.Drawing;

/// <summary>
/// Marks a recording while it is read, so that a read that arrives at the same recording again can
/// stop there. A recording only contains recordings that were finished before it, but a live brush in
/// it can be changed later to paint with the recording itself. Not thread-safe: each guard belongs to
/// the reads of one thread at a time.
/// </summary>
internal struct RecordingCycleGuard
{
    private bool _entered;
    private bool _reported;

    /// <summary>
    /// Marks the recording. Returns false if it is being read already, and logs that once.
    /// Call <see cref="Exit"/> only after a successful call.
    /// </summary>
    public bool TryEnter(object source)
    {
        if (!_entered)
            return _entered = true;

        if (!_reported)
        {
            _reported = true;
            Logger.TryGet(LogEventLevel.Warning, LogArea.Visual)?.Log(source,
                "A DrawingRecording is painted with a brush that shows the same recording. " +
                "The inner one is left out.");
        }

        return false;
    }

    public void Exit() => _entered = false;
}
