using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls.Platform;
using Avalonia.Platform;
using Avalonia.Win32.Automation.Interop;

namespace Avalonia.Win32.Automation
{
    [GeneratedComClass]
    internal partial class RootAutomationNode : AutomationNode, IRawElementProviderFragmentRoot, IRawElementProviderHwndOverride
    {
        public RootAutomationNode(AutomationPeer peer)
            : base(peer)
        {
            Peer.FocusChanged += OnRootFocusChanged;
        }

        public override IRawElementProviderFragmentRoot? GetFragmentRoot() => this;
        public new IRootProvider Peer => base.Peer.GetProvider<IRootProvider>() ?? throw new AvaloniaInternalException(
            "Attempt to create RootAutomationNode from peer which does not implement IRootProvider.");
        public IWindowBaseImpl? WindowImpl => Peer.PlatformImpl as IWindowBaseImpl;

        public IRawElementProviderFragment? ElementProviderFromPoint(double x, double y)
        {
            if (WindowImpl is null)
                return null;

            var p = WindowImpl.PointToClient(new PixelPoint((int)x, (int)y));
            var found = InvokeSync(() => Peer.GetPeerFromPoint(p));
            var result = GetOrCreate(found) as IRawElementProviderFragment;
            return result;
        }

        public IRawElementProviderFragment? GetFocus()
        {
            var focus = InvokeSync(() => Peer.GetFocus());
            return GetOrCreate(focus);
        }

        public override IRawElementProviderSimple? GetHostRawElementProvider()
        {
            var handle = WindowImpl?.Handle?.Handle ?? IntPtr.Zero;
            if (handle == IntPtr.Zero)
                return null;
            var hr = UiaCoreProviderApi.UiaHostProviderFromHwnd(handle, out var result);
            Marshal.ThrowExceptionForHR(hr);
            return result;
        }

        public IRawElementProviderSimple? GetOverrideProviderForHwnd(IntPtr hwnd)
        {
            return InvokeSync(() =>
            {
                var peerProvider = WindowImpl?.TryGetFeature(typeof(INativeControlHostImpl)) as INativeWindowPeerProvider;
                return GetOrCreate(peerProvider?.GetPeer(hwnd));
            });
        }

        private void OnRootFocusChanged(object? sender, EventArgs e)
        {
            RaiseFocusChanged(GetOrCreate(Peer.GetFocus()));
        }
    }
}
