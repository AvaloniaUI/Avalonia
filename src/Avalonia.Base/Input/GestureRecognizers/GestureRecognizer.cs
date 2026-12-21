using System;
using Avalonia.Reactive;

namespace Avalonia.Input.GestureRecognizers
{
    public abstract class GestureRecognizer : StyledElement
    {
        private PointerEventArgs? _currentPointerEventArgs;
        private IDisposable? _templatedParentSubscription;
        protected internal IInputElement? Target { get; internal set; }

        protected abstract void PointerPressed(PointerPressedEventArgs e);
        protected abstract void PointerReleased(PointerReleasedEventArgs e);
        protected abstract void PointerMoved(PointerEventArgs e);
        protected abstract void PointerCaptureLost(IPointer pointer);

        internal void PointerPressedInternal(PointerPressedEventArgs e)
        {
            _currentPointerEventArgs = e;
            PointerPressed(e);
            _currentPointerEventArgs = null;
        }

        internal void PointerReleasedInternal(PointerReleasedEventArgs e)
        {
            _currentPointerEventArgs = e;
            PointerReleased(e);
            _currentPointerEventArgs = null;
        }

        internal void PointerMovedInternal(PointerEventArgs e)
        {
            _currentPointerEventArgs = e;
            PointerMoved(e);
            _currentPointerEventArgs = null;
        }

        internal void PointerCaptureLostInternal(IPointer pointer)
        {
            PointerCaptureLost(pointer);
        }

        internal void SubscribeToTemplatedParent(StyledElement target)
        {
            _templatedParentSubscription?.Dispose();
            _templatedParentSubscription = target
                .GetObservable(TemplatedParentProperty)
                .Subscribe(parent => TemplatedParent = parent);
        }

        internal void UnsubscribeFromTemplatedParent()
        {
            _templatedParentSubscription?.Dispose();
            _templatedParentSubscription = null;
        }

        protected void Capture(IPointer pointer)
        {
            (pointer as Pointer)?.CaptureGestureRecognizer(this);

            _currentPointerEventArgs?.PreventGestureRecognition();
        }
    }
}
