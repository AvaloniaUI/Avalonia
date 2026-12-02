using System;
using Avalonia.Interactivity;

namespace Avalonia.Input
{
    public partial class InputElement
    {
        private bool _isContextMenuOnHolding;

        /// <summary>
        /// Defines the IsHoldingEnabled attached property.
        /// </summary>
        public static readonly AttachedProperty<bool> IsHoldingEnabledProperty =
            AvaloniaProperty.RegisterAttached<StyledElement, bool>("IsHoldingEnabled", typeof(InputElement), true);

        /// <summary>
        /// Defines the IsHoldWithMouseEnabled attached property.
        /// </summary>
        public static readonly AttachedProperty<bool> IsHoldWithMouseEnabledProperty =
            AvaloniaProperty.RegisterAttached<StyledElement, bool>("IsHoldWithMouseEnabled", typeof(InputElement), false);

        /// <summary>
        /// Defines the <see cref="Pinch"/> event.
        /// </summary>
        public static readonly RoutedEvent<PinchEventArgs> PinchEvent =
            RoutedEvent.Register<InputElement, PinchEventArgs>(
                nameof(Pinch), RoutingStrategies.Bubble);

        /// <summary>
        /// Defines the <see cref="PinchEnded"/> event.
        /// </summary>
        public static readonly RoutedEvent<PinchEndedEventArgs> PinchEndedEvent =
            RoutedEvent.Register<InputElement, PinchEndedEventArgs>(
                nameof(PinchEnded), RoutingStrategies.Bubble);

        /// <summary>
        /// Defines the <see cref="PullGesture"/> event.
        /// </summary>
        public static readonly RoutedEvent<PullGestureEventArgs> PullGestureEvent =
            RoutedEvent.Register<InputElement, PullGestureEventArgs>(
                nameof(PullGesture), RoutingStrategies.Bubble);

        /// <summary>
        /// Defines the <see cref="PullGestureEnded"/> event.
        /// </summary>
        public static readonly RoutedEvent<PullGestureEndedEventArgs> PullGestureEndedEvent =
            RoutedEvent.Register<InputElement, PullGestureEndedEventArgs>(
                nameof(PullGestureEnded), RoutingStrategies.Bubble);

        /// <summary>
        /// Defines the <see cref="SwipeGesture"/> event.
        /// </summary>
        public static readonly RoutedEvent<SwipeGestureEventArgs> SwipeGestureEvent =
            RoutedEvent.Register<InputElement, SwipeGestureEventArgs>(
                nameof(SwipeGesture), RoutingStrategies.Bubble);

        /// <summary>
        /// Defines the <see cref="SwipeGestureEnded"/> event.
        /// </summary>
        public static readonly RoutedEvent<SwipeGestureEndedEventArgs> SwipeGestureEndedEvent =
            RoutedEvent.Register<InputElement, SwipeGestureEndedEventArgs>(
                nameof(SwipeGestureEnded), RoutingStrategies.Bubble);

        /// <summary>
        /// Defines the <see cref="ScrollGesture"/> event.
        /// </summary>
        public static readonly RoutedEvent<ScrollGestureEventArgs> ScrollGestureEvent =
            RoutedEvent.Register<InputElement, ScrollGestureEventArgs>(
                nameof(ScrollGesture), RoutingStrategies.Bubble);

        /// <summary>
        /// Defines the <see cref="ScrollGestureInertiaStarting"/> event.
        /// </summary>
        public static readonly RoutedEvent<ScrollGestureInertiaStartingEventArgs> ScrollGestureInertiaStartingEvent =
            RoutedEvent.Register<InputElement, ScrollGestureInertiaStartingEventArgs>(
                nameof(ScrollGestureInertiaStarting), RoutingStrategies.Bubble);

        /// <summary>
        /// Defines the <see cref="ScrollGestureEnded"/> event.
        /// </summary>
        public static readonly RoutedEvent<ScrollGestureEndedEventArgs> ScrollGestureEndedEvent =
            RoutedEvent.Register<InputElement, ScrollGestureEndedEventArgs>(
                nameof(ScrollGestureEnded), RoutingStrategies.Bubble);

