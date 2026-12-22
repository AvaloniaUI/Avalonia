using System;
using Avalonia.Input.Raw;
using Avalonia.Rendering.Composition;
using Avalonia.VisualTree;

namespace Avalonia.Input
{
    internal class PointerOverPreProcessor : IObserver<RawInputEventArgs>
    {
        private IPointerDevice? _lastActivePointerDevice;
        private (IPointer pointer, PixelPoint position)? _currentPointer;
        private PixelPoint? _lastKnownPosition;

        private readonly IInputRoot _inputRoot;

        public PointerOverPreProcessor(IInputRoot inputRoot)
        {
            _inputRoot = inputRoot ?? throw new ArgumentNullException(nameof(inputRoot));
        }

        public PixelPoint? LastPosition => _lastKnownPosition;
        
        public void OnCompleted()
        {
            ClearPointerOver();
        }

        public void OnError(Exception error)
        {
        }

        public void OnNext(RawInputEventArgs value)
        {
            if (value is RawDragEvent dragArgs)
            {
                // When a platform drag operation is in progress, the application does not receive
                // pointer move events until after the drop event. This is a problem because if a
                // popup is shown at the pointer position in the drop event, it will be shown at
                // the position at which the drag was initiated, not the position at which the drop
                // occurred.
                //
                // Solve this by updating the last known pointer position when a drag event occurs.
                if (_inputRoot.RootElement is { } rootElement)
                    _lastKnownPosition = rootElement.PointToScreen(dragArgs.Location);
            }

            else if (value is RawPointerEventArgs args
                     && args.Root == _inputRoot
                     && value.Device is IPointerDevice pointerDevice)
            {
                if (pointerDevice != _lastActivePointerDevice)
                {
                    ClearPointerOver();

                    // Set last active device before processing input, because ClearPointerOver might be called and clear last device.
                    _lastActivePointerDevice = pointerDevice;
                }

                if (args.Type is RawPointerEventType.LeaveWindow or RawPointerEventType.NonClientLeftButtonDown
                    or RawPointerEventType.TouchCancel or RawPointerEventType.TouchEnd)
                {
                    if (_currentPointer is var (lastPointer, lastPosition))
                    {
                        _currentPointer = null;
                        ClearPointerOver(lastPointer, args.Root, 0, PointToClient(args.Root, lastPosition),
                            new PointerPointProperties(args.InputModifiers, args.Type.ToUpdateKind()),
                            args.InputModifiers.ToKeyModifiers());
                    }
                }
                else if (args.Type is RawPointerEventType.TouchBegin or RawPointerEventType.TouchUpdate && args.Root.RootElement is {} visual)
                {
                    _lastKnownPosition = visual.PointToScreen(args.Position);
                }
                else if (args.Type is RawPointerEventType.TouchCancel or RawPointerEventType.TouchEnd
                    && pointerDevice.TryGetPointer(args) is { } p)
                {
                    _currentPointer = null;
                    ClearPointerOver(p, args.Root, 0, args.Position,
                        new PointerPointProperties(args.InputModifiers, args.Type.ToUpdateKind()),
                        args.InputModifiers.ToKeyModifiers());
                }
                else if (pointerDevice.TryGetPointer(args) is { } pointer &&
                    pointer.Type != PointerType.Touch && args.Type != RawPointerEventType.CancelCapture)
                {
                    // The event targets the element on the screen, but pointer-over is displayed by the next frame
                    var hit = args.Root.RootElement is { } root && GetRenderer(root) is { HasPendingFrame: true } renderer
                        ? HitTestNextFrame(renderer, root, args.Position, enabledElementsOnly: false)
                        : args.InputHitTestResult.firstEnabledAncestor;
                    var element = GetEffectivePointerOverElement(hit, pointer.Captured);

                    SetPointerOver(pointer, args.Root, element, args.Timestamp, args.Position,
                        new PointerPointProperties(args.InputModifiers, args.Type.ToUpdateKind()),
                        args.InputModifiers.ToKeyModifiers());
                }
            }
        }

        public void SceneInvalidated(Rect dirtyRect)
        {
            if (_currentPointer is (var pointer, var position))
            {
                if (_inputRoot.RootElement is not { } rootElement)
                {
                    ClearPointerOver(pointer, _inputRoot, 0, null, PointerPointProperties.None, KeyModifiers.None);
                    return;
                }

                var clientPoint = rootElement.PointToClient(position);

                if (dirtyRect.Contains(clientPoint))
                {
                    var hit = GetRenderer(rootElement) is { } renderer
                        ? HitTestNextFrame(renderer, rootElement, clientPoint, enabledElementsOnly: true)
                        : rootElement.InputHitTest(clientPoint);
                    var element = GetEffectivePointerOverElement(hit, pointer.Captured);

                    SetPointerOver(pointer, _inputRoot, element, 0, clientPoint, PointerPointProperties.None, KeyModifiers.None);
                }
                else if (!rootElement.Bounds.Contains(clientPoint))
                {
                    ClearPointerOver(pointer, _inputRoot, 0, clientPoint, PointerPointProperties.None, KeyModifiers.None);
                }
            }
        }

        private static CompositingRenderer? GetRenderer(Visual root) =>
            root.PresentationSource?.HitTester as CompositingRenderer;

