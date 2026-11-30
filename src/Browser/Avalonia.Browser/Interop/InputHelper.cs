using System;
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using Avalonia.Browser.Text;

namespace Avalonia.Browser.Interop;

internal static partial class InputHelper
{
    public static Task RedirectInputAsync(int topLevelId, Action<BrowserTopLevelImpl> handler)
    {
        using var _ = JsCallbackHelper.EnsureDispatcherContext();
        if (BrowserTopLevelImpl.TryGetTopLevel(topLevelId) is { } topLevelImpl)
            handler(topLevelImpl);
        return Task.CompletedTask;
    }

    [JSImport("InputHelper.subscribeInputEvents", AvaloniaModule.MainModuleName)]
    public static partial void SubscribeInputEvents(JSObject htmlElement, int topLevelId);

    [JSImport("InputHelper.subscribeEditContextEvents", AvaloniaModule.MainModuleName)]
    public static partial JSObject SubscribeEditContextEvents(JSObject htmlElement, int topLevelId);

    /// <summary>
    /// Hands the input queue control block to JS. <paramref name="threadingEnabled"/> tells JS that
    /// synchronous exports cannot be called from the browser main thread.
    /// </summary>
    [JSImport("InputQueue.attach", AvaloniaModule.MainModuleName)]
    public static partial void AttachInputQueue(int controlBlockPtr, bool threadingEnabled);

    /// <summary>
    /// Drains the input queue and dispatches everything inline. Returns the handled state of the record just
    /// posted, which is the one whose DOM handler is asking. Single-threaded runtime only.
    /// </summary>
    [JSExport]
    public static bool FlushInputSync()
    {
        using var _ = JsCallbackHelper.EnsureDispatcherContext();
        return BrowserInputQueue.FlushSync();
    }

    [JSExport]
    public static Task OnBeforeInput(int topLevelId, string inputType, int start, int end) =>
        RedirectInputAsync(topLevelId, t => (t.InputHandler.TextInputMethod as BrowserTextInputMethod)?.OnBeforeInput(inputType, start, end));

    [JSExport]
    public static Task OnCompositionStart(int topLevelId) =>
        RedirectInputAsync(topLevelId, t => (t.InputHandler.TextInputMethod as BrowserTextInputMethod)?.OnCompositionStart());

    [JSExport]
    public static Task OnCompositionUpdate(int topLevelId, string? data) =>
        RedirectInputAsync(topLevelId, t => (t.InputHandler.TextInputMethod as BrowserTextInputMethod)?.OnCompositionUpdate(data));

    [JSExport]
    public static Task OnCompositionEnd(int topLevelId, double timeStamp, string? data) =>
        RedirectInputAsync(topLevelId, t => (t.InputHandler.TextInputMethod as BrowserTextInputMethod)?.OnCompositionEnd((ulong)timeStamp, data));

    [JSExport]
    public static Task OnEditContextCompositionStart(int topLevelId) =>
        RedirectInputAsync(topLevelId, t => (t.InputHandler.TextInputMethod as EditContextTextInputMethod)?.OnCompositionStart());

    [JSExport]
    public static Task OnEditContextTextUpdate(int topLevelId, double timeStamp, int rangeStart, int rangeEnd, string? text, int selectionStart, int selectionEnd) =>
        RedirectInputAsync(topLevelId, t => (t.InputHandler.TextInputMethod as EditContextTextInputMethod)?.OnTextUpdate((ulong)timeStamp, rangeStart, rangeEnd, text, selectionStart, selectionEnd));

    [JSExport]
    public static Task OnEditContextCharacterBoundsUpdate(int topLevelId, int rangeStart, int rangeEnd) =>
        RedirectInputAsync(topLevelId, t => (t.InputHandler.TextInputMethod as EditContextTextInputMethod)?.OnCharacterBoundsUpdate(rangeStart, rangeEnd));

    [JSExport]
    public static Task OnEditContextCompositionEnd(int topLevelId) =>
        RedirectInputAsync(topLevelId, t => (t.InputHandler.TextInputMethod as EditContextTextInputMethod)?.OnCompositionEnd());

    [JSExport]
    public static Task OnDragDrop(int topLevelId, string type, double offsetX, double offsetY, int keyModifiers, int buttons, JSObject dataTransfer, JSObject items) =>
        RedirectInputAsync(topLevelId, t => t.InputHandler.OnDragEvent(type, offsetX, offsetY, keyModifiers, buttons, dataTransfer, items));

    [JSExport]
    public static Task OnKeyboardGeometryChange(int topLevelId, double x, double y, double width, double height) =>
        RedirectInputAsync(topLevelId, t => t.InputHandler.InputPane
            .OnGeometryChange(x, y, width, height));

    [JSImport("Caniuse.supportsEditContext", AvaloniaModule.MainModuleName)]
    public static partial bool SupportsEditContext();

    [JSImport("InputHelper.clearInput", AvaloniaModule.MainModuleName)]
    public static partial void ClearInputElement(JSObject htmlElement);

