using Android.OS;
using AndroidX.Core.View.Accessibility;
using AndroidX.CustomView.Widget;
using Avalonia.Automation.Peers;

namespace Avalonia.Android.Automation
{
    internal class DefaultControlNodeInfoProvider : NodeInfoProvider<AutomationPeer>
    {
        private AutomationPeer _peer;

        public DefaultControlNodeInfoProvider(ExploreByTouchHelper owner, AutomationPeer peer, int virtualViewId) :
            base(owner, peer, virtualViewId)
        {
            _peer = peer;
        }

        public override bool PerformNodeAction(int action, Bundle? arguments)
        {
            if (action == AccessibilityNodeInfoCompat.AccessibilityActionCompat.ActionShowOnScreen?.Id)
            {
                _peer.BringIntoView();
                return true;
            }

            return false;
        }

        public override void PopulateNodeInfo(AccessibilityNodeInfoCompat nodeInfo)
        {
            if (AccessibilityNodeInfoCompat.AccessibilityActionCompat.ActionShowOnScreen is { } actionShowOnScreen)
            {
                nodeInfo.AddAction(actionShowOnScreen);
            }
        }
    }
}
