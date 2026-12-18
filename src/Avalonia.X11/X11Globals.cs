using System;
using static Avalonia.X11.XLib;

namespace Avalonia.X11
{
    internal unsafe class X11Globals
    {
        private readonly X11Info _x11;
        private readonly IntPtr _rootWindow;
        private readonly X11WindowManagerTracker _windowManager;
        private readonly X11SelectionOwnerTracker _wmSelectionOwner;
        private readonly X11SelectionOwnerTracker _compositionOwner;
        private bool _isCompositionEnabled;

        public event Action? WindowManagerChanged;
        public event Action? CompositionChanged;
        public event Action<IntPtr>? RootPropertyChanged;
        public event Action? NetActiveWindowPropertyChanged;
        public event Action? RootGeometryChangedChanged;
        public event Action? WindowActivationTrackingModeChanged;
        public event Action? NetSupportedChanged;
        
        public enum WindowActivationTrackingMode
        {
            FocusEvents,
            _NET_ACTIVE_WINDOW,
            _NET_WM_STATE_FOCUSED
        }

        public X11Globals(AvaloniaX11Platform plat)
        {
            _x11 = plat.Info;
            var screenNumber = XDefaultScreen(_x11.Display);
            _rootWindow = XRootWindow(_x11.Display, screenNumber);
            plat.Windows[_rootWindow] = new X11WindowInfo(OnRootWindowEvent, null);
            XSelectInput(_x11.Display, _rootWindow,
                new IntPtr((int)(EventMask.StructureNotifyMask | EventMask.PropertyChangeMask)));
            
            if (_x11.HasXkb)
            {
                nint supportsDetectable = 0;
                XkbSetDetectableAutoRepeat(_x11.Display, true, supportsDetectable);
            }

            _windowManager = new X11WindowManagerTracker(plat, _rootWindow);
            _windowManager.Changed += OnWindowManagerStateChanged;

            // Not all window managers own WM_Sn, so its owner is only an additional trigger.
            _wmSelectionOwner = new X11SelectionOwnerTracker(plat,
                XInternAtom(_x11.Display, "WM_S" + screenNumber, false));
            _wmSelectionOwner.OwnerChanged += _windowManager.OnWmSelectionOwnerChanged;

            _compositionOwner = new X11SelectionOwnerTracker(plat,
                XInternAtom(_x11.Display, "_NET_WM_CM_S" + screenNumber, false));
            _compositionOwner.OwnerChanged += UpdateIsCompositionEnabled;
            UpdateIsCompositionEnabled();
        }

        public string? WmName => _windowManager.State.Name;

        public bool IsCompositionEnabled => _isCompositionEnabled;

        public WindowActivationTrackingMode ActivationTrackingMode => _windowManager.State.ActivationTrackingMode;

        public IntPtr[]? NetSupported => _windowManager.State.NetSupported;

        private void UpdateIsCompositionEnabled()
        {
            var isEnabled = _compositionOwner.Owner != IntPtr.Zero;
            if (_isCompositionEnabled != isEnabled)
            {
                _isCompositionEnabled = isEnabled;
                CompositionChanged?.Invoke();
            }
        }

        private void OnWindowManagerStateChanged(X11WindowManagerTracker.WmState oldState, bool isNewWindowManager)
        {
            var state = _windowManager.State;
            if (isNewWindowManager || state.Name != oldState.Name)
                WindowManagerChanged?.Invoke();
            if (state.ActivationTrackingMode != oldState.ActivationTrackingMode)
                WindowActivationTrackingModeChanged?.Invoke();
            if (isNewWindowManager
                || !(state.NetSupported ?? []).AsSpan().SequenceEqual(oldState.NetSupported ?? []))
                NetSupportedChanged?.Invoke();
        }
        
        private void OnRootWindowEvent(ref XEvent ev)
        {
            if (ev.type == XEventName.PropertyNotify)
            {
                _windowManager.OnRootPropertyChanged(ev.PropertyEvent.atom);

                if (ev.PropertyEvent.atom == _x11.Atoms._NET_ACTIVE_WINDOW)
                    NetActiveWindowPropertyChanged?.Invoke();

                RootPropertyChanged?.Invoke(ev.PropertyEvent.atom);
            }

            if (ev.type == XEventName.ConfigureNotify)
            {
                RootGeometryChangedChanged?.Invoke();
            }

            if (ev.type == XEventName.ClientMessage)
            {
                if (ev.ClientMessageEvent.message_type == _x11.Atoms.MANAGER)
                {
                    _compositionOwner.OnManagerMessage(ev.ClientMessageEvent.ptr2);
                    _wmSelectionOwner.OnManagerMessage(ev.ClientMessageEvent.ptr2);
                }
            }
        }
    }
}