        /// <summary>
        /// Defines the <see cref="PointerTouchPadGestureMagnifyStarted"/> event.
        /// </summary>
        public static readonly RoutedEvent<PointerTouchPadGestureStartedEventArgs> PointerTouchPadGestureMagnifyStartedEvent =
            RoutedEvent.Register<InputElement, PointerTouchPadGestureStartedEventArgs>(
                nameof(PointerTouchPadGestureMagnifyStarted), RoutingStrategies.Bubble);

        /// <summary>
        /// Defines the <see cref="PointerTouchPadGestureMagnify"/> event.
        /// </summary>
        public static readonly RoutedEvent<PointerDeltaEventArgs> PointerTouchPadGestureMagnifyEvent =
            RoutedEvent.Register<InputElement, PointerDeltaEventArgs>(
                nameof(PointerTouchPadGestureMagnify), RoutingStrategies.Bubble);

        /// <summary>
        /// Defines the <see cref="PointerTouchPadGestureMagnifyEnded"/> event.
        /// </summary>
        public static readonly RoutedEvent<PointerTouchPadGestureEndedEventArgs> PointerTouchPadGestureMagnifyEndedEvent =
            RoutedEvent.Register<InputElement, PointerTouchPadGestureEndedEventArgs>(
                nameof(PointerTouchPadGestureMagnifyEnded), RoutingStrategies.Bubble);

        /// <summary>
        /// Defines the <see cref="PointerTouchPadGestureRotateStarted"/> event.
        /// </summary>
        public static readonly RoutedEvent<PointerTouchPadGestureStartedEventArgs> PointerTouchPadGestureRotateStartedEvent =
            RoutedEvent.Register<InputElement, PointerTouchPadGestureStartedEventArgs>(
                nameof(PointerTouchPadGestureRotateStarted), RoutingStrategies.Bubble);

        /// <summary>
        /// Defines the <see cref="PointerTouchPadGestureRotate"/> event.
        /// </summary>
        public static readonly RoutedEvent<PointerDeltaEventArgs> PointerTouchPadGestureRotateEvent =
            RoutedEvent.Register<InputElement, PointerDeltaEventArgs>(
                nameof(PointerTouchPadGestureRotate), RoutingStrategies.Bubble);

        /// <summary>
        /// Defines the <see cref="PointerTouchPadGestureRotateEnded"/> event.
        /// </summary>
        public static readonly RoutedEvent<PointerTouchPadGestureEndedEventArgs> PointerTouchPadGestureRotateEndedEvent =
            RoutedEvent.Register<InputElement, PointerTouchPadGestureEndedEventArgs>(
                nameof(PointerTouchPadGestureRotateEnded), RoutingStrategies.Bubble);

        /// <summary>
        /// Defines the <see cref="PointerTouchPadWheelGestureStarted"/> event.
        /// </summary>
        public static readonly RoutedEvent<PointerTouchPadWheelGestureStartedEventArgs> PointerTouchPadWheelGestureStartedEvent =
            RoutedEvent.Register<InputElement, PointerTouchPadWheelGestureStartedEventArgs>(
                nameof(PointerTouchPadWheelGestureStarted), RoutingStrategies.Bubble);

        /// <summary>
        /// Defines the <see cref="PointerTouchPadWheelGestureEnded"/> event.
        /// </summary>
        public static readonly RoutedEvent<PointerTouchPadWheelGestureEndedEventArgs> PointerTouchPadWheelGestureEndedEvent =
            RoutedEvent.Register<InputElement, PointerTouchPadWheelGestureEndedEventArgs>(
                nameof(PointerTouchPadWheelGestureEnded), RoutingStrategies.Bubble);

        /// <summary>
        /// Defines the <see cref="PointerTouchPadGestureSwipeStarted"/> event.
        /// </summary>
        public static readonly RoutedEvent<PointerTouchPadGestureStartedEventArgs> PointerTouchPadGestureSwipeStartedEvent =
            RoutedEvent.Register<InputElement, PointerTouchPadGestureStartedEventArgs>(
                nameof(PointerTouchPadGestureSwipeStarted), RoutingStrategies.Bubble);

