using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Threading.Tasks;
using UIA = Avalonia.Win32.Automation.Interop;

namespace Avalonia.IntegrationTests.Win32.Automation;

/// <summary>
/// A UI Automation client that listens for an event raised in a window of this process.
/// </summary>
/// <remarks>
/// A client must not call UI Automation on the UI thread of the window it listens to, so all calls are made on
/// the thread pool. The client interfaces are called through their vtables.
/// </remarks>
[GeneratedComClass]
internal sealed unsafe partial class UiaEventListener : IUIAutomationEventHandler, IAsyncDisposable
{
    private const int TreeScopeDescendants = 4;
    private const int TreeScopeSubtree = 7;

    private static readonly Guid s_clsidCUIAutomation = new("ff48dba4-60ef-4201-aa87-54103eef594e");
    private static readonly Guid s_iidIUIAutomation = new("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee");

    private readonly TaskCompletionSource<string> _senderName = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly UIA.UiaEventId _eventId;
    private readonly IntPtr _automation;
    private readonly IntPtr _element;
    private readonly IntPtr _handler;

    private UiaEventListener(IntPtr hwnd, UIA.UiaEventId eventId)
    {
        _eventId = eventId;

        Marshal.ThrowExceptionForHR(
            CoCreateInstance(s_clsidCUIAutomation, IntPtr.Zero, 1, s_iidIUIAutomation, out _automation));

        IntPtr element, condition, descendants;

        // IUIAutomation::ElementFromHandle
        Marshal.ThrowExceptionForHR(
            ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)GetMethod(_automation, 6))(
                _automation, hwnd, &element));
        _element = element;

        // A provider raises events only for the elements that a client has reached, so read the whole tree with
        // IUIAutomation::CreateTrueCondition and IUIAutomationElement::FindAll.
        Marshal.ThrowExceptionForHR(
            ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)GetMethod(_automation, 21))(
                _automation, &condition));
        Marshal.ThrowExceptionForHR(
            ((delegate* unmanaged[Stdcall]<IntPtr, int, IntPtr, IntPtr*, int>)GetMethod(_element, 6))(
                _element, TreeScopeDescendants, condition, &descendants));
        Marshal.Release(descendants);
        Marshal.Release(condition);

        _handler = (IntPtr)ComInterfaceMarshaller<IUIAutomationEventHandler>.ConvertToUnmanaged(this);

        // IUIAutomation::AddAutomationEventHandler
        Marshal.ThrowExceptionForHR(
            ((delegate* unmanaged[Stdcall]<IntPtr, int, IntPtr, int, IntPtr, IntPtr, int>)GetMethod(_automation, 32))(
                _automation, (int)_eventId, _element, TreeScopeSubtree, IntPtr.Zero, _handler));
    }

    /// <summary>
    /// Gets the name of the element that the event was raised on.
    /// </summary>
    public Task<string> SenderName => _senderName.Task;

    /// <summary>
    /// Starts to listen for an event raised on a window or on an element in it.
    /// </summary>
    public static Task<UiaEventListener> AddAsync(IntPtr hwnd, UIA.UiaEventId eventId) =>
        Task.Run(() => new UiaEventListener(hwnd, eventId));

    public void HandleAutomationEvent(IntPtr sender, int eventId)
    {
        IntPtr name;

        // IUIAutomationElement::get_CurrentName
        Marshal.ThrowExceptionForHR(
            ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)GetMethod(sender, 23))(sender, &name));
        _senderName.TrySetResult(Marshal.PtrToStringBSTR(name));
        Marshal.FreeBSTR(name);
    }

    public ValueTask DisposeAsync() => new(Task.Run(Remove));

    private void Remove()
    {
        // IUIAutomation::RemoveAutomationEventHandler
        Marshal.ThrowExceptionForHR(
            ((delegate* unmanaged[Stdcall]<IntPtr, int, IntPtr, IntPtr, int>)GetMethod(_automation, 33))(
                _automation, (int)_eventId, _element, _handler));
        Marshal.Release(_handler);
        Marshal.Release(_element);
        Marshal.Release(_automation);
    }

    private static void* GetMethod(IntPtr instance, int slot) => (*(void***)instance)[slot];

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(
        in Guid rclsid, IntPtr pUnkOuter, int dwClsContext, in Guid riid, out IntPtr ppv);
}

[GeneratedComInterface]
[Guid("146c3c17-f12e-4e22-8c27-f894b9b79c69")]
internal partial interface IUIAutomationEventHandler
{
    void HandleAutomationEvent(IntPtr sender, int eventId);
}
