using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Runtime.InteropServices;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Rendering;
using Avalonia.Threading;
using Avalonia.Win32.Automation;
using Avalonia.Win32.Automation.Interop;
using Avalonia.Win32.Input;
using static Avalonia.Win32.Interop.UnmanagedMethods;

namespace Avalonia.Win32
{
    internal partial class WindowImpl
    {
        private bool _killFocusRequested;

        [SuppressMessage("Microsoft.StyleCop.CSharp.NamingRules", "SA1305:FieldNamesMustNotUseHungarianNotation",
            Justification = "Using Win32 naming for consistency.")]
        [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "We do .NET COM interop availability checks")]
        [UnconditionalSuppressMessage("Trimming", "IL2050", Justification = "We do .NET COM interop availability checks")]
        protected virtual unsafe IntPtr AppWndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
        {
            const double wheelDelta = 120.0;
            const long uiaRootObjectId = -25;
            uint timestamp = unchecked((uint)GetMessageTime());
            RawInputEventArgs? e = null;
            var shouldTakeFocus = false;
            var message = (WindowsMessage)msg;
            switch (message)
            {
                case WindowsMessage.WM_ACTIVATE:
                    {
                        var wa = (WindowActivate)(ToInt32(wParam) & 0xffff);

                        switch (wa)
                        {
                            case WindowActivate.WA_ACTIVE:
                            case WindowActivate.WA_CLICKACTIVE:
                                {
                                    Activated?.Invoke();
                                    UpdateInputMethod(GetKeyboardLayout(0));
                                    break;
                                }

                            case WindowActivate.WA_INACTIVE:
                                {
                                    Deactivated?.Invoke();
                                    break;
                                }
                        }

                        return IntPtr.Zero;
                    }

                case WindowsMessage.WM_NCCALCSIZE when ToInt32(wParam) == 1:
                    {
                        if (_windowProperties.Decorations == WindowDecorations.None)
                            return IntPtr.Zero;

                        // When the client area is extended into the frame, we are still requesting the standard styles matching
                        // the wanted decorations (such as WS_CAPTION or WS_BORDER) along with window bounds larger than the client size.
                        // This allows the window to have the standard resize borders *outside* of the client area.
                        // The logic for this lies in the Resize() method.
                        //
                        // After this happens, WM_NCCALCSIZE provides us with a new window area matching those requested bounds.
                        // We need to adjust that area back to our preferred client area, keeping the resize borders around it.
                        //
                        // The same logic applies when the window gets maximized, the only difference being that Windows chose
                        // the final bounds instead of us.
                        if (_isClientAreaExtended)
                        {
                            GetWindowPlacement(hWnd, out var placement);
                            if (placement.ShowCmd == ShowWindowCommand.ShowMinimized)
                                break;

                            var paramsObj = Marshal.PtrToStructure<NCCALCSIZE_PARAMS>(lParam);
                            ref var rect = ref paramsObj.rgrc[0];

                            var style = (WindowStyles)GetWindowLong(_hwnd, (int)WindowLongParam.GWL_STYLE);
                            var adjuster = CreateWindowRectAdjuster();
                            var borderThickness = new RECT();

                            // We told Windows we have a caption, but since we're actually extending into it, it should not be taken into account.
                            if (style.HasAllFlags(WindowStyles.WS_CAPTION))
                            {
                                if (placement.ShowCmd == ShowWindowCommand.ShowMaximized)
                                {
                                    adjuster.Adjust(ref borderThickness, style & ~WindowStyles.WS_CAPTION | WindowStyles.WS_BORDER | WindowStyles.WS_THICKFRAME, 0);
                                }
                                else
                                {
                                    // There's no extra border on top with WS_CAPTION: it's part of the caption.
                                    adjuster.Adjust(ref borderThickness, style, 0);
                                    borderThickness.top = 0;
                                }
                            }
                            else if (style.HasAllFlags(WindowStyles.WS_BORDER))
                            {
                                if (placement.ShowCmd == ShowWindowCommand.ShowMaximized)
                                {
                                    adjuster.Adjust(ref borderThickness, style, 0);
                                }
                                else
                                {
                                    adjuster.Adjust(ref borderThickness, style, 0);

                                    var thinBorderThickness = new RECT();
                                    adjuster.Adjust(ref thinBorderThickness, style & ~WindowStyles.WS_THICKFRAME, 0);
                                    borderThickness.top = thinBorderThickness.top;
                                }
                            }
                            else
                            {
                                adjuster.Adjust(ref borderThickness, style, 0);
                            }

                            rect.left -= borderThickness.left;
                            rect.top -= borderThickness.top;
                            rect.right -= borderThickness.right;
                            rect.bottom -= borderThickness.bottom;

                            Marshal.StructureToPtr(paramsObj, lParam, false);

                            return IntPtr.Zero;
                        }
                        break;
                    }

                case WindowsMessage.WM_CLOSE:
                    {
                        bool? preventClosing = Closing?.Invoke(WindowCloseReason.WindowClosing);
                        if (preventClosing == true)
                        {
                            return IntPtr.Zero;
                        }

                        BeforeCloseCleanup(false);

                        // Used to distinguish between programmatic and regular close requests.
                        _isCloseRequested = true;

                        break;
                    }

                case WindowsMessage.WM_DESTROY:
                    {
                        // The first and foremost thing to do - notify the TopLevel
                        Closed?.Invoke();

                        UiaCoreProviderApi.UiaReturnRawElementProvider(_hwnd, IntPtr.Zero, IntPtr.Zero, null);

                        // We need to release IMM context and state to avoid leaks.
                        if (Imm32InputMethod.Current.Hwnd == _hwnd)
                        {
                            Imm32InputMethod.Current.ClearLanguageAndWindow();
                        }

                        // The TSF association can outlive the IMM current window (it
                        // tracks the last structured focus), so release it for this
                        // window independently.
                        TsfThreadManager.Existing?.NotifyWindowDestroyed(_hwnd);

                        // Cleanup render targets
                        (_glSurface as IDisposable)?.Dispose();

                        if (_dropTarget != null)
                        {
                            OleContext.Current?.UnregisterDragDrop(Handle);
                            _dropTarget.Dispose();
                            _dropTarget = null;
                        }

                        _framebuffer.Dispose();
                        _inputPane?.Dispose();
                        CancelPendingDrag();

                        //Window doesn't exist anymore
                        _hwnd = IntPtr.Zero;
                        //Remove root reference to this class, so unmanaged delegate can be collected
                        lock (s_instances)
                            s_instances.Remove(this);

                        _touchDevice.Dispose();
                        //Free other resources
                        Dispose();

                        // Schedule cleanup of anything that requires window to be destroyed
                        Dispatcher.UIThread.Post(AfterCloseCleanup);
                        return IntPtr.Zero;
                    }

                case WindowsMessage.WM_DPICHANGED:
                    {
                        _dpi = (uint)wParam >> 16;
                        var newDisplayRect = Marshal.PtrToStructure<RECT>(lParam);
                        _scaling = _dpi / StandardDpi;
                        RefreshIcon();
                        ScalingChanged?.Invoke(_scaling);

                        using (SetResizeReason(WindowResizeReason.DpiChange))
                        {
                            SetWindowPos(hWnd,
                                IntPtr.Zero,
                                newDisplayRect.left,
                                newDisplayRect.top,
                                newDisplayRect.right - newDisplayRect.left,
                                newDisplayRect.bottom - newDisplayRect.top,
                                SetWindowPosFlags.SWP_NOZORDER |
                                SetWindowPosFlags.SWP_NOACTIVATE);
                        }

                        return IntPtr.Zero;
                    }

                case WindowsMessage.WM_GETICON:
                    if (_iconImpl == null)
                    {
                        break;
                    }

                    var requestIcon = (Icons)wParam;
                    var requestDpi = (uint)lParam;

                    if (requestDpi == 0)
                    {
                        requestDpi = _dpi;
                    }

                    return LoadIcon(requestIcon, requestDpi)?.Handle ?? default;

                case WindowsMessage.WM_KEYDOWN:
                    // The active text service gets first claim on the key; an eaten key must
                    // not be dispatched, and its already-translated WM_CHAR is suppressed.
                    if (TsfThreadManager.Existing?.FilterKeyMessage(_hwnd, message, wParam, lParam) == true)
                    {
                        _ignoreWmChar = true;
                        return IntPtr.Zero;
                    }
                    e = TryCreateKeyDownEventArgs(timestamp, wParam, lParam, false);
                    break;

                case WindowsMessage.WM_SYSKEYDOWN:
                    if (TsfThreadManager.Existing?.FilterKeyMessage(_hwnd, message, wParam, lParam) == true)
                    {
                        _ignoreWmChar = true;
                        return IntPtr.Zero;
                    }
                    e = TryCreateKeyDownEventArgs(timestamp, wParam, lParam, true);
                    break;

                case WindowsMessage.WM_SYSCOMMAND:
                    // Disable system handling of Alt/F10 menu keys, but let Alt+Space open the system menu.
                    if (GetSysCommand(wParam) == SysCommands.SC_KEYMENU && HighWord(ToInt32(lParam)) <= 0 && ToInt32(lParam) != ' ')
                        return IntPtr.Zero;
                    break;

                case WindowsMessage.WM_SYSCHAR:
                    // DefWindowProc turns WM_SYSCHAR into SC_KEYMENU (e.g. Alt+Space opens the system menu),
                    // so skip it when the preceding WM_SYSKEYDOWN was handled.
                    if (_ignoreWmChar)
                        return IntPtr.Zero;
                    break;

                case WindowsMessage.WM_MENUCHAR:
                    {
                        // mute the system beep
                        return (IntPtr)((int)MenuCharParam.MNC_CLOSE << 16);
                    }

                case WindowsMessage.WM_KEYUP:
                    if (TsfThreadManager.Existing?.FilterKeyMessage(_hwnd, message, wParam, lParam) == true)
                    {
                        _ignoreWmChar = false;
                        return IntPtr.Zero;
                    }
                    e = TryCreateRawKeyEventArgs(RawKeyEventType.KeyUp, timestamp, wParam, lParam, true);
                    _ignoreWmChar = false;
                    break;

                case WindowsMessage.WM_SYSKEYUP:
                    if (TsfThreadManager.Existing?.FilterKeyMessage(_hwnd, message, wParam, lParam) == true)
                    {
                        _ignoreWmChar = false;
                        return IntPtr.Zero;
                    }
                    e = TryCreateRawKeyEventArgs(RawKeyEventType.KeyUp, timestamp, wParam, lParam, false);
                    _ignoreWmChar = false;
                    break;

                case WindowsMessage.WM_CHAR:
                    {
                        if (Imm32InputMethod.Current.IsComposing)
                        {
                            break;
                        }

                        // Ignore control chars and chars that were handled in WM_KEYDOWN.
                        if (!KeyInterop.IsControlChar((char)ToInt32(wParam)) && !_ignoreWmChar)
                        {
                            var text = new string((char)ToInt32(wParam), 1);

                            e = new RawTextInputEventArgs(WindowsKeyboardDevice.Instance, timestamp, Owner, text);
                        }
                        break;
                    }

                case WindowsMessage.WM_LBUTTONDOWN:
                case WindowsMessage.WM_RBUTTONDOWN:
                case WindowsMessage.WM_MBUTTONDOWN:
                case WindowsMessage.WM_XBUTTONDOWN:
                    {
                        if (IsMouseInPointerEnabled)
                        {
                            break;
                        }
                        shouldTakeFocus = ShouldTakeFocusOnClick;
                        if (ShouldIgnoreTouchEmulatedMessage())
                        {
                            if (message == WindowsMessage.WM_LBUTTONDOWN && _pendingDrag is { } pendingDrag)
                            {
                                _pendingDrag = null;
                                _cancelPendingDrag = null;
                                Dispatcher.UIThread.Post(pendingDrag, DispatcherPriority.Send);
                            }

                            break;
                        }

                        e = new RawPointerEventArgs(
                            _mouseDevice,
                            timestamp,
                            Owner,
#pragma warning disable CS8509
                            message switch
#pragma warning restore CS8509
                            {
                                WindowsMessage.WM_LBUTTONDOWN => RawPointerEventType.LeftButtonDown,
                                WindowsMessage.WM_RBUTTONDOWN => RawPointerEventType.RightButtonDown,
                                WindowsMessage.WM_MBUTTONDOWN => RawPointerEventType.MiddleButtonDown,
                                WindowsMessage.WM_XBUTTONDOWN =>
                                HighWord(ToInt32(wParam)) == 1 ?
                                    RawPointerEventType.XButton1Down :
                                    RawPointerEventType.XButton2Down,
                            },
                            DipFromLParam(lParam), GetMouseModifiers(wParam));
                        break;
                    }

                case WindowsMessage.WM_LBUTTONUP:
                case WindowsMessage.WM_RBUTTONUP:
                case WindowsMessage.WM_MBUTTONUP:
                case WindowsMessage.WM_XBUTTONUP:
                    {
                        if (IsMouseInPointerEnabled)
                        {
                            break;
                        }
                        if (ShouldIgnoreTouchEmulatedMessage())
                        {
                            break;
                        }

                        e = new RawPointerEventArgs(
                            _mouseDevice,
                            timestamp,
                            Owner,
#pragma warning disable CS8509
                            message switch
#pragma warning restore CS8509
                            {
                                WindowsMessage.WM_LBUTTONUP => RawPointerEventType.LeftButtonUp,
                                WindowsMessage.WM_RBUTTONUP => RawPointerEventType.RightButtonUp,
                                WindowsMessage.WM_MBUTTONUP => RawPointerEventType.MiddleButtonUp,
                                WindowsMessage.WM_XBUTTONUP =>
                                HighWord(ToInt32(wParam)) == 1 ?
                                    RawPointerEventType.XButton1Up :
                                    RawPointerEventType.XButton2Up,
                            },
                            DipFromLParam(lParam), GetMouseModifiers(wParam));
                        break;
                    }

                case WindowsMessage.WM_MOUSEMOVE:
                    {
                        if (IsMouseInPointerEnabled)
                        {
                            break;
                        }
                        if (ShouldIgnoreTouchEmulatedMessage())
                        {
                            break;
                        }

                        if (!_trackingMouse)
                        {
                            var tm = new TRACKMOUSEEVENT
                            {
                                cbSize = Marshal.SizeOf<TRACKMOUSEEVENT>(),
                                dwFlags = 2,
                                hwndTrack = _hwnd,
                                dwHoverTime = 0,
                            };

                            TrackMouseEvent(ref tm);
                        }

                        var point = DipFromLParam(lParam);

                        // Prepare points for the IntermediatePoints call.
                        var p = new POINT()
                        {
                            X = (int)(point.X * RenderScaling),
                            Y = (int)(point.Y * RenderScaling)
                        };
                        ClientToScreen(_hwnd, ref p);
                        var currPoint = new MOUSEMOVEPOINT()
                        {
                            x = p.X & 0xFFFF,
                            y = p.Y & 0xFFFF,
                            time = (int)timestamp
                        };
                        var prevPoint = _lastWmMousePoint;
                        _lastWmMousePoint = currPoint;

                        e = new RawPointerEventArgs(
                            _mouseDevice,
                            timestamp,
                            Owner,
                            RawPointerEventType.Move,
                            point,
                            GetMouseModifiers(wParam))
                        {
                            IntermediatePoints = new Lazy<IReadOnlyList<RawPointerPoint>?>(() => CreateIntermediatePoints(currPoint, prevPoint))
                        };

                        break;
                    }

                case WindowsMessage.WM_MOUSEWHEEL:
                    {
                        if (IsMouseInPointerEnabled)
                        {
                            break;
                        }
                        var rawDelta = ToInt32(wParam) >> 16;
                        e = new RawMouseWheelEventArgs(
                            _mouseDevice,
                            timestamp,
                            Owner,
                            PointToClient(PointFromLParam(lParam)),
                            new Vector(0, rawDelta / wheelDelta),
                            GetMouseModifiers(wParam))
                        {
                            PlatformDeltaInfo = new PointerWheelPlatformDeltaInfo(
                                KnownPointerWheelPlatformDeltaFormats.Win32,
                                new Vector(0, rawDelta), PointerWheelPlatformDeltaUnit.Value120)
                        };
                        break;
                    }

                case WindowsMessage.WM_MOUSEHWHEEL:
                    {
                        if (IsMouseInPointerEnabled)
                        {
                            break;
                        }
                        var rawDelta = ToInt32(wParam) >> 16;
                        e = new RawMouseWheelEventArgs(
                            _mouseDevice,
                            timestamp,
                            Owner,
                            PointToClient(PointFromLParam(lParam)),
                            new Vector(-rawDelta / wheelDelta, 0),
                            GetMouseModifiers(wParam))
                        {
                            PlatformDeltaInfo = new PointerWheelPlatformDeltaInfo(
                                KnownPointerWheelPlatformDeltaFormats.Win32,
                                new Vector(rawDelta, 0), PointerWheelPlatformDeltaUnit.Value120)
                        };
                        break;
                    }

                case WindowsMessage.WM_MOUSELEAVE:
                    {
                        if (IsMouseInPointerEnabled)
                        {
                            break;
                        }
                        _trackingMouse = false;
                        e = new RawPointerEventArgs(
                            _mouseDevice,
                            timestamp,
                            Owner,
                            RawPointerEventType.LeaveWindow,
                            new Point(-1, -1),
                            WindowsKeyboardDevice.Instance.Modifiers);
                        break;
                    }

                // covers WM_CANCELMODE which sends WM_CAPTURECHANGED in DefWindowProc
                case WindowsMessage.WM_CAPTURECHANGED:
                    {
                        if (IsMouseInPointerEnabled)
                        {
                            break;
                        }
                        if (!IsOurWindow(lParam))
                        {
                            _trackingMouse = false;
                            e = new RawPointerEventArgs(
                                _mouseDevice,
                                timestamp,
                                Owner,
                                RawPointerEventType.CancelCapture,
                                new Point(-1, -1),
                                WindowsKeyboardDevice.Instance.Modifiers);
                        }
                        break;
                    }

                case WindowsMessage.WM_NCLBUTTONDOWN:
                case WindowsMessage.WM_NCRBUTTONDOWN:
                case WindowsMessage.WM_NCMBUTTONDOWN:
                case WindowsMessage.WM_NCXBUTTONDOWN:
                    {
                        if (IsMouseInPointerEnabled)
                        {
                            break;
                        }
                        e = new RawPointerEventArgs(
                            _mouseDevice,
                            timestamp,
                            Owner,
#pragma warning disable CS8509
                            message switch
#pragma warning restore CS8509
                            {
                                WindowsMessage.WM_NCLBUTTONDOWN => RawPointerEventType
                                    .NonClientLeftButtonDown,
                                WindowsMessage.WM_NCRBUTTONDOWN => RawPointerEventType.RightButtonDown,
                                WindowsMessage.WM_NCMBUTTONDOWN => RawPointerEventType.MiddleButtonDown,
                                WindowsMessage.WM_NCXBUTTONDOWN =>
                                HighWord(ToInt32(wParam)) == 1 ?
                                    RawPointerEventType.XButton1Down :
                                    RawPointerEventType.XButton2Down,
                            },
                            PointToClient(PointFromLParam(lParam)), GetMouseModifiers(wParam));
                        break;
                    }
                case WindowsMessage.WM_TOUCH:
                    {
                        if (_wmPointerEnabled || Input is not { } input)
                        {
                            break;
                        }
                        var touchInputCount = wParam.ToInt32();

                        var pTouchInputs = stackalloc TOUCHINPUT[touchInputCount];
                        var touchInputs = new Span<TOUCHINPUT>(pTouchInputs, touchInputCount);

                        if (GetTouchInputInfo(lParam, (uint)touchInputCount, pTouchInputs, Marshal.SizeOf<TOUCHINPUT>()))
                        {
                            foreach (var touchInput in touchInputs)
                            {
                                var position = PointToClient(new PixelPoint(touchInput.X / 100, touchInput.Y / 100));
                                var rawPointerPoint = new RawPointerPoint()
                                {
                                    Position = position,
                                };

                                // Try to get the touch width and height.
                                // See https://learn.microsoft.com/en-us/windows/win32/api/winuser/ns-winuser-touchinput
                                // > The width of the touch contact area in hundredths of a pixel in physical screen coordinates. This value is only valid if the dwMask member has the TOUCHEVENTFMASK_CONTACTAREA flag set.
                                const int TOUCHEVENTFMASK_CONTACTAREA = 0x0004; // Known as TOUCHINPUTMASKF_CONTACTAREA in the docs.
                                if ((touchInput.Mask & TOUCHEVENTFMASK_CONTACTAREA) != 0)
                                {
                                    var centerX = touchInput.X / 100.0;
                                    var centerY = touchInput.Y / 100.0;

                                    var rightX = centerX + touchInput.CxContact / 100.0 /
                                        2 /*The center X add the half width is the right X*/;
                                    var bottomY = centerY + touchInput.CyContact / 100.0 /
                                        2 /*The center Y add the half height is the bottom Y*/;

                                    var bottomRightPixelPoint =
                                        new PixelPoint((int)rightX, (int)bottomY);
                                    var bottomRightPosition = PointToClient(bottomRightPixelPoint);

                                    var centerPosition = position;
                                    var halfWidth = bottomRightPosition.X - centerPosition.X;
                                    var halfHeight = bottomRightPosition.Y - centerPosition.Y;
                                    var leftTopPosition = new Point(centerPosition.X - halfWidth, centerPosition.Y - halfHeight);

                                    rawPointerPoint.ContactRect = new Rect(leftTopPosition, bottomRightPosition);
                                }

                                input.Invoke(new RawTouchEventArgs(_touchDevice, touchInput.Time,
                                    Owner,
                                    touchInput.Flags.HasAllFlags(TouchInputFlags.TOUCHEVENTF_UP) ?
                                        RawPointerEventType.TouchEnd :
                                        touchInput.Flags.HasAllFlags(TouchInputFlags.TOUCHEVENTF_DOWN) ?
                                            RawPointerEventType.TouchBegin :
                                            RawPointerEventType.TouchUpdate,
                                    rawPointerPoint,
                                    WindowsKeyboardDevice.Instance.Modifiers,
                                    touchInput.Id));
                            }

                            CloseTouchInputHandle(lParam);
                            return IntPtr.Zero;
                        }

                        break;
                    }
                case WindowsMessage.WM_NCPOINTERDOWN:
                case WindowsMessage.WM_NCPOINTERUP:
                case WindowsMessage.WM_POINTERDOWN:
                case WindowsMessage.WM_POINTERUP:
                case WindowsMessage.WM_POINTERUPDATE:
                    {
                        if (!_wmPointerEnabled)
                        {
                            break;
                        }
                        GetDevicePointerInfo(wParam, out var device, out var info, out var point, out var modifiers, ref timestamp);

                        // A pending drag ends when its own contact lifts, which is how a tap stays a tap, while another contact going down means a gesture such as a pinch.
                        if (message is WindowsMessage.WM_POINTERDOWN or WindowsMessage.WM_NCPOINTERDOWN
                            || (message is WindowsMessage.WM_POINTERUP or WindowsMessage.WM_NCPOINTERUP
                                && info.pointerFlags.HasFlag(PointerFlags.POINTER_FLAG_PRIMARY)))
                        {
                            CancelPendingDrag();
                        }
                        var eventType = GetEventType(message, info);

                        var args = CreatePointerArgs(device, timestamp, eventType, point, modifiers, info.pointerId);
                        args.IntermediatePoints = CreateLazyIntermediatePoints(info);
                        e = args;
                        break;
                    }
                case WindowsMessage.WM_POINTERLEAVE:
                    {
                        if (!_wmPointerEnabled)
                        {
                            break;
                        }
                        GetDevicePointerInfo(wParam, out var device, out var info, out var point, out var modifiers, ref timestamp);
                        var eventType = device is TouchDevice ? RawPointerEventType.TouchCancel : RawPointerEventType.LeaveWindow;
                        e = CreatePointerArgs(device, timestamp, eventType, point, modifiers, info.pointerId);
                        break;
                    }
                case WindowsMessage.WM_POINTERCAPTURECHANGED:
                    {
                        if (!_wmPointerEnabled)
                        {
                            break;
                        }
                        CancelPendingDrag();
                        GetDevicePointerInfo(wParam, out var device, out var info, out var point, out var modifiers, ref timestamp);
                        var eventType = device is TouchDevice ? RawPointerEventType.TouchCancel : RawPointerEventType.CancelCapture;
                        e = CreatePointerArgs(device, timestamp, eventType, point, modifiers, info.pointerId);
                        break;
                    }
                case WindowsMessage.WM_POINTERWHEEL:
                case WindowsMessage.WM_POINTERHWHEEL:
                    {
                        if (!_wmPointerEnabled)
                        {
                            break;
                        }
                        GetDevicePointerInfo(wParam, out var device, out var info, out var point, out var modifiers, ref timestamp);

                        var rawVal = ToInt32(wParam) >> 16;
                        var val = rawVal / wheelDelta;
                        var isVertical = message == WindowsMessage.WM_POINTERWHEEL;
                        var delta = isVertical ? new Vector(0, val) : new Vector(val, 0);
                        e = new RawMouseWheelEventArgs(device, timestamp, Owner, point.Position, delta, modifiers)
                        {
                            RawPointerId = info.pointerId,
                            PlatformDeltaInfo = new PointerWheelPlatformDeltaInfo(
                                KnownPointerWheelPlatformDeltaFormats.Win32,
                                isVertical ? new Vector(0, rawVal) : new Vector(rawVal, 0),
                                PointerWheelPlatformDeltaUnit.Value120)
                        };
                        break;
                    }
                case WindowsMessage.WM_POINTERACTIVATE:
                    {
                        //occurs when a pointer activates an inactive window.
                        //we should handle this and return PA_ACTIVATE or PA_NOACTIVATE
                        //https://docs.microsoft.com/en-us/previous-versions/windows/desktop/inputmsg/wm-pointeractivate
                        break;
                    }
                case WindowsMessage.WM_POINTERDEVICECHANGE:
                    {
                        //notifies about changes in the settings of a monitor that has a digitizer attached to it.
                        //https://docs.microsoft.com/en-us/previous-versions/windows/desktop/inputmsg/wm-pointerdevicechange
                        break;
                    }
                case WindowsMessage.WM_NCPOINTERUPDATE:
                    {
                        //NC stands for non-client area - window header and window border
                        //As I found above in an old message handling - we dont need to handle NC pointer move/updates.
                        //All we need is pointer down and up. So this is skipped for now.
                        break;
                    }
                case WindowsMessage.WM_POINTERENTER:
                    {
                        //this is not handled by WM_MOUSEENTER so I think there is no need to handle this too.
                        //but we can detect a new pointer by this message and calling IS_POINTER_NEW_WPARAM

                        //note: by using a pen there can be a pointer leave or enter inside a window coords
                        //when you are just lift up the pen above the display
                        break;
                    }
                case WindowsMessage.DM_POINTERHITTEST:
                    {
                        //DM stands for direct manipulation.
                        //https://docs.microsoft.com/en-us/previous-versions/windows/desktop/directmanipulation/direct-manipulation-portal
                        break;
                    }
                case WindowsMessage.WM_TOUCHHITTESTING:
                    {
                        //This is to determine the most probable touch target.
                        //provides an input bounding box and receives hit proximity
                        //https://docs.microsoft.com/en-us/previous-versions/windows/desktop/inputmsg/wm-touchhittesting
                        //https://docs.microsoft.com/en-us/windows/win32/api/winuser/ns-winuser-touch_hit_testing_input
                        break;
                    }
                case WindowsMessage.WM_PARENTNOTIFY:
                    {
                        //This message is sent in a dialog scenarios. Contains mouse position.
                        //Old message, but listed in the wm_pointer reference
                        //https://docs.microsoft.com/en-us/previous-versions/windows/desktop/inputmsg/wm-parentnotify
                        break;
                    }
                case WindowsMessage.WM_NCPAINT:
                    {
                        if (!HasFullDecorations)
                        {
                            return IntPtr.Zero;
                        }

                        break;
                    }

                case WindowsMessage.WM_NCACTIVATE:
                    {
                        if (!HasFullDecorations)
                        {
                            return new IntPtr(1);
                        }

                        break;
                    }

                case WindowsMessage.WM_PAINT:
                    {
                        using (NonPumpingSyncContext.Use(NonPumpingWaitHelperImpl.Instance))
                        {
                            if (BeginPaint(_hwnd, out PAINTSTRUCT ps) != IntPtr.Zero)
                            {
                                Paint?.Invoke(null);
                                EndPaint(_hwnd, ref ps);
                            }
                        }

                        return IntPtr.Zero;
                    }


                case WindowsMessage.WM_ENTERSIZEMOVE:
                    _resizeReason = WindowResizeReason.User;
                    break;

                case WindowsMessage.WM_SHOWWINDOW:
                    OnShowHideMessage(wParam != default);
                    break;

                case WindowsMessage.WM_SIZE:
                    {
                        var size = (SizeCommand)wParam;

                        var windowState = size switch
                        {
                            SizeCommand.Maximized => WindowState.Maximized,
                            SizeCommand.Minimized => WindowState.Minimized,
                            _ when _isFullScreenActive => WindowState.FullScreen,
                            // Ignore state changes for unshown windows. We always tell Windows that we are hidden
                            // until shown, so the OS value should be ignored while we are in the unshown state.
                            _ when !_shown => _lastWindowState,
                            _ => WindowState.Normal,
                        };

                        var stateChanged = windowState != _lastWindowState;
                        _lastWindowState = windowState;

                        if (Resized != null &&
                            (size == SizeCommand.Restored ||
                             size == SizeCommand.Maximized))
                        {
                            var clientSize = new Size(ToInt32(lParam) & 0xffff, ToInt32(lParam) >> 16);
                            Resized(clientSize / RenderScaling, _resizeReason);
                        }

                        if (IsWindowVisible(_hwnd) && !_shown)
                            _shown = true;

                        if (stateChanged)
                        {
                            var newWindowProperties = _windowProperties;

                            newWindowProperties.WindowState = windowState;

                            UpdateWindowProperties(newWindowProperties);

                            WindowStateChanged?.Invoke(windowState);

                            if (_isClientAreaExtended)
                            {
                                ExtendClientArea();

                                ExtendClientAreaToDecorationsChanged?.Invoke(true);
                            }
                        }
                        else if (windowState == WindowState.Maximized && _isClientAreaExtended)
                        {
                            ExtendClientArea();

                            ExtendClientAreaToDecorationsChanged?.Invoke(true);
                        }

                        return IntPtr.Zero;
                    }

                case WindowsMessage.WM_EXITSIZEMOVE:
                    _resizeReason = WindowResizeReason.Unspecified;
                    break;

                case WindowsMessage.WM_MOVE:
                    {
                        PositionChanged?.Invoke(Position);
                        TsfThreadManager.Existing?.NotifyLayoutChange(_hwnd);
                        return IntPtr.Zero;
                    }

                case WindowsMessage.WM_GETMINMAXINFO:
                    {
                        MINMAXINFO mmi = Marshal.PtrToStructure<MINMAXINFO>(lParam);

                        _maxTrackSize = mmi.ptMaxTrackSize;

                        // A window without a caption (i.e. None and BorderOnly decorations) maximizes to the whole screen
                        // by default. Adjust that to the screen's working area instead.
                        var style = GetStyle();
                        if (!style.HasAllFlags(WindowStyles.WS_CAPTION | WindowStyles.WS_THICKFRAME) &&
                            Screen.ScreenFromHwnd(Hwnd, MONITOR.MONITOR_DEFAULTTONEAREST) is { } screen)
                        {
                            var maximizedRect = GetCaptionlessMaximizedRect(style, screen.WorkingArea);
                            // We aren't changing ptMaxPosition because its coordinates must always target the primary screen.
                            // We can't do that, since the work area might not be the same for all screens.
                            // Instead, only set the desired max size here.
                            // WM_WINDOWPOSCHANGING moves the window to the correct position.
                            mmi.ptMaxSize.X = maximizedRect.Width;
                            mmi.ptMaxSize.Y = maximizedRect.Height;
                        }

                        if (_minSize.Width > 0)
                        {
                            mmi.ptMinTrackSize.X =
                                (int)((_minSize.Width * RenderScaling) + BorderThickness.Left + BorderThickness.Right);
                        }

                        if (_minSize.Height > 0)
                        {
                            mmi.ptMinTrackSize.Y =
                                (int)((_minSize.Height * RenderScaling) + BorderThickness.Top + BorderThickness.Bottom);
                        }

                        if (!double.IsInfinity(_maxSize.Width) && _maxSize.Width > 0)
                        {
                            mmi.ptMaxTrackSize.X =
                                (int)((_maxSize.Width * RenderScaling) + BorderThickness.Left + BorderThickness.Right);
                        }

                        if (!double.IsInfinity(_maxSize.Height) && _maxSize.Height > 0)
                        {
                            mmi.ptMaxTrackSize.Y =
                                (int)((_maxSize.Height * RenderScaling) + BorderThickness.Top + BorderThickness.Bottom);
                        }

                        Marshal.StructureToPtr(mmi, lParam, true);
                        return IntPtr.Zero;
                    }

                case WindowsMessage.WM_WINDOWPOSCHANGING:
                    {
                        var pos = (WINDOWPOS*)lParam;
                        var style = GetStyle();
                        var flags = (SetWindowPosFlags)pos->flags;

                        // A window without a caption (i.e. None and BorderOnly decorations) maximizes to the whole screen
                        // by default. Adjust that to the screen's working area instead.
                        if (!style.HasAllFlags(WindowStyles.WS_CAPTION | WindowStyles.WS_THICKFRAME) &&
                            style.HasAllFlags(WindowStyles.WS_MAXIMIZE) &&
                            !_isFullScreenActive &&
                            !flags.HasAllFlags(SetWindowPosFlags.SWP_NOMOVE | SetWindowPosFlags.SWP_NOSIZE))
                        {
                            GetWindowPlacement(Hwnd, out var placement);

                            // Prefer ScreenFromRect with the window's restored bounds.
                            // If the window was minimized, ScreenFromHwnd won't return the correct monitor at this point.
                            var screen = Screen.ScreenFromRect(placement.NormalPosition.ToPixelRect())
                                ?? Screen.ScreenFromHwnd(Hwnd, MONITOR.MONITOR_DEFAULTTONEAREST);

                            if (screen is not null)
                            {
                                var maximizedRect = GetCaptionlessMaximizedRect(style, screen.WorkingArea);
                                pos->x = maximizedRect.X;
                                pos->y = maximizedRect.Y;
                                pos->cx = maximizedRect.Width;
                                pos->cy = maximizedRect.Height;
                                return IntPtr.Zero;
                            }
                        }
                        break;
                    }

                case WindowsMessage.WM_SETFOCUS:
                    // A pending dead key can come from another window or process, where this window never saw its
                    // WM_DEADCHAR. Ending it keeps _deadCharPending in sync with the kernel.
                    KeyInterop.EndPendingDeadKey(GetKeyboardLayout(0));
                    _deadCharPending = false;
                    break;

                case WindowsMessage.WM_KILLFOCUS:
                    if (Imm32InputMethod.Current.IsComposing)
                    {
                        _killFocusRequested = true;
                    }
                    else
                    {
                        LostFocus?.Invoke();
                    }

                    break;

                case WindowsMessage.WM_INPUTLANGCHANGE:
                    {
                        _deadCharPending = false;
                        UpdateInputMethod(lParam);
                        // A layout added after startup has no table yet. Build it before the first key in that
                        // layout, which can be a dead key.
                        KeyboardLayoutTable.Get(lParam);
                        // call DefWindowProc to pass to all children
                        break;
                    }
                case WindowsMessage.WM_IME_SETCONTEXT:
                    {
                        unchecked
                        {
                            DefWindowProc(Hwnd, msg, wParam, lParam & ~(nint)ISC_SHOWUICOMPOSITIONWINDOW);
                        }

                        UpdateInputMethod(GetKeyboardLayout(0));

                        return IntPtr.Zero;
                    }
                case WindowsMessage.WM_IME_COMPOSITION:
                    {
                        Imm32InputMethod.Current.HandleComposition(wParam, lParam, timestamp);

                        break;
                    }
                case WindowsMessage.WM_IME_SELECT:
                    break;
                case WindowsMessage.WM_IME_CHAR:
                case WindowsMessage.WM_IME_COMPOSITIONFULL:
                case WindowsMessage.WM_IME_CONTROL:
                case WindowsMessage.WM_IME_KEYDOWN:
                case WindowsMessage.WM_IME_KEYUP:
                    break;
                case WindowsMessage.WM_IME_NOTIFY:
                    // Trace only; candidate windows and status stay system-handled.
                    Imm32InputMethod.Current.HandleNotify(wParam);
                    break;
                case WindowsMessage.WM_IME_REQUEST:
                    if (Imm32InputMethod.Current.HandleImeRequest(wParam, lParam, out var imeResult))
                    {
                        return imeResult;
                    }
                    break;
                case WindowsMessage.WM_IME_STARTCOMPOSITION:
                    {
                        Imm32InputMethod.Current.HandleCompositionStart();

                        return IntPtr.Zero;
                    }
                case WindowsMessage.WM_IME_ENDCOMPOSITION:
                    {
                        Imm32InputMethod.Current.HandleCompositionEnd(timestamp);

                        if (_killFocusRequested)
                        {
                            LostFocus?.Invoke();

                            _killFocusRequested = false;
                        }

                        return IntPtr.Zero;
                    }
                case WindowsMessage.WM_GETOBJECT:
                    if ((long)lParam == uiaRootObjectId && _owner?.FocusRoot is Control control)
                    {
                        var peer = ControlAutomationPeer.CreatePeerForElement(control);
                        var node = AutomationNode.GetOrCreate(peer);
                        return UiaCoreProviderApi.UiaReturnRawElementProvider(_hwnd, wParam, lParam, node);
                    }
                    break;
                case WindowsMessage.WM_WINDOWPOSCHANGED:
                    var winPos = Marshal.PtrToStructure<WINDOWPOS>(lParam);
                    if ((winPos.flags & (uint)SetWindowPosFlags.SWP_SHOWWINDOW) != 0)
                    {
                        OnShowHideMessage(true);
                    }
                    else if ((winPos.flags & (uint)SetWindowPosFlags.SWP_HIDEWINDOW) != 0)
                    {
                        OnShowHideMessage(false);
                    }
                    break;
            }

#if USE_MANAGED_DRAG
            if (_managedDrag.PreprocessInputEvent(ref e))
                return UnmanagedMethods.DefWindowProc(hWnd, msg, wParam, lParam);
#endif

            if (shouldTakeFocus)
            {
                SetFocus(_hwnd);
            }

            if (e != null && Input != null)
            {
                Input(e);

                if (message is WindowsMessage.WM_KEYDOWN or WindowsMessage.WM_SYSKEYDOWN
                    && e is RawKeyEventArgs keyDownArgs)
                {
                    if (keyDownArgs.Key == Key.ImeProcessed)
                    {
                        _ignoreWmChar = true;
                    }
                    else if (keyDownArgs.KeyText is { } pairedText)
                    {
                        // The WM_CHAR/WM_SYSCHAR messages of this key were already removed from the queue
                        if (!e.Handled)
                        {
                            if (message == WindowsMessage.WM_KEYDOWN)
                                RaisePairedTextInput(timestamp, pairedText);
                            else
                            {
                                // DefWindowProc turns WM_SYSCHAR into SC_KEYMENU (e.g. Alt+Space opens the system menu)
                                foreach (var c in pairedText)
                                    DefWindowProc(hWnd, (uint)WindowsMessage.WM_SYSCHAR, (IntPtr)c, lParam);
                            }
                        }
                    }
                    else
                    {
                        // Handling a WM_KEYDOWN/WM_SYSKEYDOWN message should cause the subsequent
                        // WM_CHAR/WM_SYSCHAR message to be ignored. This should be safe to do as these
                        // should only be produced in response to the call to TranslateMessage/DispatchMessage
                        // after a WM_KEYDOWN/WM_SYSKEYDOWN is handled.
                        _ignoreWmChar = e.Handled;
                    }

                    // Ctrl+Backspace is not an IME key, so the IME never offers reconversion for it. Drive it
                    // ourselves when the application has no use for the key and there is a selection the active
                    // IME can reconvert: through the TSF function provider when TSF owns the focus, through the
                    // IMM reconvert-string path otherwise.
                    if (!e.Handled
                        && message == WindowsMessage.WM_KEYDOWN
                        && keyDownArgs is { Key: Key.Back, Modifiers: RawInputModifiers.Control }
                        && (TsfThreadManager.Existing?.TryReconvert() == true
                            || Imm32InputMethod.Current.TryReconvert()))
                    {
                        _ignoreWmChar = true;
                        return IntPtr.Zero;
                    }
                }

                if (s_intermediatePointsPooledList.Count > 0)
                {
                    s_intermediatePointsPooledList.Dispose();
                }

                // A drag waiting on the emulated mouse button needs the default handling that produces it.
                var awaitingDragMessage = _dragRequestedFromPointer
                    && message is WindowsMessage.WM_POINTERDOWN or WindowsMessage.WM_NCPOINTERDOWN;

                _dragRequestedFromPointer = false;

                if (e.Handled && !awaitingDragMessage)
                {
                    return IntPtr.Zero;
                }
            }

            return DefWindowProc(hWnd, msg, wParam, lParam);
        }