        /// <summary>
        /// Defines the <see cref="PointerTouchPadGestureSwipe"/> event.
        /// </summary>
        public static readonly RoutedEvent<PointerDeltaEventArgs> PointerTouchPadGestureSwipeEvent =
            RoutedEvent.Register<InputElement, PointerDeltaEventArgs>(
                nameof(PointerTouchPadGestureSwipe), RoutingStrategies.Bubble);

        /// <summary>
        /// Defines the <see cref="PointerTouchPadGestureSwipeEnded"/> event.
        /// </summary>
        public static readonly RoutedEvent<PointerTouchPadGestureEndedEventArgs> PointerTouchPadGestureSwipeEndedEvent =
            RoutedEvent.Register<InputElement, PointerTouchPadGestureEndedEventArgs>(
                nameof(PointerTouchPadGestureSwipeEnded), RoutingStrategies.Bubble);

        /// <summary>
        /// Defines the <see cref="PointerTouchPadGestureSmartMagnify"/> event.
        /// </summary>
        public static readonly RoutedEvent<PointerEventArgs> PointerTouchPadGestureSmartMagnifyEvent =
            RoutedEvent.Register<InputElement, PointerEventArgs>(
                nameof(PointerTouchPadGestureSmartMagnify), RoutingStrategies.Bubble);

        /// <summary>
        /// Defines the <see cref="PointerTouchPadGestureQuickLook"/> event.
        /// </summary>
        public static readonly RoutedEvent<PointerEventArgs> PointerTouchPadGestureQuickLookEvent =
            RoutedEvent.Register<InputElement, PointerEventArgs>(
                nameof(PointerTouchPadGestureQuickLook), RoutingStrategies.Bubble);

        /// <summary>
        /// Defines the <see cref="Tapped"/> event.
        /// </summary>
        public static readonly RoutedEvent<TappedEventArgs> TappedEvent =
            RoutedEvent.Register<InputElement, TappedEventArgs>(
                nameof(Tapped),
                RoutingStrategies.Bubble);

        /// <summary>
        /// Defines the <see cref="RightTapped"/> event.
        /// </summary>
        public static readonly RoutedEvent<TappedEventArgs> RightTappedEvent =
            RoutedEvent.Register<InputElement, TappedEventArgs>(
                nameof(RightTapped),
                RoutingStrategies.Bubble);

        /// <summary>
        /// Defines the <see cref="Holding"/> event.
        /// </summary>
        public static readonly RoutedEvent<HoldingRoutedEventArgs> HoldingEvent =
            RoutedEvent.Register<InputElement, HoldingRoutedEventArgs>(
                nameof(Holding),
                RoutingStrategies.Bubble);

        /// <summary>
        /// Defines the <see cref="DoubleTapped"/> event.
        /// </summary>
        public static readonly RoutedEvent<TappedEventArgs> DoubleTappedEvent =
            RoutedEvent.Register<InputElement, TappedEventArgs>(
                nameof(DoubleTapped),
                RoutingStrategies.Bubble);

        public static bool GetIsHoldingEnabled(StyledElement element)
        {
            return element.GetValue(IsHoldingEnabledProperty);
        }

        public static void SetIsHoldingEnabled(StyledElement element, bool value)
        {
            element.SetValue(IsHoldingEnabledProperty, value);
        }

        public static bool GetIsHoldWithMouseEnabled(StyledElement element)
        {
            return element.GetValue(IsHoldWithMouseEnabledProperty);
        }

        public static void SetIsHoldWithMouseEnabled(StyledElement element, bool value)
        {
            element.SetValue(IsHoldWithMouseEnabledProperty, value);
        }

        /// <summary>
        /// Occurs when the user moves two contact points closer together.
        /// </summary>
        public event EventHandler<PinchEventArgs>? Pinch
        {
            add { AddHandler(PinchEvent, value); }
            remove { RemoveHandler(PinchEvent, value); }
        }

