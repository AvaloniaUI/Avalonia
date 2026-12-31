using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Wayland.Server.Persistent;

namespace Avalonia.Wayland;

partial class WindowBaseImpl
{
    partial class Sink
    {
        private Point ToClientPoint(Point position) => new(position.X / Parent.DesktopScaling, position.Y / Parent.DesktopScaling);

        void IWSurfaceEventSink.OnPointerEnter(ulong timestamp, uint serial, Point position)
        {
            if (InputRoot is null)
                return;
            ScheduleInput(new RawPointerEventArgs(Mouse, timestamp, InputRoot,
                RawPointerEventType.Move, ToClientPoint(position), RawInputModifiers.None));
        }

        void IWSurfaceEventSink.OnPointerLeave(uint serial)
        {
            if (InputRoot is null)
                return;
            ScheduleInput(new RawPointerEventArgs(Mouse, 0, InputRoot,
                RawPointerEventType.LeaveWindow, new Point(), RawInputModifiers.None));
        }

        void IWSurfaceEventSink.OnPointerMotion(ulong timestamp, Point position, RawInputModifiers modifiers)
        {
            if (InputRoot is null)
                return;
            ScheduleInput(new RawPointerEventArgs(Mouse, timestamp, InputRoot,
                RawPointerEventType.Move, ToClientPoint(position), modifiers));
        }

        void IWSurfaceEventSink.OnPointerButton(ulong timestamp, uint serial, RawPointerEventType type,
            RawInputModifiers modifiers, Point position, object? platformCookie)
        {
            if (InputRoot is null)
                return;
            ScheduleInput(new RawPointerEventArgs(Mouse, timestamp, InputRoot,
                type, ToClientPoint(position), modifiers) { PlatformInputEventCookie = platformCookie });
        }

        void IWSurfaceEventSink.OnPointerAxis(ulong timestamp, Vector delta,
            PointerWheelPlatformDeltaInfo platformDeltaInfo, RawInputModifiers modifiers, Point position)
        {
            if (InputRoot is null)
                return;
            ScheduleInput(new RawMouseWheelEventArgs(Mouse, timestamp, InputRoot,
                ToClientPoint(position), delta, modifiers)
            {
                PlatformDeltaInfo = platformDeltaInfo
            });
        }

        void IWSurfaceEventSink.OnTouchDown(ulong timestamp, int touchId, Point position, object? platformCookie)
        {
            if (InputRoot is null)
                return;
            ScheduleInput(new RawTouchEventArgs(Touch, timestamp, InputRoot,
                    RawPointerEventType.TouchBegin, ToClientPoint(position), RawInputModifiers.None, touchId)
                { PlatformInputEventCookie = platformCookie });
        }

        void IWSurfaceEventSink.OnTouchMove(ulong timestamp, int touchId, Point position)
        {
            if (InputRoot is null)
                return;
            ScheduleInput(new RawTouchEventArgs(Touch, timestamp, InputRoot,
                RawPointerEventType.TouchUpdate, ToClientPoint(position), RawInputModifiers.None, touchId));
        }

        void IWSurfaceEventSink.OnTouchUp(ulong timestamp, int touchId, Point position)
        {
            if (InputRoot is null)
                return;
            ScheduleInput(new RawTouchEventArgs(Touch, timestamp, InputRoot,
                RawPointerEventType.TouchEnd, ToClientPoint(position), RawInputModifiers.None, touchId));
        }

        void IWSurfaceEventSink.OnTouchCancel(int touchId, Point position)
        {
            if (InputRoot is null)
                return;
            ScheduleInput(new RawTouchEventArgs(Touch, 0, InputRoot,
                RawPointerEventType.TouchCancel, ToClientPoint(position), RawInputModifiers.None, touchId));
        }
    }
}
