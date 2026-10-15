using System;
using System.Runtime.InteropServices.JavaScript;

namespace Avalonia.Browser.Interop;

internal static partial class TimerHelper
{
    [JSImport("TimerHelper.requestAnimationFrames", AvaloniaModule.MainModuleName)]
    public static partial void RequestAnimationFrames();

    /// <summary>
    /// Invoked on each animation frame with its timestamp. Returns true to request the next frame.
    /// </summary>
    public static Func<double, bool>? AnimationFrame;

    [JSExport]
    public static bool JsExportOnAnimationFrame(double timestamp)
    {
        return AnimationFrame?.Invoke(timestamp) ?? false;
    }
}