        /// <summary>
        /// Occurs when the user releases both contact points used in a pinch gesture.
        /// </summary>
        public event EventHandler<PinchEndedEventArgs>? PinchEnded
        {
            add { AddHandler(PinchEndedEvent, value); }
            remove { RemoveHandler(PinchEndedEvent, value); }
        }

        /// <summary>
        /// Occurs when the user drags from the edge of a control.
        /// </summary>
        public event EventHandler<PullGestureEventArgs>? PullGesture
        {
            add { AddHandler(PullGestureEvent, value); }
            remove { RemoveHandler(PullGestureEvent, value); }
        }

        /// <summary>
        /// Occurs when the user releases the pointer after a pull gesture.
        /// </summary>
        public event EventHandler<PullGestureEndedEventArgs>? PullGestureEnded
        {
            add { AddHandler(PullGestureEndedEvent, value); }
            remove { RemoveHandler(PullGestureEndedEvent, value); }
        }

        /// <summary>
        /// Occurs when the user continuously moves the pointer in the same direction within the control’s boundaries.
        /// </summary>
        public event EventHandler<ScrollGestureEventArgs>? ScrollGesture
        {
            add { AddHandler(ScrollGestureEvent, value); }
            remove { RemoveHandler(ScrollGestureEvent, value); }
        }

        /// <summary>
        /// Occurs within a scroll gesture, when the user releases the pointer, and scrolling continues by transitioning to momentum-based gliding movement.
        /// </summary>
        public event EventHandler<ScrollGestureInertiaStartingEventArgs>? ScrollGestureInertiaStarting
        {
            add { AddHandler(ScrollGestureInertiaStartingEvent, value); }
            remove { RemoveHandler(ScrollGestureInertiaStartingEvent, value); }
        }

        /// <summary>
        /// Occurs when a scroll gesture has fully stopped, taking into account any inertial movement that continues the scroll after the user has released the pointer.
        /// </summary>
        public event EventHandler<ScrollGestureEndedEventArgs>? ScrollGestureEnded
        {
            add { AddHandler(ScrollGestureEndedEvent, value); }
            remove { RemoveHandler(ScrollGestureEndedEvent, value); }
        }

        /// <summary>
        /// Occurs when the user starts a magnify gesture on a touchpad.
        /// </summary>
        /// <remarks>
        /// This event is only raised on platforms reporting the start of a gesture.
        /// Until <see cref="PointerTouchPadGestureMagnifyEnded"/>, all the <see cref="PointerTouchPadGestureMagnify"/> events
        /// of the gesture are raised on the element that received this event.
        /// </remarks>
        public event EventHandler<PointerTouchPadGestureStartedEventArgs>? PointerTouchPadGestureMagnifyStarted
        {
            add { AddHandler(PointerTouchPadGestureMagnifyStartedEvent, value); }
            remove { RemoveHandler(PointerTouchPadGestureMagnifyStartedEvent, value); }
        }

        /// <summary>
        /// Occurs when the user moves two contact points away from each other on a touchpad.
        /// </summary>
        public event EventHandler<PointerDeltaEventArgs>? PointerTouchPadGestureMagnify
        {
            add { AddHandler(PointerTouchPadGestureMagnifyEvent, value); }
            remove { RemoveHandler(PointerTouchPadGestureMagnifyEvent, value); }
        }

        /// <summary>
        /// Occurs when the user ends a magnify gesture on a touchpad, or when the system cancels it.
        /// </summary>
        public event EventHandler<PointerTouchPadGestureEndedEventArgs>? PointerTouchPadGestureMagnifyEnded
        {
            add { AddHandler(PointerTouchPadGestureMagnifyEndedEvent, value); }
            remove { RemoveHandler(PointerTouchPadGestureMagnifyEndedEvent, value); }
        }

