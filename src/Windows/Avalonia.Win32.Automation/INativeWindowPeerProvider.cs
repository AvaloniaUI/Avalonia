using System;
using Avalonia.Automation.Peers;

namespace Avalonia.Win32.Automation;

/// <summary>
/// Finds the automation peers of native controls hosted in a top-level window.
/// </summary>
internal interface INativeWindowPeerProvider
{
    /// <summary>
    /// Gets the peer of the native control hosted in <paramref name="hwnd"/>, a direct child of the top-level window.
    /// </summary>
    AutomationPeer? GetPeer(IntPtr hwnd);
}