        /// <summary>
        /// Finds the element at a point like the hit tests of the input system do, but in the frame that is rendered
        /// next. Without <paramref name="enabledElementsOnly"/>, a disabled element is replaced by its first enabled
        /// ancestor instead of being skipped, which is what raw input does.
        /// </summary>
        private static IInputElement? HitTestNextFrame(CompositingRenderer renderer, Visual root, Point p,
            bool enabledElementsOnly)
        {
            var element = renderer.HitTestNextFrame(p, root, enabledElementsOnly
                ? InputExtensions.IsHitTestVisible_EnabledOnly
                : InputExtensions.IsHitTestVisible) as IInputElement;
            while (element is { IsEffectivelyEnabled: false })
                element = GetVisualParent(element);
            return element;
        }

        private static IInputElement? GetEffectivePointerOverElement(IInputElement? hitTestElement, IInputElement? captured)
        {
            if (captured is null || hitTestElement == captured)
            {
                return hitTestElement;
            }

            var ancestor = (hitTestElement as Visual).FindCommonVisualAncestor(captured as Visual);

            while (ancestor is not null and not IInputElement)
            {
                ancestor = ancestor.VisualParent;
            }

            return ancestor as IInputElement;
        }

        private void ClearPointerOver()
        {
            if (_currentPointer is (var pointer, var position))
            {
                var clientPoint = PointToClient(_inputRoot, position);
                ClearPointerOver(pointer, _inputRoot, 0, clientPoint, PointerPointProperties.None, KeyModifiers.None);
            }
            _currentPointer = null;
            _lastActivePointerDevice = null;
        }

        private void ClearPointerOver(IPointer pointer, IInputRoot root,
            ulong timestamp, Point? position, PointerPointProperties properties, KeyModifiers inputModifiers)
        {
            var element = root.PointerOverElement;
            if (element is null)
            {
                return;
            }

            // Do not pass rootVisual, when we have unknown position,
            // so GetPosition won't return invalid values.
            var e = new PointerEventArgs(InputElement.PointerExitedEvent, element, pointer,
                position.HasValue ? root.RootElement : null, position.HasValue ? position.Value : default,
                timestamp, properties, inputModifiers);

            if (element is Visual v && !v.IsAttachedToVisualTree)
            {
                // element has been removed from visual tree so do top down cleanup
                if (root.RootElement is { IsPointerOver: true } rootElement)
                {
                    ClearChildrenPointerOver(e, rootElement, true);
                }
            }
            while (element != null)
            {
                e.Source = element;
                e.Handled = false;
                element.RaiseEvent(e);
                element = GetVisualParent(element);
            }

            root.PointerOverElement = null;
            root.CursorElement = pointer.Captured;

            _lastActivePointerDevice = null;
            _currentPointer = null;
        }

        private void ClearChildrenPointerOver(PointerEventArgs e, IInputElement element, bool clearRoot)
        {
            if (element is Visual v)
            {
                foreach (var el in v.TypedVisualChildren)
                {
                    if (el is IInputElement { IsPointerOver: true } child)
                    {
                        ClearChildrenPointerOver(e, child, true);
                        break;
                    }
                }
            }
            
            if (clearRoot)
            {
                e.Source = element;
                e.Handled = false;
                element.RaiseEvent(e);
            }
        }

        private void SetPointerOver(IPointer pointer, IInputRoot root, IInputElement? element,
            ulong timestamp, Point position, PointerPointProperties properties, KeyModifiers inputModifiers)
        {
            if (root.RootElement is not { } rootElement)
            {
                ClearPointerOver(pointer, root, timestamp, position, properties, inputModifiers);
                return;
            }

            var pointerOverElement = root.PointerOverElement;
            var screenPosition = rootElement.PointToScreen(position);
            _lastKnownPosition = screenPosition;

            if (element != pointerOverElement)
            {
                if (element != null)
                {
                    SetPointerOverToElement(pointer, root, element, timestamp, position, properties, inputModifiers);
                }
                else
                {
                    ClearPointerOver(pointer, root, timestamp, position, properties, inputModifiers);
                }
            }
            else
            {
                root.CursorElement = pointer.Captured ?? element;
            }

            _currentPointer = (pointer, screenPosition);
        }

        private void SetPointerOverToElement(IPointer pointer, IInputRoot root, IInputElement element,
            ulong timestamp, Point position, PointerPointProperties properties, KeyModifiers inputModifiers)
        {
            IInputElement? branch = null;

            IInputElement? el = element;

            while (el != null)
            {
                if (el.IsPointerOver)
                {
                    branch = el;
                    break;
                }
                el = GetVisualParent(el);
            }

            el = root.PointerOverElement;

            var e = new PointerEventArgs(InputElement.PointerExitedEvent, el, pointer, root.RootElement, position,
                timestamp, properties, inputModifiers);

            if (el is Visual v && branch != null && !v.IsAttachedToVisualTree)
            {
                ClearChildrenPointerOver(e, branch, false);
            }

            while (el != null && el != branch)
            {
                e.Source = el;
                e.Handled = false;
                el.RaiseEvent(e);
                el = GetVisualParent(el);
            }

            el = root.PointerOverElement = element;
            root.CursorElement = pointer.Captured ?? element;

            e.RoutedEvent = InputElement.PointerEnteredEvent;

            while (el != null && el != branch)
            {
                e.Source = el;
                e.Handled = false;
                el.RaiseEvent(e);
                el = GetVisualParent(el);
            }
        }

        private static IInputElement? GetVisualParent(IInputElement e)
        {
            return (e as Visual)?.VisualParent as IInputElement;
        }

        private static Point? PointToClient(IInputRoot root, PixelPoint p)
        {
            return root.RootElement?.PointToClient(p);
        }
    }
}