        /// <summary>
        /// Occurs when the user starts a rotate gesture on a touchpad.
        /// </summary>
        /// <remarks>
        /// This event is only raised on platforms reporting the start of a gesture.
        /// Until <see cref="PointerTouchPadGestureRotateEnded"/>, all the <see cref="PointerTouchPadGestureRotate"/> events
        /// of the gesture are raised on the element that received this event.
        /// </remarks>
        public event EventHandler<PointerTouchPadGestureStartedEventArgs>? PointerTouchPadGestureRotateStarted
        {
            add { AddHandler(PointerTouchPadGestureRotateStartedEvent, value); }
            remove { RemoveHandler(PointerTouchPadGestureRotateStartedEvent, value); }
        }

        /// <summary>
        /// Occurs when the user places two contact points and moves them in a circular motion on a touchpad.
        /// </summary>
        public event EventHandler<PointerDeltaEventArgs>? PointerTouchPadGestureRotate
        {
            add { AddHandler(PointerTouchPadGestureRotateEvent, value); }
            remove { RemoveHandler(PointerTouchPadGestureRotateEvent, value); }
        }

        /// <summary>
        /// Occurs when the user ends a rotate gesture on a touchpad, or when the system cancels it.
        /// </summary>
        public event EventHandler<PointerTouchPadGestureEndedEventArgs>? PointerTouchPadGestureRotateEnded
        {
            add { AddHandler(PointerTouchPadGestureRotateEndedEvent, value); }
            remove { RemoveHandler(PointerTouchPadGestureRotateEndedEvent, value); }
        }

        /// <summary>
        /// Occurs when a continuous scroll gesture starts, either when the user starts scrolling with
        /// their fingers on the device, or when the scroll continues with inertia after they lift them.
        /// </summary>
        /// <remarks>
        /// This event is only raised on platforms and devices reporting the start of a scroll gesture.
        /// Until <see cref="PointerTouchPadWheelGestureEnded"/>, all the <see cref="PointerWheelChanged"/> events
        /// of the gesture are raised on the element that received this event.
        /// </remarks>
        public event EventHandler<PointerTouchPadWheelGestureStartedEventArgs>? PointerTouchPadWheelGestureStarted
        {
            add { AddHandler(PointerTouchPadWheelGestureStartedEvent, value); }
            remove { RemoveHandler(PointerTouchPadWheelGestureStartedEvent, value); }
        }

        /// <summary>
        /// Occurs when a continuous scroll gesture ends, or when the system cancels it.
        /// </summary>
        public event EventHandler<PointerTouchPadWheelGestureEndedEventArgs>? PointerTouchPadWheelGestureEnded
        {
            add { AddHandler(PointerTouchPadWheelGestureEndedEvent, value); }
            remove { RemoveHandler(PointerTouchPadWheelGestureEndedEvent, value); }
        }

        /// <summary>
        /// Occurs when the user rapidly drags the pointer in a single direction across the control.
        /// </summary>
        public event EventHandler<SwipeGestureEventArgs>? SwipeGesture
        {
            add { AddHandler(SwipeGestureEvent, value); }
            remove { RemoveHandler(SwipeGestureEvent, value); }
        }

        /// <summary>
        /// Occurs when a swipe gesture ends on the control.
        /// </summary>
        public event EventHandler<SwipeGestureEndedEventArgs>? SwipeGestureEnded
        {
            add { AddHandler(SwipeGestureEndedEvent, value); }
            remove { RemoveHandler(SwipeGestureEndedEvent, value); }
        }

        /// <summary>
        /// Occurs when the user starts a swipe gesture on a touchpad.
        /// </summary>
        /// <remarks>
        /// This event is only raised on platforms reporting the start of a gesture.
        /// Until <see cref="PointerTouchPadGestureSwipeEnded"/>, all the <see cref="PointerTouchPadGestureSwipe"/> events
        /// of the gesture are raised on the element that received this event.
        /// </remarks>
        public event EventHandler<PointerTouchPadGestureStartedEventArgs>? PointerTouchPadGestureSwipeStarted
        {
            add { AddHandler(PointerTouchPadGestureSwipeStartedEvent, value); }
            remove { RemoveHandler(PointerTouchPadGestureSwipeStartedEvent, value); }
        }

