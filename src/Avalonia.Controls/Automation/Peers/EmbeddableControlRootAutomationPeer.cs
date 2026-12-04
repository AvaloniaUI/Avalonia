using System;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls.Embedding;
using Avalonia.Platform;
using Avalonia.VisualTree;

namespace Avalonia.Controls.Automation.Peers
{
    public class EmbeddableControlRootAutomationPeer : ContentControlAutomationPeer, IEmbeddedRootProvider, IRootProvider
    {
        private readonly AutomationRootFocusTracker _focusTracker;

        public EmbeddableControlRootAutomationPeer(EmbeddableControlRoot owner) : base(owner)
        {
            _focusTracker = new AutomationRootFocusTracker(owner, () => FocusChanged?.Invoke(this, EventArgs.Empty));

            if (owner.IsVisible)
                _focusTracker.Start();
            else
                owner.Opened += OnOpened;
            owner.Closed += OnClosed;
        }

        public new EmbeddableControlRoot Owner => (EmbeddableControlRoot)base.Owner;

        ITopLevelImpl? IRootProvider.PlatformImpl => Owner.PlatformImpl;

        public event EventHandler? FocusChanged;

        public AutomationPeer? GetFocus() => _focusTracker.Focus is { } focus ? GetOrCreate(focus) : null;

        public AutomationPeer? GetPeerFromPoint(Point p)
        {
            var hit = Owner.GetVisualAt(p)?.FindAncestorOfType<Control>(includeSelf: true);

            if (hit is null)
                return null;

            var peer = GetOrCreate(hit);
            return peer;
        }

        private void OnOpened(object? sender, EventArgs e)
        {
            Owner.Opened -= OnOpened;
            _focusTracker.Start();
        }

        private void OnClosed(object? sender, EventArgs e)
        {
            Owner.Closed -= OnClosed;
            _focusTracker.Stop();
        }

        private protected override Visual? GetVisualParent() => null;
    }
}
