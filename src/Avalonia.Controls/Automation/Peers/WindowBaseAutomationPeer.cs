using System;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.VisualTree;

namespace Avalonia.Automation.Peers
{
    public class WindowBaseAutomationPeer : ControlAutomationPeer, IRootProvider
    {
        private readonly AutomationRootFocusTracker _focusTracker;

        public WindowBaseAutomationPeer(WindowBase owner)
            : base(owner)
        {
            _focusTracker = new AutomationRootFocusTracker(owner, () => FocusChanged?.Invoke(this, EventArgs.Empty));
        }

        public new WindowBase Owner => (WindowBase)base.Owner;
        public ITopLevelImpl? PlatformImpl => Owner.PlatformImpl;

        public event EventHandler? FocusChanged;

        protected override AutomationControlType GetAutomationControlTypeCore()
        {
            return AutomationControlType.Window;
        }

        public AutomationPeer? GetFocus()
            => _focusTracker.Focus is { } focus ? GetOrCreate(focus) : null;

        public AutomationPeer? GetPeerFromPoint(Point p)
        {
            var hit = Owner.GetVisualAt(p)?.FindAncestorOfType<Control>(includeSelf: true);

            if (hit is null)
                return null;

            var peer = GetOrCreate(hit);

            while (peer != this && peer.GetProvider<IEmbeddedRootProvider>() is { } embedded)
            {
                var embeddedHit = embedded.GetPeerFromPoint(p);
                if (embeddedHit is null)
                    break;
                peer = embeddedHit;
            }

            return peer;
        }

        protected void StartTrackingFocus()
            => _focusTracker.Start();

        protected void StopTrackingFocus()
            => _focusTracker.Stop();

        private protected override Visual? GetVisualParent()
        {
            return null;
        }
    }
}


