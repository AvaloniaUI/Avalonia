using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Utilities;
using Avalonia.VisualTree;

namespace Avalonia.Automation.Peers
{
    /// <summary>
    /// An automation peer which represents a <see cref="Control"/> element.
    /// </summary>
    public class ControlAutomationPeer : AutomationPeer
    {
        private IReadOnlyList<AutomationPeer>? _children;
        private bool _hadChildren;
        private List<WeakReference<AutomationPeer>>? _previousExternalChildren;
        private AutomationPeer? _parent;
        private bool _parentValid;

        public ControlAutomationPeer(Control owner)
        {
            Owner = owner ?? throw new ArgumentNullException(nameof(owner));
            Initialize();
        }

        public Control Owner { get; }

        public AutomationPeer GetOrCreate(Control element)
        {
            if (element == Owner)
                return this;
            return CreatePeerForElement(element);
        }

        /// <summary>
        /// Gets the <see cref="AutomationPeer"/> for a <see cref="Control"/>, creating it if
        /// necessary.
        /// </summary>
        /// <param name="element">The control.</param>
        /// <returns>The automation peer.</returns>
        /// <remarks>
        /// Despite the name (which comes from the analogous WPF API), this method does not create
        /// a new peer if one already exists: instead it returns the existing peer.
        /// </remarks>
        public static AutomationPeer CreatePeerForElement(Control element)
        {
            return element.GetOrCreateAutomationPeer();
        }

        /// <summary>
        /// Gets an existing <see cref="AutomationPeer"/> for a <see cref="Control"/>.
        /// </summary>
        /// <param name="element">The control.</param>
        /// <returns>The automation peer if already created; otherwise null.</returns>
        /// <remarks>
        /// To ensure that a peer is created, use <see cref="CreatePeerForElement(Control)"/>.
        /// </remarks>
        public static AutomationPeer? FromElement(Control element) => element.GetAutomationPeer();

        protected override void BringIntoViewCore() => Owner.BringIntoView();

        protected override IReadOnlyList<AutomationPeer> GetOrCreateChildrenCore()
        {
            if (_children is not null)
                return _children;

            var children = GetChildrenCore() ?? [];

            if (_hadChildren)
            {
                _hadChildren = false;
                UnlinkRemovedChildren(children);
            }

            foreach (var peer in children)
                peer.TrySetParent(this);

            return _children = children;
        }

        /// <summary>
        /// Clears the parent of the previous children that aren't in <paramref name="children"/>.
        /// </summary>
        private void UnlinkRemovedChildren(IReadOnlyList<AutomationPeer> children)
        {
            var externalChildren = _previousExternalChildren;
            _previousExternalChildren = null;
            var current = new HashSet<AutomationPeer>(children);

            // Unlink visual children who aren't automation children anymore (e.g. they're now hidden)
            foreach (var visualChild in Owner.TypedVisualChildren)
            {
                if (visualChild is Control control && FromElement(control) is { } peer)
                    UnlinkIfRemoved(peer);
            }

            // Unlink any previous external child that isn't current anymore
            if (externalChildren is not null)
            {
                foreach (var reference in externalChildren)
                {
                    if (reference.TryGetTarget(out var peer))
                        UnlinkIfRemoved(peer);
                }
            }

            void UnlinkIfRemoved(AutomationPeer peer)
            {
                if (!current.Contains(peer) && IsParentOf(peer))
                    peer.TrySetParent(null);
            }
        }

        private bool IsParentOf(AutomationPeer peer)
            => (peer is ControlAutomationPeer controlPeer ? controlPeer._parent : peer.GetParent()) == this;

        private bool IsVisualChildPeer(AutomationPeer peer)
            => peer is ControlAutomationPeer { Owner: var peerOwner } &&
               peerOwner.GetVisualParent() == Owner &&
               FromElement(peerOwner) == peer;

        protected virtual IReadOnlyList<AutomationPeer>? GetChildrenCore()
        {
            var children = Owner.VisualChildren;

            if (children.Count == 0)
                return null;

            var result = new List<AutomationPeer>();

            foreach (var child in children)
            {
                if (child is Control c)
                {
                    var peer = GetOrCreate(c);
                    if (c.IsVisible)
                        result.Add(peer);
                }
            }

            return result;
        }

        protected override AutomationPeer? GetLabeledByCore()
        {
            var label = AutomationProperties.GetLabeledBy(Owner);
            return label is Control c ? GetOrCreate(c) : null;
        }

        protected override string? GetNameCore()
        {
            var result = AutomationProperties.GetName(Owner);

            if (string.IsNullOrWhiteSpace(result) && GetLabeledBy() is AutomationPeer labeledBy)
            {
                result = labeledBy.GetName();
            }

            return result;
        }

