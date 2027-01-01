using System;
using System.Collections.Generic;
using static Avalonia.X11.XLib;

namespace Avalonia.X11;

/// <summary>
/// Delivers events of windows that belong to other clients. Several watches can share a window.
/// </summary>
internal sealed class X11ForeignWindowWatcher(AvaloniaX11Platform platform)
{
    private readonly Dictionary<IntPtr, WindowEntry> _entries = new();
    private IntPtr Display => platform.Display;

    /// <summary>
    /// Selects <paramref name="mask"/> and StructureNotifyMask on the window until the returned
    /// object is disposed. The watch ends without a dispose call when a DestroyNotify arrives
    /// for the window.
    /// </summary>
    public IDisposable Watch(IntPtr xid, EventMask mask, X11EventDispatcher.EventHandler handler)
    {
        if (!_entries.TryGetValue(xid, out var entry))
        {
            // The window has another event consumer in this process.
            if (platform.Windows.ContainsKey(xid))
                return new Subscription(null, mask, handler);

            _entries[xid] = entry = new WindowEntry(this, xid);
            platform.Windows[xid] = new X11WindowInfo(entry.OnEvent, null);
        }

        var subscription = new Subscription(entry, mask, handler);
        entry.Subscriptions.Add(subscription);
        entry.UpdateEventMask();
        return subscription;
    }

    private void Remove(WindowEntry entry)
    {
        if (_entries.TryGetValue(entry.Xid, out var current) && current == entry)
        {
            _entries.Remove(entry.Xid);
            platform.Windows.Remove(entry.Xid);
        }
    }

    private sealed class WindowEntry(X11ForeignWindowWatcher owner, IntPtr xid)
    {
        public IntPtr Xid => xid;
        public List<Subscription> Subscriptions { get; } = new();
        public bool IsDestroyed { get; private set; }

        public void UpdateEventMask()
        {
            if (IsDestroyed)
                return;

            var mask = EventMask.NoEventMask;
            if (Subscriptions.Count == 0)
                owner.Remove(this);
            else
                mask = EventMask.StructureNotifyMask;
            foreach (var subscription in Subscriptions)
                mask |= subscription.Mask;
            XSelectInput(owner.Display, xid, new IntPtr((int)mask));
        }

        public void OnEvent(ref XEvent ev)
        {
            if (ev.type == XEventName.DestroyNotify && ev.DestroyWindowEvent.window == xid)
            {
                IsDestroyed = true;
                owner.Remove(this);
            }

            foreach (var subscription in Subscriptions.ToArray())
                subscription.OnEvent(ref ev);
        }
    }

    private sealed class Subscription(WindowEntry? entry, EventMask mask, X11EventDispatcher.EventHandler handler)
        : IDisposable
    {
        private bool _isDisposed;

        public EventMask Mask => mask;

        public void OnEvent(ref XEvent ev)
        {
            if (!_isDisposed)
                handler(ref ev);
        }

        public void Dispose()
        {
            if (_isDisposed)
                return;
            _isDisposed = true;
            if (entry?.Subscriptions.Remove(this) == true)
                entry.UpdateEventMask();
        }
    }
}
