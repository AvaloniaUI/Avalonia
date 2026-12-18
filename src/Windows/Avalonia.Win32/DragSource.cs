using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Avalonia.Win32.Interop;
using MicroCom.Runtime;

namespace Avalonia.Win32
{
    internal sealed class DragSource : IPlatformDragSource
    {
        private static bool s_isDragging;

        public Task<DragDropEffects> DoDragDropAsync(
            PointerPressedEventArgs triggerEvent,
            IDataTransfer dataTransfer,
            DragDropEffects allowedEffects)
        {
            Dispatcher.UIThread.VerifyAccess();

            triggerEvent.Pointer.Capture(null);

            // Windows emulates the mouse messages that OLE follows for the primary contact only, so a second finger would drag with the wrong one.
            if (!triggerEvent.Pointer.IsPrimary)
            {
                dataTransfer.Dispose();
                return Task.FromResult(DragDropEffects.None);
            }

            if (TopLevel.GetTopLevel(triggerEvent.Source as Visual)?.PlatformImpl is WindowImpl window)
            {
                var result = new TaskCompletionSource<DragDropEffects>(TaskCreationOptions.RunContinuationsAsynchronously);

                var pending = window.TrySetPendingDrag(
                    triggerEvent,
                    async () =>
                    {
                        try
                        {
                            result.TrySetResult(await StartDragDrop(dataTransfer, allowedEffects).ConfigureAwait(false));
                        }
                        catch (Exception ex)
                        {
                            result.TrySetException(ex);
                        }
                    },
                    () =>
                    {
                        dataTransfer.Dispose();
                        result.TrySetResult(DragDropEffects.None);
                    });

                if (pending)
                {
                    return result.Task;
                }
            }

            return StartDragDrop(dataTransfer, allowedEffects);
        }

        internal static Task<DragDropEffects> StartDragDrop(IDataTransfer dataTransfer, DragDropEffects allowedEffects)
        {
            // Touch messages are still dispatched during a drag, so another press can start a second one, which OLE rejects.
            if (s_isDragging)
            {
                dataTransfer.Dispose();
                return Task.FromResult(DragDropEffects.None);
            }

            DataTransferToOleDataObjectWrapper? dataObject = null;
            Task<bool>? completion = null;
            var effect = DragDropEffects.None;
            s_isDragging = true;
            try
            {
                dataObject = AsyncFileDragDataObject.Create(dataTransfer, allowedEffects);
                using var src = new OleDragSource();
                var allowed = OleDropTarget.ConvertDropEffect(allowedEffects);
                var objPtr = dataObject.GetNativeIntPtr<Win32Com.IDataObject>();
                var srcPtr = src.GetNativeIntPtr<Win32Com.IDropSource>();

                var result = UnmanagedMethods.DoDragDrop(objPtr, srcPtr, (int)allowed, out var finalEffect);
                Marshal.ThrowExceptionForHR(result);
                if (result == OleDragSource.DRAGDROP_S_DROP || result == (int)UnmanagedMethods.HRESULT.S_OK)
                    effect = OleDropTarget.ConvertDropEffect((Win32Com.DropEffect)finalEffect) & allowedEffects;
            }
            finally
            {
                s_isDragging = false;
                if (dataObject is null)
                    dataTransfer.Dispose();
                else
                {
                    using (dataObject)
                        completion = dataObject.FinishDrag(effect != DragDropEffects.None);
                }
            }

            return completion is null ? Task.FromResult(effect) : AwaitOperation(completion, effect);
        }

        private static async Task<DragDropEffects> AwaitOperation(Task<bool> completion, DragDropEffects effect)
            => await completion.ConfigureAwait(false) ? effect : DragDropEffects.None;
    }
}