        /// <summary>
        /// Gets the expected maximized rect for a window without a caption.
        /// </summary>
        private PixelRect GetCaptionlessMaximizedRect(WindowStyles style, PixelRect workingArea)
        {
            var x = workingArea.X;
            var y = workingArea.Y;
            var cx = workingArea.Width;
            var cy = workingArea.Height;

            var adjuster = CreateWindowRectAdjuster();
            var borderThickness = new RECT();

            var adjustedStyle = style & ~WindowStyles.WS_CAPTION;

            if (style.HasAllFlags(WindowStyles.WS_BORDER))
                adjustedStyle |= WindowStyles.WS_BORDER;

            if (style.HasAllFlags(WindowStyles.WS_CAPTION))
                adjustedStyle |= WindowStyles.WS_THICKFRAME;

            adjuster.Adjust(ref borderThickness, adjustedStyle, 0);

            x += borderThickness.left;
            y += borderThickness.top;
            cx += -borderThickness.left + borderThickness.right;
            cy += -borderThickness.top + borderThickness.bottom;

            return new PixelRect(x, y, cx, cy);
        }

        internal bool IsOurWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero)
                return false;

            if (hwnd == _hwnd)
                return true;

            return IsOurWindowGlobal(hwnd);
        }

        internal static bool IsOurWindowGlobal(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero)
                return false;

            lock (s_instances)
                for (int i = 0; i < s_instances.Count; i++)
                    if (s_instances[i]._hwnd == hwnd)
                        return true;

            return false;
        }

        private void OnShowHideMessage(bool shown)
        {
            _shown = shown;

            if (_isClientAreaExtended)
            {
                ExtendClientArea();
            }
        }

        private Lazy<IReadOnlyList<RawPointerPoint>?>? CreateLazyIntermediatePoints(POINTER_INFO info)
        {
            var historyCount = Math.Min((int)info.historyCount, MaxPointerHistorySize);
            if (historyCount > 1)
            {
                return new Lazy<IReadOnlyList<RawPointerPoint>?>(() =>
                {
                    s_intermediatePointsPooledList.Clear();
                    s_intermediatePointsPooledList.Capacity = historyCount;

                    // Pointers in history are ordered from newest to oldest, so we need to reverse iteration.
                    // Also we skip the newest pointer, because original event arguments already contains it.

                    if (info.pointerType == PointerInputType.PT_TOUCH)
                    {
                        s_historyTouchInfos ??= new POINTER_TOUCH_INFO[MaxPointerHistorySize];
                        if (GetPointerTouchInfoHistory(info.pointerId, ref historyCount, s_historyTouchInfos))
                        {
                            for (int i = historyCount - 1; i >= 1; i--)
                            {
                                var historyTouchInfo = s_historyTouchInfos[i];
                                s_intermediatePointsPooledList.Add(CreateRawPointerPoint(historyTouchInfo));
                            }
                        }
                    }
                    else if (info.pointerType == PointerInputType.PT_PEN)
                    {
                        s_historyPenInfos ??= new POINTER_PEN_INFO[MaxPointerHistorySize];
                        if (GetPointerPenInfoHistory(info.pointerId, ref historyCount, s_historyPenInfos))
                        {
                            for (int i = historyCount - 1; i >= 1; i--)
                            {
                                var historyPenInfo = s_historyPenInfos[i];
                                s_intermediatePointsPooledList.Add(CreateRawPointerPoint(historyPenInfo));
                            }
                        }
                    }
                    else
                    {
                        s_historyInfos ??= new POINTER_INFO[MaxPointerHistorySize];
                        // Currently Windows does not return history info for mouse input, but we handle it just for case.
                        if (GetPointerInfoHistory(info.pointerId, ref historyCount, s_historyInfos))
                        {
                            for (int i = historyCount - 1; i >= 1; i--)
                            {
                                var historyInfo = s_historyInfos[i];
                                s_intermediatePointsPooledList.Add(CreateRawPointerPoint(historyInfo));
                            }
                        }
                    }
                    return s_intermediatePointsPooledList;
                });
            }

            return null;
        }

        private unsafe IReadOnlyList<RawPointerPoint> CreateIntermediatePoints(MOUSEMOVEPOINT movePoint,
            MOUSEMOVEPOINT prevMovePoint)
        {
            // To understand some of this code, please check MS docs:
            // https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getmousemovepointsex#remarks

            s_mouseHistoryInfos ??= new MOUSEMOVEPOINT[64];

            fixed (MOUSEMOVEPOINT* movePoints = s_mouseHistoryInfos)
            {
                var movePointCopy = movePoint;
                movePointCopy.time = 0; // empty "time" as otherwise WinAPI will always fail

                int pointsCount = GetMouseMovePointsEx(
                    (uint)(Marshal.SizeOf(movePointCopy)),
                    &movePointCopy, movePoints, s_mouseHistoryInfos.Length,
                    1);

                // GetMouseMovePointsEx can return -1 if point wasn't found or there is so beeg delay that original points were erased from the buffer.
                if (pointsCount <= 1)
                    return Array.Empty<RawPointerPoint>();

                s_intermediatePointsPooledList.Clear();
                s_sortedPoints.Clear();

                s_sortedPoints.Capacity = pointsCount;

                for (int i = 0; i < pointsCount; i++)
                {
                    var mp = movePoints[i];

                    var x = mp.x > 32767 ? mp.x - 65536 : mp.x;
                    var y = mp.y > 32767 ? mp.y - 65536 : mp.y;

                    if (mp.time <= prevMovePoint.time || mp.time >= movePoint.time)
                        continue;

                    s_sortedPoints.Add(new InternalPoint
                    {
                        Time = mp.time,
                        Pt = new PixelPoint(x, y)
                    });
                }

                // sorting is required to ensure points are in order from oldest to newest
                s_sortedPoints.Sort(static (a, b) => a.Time.CompareTo(b.Time));

                foreach (var p in s_sortedPoints)
                {
                    var client = PointToClient(p.Pt);

                    s_intermediatePointsPooledList.Add(new RawPointerPoint
                    {
                        Position = client
                    });
                }

                return s_intermediatePointsPooledList;
            }

        }

        private RawPointerEventArgs CreatePointerArgs(IInputDevice device, ulong timestamp, RawPointerEventType eventType, RawPointerPoint point, RawInputModifiers modifiers, uint rawPointerId)
        {
            return device is TouchDevice
                ? new RawTouchEventArgs(device, timestamp, Owner, eventType, point, modifiers, rawPointerId)
                : new RawPointerEventArgs(device, timestamp, Owner, eventType, point, modifiers)
                {
                    RawPointerId = rawPointerId
                };
        }

        private void GetDevicePointerInfo(IntPtr wParam,
            out IPointerDevice device, out POINTER_INFO info, out RawPointerPoint point,
            out RawInputModifiers modifiers, ref uint timestamp)
        {
            var pointerId = (uint)(ToInt32(wParam) & 0xFFFF);
            GetPointerType(pointerId, out var type);

            modifiers = default;

            switch (type)
            {
                case PointerInputType.PT_PEN:
                    device = _penDevice;
                    GetPointerPenInfo(pointerId, out var penInfo);
                    info = penInfo.pointerInfo;
                    point = CreateRawPointerPoint(penInfo);
                    if (penInfo.penFlags.HasFlag(PenFlags.PEN_FLAGS_BARREL))
                    {
                        modifiers |= RawInputModifiers.PenBarrelButton;
                    }
                    if (penInfo.penFlags.HasFlag(PenFlags.PEN_FLAGS_ERASER))
                    {
                        modifiers |= RawInputModifiers.PenEraser;
                    }
                    if (penInfo.penFlags.HasFlag(PenFlags.PEN_FLAGS_INVERTED))
                    {
                        modifiers |= RawInputModifiers.PenInverted;
                    }
                    break;
                case PointerInputType.PT_TOUCH:
                    device = _touchDevice;
                    GetPointerTouchInfo(pointerId, out var touchInfo);
                    info = touchInfo.pointerInfo;
                    point = CreateRawPointerPoint(touchInfo);
                    break;
                default:
                    device = _mouseDevice;
                    GetPointerInfo(pointerId, out info);
                    point = CreateRawPointerPoint(info);
                    break;
            }

            if (info.dwTime != 0)
            {
                timestamp = info.dwTime;
            }

            modifiers |= GetInputModifiers(info.pointerFlags);
        }

        private RawPointerPoint CreateRawPointerPoint(POINTER_INFO pointerInfo)
        {
            var point = PointToClient(new PixelPoint(pointerInfo.ptPixelLocationX, pointerInfo.ptPixelLocationY));
            return new RawPointerPoint
            {
                Position = point
            };
        }
        private RawPointerPoint CreateRawPointerPoint(POINTER_TOUCH_INFO info)
        {
            var himetricLocation = GetHimetricLocation(info.pointerInfo);
            var point = PointToClient(himetricLocation);

            var pointerPoint = new RawPointerPoint
            {
                Position = point,
                // POINTER_PEN_INFO.pressure is normalized to a range between 0 and 1024, with 512 as a default.
                // But in our API we use range from 0.0 to 1.0.
                Pressure = info.pressure / 1024f,
            };

            // See https://learn.microsoft.com/en-us/windows/win32/inputmsg/touch-mask-constants
            // > TOUCH_MASK_CONTACTAREA: rcContact of the POINTER_TOUCH_INFO structure is valid.
            if ((info.touchMask & TouchMask.TOUCH_MASK_CONTACTAREA) != 0)
            {
                // See https://learn.microsoft.com/en-us/windows/win32/api/winuser/ns-winuser-pointer_touch_info
                // > The predicted screen coordinates of the contact area, in pixels. By default, if the device does not report a contact area, this field defaults to a 0-by-0 rectangle centered around the pointer location.
                var leftTopPixelPoint =
                    new PixelPoint(info.rcContactLeft, info.rcContactTop);
                var leftTopPosition = PointToClient(leftTopPixelPoint);

                var bottomRightPixelPoint =
                    new PixelPoint(info.rcContactRight, info.rcContactBottom);
                var bottomRightPosition = PointToClient(bottomRightPixelPoint);

                // Why not use ptPixelLocationX and ptPixelLocationY to as leftTopPosition?
                // Because ptPixelLocationX and ptPixelLocationY will be the center of the contact area.
                pointerPoint.ContactRect = new Rect(leftTopPosition, bottomRightPosition);
            }

            return pointerPoint;
        }
        private RawPointerPoint CreateRawPointerPoint(POINTER_PEN_INFO info)
        {
            var himetricLocation = GetHimetricLocation(info.pointerInfo);
            var point = PointToClient(himetricLocation);
            return new RawPointerPoint
            {
                Position = point,
                // POINTER_PEN_INFO.pressure is normalized to a range between 0 and 1024, with 512 as a default.
                // But in our API we use range from 0.0 to 1.0.
                Pressure = info.pressure / 1024f,
                Twist = info.rotation,
                XTilt = info.tiltX,
                YTilt = info.tiltY
            };
        }

        private static RawPointerEventType GetEventType(WindowsMessage message, POINTER_INFO info)
        {
            var isTouch = info.pointerType == PointerInputType.PT_TOUCH;
            if (info.pointerFlags.HasFlag(PointerFlags.POINTER_FLAG_CANCELED))
            {
                return isTouch ? RawPointerEventType.TouchCancel : RawPointerEventType.CancelCapture;
            }

            var eventType = ToEventType(info.ButtonChangeType, isTouch);
            if (eventType == RawPointerEventType.LeftButtonDown &&
                message == WindowsMessage.WM_NCPOINTERDOWN)
            {
                eventType = RawPointerEventType.NonClientLeftButtonDown;
            }

            return eventType;
        }

        private static RawPointerEventType ToEventType(PointerButtonChangeType type, bool isTouch)
        {
            return type switch
            {
                PointerButtonChangeType.POINTER_CHANGE_FIRSTBUTTON_DOWN when isTouch => RawPointerEventType.TouchBegin,
                PointerButtonChangeType.POINTER_CHANGE_FIRSTBUTTON_DOWN when !isTouch => RawPointerEventType.LeftButtonDown,
                PointerButtonChangeType.POINTER_CHANGE_SECONDBUTTON_DOWN => RawPointerEventType.RightButtonDown,
                PointerButtonChangeType.POINTER_CHANGE_THIRDBUTTON_DOWN => RawPointerEventType.MiddleButtonDown,
                PointerButtonChangeType.POINTER_CHANGE_FOURTHBUTTON_DOWN => RawPointerEventType.XButton1Down,
                PointerButtonChangeType.POINTER_CHANGE_FIFTHBUTTON_DOWN => RawPointerEventType.XButton2Down,

                PointerButtonChangeType.POINTER_CHANGE_FIRSTBUTTON_UP when isTouch => RawPointerEventType.TouchEnd,
                PointerButtonChangeType.POINTER_CHANGE_FIRSTBUTTON_UP when !isTouch => RawPointerEventType.LeftButtonUp,
                PointerButtonChangeType.POINTER_CHANGE_SECONDBUTTON_UP => RawPointerEventType.RightButtonUp,
                PointerButtonChangeType.POINTER_CHANGE_THIRDBUTTON_UP => RawPointerEventType.MiddleButtonUp,
                PointerButtonChangeType.POINTER_CHANGE_FOURTHBUTTON_UP => RawPointerEventType.XButton1Up,
                PointerButtonChangeType.POINTER_CHANGE_FIFTHBUTTON_UP => RawPointerEventType.XButton2Up,
                _ when isTouch => RawPointerEventType.TouchUpdate,
                _ => RawPointerEventType.Move
            };
        }

        private void UpdateInputMethod(IntPtr hkl)
        {
            // note: for non-ime language, also create it so that emoji panel tracks cursor
            var langid = LGID(hkl);

            if (langid == _langid && Imm32InputMethod.Current.Hwnd == Hwnd)
            {
                return;
            }

            _langid = langid;

            Imm32InputMethod.Current.SetLanguageAndWindow(this, Hwnd, hkl);
        }

        // GetPointerDeviceRects is part of the WM_POINTER API (Windows 8+) but is not implemented
        // by Wine/Proton. Probe once and fall back to the integer pixel location when missing,
        // otherwise the P/Invoke throws EntryPointNotFoundException for every pointer message.
        // See https://github.com/AvaloniaUI/Avalonia/issues/21081.
        private static readonly bool s_isGetPointerDeviceRectsAvailable = ProbeGetPointerDeviceRects();

        private static bool ProbeGetPointerDeviceRects()
        {
            var user32 = LoadLibrary("user32.dll");
            return user32 != IntPtr.Zero
                && GetProcAddress(user32, nameof(GetPointerDeviceRects)) != IntPtr.Zero;
        }

        /// <summary>
        /// Get the location of the pointer in screen coordinates with HIMETRIC sub-pixel precision
        /// when supported, falling back to the integer pixel location on platforms that do not
        /// implement <c>GetPointerDeviceRects</c> (e.g. Wine/Proton).
        /// </summary>
        /// <param name="info">The pointer info.</param>
        /// <returns>The pointer location in screen pixels.</returns>
        private Point GetHimetricLocation(POINTER_INFO info)
        {
            if (!s_isGetPointerDeviceRectsAvailable)
            {
                return new Point(info.ptPixelLocationX, info.ptPixelLocationY);
            }

            GetPointerDeviceRects(info.sourceDevice, out var pointerDeviceRect, out var displayRect);
            var himetricLocation = new Point(
                info.ptHimetricLocationRawX * displayRect.Width / (double)pointerDeviceRect.Width + displayRect.left,
                info.ptHimetricLocationRawY * displayRect.Height / (double)pointerDeviceRect.Height + displayRect.top);
            return himetricLocation;
        }

        private static int ToInt32(IntPtr ptr)
        {
            if (IntPtr.Size == 4)
                return ptr.ToInt32();

            return (int)(ptr.ToInt64() & 0xffffffff);
        }

        private static int HighWord(int param) => param >> 16;

        private static SysCommands GetSysCommand(IntPtr wParam) => (SysCommands)(ToInt32(wParam) & 0xfff0);

        private Point DipFromLParam(IntPtr lParam)
        {
            return new Point((short)(ToInt32(lParam) & 0xffff), (short)(ToInt32(lParam) >> 16)) / RenderScaling;
        }

        private static PixelPoint PointFromLParam(IntPtr lParam)
        {
            return new PixelPoint((short)(ToInt32(lParam) & 0xffff), (short)(ToInt32(lParam) >> 16));
        }

        private bool ShouldIgnoreTouchEmulatedMessage()
        {
            // Note: GetMessageExtraInfo doesn't work with WM_POINTER events.

            // MI_WP_SIGNATURE
            // https://docs.microsoft.com/en-us/windows/win32/tablet/system-events-and-mouse-messages
            const long marker = 0xFF515700L;

            var info = GetMessageExtraInfo().ToInt64();
            return (info & marker) == marker;
        }

        private static RawInputModifiers GetMouseModifiers(IntPtr wParam)
        {
            var keys = (ModifierKeys)ToInt32(wParam);
            return GetInputModifiers(keys);
        }

        private static RawInputModifiers GetInputModifiers(ModifierKeys keys)
        {
            var modifiers = WindowsKeyboardDevice.Instance.Modifiers;

            if (keys.HasAllFlags(ModifierKeys.MK_LBUTTON))
            {
                modifiers |= RawInputModifiers.LeftMouseButton;
            }

            if (keys.HasAllFlags(ModifierKeys.MK_RBUTTON))
            {
                modifiers |= RawInputModifiers.RightMouseButton;
            }

            if (keys.HasAllFlags(ModifierKeys.MK_MBUTTON))
            {
                modifiers |= RawInputModifiers.MiddleMouseButton;
            }

            if (keys.HasAllFlags(ModifierKeys.MK_XBUTTON1))
            {
                modifiers |= RawInputModifiers.XButton1MouseButton;
            }

            if (keys.HasAllFlags(ModifierKeys.MK_XBUTTON2))
            {
                modifiers |= RawInputModifiers.XButton2MouseButton;
            }

            return modifiers;
        }

        private static RawInputModifiers GetInputModifiers(PointerFlags flags)
        {
            var modifiers = WindowsKeyboardDevice.Instance.Modifiers;

            if (flags.HasAllFlags(PointerFlags.POINTER_FLAG_FIRSTBUTTON))
            {
                modifiers |= RawInputModifiers.LeftMouseButton;
            }

            if (flags.HasAllFlags(PointerFlags.POINTER_FLAG_SECONDBUTTON))
            {
                modifiers |= RawInputModifiers.RightMouseButton;
            }

            if (flags.HasAllFlags(PointerFlags.POINTER_FLAG_THIRDBUTTON))
            {
                modifiers |= RawInputModifiers.MiddleMouseButton;
            }

            if (flags.HasAllFlags(PointerFlags.POINTER_FLAG_FOURTHBUTTON))
            {
                modifiers |= RawInputModifiers.XButton1MouseButton;
            }

            if (flags.HasAllFlags(PointerFlags.POINTER_FLAG_FIFTHBUTTON))
            {
                modifiers |= RawInputModifiers.XButton2MouseButton;
            }

            return modifiers;
        }

        private RawKeyEventArgs? TryCreateKeyDownEventArgs(ulong timestamp, IntPtr wParam, IntPtr lParam, bool isSystemKey)
        {
            var virtualKey = ToInt32(wParam);
            var keyData = ToInt32(lParam);
            var key = KeyInterop.KeyFromVirtualKey(virtualKey, keyData);
            var physicalKey = KeyInterop.PhysicalKeyFromVirtualKey(virtualKey, keyData);

            if ((key == Key.None && physicalKey == PhysicalKey.None)
                || virtualKey is (int)VirtualKeyStates.VK_PROCESSKEY or (int)VirtualKeyStates.VK_PACKET)
            {
                // No pairing: the chars of this key stay in the queue for the WM_CHAR handler
                return TryCreateRawKeyEventArgs(RawKeyEventType.KeyDown, timestamp, wParam, lParam, !isSystemKey);
            }

            var keyText = TakePairedChars(isSystemKey, keyData, out var deadChar);
            var isControlOrAlt = GetKeyState((int)VirtualKeyStates.VK_CONTROL) < 0
                                 || GetKeyState((int)VirtualKeyStates.VK_MENU) < 0;

            string? keySymbol, alternateKeyText;
            if (isSystemKey)
            {
                // No ToUnicodeEx call during WM_SYSKEYDOWN: it breaks the keyboard state.
                keySymbol = KeyInterop.GetKeySymbolFromVirtualKey(virtualKey);
                alternateKeyText = KeyInterop.IsPrintable(keyText) ?
                    keyText :
                    KeyInterop.GetTextIgnoringControlAndAlt(virtualKey);
            }
            else if (!isControlOrAlt)
            {
                keySymbol = KeyInterop.GetKeySymbol(virtualKey, keyData, out alternateKeyText);
            }
            else
            {
                // The paired chars are the result of the full-state translation, so KeySymbol doesn't need
                // another ToUnicodeEx call. At most one call per key event keeps the dead-key state intact
                // on Windows versions that ignore the "do not change keyboard state" flag.
                keySymbol = deadChar ?? KeyInterop.FilterKeySymbol(keyText);
                alternateKeyText = KeyInterop.IsPrintable(keyText) ?
                    keyText :
                    KeyInterop.GetTextIgnoringControlAndAlt(virtualKey);
            }

            // A dead key produces no text by itself, and the translation above sees the dead state that
            // TranslateMessage already set, so it reports the char twice
            if (deadChar != null)
                alternateKeyText = deadChar;

            // A key that produces text uses a pending dead key. If that text is printable, the key is masked, so that
            // it can't match any gesture. Keys like Enter produce the dead char and a control char, and stay unmasked.
            // Ctrl chords that produce only control chars leave the dead key pending.
            if (keyText != null)
            {
                var isPrintable = KeyInterop.IsPrintable(keyText);
                if (_deadCharPending && isPrintable && !isSystemKey)
                    key = Key.DeadCharProcessed;
                if (isPrintable || !isControlOrAlt)
                    _deadCharPending = false;
            }

            return new RawKeyEventArgs(
                WindowsKeyboardDevice.Instance,
                timestamp,
                Owner,
                RawKeyEventType.KeyDown,
                key,
                WindowsKeyboardDevice.Instance.Modifiers,
                physicalKey,
                keySymbol)
            {
                KeyText = keyText,
                AlternateKeyText = alternateKeyText,
                ConsumedModifiers = KeyInterop.GetConsumedModifiers(virtualKey, WindowsKeyboardDevice.Instance.Modifiers),
                PlatformKeyInfo = KeyInterop.GetPlatformKeyInfo(virtualKey, keyData)
            };
        }

        /// <summary>
        /// Removes the WM_CHAR (or WM_SYSCHAR) messages that TranslateMessage posted for the key down being
        /// processed, and returns their text. A pending WM_DEADCHAR stays in the queue for DefWindowProc.
        /// </summary>
        private string? TakePairedChars(bool isSystemKey, int keyData, out string? deadChar)
        {
            const uint pmNoRemove = 0x0;
            const uint pmRemove = 0x1;
            // PM_QS_* filters would keep sent messages from being dispatched here, but they also skip the chars that
            // TranslateMessage queued
            const uint flags = 0x2; // PM_NOYIELD
            const int maxChars = 16;

            var charMessage = (uint)(isSystemKey ? WindowsMessage.WM_SYSCHAR : WindowsMessage.WM_CHAR);
            var deadCharMessage = (uint)(isSystemKey ? WindowsMessage.WM_SYSDEADCHAR : WindowsMessage.WM_DEADCHAR);
            var scanCode = KeyInterop.GetNativeScanCode(keyData);

            deadChar = null;

            if (PeekMessage(out var msg, _hwnd, deadCharMessage, deadCharMessage, pmNoRemove | flags)
                && KeyInterop.GetNativeScanCode(ToInt32(msg.lParam)) == scanCode)
            {
                deadChar = new string((char)ToInt32(msg.wParam), 1);
                _deadCharPending = true;
                return null;
            }

            // Scan codes are compared so that chars posted by other means are not attached to this key.
            // Surrogate pairs and ligature keys produce several messages.
            System.Text.StringBuilder? text = null;
            while ((text?.Length ?? 0) < maxChars
                   && PeekMessage(out msg, _hwnd, charMessage, charMessage, pmNoRemove | flags)
                   && KeyInterop.GetNativeScanCode(ToInt32(msg.lParam)) == scanCode)
            {
                PeekMessage(out msg, _hwnd, charMessage, charMessage, pmRemove | flags);
                (text ??= new System.Text.StringBuilder()).Append((char)ToInt32(msg.wParam));
            }

            return text?.ToString();
        }

        private void RaisePairedTextInput(ulong timestamp, string text)
        {
            if (Imm32InputMethod.Current.IsComposing || Input == null)
                return;

            var filtered = new System.Text.StringBuilder(text.Length);
            foreach (var c in text)
            {
                if (!KeyInterop.IsControlChar(c))
                    filtered.Append(c);
            }

            if (filtered.Length > 0)
                Input(new RawTextInputEventArgs(WindowsKeyboardDevice.Instance, timestamp, Owner, filtered.ToString()));
        }

        private RawKeyEventArgs? TryCreateRawKeyEventArgs(RawKeyEventType eventType, ulong timestamp, IntPtr wParam, IntPtr lParam, bool useKeySymbol)
        {
            var virtualKey = ToInt32(wParam);
            var keyData = ToInt32(lParam);
            var key = KeyInterop.KeyFromVirtualKey(virtualKey, keyData);
            var physicalKey = KeyInterop.PhysicalKeyFromVirtualKey(virtualKey, keyData);

            // Avoid calling GetKeySymbol() for WM_SYSKEYDOWN/UP:
            // it ultimately calls ToUnicodeEx, which corrupts keyboard state for system key events.
            // Use MapVirtualKey-based fallback instead — it's layout-aware without touching keyboard state.
            var keySymbol = useKeySymbol
                ? KeyInterop.GetKeySymbol(virtualKey, keyData)
                : KeyInterop.GetKeySymbolFromVirtualKey(virtualKey);

            if (key == Key.None && physicalKey == PhysicalKey.None && string.IsNullOrWhiteSpace(keySymbol))
                return null;

            return new RawKeyEventArgs(
                WindowsKeyboardDevice.Instance,
                timestamp,
                Owner,
                eventType,
                key,
                WindowsKeyboardDevice.Instance.Modifiers,
                physicalKey,
                keySymbol)
            {
                PlatformKeyInfo = KeyInterop.GetPlatformKeyInfo(virtualKey, keyData)
            };
        }
    }
}
