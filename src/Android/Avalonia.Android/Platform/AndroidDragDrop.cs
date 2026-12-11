using System;
using System.Threading.Tasks;
using Android.App;
using Android.Views;
using Avalonia.Android.Platform.SkiaPlatform;
using Avalonia.Input;
using Avalonia.Input.Raw;

namespace Avalonia.Android.Platform
{
    internal class AndroidDragDrop : Java.Lang.Object, View.IOnDragListener, IDisposable
    {
        private const DragFlags DragFlags = DragFlags.Global | DragFlags.GlobalUriRead;
        private readonly TopLevelImpl _topLevel;
        private View? _view;
        private TaskCompletionSource<DragDropEffects>? _currentDragTcs;
        private bool _isInActiveDragDrop;
        private bool _initialEventSent;
        private Point _lastposition;
        private IDragDropDevice? _dragDropDevice;

        public AndroidDragDrop(TopLevelImpl topLevel)
        {
            _topLevel = topLevel;
            _view = topLevel.View;
            _topLevel.View?.SetOnDragListener(this);
            _dragDropDevice = AvaloniaLocator.Current.GetService<IDragDropDevice>();
        }

        void IDisposable.Dispose()
        {
            _currentDragTcs?.TrySetResult(DragDropEffects.None);
            _currentDragTcs = null;
            _topLevel.View?.SetOnDragListener(null);
            _view = null;
        }

        public bool OnDrag(View? v, DragEvent? e)
        {
            RawDragEvent? dragEvent = null;
            if (e is { } ev)
            {
                switch (ev.Action)
                {
                    case DragAction.Ended:
                        if (ev.LocalState != this)
                            return false;
                        var result = ev.Result;

                        // Android currently doesn't supprt drag effects. Drag and Drop actions are treated as copying, though the drag source
                        // can allow the target to modify the source data. We set our data to read-only.
                        _currentDragTcs?.TrySetResult(result ? DragDropEffects.Copy : DragDropEffects.None);
                        _currentDragTcs = null;
                        break;
                    case DragAction.Entered:
                        _isInActiveDragDrop = true;
                        _initialEventSent = false;
                        _lastposition = default;
                        // We do not get position information here, so we defer sending the event to DragAction.Location
                        break;
                    case DragAction.Exited:
                        _isInActiveDragDrop = false;
                        _initialEventSent = false;

                        if (_dragDropDevice == null ||
                                _topLevel.InputRoot is null)
                            return true;

                        dragEvent = new RawDragEvent(
                            _dragDropDevice,
                            RawDragEventType.DragLeave,
                            _topLevel.InputRoot,
                            _lastposition,
                            new ClipDescriptionToDataTransferWrapper(ev.ClipDescription!),
                            DragDropEffects.Copy,
                            RawInputModifiers.None
                            );

                        _initialEventSent = true;
                        _topLevel?.Input?.Invoke(dragEvent);
                        break;
                    case DragAction.Location:
                        if (_isInActiveDragDrop)
                        {
                            if (_dragDropDevice == null ||
                                _topLevel.InputRoot is null)
                                return true;

                            _lastposition = new PixelPoint((int)ev.GetX(), (int)ev.GetY()).ToPoint(_topLevel.RenderScaling);
                            dragEvent = new RawDragEvent(
                                _dragDropDevice,
                                _initialEventSent ? RawDragEventType.DragOver : RawDragEventType.DragEnter,
                                _topLevel.InputRoot,
                                _lastposition,
                                new ClipDescriptionToDataTransferWrapper(ev.ClipDescription!),
                                DragDropEffects.Copy,
                                RawInputModifiers.None
                                );

                            _initialEventSent = true;
                            _topLevel?.Input?.Invoke(dragEvent);
                        }
                        break;
                    case DragAction.Started:
                        // This event is sent when any drag operation start on the device, including from other apps. Even if the pointer isn't within
                        // the bounds of the view, we will still receive this event.
                        break;
                    case DragAction.Drop:
                        _initialEventSent = false;
                        if (_isInActiveDragDrop)
                        {
                            _isInActiveDragDrop = false;
                            if (_dragDropDevice == null ||
                                _view?.Context is not Activity activity ||
                                _topLevel.InputRoot is null)
                                return true;

                            var dropPermissions =
                                activity.RequestDragAndDropPermissions(ev);

                            try
                            {
                                dragEvent = new RawDragEvent(
                                    _dragDropDevice,
                                    RawDragEventType.Drop,
                                    _topLevel.InputRoot!,
                                    _lastposition,
                                    new ClipDataToDataTransferWrapper(ev.ClipData!, _view?.Context),
                                    DragDropEffects.Copy,
                                    RawInputModifiers.None
                                    );

                                _initialEventSent = true;
                                _topLevel?.Input?.Invoke(dragEvent);
                            }
                            finally
                            {
                                dropPermissions?.Release();
                            }
                        }
                        break;
                    default:
                        break;
                }
            }

            return true;
        }

        public async Task<DragDropEffects> StartDragDrop(IDataTransfer dataTransfer)
        {
            _currentDragTcs?.TrySetResult(DragDropEffects.None);

            var clipWrapper = new DataTransferToClipDataWrapper(dataTransfer);
            var clipData = await clipWrapper.GetClipData();
            if (clipData == null)
            {
                return DragDropEffects.None;
            }

            var started = _view?.StartDragAndDrop(clipData,
                new View.DragShadowBuilder(_view),
                this,
                (int)DragFlags);

            if (started == true)
            {
                _currentDragTcs = new TaskCompletionSource<DragDropEffects>();

                try
                {
                    return await _currentDragTcs.Task;
                }
                finally
                {
                    dataTransfer.Dispose();
                    _currentDragTcs = null;
                }
            }


            return DragDropEffects.None;
        }
    }
}