        protected override int GetPositionInSetCore()
        {
            if (Owner.IsSet(AutomationProperties.PositionInSetProperty))
                return AutomationProperties.GetPositionInSet(Owner);

            var itemsControl = ItemsControl.ItemsControlFromItemContainer(Owner);
            var index = itemsControl?.IndexFromContainer(Owner) ?? -1;
            return index >= 0 ? index + 1 : -1;
        }

        protected override int GetSizeOfSetCore()
        {
            if (Owner.IsSet(AutomationProperties.SizeOfSetProperty))
                return AutomationProperties.GetSizeOfSet(Owner);

            return ItemsControl.ItemsControlFromItemContainer(Owner)?.ItemCount ?? -1;
        }

        protected override string? GetHelpTextCore()
        {
            var result = AutomationProperties.GetHelpText(Owner);

            if (string.IsNullOrWhiteSpace(result))
            {
                var errors = DataValidationErrors.GetErrors(Owner);
                var errorsStringList = errors?.Select(x => x.ToString());
                result = errorsStringList != null ? string.Join(Environment.NewLine, errorsStringList.ToArray()) : null;
            }

            if (string.IsNullOrWhiteSpace(result))
            {
                result = ToolTip.GetTip(Owner) as string;
            }

            // Windows uses HelpText for placeholder text; macOS uses a separate property.
            if (string.IsNullOrWhiteSpace(result))
            {
                result = GetPlaceholderTextCore();
            }

            return result;
        }
        protected override AutomationLandmarkType? GetLandmarkTypeCore() => AutomationProperties.GetLandmarkType(Owner);
        protected override int GetHeadingLevelCore() => AutomationProperties.GetHeadingLevel(Owner);
        protected override AutomationPeer? GetParentCore()
        {
            EnsureConnected();
            return _parent;
        }
        
        private protected override AutomationPeer? GetVisualRootCore()
        {
            if (Owner?.PresentationSource?.InputRoot?.FocusRoot is Control c)
                return CreatePeerForElement(c);
            return null;
        }

        private protected override Rect? ToScreenCore(Rect rect)
        {
            if (Owner?.PresentationSource?.RootVisual is not { } root)
                return null;
            return new PixelRect(root.PointToScreen(rect.TopLeft), root.PointToScreen(rect.BottomRight)).ToRect(1);
        }

        /// <summary>
        /// Invalidates the peer's children and causes a re-read from <see cref="GetChildrenCore"/>.
        /// </summary>
        protected void InvalidateChildren()
        {
            // Clients may never query the children again: reference the existing peers that aren't visual children weakly.
            // We can't unlink their parent (this peer) right now as they might still be used.
            // The next call to GetOrCreateChildrenCore is going to remove them if needed.
            if (_children is { Count: > 0 } children)
            {
                _hadChildren = true;

                for (var i = 0; i < children.Count; ++i)
                {
                    var child = children[i];

                    if (!IsVisualChildPeer(child))
                        (_previousExternalChildren ??= new()).Add(new WeakReference<AutomationPeer>(child));
                }
            }

            _children = null;
            RaiseChildrenChangedEvent();
        }

        /// <summary>
        /// Invalidates the peer's parent.
        /// </summary>
        protected void InvalidateParent()
        {
            _parent = null;
            _parentValid = false;
        }

        internal bool HasContextMenu
        {
            get
            {
                using var route = Owner.BuildEventRoute(InputElement.ContextRequestedEvent);
                return route.HasHandlers;
            }
        }

        protected override bool ShowContextMenuCore()
        {
            var args = new ContextRequestedEventArgs();
            Owner.RaiseEvent(args);
            return args.Handled;
        }

        protected override AutomationLiveSetting GetLiveSettingCore() => AutomationProperties.GetLiveSetting(Owner);

        protected internal override bool TrySetParent(AutomationPeer? parent)
        {
            _parent = parent;
            return true;
        }

        protected override string? GetAcceleratorKeyCore() => AutomationProperties.GetAcceleratorKey(Owner);
        protected override string? GetAccessKeyCore() => AutomationProperties.GetAccessKey(Owner);
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Custom;
        protected override string? GetAutomationIdCore() => AutomationProperties.GetAutomationId(Owner) ?? Owner.Name;
        protected override Rect GetBoundingRectangleCore() => GetBounds(Owner);
        protected override string GetClassNameCore() => Owner.GetType().Name;
        protected override string? GetItemStatusCore() => AutomationProperties.GetItemStatus(Owner);
        protected override string? GetItemTypeCore() => AutomationProperties.GetItemType(Owner);
        protected override int GetPositionInSetCore() => AutomationProperties.GetPositionInSet(Owner);
        protected override int GetSizeOfSetCore() => AutomationProperties.GetSizeOfSet(Owner);
        protected override bool HasKeyboardFocusCore() => Owner.IsFocused;
        protected override bool IsContentElementCore() => true;
        protected override bool IsControlElementCore() => true;
        protected override bool IsEnabledCore() => Owner.IsEffectivelyEnabled;
        protected override bool IsKeyboardFocusableCore() => Owner.Focusable;
        protected override void SetFocusCore() => Owner.Focus();