    [JSImport("InputHelper.attachEditContext", AvaloniaModule.MainModuleName)]
    public static partial JSObject AttachEditContext(JSObject htmlElement);

    [JSImport("InputHelper.detachEditContext", AvaloniaModule.MainModuleName)]
    public static partial void DetachEditContext(JSObject htmlElement);

    [JSImport("InputHelper.focusElement", AvaloniaModule.MainModuleName)]
    public static partial void FocusElement(JSObject htmlElement);

    [JSImport("InputHelper.setCursor", AvaloniaModule.MainModuleName)]
    public static partial void SetCursor(JSObject htmlElement, string kind);

    [JSImport("InputHelper.hide", AvaloniaModule.MainModuleName)]
    public static partial void HideElement(JSObject htmlElement);

    [JSImport("InputHelper.show", AvaloniaModule.MainModuleName)]
    public static partial void ShowElement(JSObject htmlElement);

    [JSImport("InputHelper.setSurroundingText", AvaloniaModule.MainModuleName)]
    public static partial void SetSurroundingText(JSObject htmlElement, string text, int start, int end);

    [JSImport("InputHelper.setBounds", AvaloniaModule.MainModuleName)]
    public static partial void SetBounds(JSObject htmlElement, int x, int y, int width, int height, int caret);

    [JSImport("InputHelper.initializeBackgroundHandlers", AvaloniaModule.MainModuleName)]
    public static partial void InitializeBackgroundHandlers(JSObject globalThis);

    [JSImport("InputHelper.isClipboardFormatSupported", AvaloniaModule.MainModuleName)]
    public static partial bool IsClipboardFormatSupported(string format);

    [JSImport("InputHelper.createWriteableClipboardSource", AvaloniaModule.MainModuleName)]
    public static partial JSObject CreateWriteableClipboardSource();

    [JSImport("InputHelper.createWriteableClipboardItem", AvaloniaModule.MainModuleName)]
    public static partial JSObject CreateWriteableClipboardItem(JSObject source);

    [JSImport("InputHelper.addStringToWriteableClipboardItem", AvaloniaModule.MainModuleName)]
    public static partial void AddStringToWriteableClipboardItem(JSObject item, string format, string value);

    [JSImport("InputHelper.addBytesToWriteableClipboardItem", AvaloniaModule.MainModuleName)]
    public static partial void AddBytesToWriteableClipboardItem(JSObject item, string format, [JSMarshalAs<JSType.MemoryView>] Span<byte> value);

    [JSImport("InputHelper.readClipboard", AvaloniaModule.MainModuleName)]
    public static partial Task<JSObject> ReadClipboardAsync(JSObject window);

    [JSImport("InputHelper.writeClipboard", AvaloniaModule.MainModuleName)]
    public static partial Task<string> WriteClipboardAsync(JSObject globalThis, JSObject? source);

    [JSImport("InputHelper.getReadableDataItemFormats", AvaloniaModule.MainModuleName)]
    public static partial string[] GetReadableDataItemFormats(JSObject item);

    [JSImport("InputHelper.tryGetReadableDataItemValueAsync", AvaloniaModule.MainModuleName)]
    public static partial Task<JSObject?> TryGetReadableDataItemValueAsync(JSObject item, string format);

    [JSImport("InputHelper.tryGetReadableDataItemValue", AvaloniaModule.MainModuleName)]
    public static partial JSObject? TryGetReadableDataItemValue(JSObject item, string format);

    [JSImport("InputHelper.setPointerCapture", AvaloniaModule.MainModuleName)]
    public static partial void
        SetPointerCapture(JSObject containerElement, [JSMarshalAs<JSType.Number>] long pointerId);

    [JSImport("InputHelper.releasePointerCapture", AvaloniaModule.MainModuleName)]
    public static partial void ReleasePointerCapture(JSObject containerElement,
        [JSMarshalAs<JSType.Number>] long pointerId);

    [JSImport("InputHelper.updateText", AvaloniaModule.MainModuleName)]
    public static partial void UpdateText(JSObject item, int rangeStart, int rangeEnd, string? text);

    [JSImport("InputHelper.clearText", AvaloniaModule.MainModuleName)]
    public static partial void ClearText(JSObject item);

    [JSImport("InputHelper.updateSelection", AvaloniaModule.MainModuleName)]
    public static partial void UpdateSelection(JSObject item, int start, int end);

    [JSImport("InputHelper.updateControlBounds", AvaloniaModule.MainModuleName)]
    public static partial void UpdateControlBounds(JSObject item, int x, int y, int width, int height);

    [JSImport("InputHelper.updateSelectionBounds", AvaloniaModule.MainModuleName)]
    public static partial void UpdateSelectionBounds(JSObject item, int x, int y, int width, int height);

    [JSImport("InputHelper.updateCharacterBounds", AvaloniaModule.MainModuleName)]
    public static partial void UpdateCharacterBounds(JSObject item, int rangeStart, int x, int y, int width, int height);
}
