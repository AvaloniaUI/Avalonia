using System;
using System.Threading.Tasks;
using Avalonia.Wayland.Server.Persistent;
using NWayland;
using NWayland.Protocols.Wayland;
using NWayland.Protocols.XdgForeignUnstableV1;
using NWayland.Protocols.XdgForeignUnstableV2;

namespace Avalonia.Wayland.Server.Transient;

/// <summary>
/// Worker-thread handle to a single xdg-foreign export of a Wayland
/// toplevel. Implements the UI-facing <see cref="IWaylandXdgTopLevelExport"/>
/// directly so it can be returned through the cross-thread proxy: <see cref="IWaylandXdgTopLevelExport.HandleTask"/>
/// is just a TCS that the worker completes when the compositor delivers the handle event,
/// and Dispose hops back to the worker thread for the actual destroy.
/// </summary>
internal sealed class XdgToplevelExport : IDisposable
{
    private readonly WXdgTopLevel _owner;
    private readonly WaylandWorker _worker;
    private readonly TaskCompletionSource<string?> _handleTcs =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Action? _destroy;

    internal XdgToplevelExport(WXdgTopLevel owner, WaylandGlobals globals, WlSurface surface)
    {
        _owner = owner;
        _worker = globals.Worker;
        var queue = globals.Connection.Queue;
        _destroy = globals.XdgExporterV2 is { } v2
            ? v2.ExportToplevel(surface, new ZxdgExportedV2.Listener.Relay { OnHandle = OnHandle }, queue).Destroy
            : globals.XdgExporterV1!.Export(surface, new ZxdgExportedV1.Listener.Relay { OnHandle = OnHandle }, queue).Destroy;
    }

    public IWaylandXdgTopLevelExport GetUiThreadHandle() => new UiThreadHandle(this);
    
    class UiThreadHandle(XdgToplevelExport parent) : IWaylandXdgTopLevelExport
    {
        public Task<string?> HandleTask => parent._handleTcs.Task;
        
        public void Dispose() => parent._worker.PostOob(parent.Dispose);
    }

    public void Dispose()
    {
        if (_destroy == null)
            return;
        _destroy();
        _destroy = null;
        _owner.RemoveExport(this);
        // Unblock any awaiter that's still waiting on a handle event we'll never get.
        _handleTcs.TrySetResult(null);
    }

    private void OnHandle(WlProxy sender, string handle) => _handleTcs.TrySetResult(handle);
}