        protected override AutomationControlType GetControlTypeOverrideCore()
        {
            return AutomationProperties.GetControlTypeOverride(Owner) ?? GetAutomationControlTypeCore();
        }

        protected override string GetClassNameOverrideCore()
        {
            return AutomationProperties.GetClassNameOverride(Owner) ?? GetClassNameCore();
        }

        protected override bool IsContentElementOverrideCore()
        {
            var view = AutomationProperties.GetAccessibilityView(Owner);
            return view == AccessibilityView.Default ? IsContentElementCore() : view >= AccessibilityView.Content;
        }

        protected override bool IsControlElementOverrideCore()
        {
            if (AutomationProperties.GetIsControlElementOverride(Owner) is { } isControlElement)
                return isControlElement;
            var view = AutomationProperties.GetAccessibilityView(Owner);
            return view == AccessibilityView.Default ? IsControlElementCore() : view >= AccessibilityView.Control;
        }

        protected override bool IsOffscreenCore()
        {
            return AutomationProperties.GetIsOffscreenBehavior(Owner) switch
            {
                IsOffscreenBehavior.Onscreen => false,
                IsOffscreenBehavior.Offscreen => true,
                IsOffscreenBehavior.FromClip => Owner.GetTransformedBounds() is not { } bounds ||
                    MathUtilities.IsZero(bounds.Clip.Width) ||
                    MathUtilities.IsZero(bounds.Clip.Height),
                _ => !Owner.IsEffectivelyVisible || !(Owner.GetVisualRoot()?.IsEffectivelyVisible ?? false),
            };
        }

        private static Rect GetBounds(Control control)
        {
            var root = control.GetVisualRoot();

            if (root is not Visual rootVisual)
                return default;

            var transform = control.TransformToVisual(rootVisual);

            if (!transform.HasValue)
                return default;

            return new Rect(control.Bounds.Size).TransformToAABB(transform.Value);
        }

        private void Initialize()
        {
            Owner.PropertyChanged += OwnerPropertyChanged;
            var visualChildren = Owner.VisualChildren;
            visualChildren.CollectionChanged += VisualChildrenChanged;
        }

        private void VisualChildrenChanged(object? sender, EventArgs e) => InvalidateChildren();

        private protected virtual Visual? GetVisualParent() => Owner.GetVisualParent();

        private void OwnerPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (e.Property == Visual.IsVisibleProperty)
            {
                var parent = GetVisualParent();
                if (parent is Control c)
                    (GetOrCreate(c) as ControlAutomationPeer)?.InvalidateChildren();
            }
            else if (e.Property == Visual.BoundsProperty || 
                     e.Property == Visual.RenderTransformProperty ||
                     e.Property == Visual.RenderTransformOriginProperty)
            {
                RaisePropertyChangedEvent(
                    AutomationElementIdentifiers.BoundingRectangleProperty,
                    null,
                    GetBounds(Owner));
            }
            else if (e.Property == Visual.VisualParentProperty)
            {
                InvalidateParent();
            }
            else if (e.Property == AutomationProperties.ItemStatusProperty)
            {
                RaisePropertyChangedEvent(
                    AutomationElementIdentifiers.ItemStatusProperty,
                    e.OldValue,
                    e.NewValue);
            }
            else if (e.Property == AutomationProperties.AutomationIdProperty)
            {
                RaisePropertyChangedEvent(
                    AutomationElementIdentifiers.AutomationIdProperty,
                    null,
                    GetAutomationId());
            }
            else if (e.Property == AutomationProperties.PositionInSetProperty)
            {
                RaisePropertyChangedEvent(
                    AutomationElementIdentifiers.PositionInSetProperty,
                    e.OldValue,
                    e.NewValue);
            }
            else if (e.Property == AutomationProperties.SizeOfSetProperty)
            {
                RaisePropertyChangedEvent(
                    AutomationElementIdentifiers.SizeOfSetProperty,
                    e.OldValue,
                    e.NewValue);
            }
        }


        private void EnsureConnected()
        {
            if (!_parentValid)
            {
                var parent = GetVisualParent();

                _parentValid = true;

                while (parent is object)
                {
                    if (parent is Control c)
                    {
                        var parentPeer = GetOrCreate(c);
                        parentPeer.GetChildren();
                        if (parentPeer is ControlAutomationPeer controlPeer)
                        {
                            parent = controlPeer.GetVisualParent();
                            continue;
                        }
                    }

                    parent = parent.GetVisualParent();
                }
            }
        }
    }
}

