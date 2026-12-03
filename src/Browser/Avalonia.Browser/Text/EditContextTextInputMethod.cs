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

    // Identifies the attached EditContext, so events queued by one that was replaced since are dropped.
    private int _generation;

    // The text updates of the attached EditContext applied to the client so far. The EditContext counts the ones
    // it has queued; while some are still waiting, the client's text is older than the EditContext's.
    private int _appliedSequence;

    // Text updates up to this one were made on top of text the client did not end up with, and are dropped.
    private int _discardedSequence;

    // The caret in top-level coordinates, and where it was when the current composition started.
    private Rect _cursorRect;
    private Rect? _compositionStartRect;

    // Set while an edit reported by the browser is applied to the client, so the client's change
    // notifications are not echoed back into the EditContext.
    private bool _isUpdating;

    // The keyboard and the IME read the EditContext's text, so sensitive text is sent masked, keeping its length
    // and with it every offset the browser reports.
    private bool _isSensitive;

    // What the EditContext holds, so a client change is sent as the one span that differs.
    private string _editContextText = "";
    private TextSelection _editContextSelection;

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
            _editContextText = "";
            _editContextSelection = default;
            _appliedSequence = 0;
            _discardedSequence = 0;
            _subscription = InputHelper.SubscribeEditContextEvents(_editContext, topLevelId, ++_generation);

            ShowIme();
            SyncText();
            UpdateBounds();
        }
        else
        {
            HideIme();
        }
    }

    public void SetCursorRect(Rect rect)
    {
        _cursorRect = rect;
        UpdateBounds();
    }

    public void SetOptions(TextInputOptions options)
    {
        _isSensitive = options.IsSensitive
                       || options.ContentType is TextInputContentType.Password or TextInputContentType.Pin;

        var inputMode = options.ContentType switch
        {
            TextInputContentType.Digits or TextInputContentType.Pin => "numeric",
            TextInputContentType.Number => "decimal",
            TextInputContentType.Email => "email",
            TextInputContentType.Url => "url",
            TextInputContentType.Search => "search",
            _ => "text"
        };

        var enterKeyHint = options.ReturnKeyType switch
        {
            TextInputReturnKeyType.Return => "enter",
            TextInputReturnKeyType.Done => "done",
            TextInputReturnKeyType.Go => "go",
            TextInputReturnKeyType.Send => "send",
            TextInputReturnKeyType.Search => "search",
            TextInputReturnKeyType.Next => "next",
            TextInputReturnKeyType.Previous => "previous",
            _ => ""
        };

        var autoCapitalize = options.Uppercase ? "characters"
            : options.AutoCapitalization && !options.Lowercase ? "sentences"
            : "off";

        // The input method manager sets the options before the client they belong to, which then syncs the text.
        InputHelper.SetInputOptions(inputElement, inputMode, enterKeyHint, autoCapitalize,
            !_isSensitive && options.ShowSuggestions != false);
    }

    public void Reset()
    {
        if (_editContext != null)
        {
            InputHelper.ClearText(_editContext);
            _editContextText = "";
            _editContextSelection = default;
        }

        SyncText();
    }

    internal void OnTextUpdate(int generation, int sequence, ulong timestamp, int rangeStart, int rangeEnd,
        string? text, int selectionStart, int selectionEnd)
    {
        if (generation != _generation || sequence <= _discardedSequence || _client is not { } client || _isUpdating)
            return;

        _appliedSequence = sequence;

        // The EditContext has applied the edit to its own copy already.
        var start = Math.Clamp(rangeStart, 0, _editContextText.Length);
        var end = Math.Clamp(rangeEnd, start, _editContextText.Length);
        _editContextText = string.Concat(_editContextText.AsSpan(0, start), text, _editContextText.AsSpan(end));
        _editContextSelection = new TextSelection(selectionStart, selectionEnd);

        var before = client.SurroundingText ?? "";
        var applied = false;

        // Selection and text input handlers can move focus, which replaces the client.
        _isUpdating = true;
        try
        {
            client.Selection = new TextSelection(rangeStart, rangeEnd);

            if (_client == client)
            {
                if (!string.IsNullOrEmpty(text))
                {
                    inputHandler.RawTextEvent(timestamp, text);
                }
                else if (rangeStart != rangeEnd)
                {
                    inputHandler.RawKeyEvent(RawKeyEventType.KeyDown, timestamp, "Delete", "Delete");
                    inputHandler.RawKeyEvent(RawKeyEventType.KeyUp, timestamp, "Delete", "Delete");
                }

                applied = _client == client;
            }
        }
        finally
        {
            _isUpdating = false;
        }

        // The browser's caret is only right for the text the browser expects. A client that changes the edit,
        // truncating it to a maximum length or applying a mask, keeps its own caret, and the sync below sends
        // its text and caret back.
        var changed = false;
        if (applied)
        {
            var clientStart = Math.Clamp(rangeStart, 0, before.Length);
            var clientEnd = Math.Clamp(rangeEnd, clientStart, before.Length);
            var expected = string.Concat(before.AsSpan(0, clientStart), text, before.AsSpan(clientEnd));

            if (string.Equals(client.SurroundingText, expected, StringComparison.Ordinal))
                client.Selection = new TextSelection(selectionStart, selectionEnd);
            else
                changed = true;
        }

        // Text updates queued behind a changed edit point into the browser's text, which the client does not have,
        // so the EditContext takes the client's text now and those updates are dropped.
        SyncText(force: changed);
    }

    internal void OnCharacterBoundsUpdate(int generation, int rangeStart, int rangeEnd)
    {
        if (generation != _generation || _editContext == null || rangeEnd <= rangeStart)
            return;

        InputHelper.UpdateEditContextCharacterBounds(_editContext, containerElement, rangeStart,
            GetCharacterBounds(rangeEnd - rangeStart));
    }

    internal void OnCompositionStart(int generation)
    {
        if (generation == _generation)
            _compositionStartRect = _cursorRect;
    }

    internal void OnCompositionEnd(int generation)
    {
        if (generation == _generation)
            _compositionStartRect = null;
    }

    // The client only exposes the caret, so a composition on one line is laid out evenly between the caret
    // at its start and the caret now; otherwise every character gets the caret rectangle.
    private double[] GetCharacterBounds(int count)
    {
        var end = _cursorRect;
        var start = _compositionStartRect is { } s && s.Y == end.Y && s.X <= end.X ? s : end;
        var width = (end.X - start.X) / count;
        var rects = new double[count * 4];

        for (var i = 0; i < count; i++)
        {
            rects[i * 4] = start.X + width * i;
            rects[i * 4 + 1] = end.Y;
            rects[i * 4 + 2] = width;
            rects[i * 4 + 3] = end.Height;
        }

        return rects;
    }

    private void InputPaneActivationRequested(object? sender, EventArgs e)
    {
        if (_client != null)
            ShowIme();
    }

    private void SurroundingTextChanged(object? sender, EventArgs e) => SyncText();

    private void SyncText(bool force = false)
    {
        if (_client == null || _editContext == null || _isUpdating)
            return;

        var text = _client.SurroundingText ?? "";
        if (_isSensitive)
            text = new string('\u2022', text.Length);

        // With the managed dispatcher the browser keeps applying the user's edits while ours are on their way to it,
        // so the copy tracked here can fall behind. The diff is taken against what the EditContext holds, in one call
        // so no edit lands between reading it and updating it. Text updates still queued were made on top of the
        // EditContext's text; the client's older text would undo them, so the sync waits for the last of them
        // unless it is forced, which drops them.
        if (BrowserWindowingPlatform.IsThreadingEnabled)
        {
            var clientSelection = _client.Selection;
            var synced = InputHelper.SyncEditContext(_editContext, force ? -1 : _appliedSequence, text,
                clientSelection.Start, clientSelection.End);

            if (force)
                _appliedSequence = _discardedSequence = synced;

            return;
        }

        var old = _editContextText;

        if (!string.Equals(text, old, StringComparison.Ordinal))
        {
            var prefix = 0;
            var maxPrefix = Math.Min(text.Length, old.Length);
            while (prefix < maxPrefix && text[prefix] == old[prefix])
                prefix++;

            var suffix = 0;
            var maxSuffix = maxPrefix - prefix;
            while (suffix < maxSuffix && text[text.Length - 1 - suffix] == old[old.Length - 1 - suffix])
                suffix++;

            InputHelper.UpdateText(_editContext, prefix, old.Length - suffix,
                text.Substring(prefix, text.Length - suffix - prefix));
            _editContextText = text;
        }

        var selection = _client.Selection;
        if (selection != _editContextSelection)
        {
            InputHelper.UpdateSelection(_editContext, selection.Start, selection.End);
            _editContextSelection = selection;
        }
    }

    private void UpdateBounds()
    {
        if (_editContext != null)
        {
            InputHelper.UpdateEditContextBounds(_editContext, containerElement,
                _cursorRect.X, _cursorRect.Y, _cursorRect.Width, _cursorRect.Height);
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
