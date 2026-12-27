namespace Avalonia.Rendering
{
    /// <summary>
    /// Implemented by render timers that can tick before their next regular tick.
    /// </summary>
    internal interface IRenderTimerWithTickNow
    {
        /// <summary>
        /// Requests a tick as soon as possible. Can be called from any thread, and doesn't wait for the tick.
        /// </summary>
        void TickNow();
    }
}
