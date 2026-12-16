using System;
using static Avalonia.X11.XLib;

namespace Avalonia.X11;

/// <summary>
/// Tracks the owner of a manager selection as described in
/// https://tronche.com/gui/x/icccm/sec-2.html#s-2.8
/// </summary>
internal sealed class X11SelectionOwnerTracker
{
    private readonly AvaloniaX11Platform _platform;
    private readonly IntPtr _selection;
    private IDisposable? _ownerWatch;

    public X11SelectionOwnerTracker(AvaloniaX11Platform platform, IntPtr selection)
    {
        _platform = platform;
        _selection = selection;
        Update(false);
    }

    public IntPtr Owner { get; private set; }

    /// <summary>
    /// Raised after the tracker state is complete. A new owner can have the window id of the previous one.
    /// </summary>
    public event Action? OwnerChanged;

    /// <summary>
    /// Handles a MANAGER client message that the root window received.
    /// </summary>
    public void OnManagerMessage(IntPtr selection)
    {
        if (selection == _selection)
            Update(true);
    }

    private void Update(bool isNewOwner)
    {
        var previousOwner = Owner;

        // Check the server-side selection owner
        var newOwner = XGetSelectionOwner(_platform.Display, _selection);
        while (Owner != newOwner || (newOwner != IntPtr.Zero && _ownerWatch == null))
        {
            // We have a new owner, unsubscribe from the previous one first
            _ownerWatch?.Dispose();
            _ownerWatch = null;

            // Set it as the current owner and select input
            Owner = newOwner;
            if (newOwner != IntPtr.Zero)
                _ownerWatch = _platform.WatchWindowEvents(newOwner, EventMask.StructureNotifyMask, OnOwnerEvent);

            // Check for the new owner again and repeat the procedure if it was changed between XGetSelectionOwner and XSelectInput call
            newOwner = XGetSelectionOwner(_platform.Display, _selection);
        }

        if (isNewOwner || Owner != previousOwner)
            OwnerChanged?.Invoke();
    }

    private void OnOwnerEvent(ref XEvent ev)
    {
        if (ev.type == XEventName.DestroyNotify && ev.DestroyWindowEvent.window == Owner)
        {
            // A new owner can have the id of the destroyed window, so it needs a new watch.
            _ownerWatch = null;
            Update(true);
        }
    }
}
