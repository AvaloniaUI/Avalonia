using Avalonia.Media;
using Avalonia.Rendering.Composition.Drawing;
using Avalonia.Rendering.Composition.Server;

namespace Avalonia.Rendering.Composition
{
    /// <summary>
    /// The base visual object in the composition visual hierarchy.
    /// </summary>
    public abstract partial class CompositionVisual
    {
        private IBrush? _opacityMask;
        protected int CustomHitTestCountInSubTree;
        public bool DisableSubTreeBoundsHitTestOptimization => CustomHitTestCountInSubTree != 0;
        
        private protected virtual void OnRootChangedCore()
        {
        }

        partial void OnRootChanged() => OnRootChangedCore();

        partial void OnParentChanging()
        {
            // Propagate the blight
            if (CustomHitTestCountInSubTree != 0)
            {
                var parent = Parent;
                while (parent != null)
                {
                    parent.CustomHitTestCountInSubTree -= CustomHitTestCountInSubTree;
                    parent = parent.Parent;
                }
            }
        }
        
        partial void OnParentChanged()
        {
            Root = Parent?.Root;
            // Propagate the blight
            if (CustomHitTestCountInSubTree != 0)
            {
                var parent = Parent;
                while (parent != null)
                {
                    parent.CustomHitTestCountInSubTree += CustomHitTestCountInSubTree;
                    parent = parent.Parent;
                }
            }
        }


        public IBrush? OpacityMask
        {
            get => _opacityMask;
            set
            {
                if (ReferenceEquals(_opacityMask, value))
                    return;
                
                // Release the previous compositor-resource based brush
                if (_opacityMask is ICompositionRenderResource<IBrush> oldCompositorBrush)
                {
                    oldCompositorBrush.ReleaseOnCompositor(Compositor);
                    _opacityMask = null;
                    OpacityMaskBrushTransportField = null;
                }

                if (value is ICompositionRenderResource<IBrush> newCompositorBrush)
                {
                    newCompositorBrush.AddRefOnCompositor(Compositor);
                    OpacityMaskBrushTransportField = newCompositorBrush.GetForCompositor(Compositor);
                    _opacityMask = value;
                }
                else
                    OpacityMaskBrushTransportField = (_opacityMask = value)?.ToImmutable();
            }
        }

        internal ServerCompositionVisual.ReadbackData? TryGetValidReadback()
        {
            if (Root == null)
                return null;
            var i = Server.Compositor.Readback;
            var readback = Server.GetReadback(i.ReadRevision);
            if (readback == null)
                return null;
            
            // CompositionVisual wasn't visible or wasn't even attached to the composition target during the lat frame
            if (!readback.Visible || readback.TargetId != Root.Server.Id)
                return null;
            
            // CompositionVisual was reparented (potential race here)
            if (readback.TargetId != Root.Server.Id)
                return null;

            return readback;
        }
        
        /// <summary>
        /// The version of the last frame that has changed this visual or one of its descendants, see
        /// <see cref="CompositionTarget.InvalidateHitTest"/>.
        /// </summary>
        internal long HitTestVersion { get; set; }

        internal object? Tag { get; set; }

        internal virtual bool HitTest(Point point) => true;
        internal virtual IntersectionResult HitTest(Geometry geometry) => IntersectionResult.Intersects;
    }
}
