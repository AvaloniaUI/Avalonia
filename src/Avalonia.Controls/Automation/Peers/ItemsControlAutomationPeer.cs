using System.Collections.Generic;
using Avalonia.Automation.Provider;
using Avalonia.Controls;

namespace Avalonia.Automation.Peers
{
    public class ItemsControlAutomationPeer : ControlAutomationPeer, IScrollProvider
    {
        public ItemsControlAutomationPeer(ItemsControl owner)
            : base(owner)
        {
        }

        public new ItemsControl Owner => (ItemsControl)base.Owner;
        public bool HorizontallyScrollable => Scroller?.HorizontallyScrollable ?? false;
        public double HorizontalScrollPercent => Scroller?.HorizontalScrollPercent ?? -1;
        public double HorizontalViewSize => Scroller?.HorizontalViewSize ?? 0;
        public bool VerticallyScrollable => Scroller?.VerticallyScrollable ?? false;
        public double VerticalScrollPercent => Scroller?.VerticalScrollPercent ?? -1;
        public double VerticalViewSize => Scroller?.VerticalViewSize ?? 0;

        protected virtual IScrollProvider? Scroller => null;

        protected override AutomationControlType GetAutomationControlTypeCore()
        {
            return AutomationControlType.List;
        }

        public void Scroll(ScrollAmount horizontalAmount, ScrollAmount verticalAmount)
        {
            Scroller?.Scroll(horizontalAmount, verticalAmount);
        }

        public void SetScrollPercent(double horizontalPercent, double verticalPercent)
        {
            Scroller?.SetScrollPercent(horizontalPercent, verticalPercent);
        }
    }
}
