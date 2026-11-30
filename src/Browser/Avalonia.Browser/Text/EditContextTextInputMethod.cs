using System;
using System.Runtime.InteropServices.JavaScript;
using Avalonia.Browser.Interop;
using Avalonia.Input.Raw;
using Avalonia.Input.TextInput;

namespace Avalonia.Browser.Text;

/// <summary>
/// Text input through the browser's EditContext API. The EditContext holds a copy of the client's text and
/// selection; the browser reports edits as ranges in that copy, and composition text is written into the
/// document as it changes, like the Android backend does.
/// </summary>
internal class EditContextTextInputMethod(
    BrowserInputHandler inputHandler,
    JSObject containerElement,
    JSObject inputElement,
    int topLevelId)
    : ITextInputMethodImpl
{
    private TextInputMethodClient? _client;
    private JSObject? _editContext;
    private JSObject? _subscription;

    // Set while an edit reported by the browser is applied to the client, so the client's change
    // notifications are not echoed back into the EditContext.
    private bool _isUpdating;

    public void SetClient(TextInputMethodClient? client)
    {
        if (_client != null)
        {
            _client.InputPaneActivationRequested -= InputPaneActivationRequested;
            _client.SurroundingTextChanged -= SurroundingTextChanged;
            _client.SelectionChanged -= SurroundingTextChanged;
        }

        DetachEditContext();

        _client = client;

        if (client != null)
        {
            client.InputPaneActivationRequested += InputPaneActivationRequested;
            client.SurroundingTextChanged += SurroundingTextChanged;
            client.SelectionChanged += SurroundingTextChanged;

            _editContext = InputHelper.AttachEditContext(inputElement);
            _subscription = InputHelper.SubscribeEditContextEvents(_editContext, topLevelId);

            ShowIme();
            SyncText();
        }
        else
        {
            HideIme();
        }
    }

    public void SetCursorRect(Rect rect)
    {
        UpdateCharacterBounds();
    }

    public void SetOptions(TextInputOptions options)
    {
    }

    public void Reset()
    {
        if (_editContext != null)
            InputHelper.ClearText(_editContext);
    }

    internal void OnTextUpdate(ulong timestamp, int rangeStart, int rangeEnd, string? text, int selectionStart, int selectionEnd)
    {
        if (_client == null || _isUpdating)
            return;

        _isUpdating = true;
        try
        {
            _client.Selection = new TextSelection(rangeStart, rangeEnd);

            if (!string.IsNullOrEmpty(text))
            {
                inputHandler.RawTextEvent(timestamp, text);
            }
            else if (rangeStart != rangeEnd)
            {
                inputHandler.RawKeyEvent(RawKeyEventType.KeyDown, timestamp, "Delete", "Delete");
                inputHandler.RawKeyEvent(RawKeyEventType.KeyUp, timestamp, "Delete", "Delete");
            }
        }
        finally
        {
            _isUpdating = false;
            _client.Selection = new TextSelection(selectionStart, selectionEnd);
        }
    }

    internal void OnCharacterBoundsUpdate(int rangeStart, int rangeEnd)
    {
        UpdateCharacterBounds();
    }

    internal void OnCompositionStart()
    {
    }

    internal void OnCompositionEnd()
    {
    }

    private void InputPaneActivationRequested(object? sender, EventArgs e)
    {
        if (_client != null)
            ShowIme();
    }

    private void SurroundingTextChanged(object? sender, EventArgs e) => SyncText();

    private void SyncText()
    {
        if (_client == null || _editContext == null || _isUpdating)
            return;

        _isUpdating = true;
        try
        {
            var selection = _client.Selection;
            InputHelper.ClearText(_editContext);
            InputHelper.UpdateText(_editContext, 0, 0, _client.SurroundingText ?? "");
            InputHelper.UpdateSelection(_editContext, selection.Start, selection.End);
        }
        finally
        {
            _isUpdating = false;
        }
    }

    private void UpdateCharacterBounds()
    {
        if (_client != null && _editContext != null)
        {
            var rect = _client.CursorRectangle;
            InputHelper.UpdateCharacterBounds(_editContext, _client.Selection.Start,
                (int)rect.X, (int)rect.Y, (int)rect.Width, (int)rect.Height);
        }
    }

    private void DetachEditContext()
    {
        if (_subscription != null)
        {
            GeneralHelpers.IntCallLambda(_subscription);
            _subscription = null;
        }

        if (_editContext != null)
        {
            InputHelper.DetachEditContext(inputElement);
            _editContext = null;
        }
    }

    private void ShowIme()
    {
        InputHelper.ShowElement(inputElement);
        InputHelper.FocusElement(inputElement);
    }

    private void HideIme()
    {
        InputHelper.HideElement(inputElement);
        InputHelper.FocusElement(containerElement);
    }
}