        /// <summary>
        /// Occurs when the user performs a rapid dragging motion in a single direction on a touchpad.
        /// </summary>
        public event EventHandler<PointerDeltaEventArgs>? PointerTouchPadGestureSwipe
        {
            add { AddHandler(PointerTouchPadGestureSwipeEvent, value); }
            remove { RemoveHandler(PointerTouchPadGestureSwipeEvent, value); }
        }

        /// <summary>
        /// Occurs when the user ends a swipe gesture on a touchpad, or when the system cancels it.
        /// </summary>
        public event EventHandler<PointerTouchPadGestureEndedEventArgs>? PointerTouchPadGestureSwipeEnded
        {
            add { AddHandler(PointerTouchPadGestureSwipeEndedEvent, value); }
            remove { RemoveHandler(PointerTouchPadGestureSwipeEndedEvent, value); }
        }

        /// <summary>
        /// Occurs when the user performs a smart magnify gesture on a touchpad.
        /// </summary>
        /// <remarks>
        /// This gesture asks to zoom on the content under the pointer, or to zoom out if it's already zoomed in.
        /// </remarks>
        public event EventHandler<PointerEventArgs>? PointerTouchPadGestureSmartMagnify
        {
            add { AddHandler(PointerTouchPadGestureSmartMagnifyEvent, value); }
            remove { RemoveHandler(PointerTouchPadGestureSmartMagnifyEvent, value); }
        }

        /// <summary>
        /// Occurs when the user performs a quick look gesture on a touchpad, asking for a preview of,
        /// or more information about, the content under the pointer.
        /// </summary>
        public event EventHandler<PointerEventArgs>? PointerTouchPadGestureQuickLook
        {
            add { AddHandler(PointerTouchPadGestureQuickLookEvent, value); }
            remove { RemoveHandler(PointerTouchPadGestureQuickLookEvent, value); }
        }

        /// <summary>
        /// Occurs when the user briefly contacts and releases a single point, without significant movement.
        /// </summary>
        public event EventHandler<TappedEventArgs>? Tapped
        {
            add { AddHandler(TappedEvent, value); }
            remove { RemoveHandler(TappedEvent, value); }
        }

        /// <summary>
        /// Occurs when the user briefly contacts and releases a single point, without significant movement, using a mechanism on the input device recognized as a right button or equivalent.
        /// </summary>
        public event EventHandler<TappedEventArgs>? RightTapped
        {
            add { AddHandler(RightTappedEvent, value); }
            remove { RemoveHandler(RightTappedEvent, value); }
        }

        /// <summary>
        /// Occurs when the user makes a single contact, then maintains contact beyond a given time threshold without releasing or making another contact.
        /// </summary>
        public event EventHandler<HoldingRoutedEventArgs>? Holding
        {
            add { AddHandler(HoldingEvent, value); }
            remove { RemoveHandler(HoldingEvent, value); }
        }

        /// <summary>
        /// Occurs when the user briefly contacts and releases twice on a single point, without significant movement.
        /// </summary>
        public event EventHandler<TappedEventArgs>? DoubleTapped
        {
            add { AddHandler(DoubleTappedEvent, value); }
            remove { RemoveHandler(DoubleTappedEvent, value); }
        }

        private static void OnPreviewHolding(object? sender, HoldingRoutedEventArgs e)
        {
            if (sender is InputElement inputElement)
            {
                inputElement.RaiseEvent(e);

                if (!e.Handled && e.HoldingState == HoldingState.Started)
                {
                    var contextEvent = new ContextRequestedEventArgs(e);
                    inputElement.RaiseEvent(contextEvent);
                    e.Handled = contextEvent.Handled;

                    if (contextEvent.Handled)
                    {
                        inputElement._isContextMenuOnHolding = true;
                    }
                }
                else if (e.HoldingState == HoldingState.Canceled && inputElement._isContextMenuOnHolding)
                {
                    inputElement.RaiseEvent(new RoutedEventArgs(InputElement.ContextCanceledEvent)
                    {
                        Source = inputElement
                    });

                    inputElement._isContextMenuOnHolding = false;
                }
                else if (e.HoldingState == HoldingState.Completed)
                {
                    inputElement._isContextMenuOnHolding = false;
                }
            }
        }
    }
}
