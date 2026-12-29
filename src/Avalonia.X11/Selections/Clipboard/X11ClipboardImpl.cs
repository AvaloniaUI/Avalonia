using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Input;
using Avalonia.Input.Platform;
using static Avalonia.X11.XLib;

namespace Avalonia.X11.Selections.Clipboard;

internal sealed class X11ClipboardImpl : SelectionDataProvider, IOwnedClipboardImpl
{
    private readonly IntPtr _selection;
    private TaskCompletionSource? _storeAtomTcs;
    private IntPtr _handle;

    public X11ClipboardImpl(AvaloniaX11Platform platform, IntPtr selection)
        : base(platform, selection)
    {
        _selection = selection;
        _handle = CreateEventWindow(platform, OnEvent);
    }

    private void OnEvent(ref XEvent evt)
    {
        if (evt.type == XEventName.SelectionClear)
        {
            // We might have already regained the clipboard ownership by the time a SelectionClear message arrives.
            if (GetOwner() != _handle)
                DataTransfer = null;

            _storeAtomTcs?.TrySetResult();
        }

        else if (evt.type == XEventName.SelectionNotify)
        {
            var atoms = Platform.Info.Atoms;

            if (evt.SelectionEvent.selection == atoms.CLIPBOARD_MANAGER &&
                evt.SelectionEvent.target == atoms.SAVE_TARGETS)
            {
                _storeAtomTcs?.TrySetResult();
            }
        }

        else if (evt.type == XEventName.SelectionRequest)
            OnSelectionRequest(in evt.SelectionRequestEvent);
    }

    private SelectionReadSession OpenReadSession()
        => ClipboardReadSessionFactory.CreateSession(Platform, _selection);

    private Task StoreAtomsInClipboardManager(IAsyncDataTransfer dataTransfer)
    {
        var atoms = Platform.Info.Atoms;

        // The clipboard manager (SAVE_TARGETS) protocol only applies to the CLIPBOARD selection.
        if (_selection != atoms.CLIPBOARD)
            return Task.CompletedTask;

        var clipboardManager = XGetSelectionOwner(Platform.Display, atoms.CLIPBOARD_MANAGER);
        if (clipboardManager == IntPtr.Zero)
            return Task.CompletedTask;

        // Skip storing atoms if the data object contains any non-trivial formats
        if (dataTransfer.Formats.Any(f => !DataFormat.Text.Equals(f)))
            return Task.CompletedTask;

        return StoreTextCoreAsync();

        async Task StoreTextCoreAsync()
        {
            // Skip storing atoms if the trivial formats are too big
            var text = await dataTransfer.TryGetTextAsync();
            if (text is null || text.Length * 2 > 64 * 1024)
                return;

            if (_storeAtomTcs is null || _storeAtomTcs.Task.IsCompleted)
                _storeAtomTcs = new TaskCompletionSource();

            var atomValues = ConvertDataTransfer(dataTransfer);

            XChangeProperty(Platform.Display, _handle, atoms.AVALONIA_SAVE_TARGETS_PROPERTY_ATOM, atoms.ATOM, 32,
                PropertyMode.Replace, atomValues, atomValues.Length);

            XConvertSelection(Platform.Display, atoms.CLIPBOARD_MANAGER, atoms.SAVE_TARGETS,
                atoms.AVALONIA_SAVE_TARGETS_PROPERTY_ATOM, _handle, 0);

            // Clipboard managers can disappear or never answer SAVE_TARGETS. Selection ownership
            // already succeeded; persistence is best effort and must not leave Cut awaiting forever.
            XFlush(Platform.Display);
            var pending = _storeAtomTcs;
            await Task.WhenAny(pending.Task, Task.Delay(TimeSpan.FromSeconds(2)));
            if (_storeAtomTcs == pending)
                _storeAtomTcs = null;
        }
    }

    public Task ClearAsync()
    {
        DataTransfer = null;
        SetOwner(0);
        return Task.CompletedTask;
    }

    public async Task<IAsyncDataTransfer?> TryGetDataAsync()
    {
        var owner = GetOwner();
        if (owner == 0)
            return null;

        if (owner == _handle && DataTransfer is { } storedDataTransfer)
            return storedDataTransfer;

        // Get the formats while we're in an async method, since IAsyncDataTransfer.GetFormats() is synchronous.
        // No ConfigureAwait(false) here: CreateItemsAsync() below opens read sessions, which must stay on the UI thread.
        var (dataFormats, textFormatAtoms) = await GetDataFormatsCoreAsync();
        if (dataFormats.Length == 0)
            return null;

        // Get the items while we're in an async method. This does not get values, except for DataFormat.File.
        var reader = new ClipboardDataReader(Platform, _selection, textFormatAtoms, dataFormats, owner);
        var items = await reader.CreateItemsAsync();
        return new ClipboardDataTransfer(reader, dataFormats, items);
    }

    private async Task<(DataFormat[] DataFormats, IntPtr[] TextFormatAtoms)> GetDataFormatsCoreAsync()
    {
        using var session = OpenReadSession();

        var formatAtoms = await session.SendFormatRequest(0) ?? [];
        return DataFormatHelper.ToDataFormats(formatAtoms, Platform.Info.Atoms);
    }

    public Task SetDataAsync(IAsyncDataTransfer dataTransfer)
    {
        DataTransfer = dataTransfer;
        SetOwner(_handle);
        return StoreAtomsInClipboardManager(dataTransfer);
    }

    public Task<bool> IsCurrentOwnerAsync()
        => Task.FromResult(GetOwner() == _handle);

    public override void Dispose()
    {
        if (_handle == 0)
            return;

        Platform.Windows.Remove(_handle);
        XDestroyWindow(Platform.Display, _handle);
        _handle = 0;
    }
}
