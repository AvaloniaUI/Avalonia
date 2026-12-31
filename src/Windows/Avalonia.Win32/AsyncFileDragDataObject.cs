using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Input;
using Avalonia.Win32.Win32Com;
using static Avalonia.Win32.Interop.UnmanagedMethods;

namespace Avalonia.Win32;

internal sealed class AsyncFileDragDataObject(IDataTransfer dataTransfer, FileDragSnapshot snapshot)
    : DataTransferToOleDataObjectWrapper(dataTransfer), IDataObjectAsyncCapability
{
    private readonly object _operationLock = new();
    private FileDragSnapshot? _snapshot = snapshot;
    private TaskCompletionSource<bool>? _completion;
    private bool _asyncMode = true;
    private OperationState _state;

    private enum OperationState
    {
        Ready,
        Started,
        EndedBeforeDragReturned,
        HandedOff,
        Closed
    }

    protected override NativePayload GetNativePayload()
        => new(null, Volatile.Read(ref _snapshot));

    public static DataTransferToOleDataObjectWrapper Create(IDataTransfer dataTransfer, DragDropEffects effects)
        // A Move result can authorize the caller to remove the source data.
        => effects == DragDropEffects.Copy && FileDragSnapshot.TryCreate(dataTransfer) is { } snapshot
            ? new AsyncFileDragDataObject(dataTransfer, snapshot)
            : new DataTransferToOleDataObjectWrapper(dataTransfer);

    public override Task<bool>? FinishDrag(bool accepted)
    {
        Task<bool>? completion;
        lock (_operationLock)
        {
            if (_state is OperationState.HandedOff or OperationState.Closed)
                return accepted ? _completion?.Task : null;

            if (accepted && _state == OperationState.Started)
                _state = OperationState.HandedOff;
            else
                CloseOperation();

            completion = accepted ? _completion?.Task : null;
        }

        base.FinishDrag(accepted);
        return completion;
    }

    void IDataObjectAsyncCapability.SetAsyncMode(int enabled)
    {
        lock (_operationLock)
        {
            if (_state == OperationState.Ready)
                _asyncMode = enabled != 0;
        }
    }

    int IDataObjectAsyncCapability.AsyncMode
    {
        get
        {
            lock (_operationLock)
                return _asyncMode ? 1 : 0;
        }
    }

    unsafe void IDataObjectAsyncCapability.StartOperation(void* reserved)
    {
        lock (_operationLock)
        {
            if (!_asyncMode || _state != OperationState.Ready)
                throw new COMException("The file drag cannot start an asynchronous operation.", unchecked((int)HRESULT.E_UNEXPECTED));

            _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
            _state = OperationState.Started;
        }
    }

    int IDataObjectAsyncCapability.InOperation()
    {
        lock (_operationLock)
            return _state is OperationState.Started or OperationState.HandedOff ? 1 : 0;
    }

    unsafe void IDataObjectAsyncCapability.EndOperation(int result, void* reserved, int effects)
    {
        lock (_operationLock)
        {
            if (_state is not (OperationState.Started or OperationState.HandedOff))
                return;

            if (_state == OperationState.Started)
            {
                _state = OperationState.EndedBeforeDragReturned;
                _completion!.TrySetResult(result >= 0);
            }
            else
                CloseOperation(result >= 0);
        }
    }

    protected override void Destroyed()
    {
        // A Shell target can release its last reference without calling EndOperation.
        lock (_operationLock)
            CloseOperation();

        base.Destroyed();
    }

    private void CloseOperation(bool succeeded = true)
    {
        _state = OperationState.Closed;
        Volatile.Write(ref _snapshot, null);
        _completion?.TrySetResult(succeeded);
    }
}
