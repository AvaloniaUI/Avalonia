namespace Avalonia.FreeDesktop.AtSpi.Handlers
{
    /// <summary>
    /// Coordinate translation utilities between screen, window, and parent frames.
    /// </summary>
    internal static class AtSpiCoordinateHelper
    {
        public static Rect GetScreenExtents(AtSpiNode node)
        {
            var bounds = node.Peer.GetBoundingRectangle();
            if (node is RootAtSpiNode rootNode)
                return rootNode.ToScreen(bounds);

            var root = node.Peer.GetVisualRoot();

            if (root is null) 
                return bounds;

            if (node.Server.TryGetAttachedNode(root) is RootAtSpiNode rootNode2)
                return rootNode2.ToScreen(bounds);

            return node.Peer.ToScreen(bounds) ?? bounds;
        }

        public static Rect TranslateRect(AtSpiNode node, Rect screenRect, uint coordType)
        {
            var ct = (AtSpiCoordType)coordType;

            switch (ct)
            {
                case AtSpiCoordType.Screen:
                    return screenRect;
                case AtSpiCoordType.Window:
                {
                    var windowRect = GetWindowRect(node);
                    return new Rect(
                        screenRect.X - windowRect.X,
                        screenRect.Y - windowRect.Y,
                        screenRect.Width,
                        screenRect.Height);
                }
                case AtSpiCoordType.Parent:
                {
                    var parentRect = GetParentScreenRect(node);
                    return new Rect(
                        screenRect.X - parentRect.X,
                        screenRect.Y - parentRect.Y,
                        screenRect.Width,
                        screenRect.Height);
                }
                default:
                    return screenRect;
            }
        }

        public static Rect GetWindowRect(AtSpiNode node)
        {
            var root = node.Peer.GetVisualRoot();
            if (root is null) return default;

            if (node.Server.TryGetAttachedNode(root) is RootAtSpiNode rootNode)
                return rootNode.ToScreen(root.GetBoundingRectangle());

            // The root has no node itself (e.g. a ComboBox's popup), use the next root.
            for (var ancestor = node.Parent; ancestor is not null; ancestor = ancestor.Parent)
            {
                if (ancestor is RootAtSpiNode windowNode)
                    return windowNode.ToScreen(windowNode.Peer.GetBoundingRectangle());
            }

            return default;
        }

        public static Rect GetParentScreenRect(AtSpiNode node)
        {
            var parent = node.Peer.GetParent();
            if (parent is null)
                return default;
            var bounds = parent.GetBoundingRectangle();
            var root = parent.GetVisualRoot();
            if (root is null)
                return bounds;
            var rootNode = node.Server.TryGetAttachedNode(root) as RootAtSpiNode;
            return rootNode?.ToScreen(bounds) ?? parent.ToScreen(bounds) ?? bounds;
        }
    }
}
