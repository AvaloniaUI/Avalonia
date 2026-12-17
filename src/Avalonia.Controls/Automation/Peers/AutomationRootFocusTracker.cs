using System;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Avalonia.Automation.Peers;

/// <summary>
/// Tracks the focused control of an automation root,
/// whether it's inside the root itself or inside one of its descendant popups.
/// </summary>
internal sealed class AutomationRootFocusTracker(TopLevel root, Action focusChanged)
{
    public Control? Focus { get; private set; }

    public void Start()
    {
        if (KeyboardDevice.Instance is { } keyboard)
        {
            keyboard.PropertyChanged += KeyboardDevicePropertyChanged;
            OnFocusChanged(keyboard.FocusedElement);
        }
    }

    public void Stop()
    {
        KeyboardDevice.Instance?.PropertyChanged -= KeyboardDevicePropertyChanged;
    }

    private void OnFocusChanged(IInputElement? focus)
    {
        var oldFocus = Focus;
        var newFocus = focus as Control;

        var isInDescendantPopup = TopLevel.GetTopLevel(newFocus) is PopupRoot popupRoot && popupRoot.IsDescendantOf(root);
        Focus = isInDescendantPopup || root.IsVisualAncestorOf(newFocus) ? newFocus : null;

        // Focus changes in popups are raised by the root top-level only
        if (Focus != oldFocus && root is not PopupRoot)
            focusChanged();
    }

    private void KeyboardDevicePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(KeyboardDevice.FocusedElement))
            OnFocusChanged(((KeyboardDevice)sender!).FocusedElement);
    }
}
