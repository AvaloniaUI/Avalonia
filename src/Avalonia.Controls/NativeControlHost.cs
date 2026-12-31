using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Avalonia.Automation.Peers;
using Avalonia.Controls.Automation.Peers;
using Avalonia.Controls.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Avalonia.Controls
{
    public class NativeControlHost : Control
    {
        private PresentationSource? _currentRoot;
        private INativeControlHostImpl? _currentHost;
        private INativeControlHostControlTopLevelAttachment? _attachment;
        private IPlatformHandle? _nativeControlHandle;
        private bool _queuedForDestruction;
        private bool _queuedForMoveResize;
        private readonly List<Visual> _propertyChangedSubscriptions = new();
        private List<IMutableTransform>? _transformChangedSubscriptions;

        static NativeControlHost()
        {
            FlowDirectionProperty.Changed.AddClassHandler<NativeControlHost>(OnFlowDirectionChanged);
        }

        internal IPlatformHandle? NativeControlHandle
        {
            get => _nativeControlHandle;
            set
            {
                if (_nativeControlHandle != value)
                {
                    _nativeControlHandle = value;
                    NativeControlHandleChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        internal event EventHandler? NativeControlHandleChanged;

        /// <inheritdoc />
        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            _currentRoot = (PresentationSource)e.PresentationSource;
            var visual = (Visual)this;
            while (visual != null)
            {
                visual.PropertyChanged += PropertyChangedHandler;
                _propertyChangedSubscriptions.Add(visual);

                if (visual.RenderTransform is IMutableTransform mutableTransform)
                    SubscribeToTransform(mutableTransform);

                visual = visual.GetVisualParent();
            }

            UpdateHost();
        }
        
        private static void OnFlowDirectionChanged(NativeControlHost nativeControlHost,
            AvaloniaPropertyChangedEventArgs propertyChangedEventArgs)
        {
            nativeControlHost.TryUpdateNativeControlPosition();
        }

        private void PropertyChangedHandler(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (!e.IsEffectiveValueChange)
                return;

            if (e.Property == BoundsProperty || e.Property == IsVisibleProperty)
            {
                EnqueueForMoveResize();
            }
            else if (e.Property == RenderTransformProperty)
            {
                if (e.OldValue is IMutableTransform oldTransform)
                    UnsubscribeFromTransform(oldTransform);

                if (e.NewValue is IMutableTransform newTransform)
                    SubscribeToTransform(newTransform);

                EnqueueForMoveResize();
            }
            else if (e.Property == RenderTransformOriginProperty &&
                     sender is Visual { RenderTransform: not null })
            {
                EnqueueForMoveResize();
            }
        }

        private void TransformChangedHandler(object? sender, EventArgs e)
        {
            EnqueueForMoveResize();
        }

        private void SubscribeToTransform(IMutableTransform transform)
        {
            _transformChangedSubscriptions ??= new List<IMutableTransform>();
            _transformChangedSubscriptions.Add(transform);
            transform.Changed += TransformChangedHandler;
        }

        private void UnsubscribeFromTransform(IMutableTransform transform)
        {
            if (_transformChangedSubscriptions != null && _transformChangedSubscriptions.Remove(transform))
                transform.Changed -= TransformChangedHandler;
        }

        /// <inheritdoc />
        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            _currentRoot = null;
            foreach (var v in _propertyChangedSubscriptions)
                v.PropertyChanged -= PropertyChangedHandler;
            _propertyChangedSubscriptions.Clear();

            if (_transformChangedSubscriptions != null)
            {
                foreach (var transform in _transformChangedSubscriptions)
                    transform.Changed -= TransformChangedHandler;
                _transformChangedSubscriptions.Clear();
            }

            UpdateHost();
        }


        private void UpdateHost()
        {
            _queuedForMoveResize = false;
            _currentHost = _currentRoot?.PlatformImpl?.TryGetFeature<INativeControlHostImpl>();
            
            if (_currentHost != null)
            {
                // If there is an existing attachment, ensure that we are attached to the proper host or destroy the attachment
                if (_attachment != null && _attachment.AttachedTo != _currentHost)
                {
                    if (_attachment != null)
                    {
                        if (_attachment.IsCompatibleWith(_currentHost))
                        {
                            _attachment.AttachedTo = _currentHost;
                        }
                        else
                        {
                            _attachment.Dispose();
                            _attachment = null;
                        }
                    }
                }

                // If there is no attachment, but the control exists,
                // attempt to attach to the current toplevel or destroy the control if it's incompatible
                if (_attachment == null && NativeControlHandle != null)
                {
                    if (_currentHost.IsCompatibleWith(NativeControlHandle))
                    {
                        _attachment = _currentHost.CreateNewAttachment(NativeControlHandle);
                        _attachment.AutomationPeerFactory = GetInteropAutomationPeer;
                    }
                    else
                        DestroyNativeControl();
                }

                // There is no control handle an no attachment, create both
                if (NativeControlHandle == null)
                {
                    _attachment = _currentHost.CreateNewAttachment(parent =>
                        NativeControlHandle = CreateNativeControlCore(parent));
                    _attachment.AutomationPeerFactory = GetInteropAutomationPeer;
                }
            }
            else
            {
                // Immediately detach the control from the current toplevel if there is an existing attachment
                if (_attachment != null)
                    _attachment.AttachedTo = null;
                
                // Don't destroy the control immediately, it might be just being reparented to another TopLevel
                if (NativeControlHandle != null && !_queuedForDestruction)
                {
                    _queuedForDestruction = true;
                    Dispatcher.UIThread.Post(CheckDestruction, DispatcherPriority.Background);
                }
            }

            if (_attachment?.AttachedTo != _currentHost)
                return;

            TryUpdateNativeControlPosition();
        }

        
        private Rect? GetAbsoluteBounds()
        {
            Debug.Assert(_currentRoot is not null);

            var bounds = Bounds;
            // Native window is not rendered by Avalonia
            var transformToVisual = _currentRoot.RootVisual != null ? this.TransformToVisual(_currentRoot.RootVisual) : null;
            if (transformToVisual == null)
                return null;
            var transformedRect = new Rect(default, bounds.Size).TransformToAABB(transformToVisual.Value);
            // Transformed rect should be pixel-rounded if layout rounding is enabled.
            // This is important for native controls to align correctly with Avalonia's visual tree.
            if (UseLayoutRounding)
            {
                var scale = LayoutHelper.GetLayoutScale(this);
                var left = LayoutHelper.RoundLayoutValue(transformedRect.X, scale);
                var top = LayoutHelper.RoundLayoutValue(transformedRect.Y, scale);
                var right = LayoutHelper.RoundLayoutValue(transformedRect.Right, scale);
                var bottom = LayoutHelper.RoundLayoutValue(transformedRect.Bottom, scale);
                transformedRect = new Rect(new Point(left, top), new Point(right, bottom));
            }

            return transformedRect;
        }

        private void EnqueueForMoveResize()
        {
            if(_queuedForMoveResize)
                return;
            _queuedForMoveResize = true;
            Dispatcher.UIThread.Post(UpdateHost, DispatcherPriority.AfterRender);
        }

        public bool TryUpdateNativeControlPosition()
        {
            if (_currentHost == null)
                return false;
            
            var bounds = GetAbsoluteBounds();

            if (IsEffectivelyVisible && bounds.HasValue)
            {
                if (bounds.Value.Width == 0 && bounds.Value.Height == 0)
                    return false;
                _attachment?.ShowInBounds(bounds.Value);
            }
            else
                _attachment?.HideWithSize(Bounds.Size);
            return true;
        }

        private void CheckDestruction()
        {
            _queuedForDestruction = false;
            if (_currentRoot == null)
                DestroyNativeControl();
        }
        
        protected virtual IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
        {
            if (_currentHost == null)
                throw new InvalidOperationException();
            return _currentHost.CreateDefaultChild(parent);
        }

        private void DestroyNativeControl()
        {
            if (NativeControlHandle != null)
            {
                _attachment?.Dispose();
                _attachment = null;
                
                DestroyNativeControlCore(NativeControlHandle);
                NativeControlHandle = null;
            }
        }

        protected virtual void DestroyNativeControlCore(IPlatformHandle control)
        {
            if (control is INativeControlHostDestroyableControlHandle nativeControlHostDestroyableControlHandle)
            {
                nativeControlHostDestroyableControlHandle.Destroy();
            }
        }

        protected override AutomationPeer OnCreateAutomationPeer() => new NativeControlHostPeer(this);

        private AutomationPeer? GetInteropAutomationPeer() =>
            ControlAutomationPeer.CreatePeerForElement(this)
                .GetChildren()
                .OfType<InteropAutomationPeer>()
                .FirstOrDefault();
    }
}
