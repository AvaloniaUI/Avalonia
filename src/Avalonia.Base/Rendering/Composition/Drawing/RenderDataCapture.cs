namespace Avalonia.Rendering.Composition.Drawing;

/// <summary>
/// How a <see cref="RenderDataDrawingContext"/> treats the resources of the content it records.
/// </summary>
internal enum RenderDataCapture
{
    /// <summary>
    /// Keeps references to live resources. With a compositor they are tracked through their server
    /// counterparts; without one the content is only valid for drawing on the UI thread.
    /// </summary>
    Live,

    /// <summary>
    /// Copies every resource to an immutable one, so the content never changes and can be drawn on
    /// any thread. Used without a compositor.
    /// </summary>
    Snapshot,

    /// <summary>
    /// Builds a <see cref="DrawingRecording"/>, taking ownership of children drawn with
    /// <see cref="Media.DrawingRecordingOwnership.Owned"/>. Without a compositor, resources are
    /// copied as for <see cref="Snapshot"/>, but compositor-bound ones drawn directly are rejected.
    /// </summary>
    Recording
}
