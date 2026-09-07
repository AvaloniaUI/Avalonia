using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls.Automation.Peers;
using Avalonia.DBus;
using Avalonia.FreeDesktop.AtSpi.DBusXml;
using Avalonia.FreeDesktop.AtSpi.Handlers;
using Avalonia.Input.TextInput;
using Avalonia.Logging;
using Avalonia.Threading;
using static Avalonia.FreeDesktop.AtSpi.AtSpiConstants;

namespace Avalonia.FreeDesktop.AtSpi
{
    /// <summary>
    /// Represents an element in the AT-SPI tree, backed by an AutomationPeer.
    /// </summary>
    internal partial class AtSpiNode
    {
        private protected bool _detached;
        private bool _attached;
        private bool _childrenDirty = true;
        private List<AtSpiNode> _attachedChildren = [];
        private bool _childrenUpdatePosted;
        private HashSet<AutomationPeer>? _itemHosts;

        private readonly string _path;

        protected AtSpiNode(AutomationPeer peer, AtSpiServer server)
        {
            Peer = peer;
            Server = server;
            _path = server.AllocateNodePath();
        }

        public AutomationPeer Peer { get; }
        public AtSpiServer Server { get; }
        public string Path => _path;
        internal bool IsAttached => _attached && !_detached;
        internal AtSpiNode? Parent { get; private set; }
        internal IReadOnlyList<AtSpiNode> AttachedChildren => _attachedChildren;
        internal Task<IDisposable>? PathRegistrationTask { get; private set; }

        public HashSet<string> GetSupportedInterfaces()
        {
            var interfaces = new HashSet<string>(StringComparer.Ordinal) { IfaceAccessible, IfaceComponent };
            if (ApplicationHandler is not null) interfaces.Add(IfaceApplication);
            if (ActionHandler is not null) interfaces.Add(IfaceAction);
            if (ValueHandler is not null) interfaces.Add(IfaceValue);
            if (SelectionHandler is not null) interfaces.Add(IfaceSelection);
            if (TextHandler is not null) interfaces.Add(IfaceText);
            if (EditableTextHandler is not null) interfaces.Add(IfaceEditableText);
            if (ImageHandler is not null) interfaces.Add(IfaceImage);
            return interfaces;
        }

        internal AtSpiAccessibleHandler? AccessibleHandler { get; private set; }
        internal ApplicationNodeApplicationHandler? ApplicationHandler { get; private set; }
        internal AtSpiComponentHandler? ComponentHandler { get; private set; }
        internal AtSpiActionHandler? ActionHandler { get; private set; }
        internal AtSpiValueHandler? ValueHandler { get; private set; }
        internal AtSpiSelectionHandler? SelectionHandler { get; private set; }
        internal IOrgA11yAtspiText? TextHandler { get; private set; }

        // The AT-SPI character view of the peer's accessible text, alive while the node is attached.
        internal AtSpiTextModel? TextModel { get; private set; }
        internal AtSpiEditableTextHandler? EditableTextHandler { get; private set; }
        internal AtSpiImageHandler? ImageHandler { get; private set; }
        internal AtSpiEventObjectHandler? EventObjectHandler { get; private set; }
        internal AtSpiEventWindowHandler? EventWindowHandler { get; private set; }

        internal void BuildAndRegisterHandlers(
            IDBusConnection connection,
            SynchronizationContext? synchronizationContext = null)
        {
            var previousRegistrationTask = PathRegistrationTask;

            var targets = new List<object>();

            // Accessible - always present
            targets.Add(AccessibleHandler = new AtSpiAccessibleHandler(Server, this));

            if (Peer.GetProvider<IRootProvider>() is not null)
                targets.Add(ApplicationHandler = new ApplicationNodeApplicationHandler());

            // Component - all visual elements
            targets.Add(ComponentHandler = new AtSpiComponentHandler(Server, this));

            if (Peer.GetProvider<IInvokeProvider>() is not null ||
                Peer.GetProvider<IToggleProvider>() is not null ||
                Peer.GetProvider<IExpandCollapseProvider>() is not null ||
                Peer.GetProvider<IScrollProvider>() is not null ||
                Peer.GetProvider<ISelectionItemProvider>() is not null ||
                Peer is ControlAutomationPeer { HasContextMenu: true })
            {
                targets.Add(ActionHandler = new AtSpiActionHandler(Server, this));
            }

            if (Peer.GetProvider<IRangeValueProvider>() is not null)
                targets.Add(ValueHandler = new AtSpiValueHandler(Server, this));

            if (Peer.GetProvider<ISelectionProvider>() is not null)
                targets.Add(SelectionHandler = new AtSpiSelectionHandler(Server, this));

            // A control that exposes a text view gets the full Text interface; one that only exposes a
            // value gets the value read as text.
            if (TextModel is { } textModel)
                targets.Add(TextHandler = new AtSpiAccessibleTextHandler(this, textModel));
            else if (Peer.GetProvider<IValueProvider>() is not null && Peer.GetProvider<IRangeValueProvider>() is null)
                targets.Add(TextHandler = new AtSpiTextHandler(this));

            if (TextHandler is not null && Peer.GetProvider<IValueProvider>() is { IsReadOnly: false })
                targets.Add(EditableTextHandler = new AtSpiEditableTextHandler(this));

            if (Peer.GetAutomationControlType() == AutomationControlType.Image)
                targets.Add(ImageHandler = new AtSpiImageHandler(Server, this));

            // Event handlers - always present
            targets.Add(EventObjectHandler = new AtSpiEventObjectHandler(Server, Path));

            if (this is RootAtSpiNode)
                targets.Add(EventWindowHandler = new AtSpiEventWindowHandler(Server, Path));

            PathRegistrationTask = ReplacePathRegistrationAsync(
                previousRegistrationTask,
                connection,
                targets,
                synchronizationContext);
        }

        internal static AtSpiNode Create(AutomationPeer peer, AtSpiServer server)
        {
            return peer.GetProvider<IRootProvider>() is not null
                ? new RootAtSpiNode(peer, server)
                : new AtSpiNode(peer, server);
        }

        internal static string GetAccessibleName(AutomationPeer peer)
        {
            var name = peer.GetName();
            if (!string.IsNullOrWhiteSpace(name))
                return name;

            var visualTypeName = peer.GetClassName();
            return string.IsNullOrWhiteSpace(visualTypeName) ? string.Empty : visualTypeName;
        }

        /// <summary>
        /// Gets what a live region announces when its name changes.
        /// </summary>
        /// <returns>False when the peer is not a live region or has no name to announce.</returns>
        internal static bool TryGetLiveAnnouncement(AutomationPeer peer, out string text, out AtSpiLive politeness)
        {
            text = peer.GetName();
            politeness = peer.GetLiveSetting() switch
            {
                AutomationLiveSetting.Polite => AtSpiLive.Polite,
                AutomationLiveSetting.Assertive => AtSpiLive.Assertive,
                _ => AtSpiLive.None,
            };

            return politeness != AtSpiLive.None && !string.IsNullOrWhiteSpace(text);
        }

        /// <summary>
        /// Builds the AT-SPI object attributes reported for this node.
        /// </summary>
        /// <returns>The attributes shared by Accessible.GetAttributes and Collection matching.</returns>
        internal AtSpiAttributeSet GetAttributes()
        {
            var peer = Peer;
            var attrs = new AtSpiAttributeSet { ["toolkit"] = "Avalonia" };

            var name = peer.GetName();
            if (!string.IsNullOrEmpty(name))
                attrs["explicit-name"] = "true";

            var acceleratorKey = peer.GetAcceleratorKey();
            if (!string.IsNullOrEmpty(acceleratorKey))
                attrs["accelerator-key"] = acceleratorKey;

            var accessKey = peer.GetAccessKey();
            if (!string.IsNullOrEmpty(accessKey))
                attrs["access-key"] = accessKey;

            var placeholderText = peer.GetPlaceholderText();
            if (!string.IsNullOrEmpty(placeholderText))
                attrs["placeholder-text"] = placeholderText;

            var headingLevel = peer.GetHeadingLevel();
            if (headingLevel > 0)
                attrs["level"] = headingLevel.ToString(CultureInfo.InvariantCulture);

            var position = peer.GetPositionInSet();
            if (position > 0)
                attrs["posinset"] = position.ToString(CultureInfo.InvariantCulture);

            var size = peer.GetSizeOfSet();
            if (size > 0)
                attrs["setsize"] = size.ToString(CultureInfo.InvariantCulture);

            if (this is RootAtSpiNode { WindowImpl.Handle: { HandleDescriptor: "XID" } handle })
                attrs["avalonia-window-handle"] = handle.Handle.ToInt64().ToString(CultureInfo.InvariantCulture);

            return attrs;
        }

        internal void Attach(AtSpiNode? parent)
        {
            if (_detached)
                return;

            if (_attached)
            {
                Parent = parent;
                return;
            }

            _attached = true;
            _childrenDirty = true;
            Parent = parent;
            Peer.ChildrenChanged += OnPeerChildrenChanged;
            Peer.PropertyChanged += OnPeerPropertyChanged;

            if (Peer.GetProvider<IAccessibleText>() is { } accessibleText)
            {
                TextModel = new AtSpiTextModel(accessibleText);
                TextModel.RecordBaseline();
                _lastCaretOffset = TextModel.ToOffset(accessibleText.GetCaret().Start);
                _hadTextSelection = !accessibleText.GetSelection().IsEmpty;
                accessibleText.Document.TextChanged += OnPlainTextChanged;
                accessibleText.SelectionChanged += OnTextSelectionChanged;
            }

            if (Server.A11yConnection is { } connection)
                BuildAndRegisterHandlers(connection, Server.SyncContext);
        }

        internal void SetParent(AtSpiNode? parent) => Parent = parent;

        internal bool RemoveAttachedChild(AtSpiNode child) => _attachedChildren.Remove(child);

        // Present a selection container's realized item containers as its direct
        // AT-SPI children so SelectChild-by-index and parent lookups work.
        private IReadOnlyList<AutomationPeer> GetChildPeers()
        {
            if (Peer.GetProvider<ISelectionProvider>() is null)
                return Peer.GetChildren();

            var items = new List<AutomationPeer>();
            var hosts = new HashSet<AutomationPeer>();
            CollectSelectionItemPeers(Peer.GetChildren(), items, hosts);
            WatchItemHosts(hosts);
            return items.Count > 0 ? items : Peer.GetChildren();
        }

        private static void CollectSelectionItemPeers(
            IReadOnlyList<AutomationPeer> peers, List<AutomationPeer> result, HashSet<AutomationPeer>? hosts)
        {
            foreach (var peer in peers)
            {
                if (peer is InteropAutomationPeer)
                    continue;

                if (peer.GetProvider<ISelectionItemProvider>() is not null)
                {
                    result.Add(peer);
                }
                else
                {
                    // A popup is its own window, whose node already follows the peers inside it.
                    var hostsToWatch = peer.GetProvider<IRootProvider>() is null ? hosts : null;
                    hostsToWatch?.Add(peer);
                    CollectSelectionItemPeers(peer.GetChildren(), result, hostsToWatch);
                }
            }
        }

        // The peers between a selection container and its items, such as its items panel, have no node of their
        // own, so a change to their children is a change to this node's.
        private void WatchItemHosts(HashSet<AutomationPeer> hosts)
        {
            foreach (var host in _itemHosts ?? [])
            {
                if (!hosts.Contains(host))
                    host.ChildrenChanged -= OnPeerChildrenChanged;
            }

            foreach (var host in hosts)
            {
                if (_itemHosts?.Contains(host) != true)
                    host.ChildrenChanged += OnPeerChildrenChanged;
            }

            _itemHosts = hosts;
        }

        internal IReadOnlyList<AtSpiNode> EnsureChildren()
        {
            if (!IsAttached)
                return Array.Empty<AtSpiNode>();

            if (_childrenDirty)
                UpdateChildren(null);

            return _attachedChildren;
        }

        /// <summary>
        /// Lists the removals and additions that turn one child list into another.
        /// </summary>
        /// <param name="oldChildren">The children before the change.</param>
        /// <param name="newChildren">The children after the change.</param>
        /// <param name="removed">Receives each removed child with its index in <paramref name="oldChildren"/>, highest index first.</param>
        /// <param name="added">Receives each added child with its index in <paramref name="newChildren"/>, lowest index first.</param>
        /// <remarks>
        /// Applying the removals and then the additions in the order given turns the old list into the new one.
        /// A child that changed position is reported as removed and added.
        /// </remarks>
        internal static void DiffChildren<T>(
            IReadOnlyList<T> oldChildren,
            IReadOnlyList<T> newChildren,
            List<(int Index, T Child)> removed,
            List<(int Index, T Child)> added)
            where T : class
        {
            var oldIndices = new Dictionary<T, int>(oldChildren.Count);
            for (var i = 0; i < oldChildren.Count; i++)
                oldIndices[oldChildren[i]] = i;

            // Children that keep their place must stay in the same order in both lists. Keeping the longest
            // increasing run of old indices, taken in new order, reports the fewest moves.
            var common = new List<T>();
            var commonOldIndices = new List<int>();
            foreach (var child in newChildren)
            {
                if (oldIndices.TryGetValue(child, out var oldIndex))
                {
                    common.Add(child);
                    commonOldIndices.Add(oldIndex);
                }
            }

            var kept = new HashSet<T>();
            foreach (var position in LongestIncreasingRun(commonOldIndices))
                kept.Add(common[position]);

            for (var i = oldChildren.Count - 1; i >= 0; i--)
            {
                if (!kept.Contains(oldChildren[i]))
                    removed.Add((i, oldChildren[i]));
            }

            for (var i = 0; i < newChildren.Count; i++)
            {
                if (!kept.Contains(newChildren[i]))
                    added.Add((i, newChildren[i]));
            }
        }

        // Returns the positions of a longest strictly increasing subsequence of the values.
        private static List<int> LongestIncreasingRun(List<int> values)
        {
            // tails[k] is the position of the smallest value that ends an increasing run of length k + 1.
            var tails = new List<int>();
            var previous = new int[values.Count];
            for (var i = 0; i < values.Count; i++)
            {
                int low = 0, high = tails.Count;
                while (low < high)
                {
                    var middle = (low + high) / 2;
                    if (values[tails[middle]] < values[i])
                        low = middle + 1;
                    else
                        high = middle;
                }

                previous[i] = low > 0 ? tails[low - 1] : -1;
                if (low == tails.Count)
                    tails.Add(i);
                else
                    tails[low] = i;
            }

            var run = new List<int>(tails.Count);
            for (var i = tails.Count > 0 ? tails[tails.Count - 1] : -1; i >= 0; i = previous[i])
                run.Add(i);
            return run;
        }

        // Rebuilds the child list. With an event handler, reports each change to clients as AT-SPI specifies.
        private void UpdateChildren(AtSpiEventObjectHandler? eventHandler)
        {
            var oldChildren = _attachedChildren;
            var childPeers = GetChildPeers();
            var newChildren = new List<AtSpiNode>(childPeers.Count);
            foreach (var childPeer in childPeers)
            {
                if (childPeer is InteropAutomationPeer)
                    continue;

                var childNode = Server.GetOrCreateNode(childPeer);
                if (Server.AttachNode(childNode, this))
                    newChildren.Add(childNode);
            }

            _attachedChildren = newChildren;
            _childrenDirty = false;

            if (oldChildren.Count == 0 && eventHandler is null)
                return;

            var removed = new List<(int Index, AtSpiNode Child)>();
            var added = new List<(int Index, AtSpiNode Child)>();
            DiffChildren(oldChildren, newChildren, removed, added);

            if (removed.Count > 0)
            {
                var remaining = new HashSet<AtSpiNode>(newChildren);
                foreach (var (index, child) in removed)
                {
                    // The reference must be sent before the child is detached, when it becomes the null reference.
                    eventHandler?.EmitChildrenChangedSignal("remove", index, GetChildVariant(child));

                    if (!remaining.Contains(child) && ReferenceEquals(child.Parent, this))
                        Server.DetachSubtreeRecursive(child);
                }
            }

            if (eventHandler is null)
                return;

            foreach (var (index, child) in added)
                eventHandler.EmitChildrenChangedSignal("add", index, GetChildVariant(child));
        }

        private DBusVariant GetChildVariant(AtSpiNode child) =>
            new(Server.GetReference(child).ToDbusStruct());

        public virtual void Detach()
        {
            if (_detached)
                return;

            _detached = true;
            _attached = false;
            _childrenDirty = true;
            _attachedChildren.Clear();
            Parent = null;
            Peer.ChildrenChanged -= OnPeerChildrenChanged;
            Peer.PropertyChanged -= OnPeerPropertyChanged;
            if (_itemHosts is not null)
                WatchItemHosts([]);

            if (TextModel is { } textModel)
            {
                textModel.Text.Document.TextChanged -= OnPlainTextChanged;
                textModel.Text.SelectionChanged -= OnTextSelectionChanged;
                textModel.Detach();
                TextModel = null;
            }

            DisposePathRegistration();
        }

        internal async Task DisposePathRegistrationAsync()
        {
            var registrationTask = PathRegistrationTask;
            PathRegistrationTask = null;
            await DisposeRegistrationAsync(registrationTask).ConfigureAwait(false);
        }

        internal void DisposePathRegistration()
        {
            var registrationTask = PathRegistrationTask;
            PathRegistrationTask = null;

            if (registrationTask is null)
                return;

            if (registrationTask.IsCompletedSuccessfully)
            {
                registrationTask.Result.Dispose();
                return;
            }

            _ = DisposeRegistrationAsync(registrationTask);
        }

        private async Task<IDisposable> ReplacePathRegistrationAsync(
            Task<IDisposable>? previousRegistrationTask,
            IDBusConnection connection,
            IReadOnlyCollection<object> targets,
            SynchronizationContext? synchronizationContext)
        {
            await DisposeRegistrationAsync(previousRegistrationTask).ConfigureAwait(false);
            return await connection.RegisterObjects((DBusObjectPath)Path, targets, synchronizationContext)
                .ConfigureAwait(false);
        }

        private static async Task DisposeRegistrationAsync(Task<IDisposable>? registrationTask)
        {
            if (registrationTask is null)
                return;

            try
            {
                var registration = await registrationTask.ConfigureAwait(false);
                registration.Dispose();
            }
            catch (Exception e)
            {
                // Best-effort cleanup: path may have failed to register or connection may be gone.
                Logger.TryGet(LogEventLevel.Debug, LogArea.FreeDesktopPlatform)?
                    .Log(null, "AT-SPI node path registration cleanup failed: {Exception}", e);
            }
        }

        private void OnPeerChildrenChanged(object? sender, EventArgs e)
        {
            if (Server.A11yConnection is null || !IsAttached)
                return;

            // No client has read these children, so there is nothing to report. The next read builds them.
            if (_childrenDirty || _childrenUpdatePosted)
                return;

            // Scrolling realizes and recycles many items at once; one update afterwards reports only the net change.
            _childrenUpdatePosted = true;
            Dispatcher.UIThread.Post(() =>
            {
                _childrenUpdatePosted = false;
                if (IsAttached && !_childrenDirty)
                    UpdateChildren(Server.HasEventListeners ? EventObjectHandler : null);
            });
        }

        private void OnPeerPropertyChanged(object? sender, AutomationPropertyChangedEventArgs e)
        {
            if (Server.A11yConnection is null || !Server.HasEventListeners)
                return;

            if (EventObjectHandler is not { } eventHandler)
                return;

            if (e.Property == AutomationElementIdentifiers.NameProperty)
            {
                eventHandler.EmitPropertyChangeSignal(
                    "accessible-name",
                    new DBusVariant(GetAccessibleName(Peer)));

                if (TryGetLiveAnnouncement(Peer, out var text, out var politeness))
                    eventHandler.EmitAnnouncementSignal(text, politeness);
            }
            else if (e.Property == AutomationElementIdentifiers.IsPasswordProperty)
            {
                eventHandler.EmitPropertyChangeSignal(
                    "accessible-role",
                    new DBusVariant((uint)ToAtSpiRole(Peer.GetAutomationControlType(), Peer)));
            }
            else if (e.Property == AutomationElementIdentifiers.HelpTextProperty)
            {
                eventHandler.EmitPropertyChangeSignal(
                    "accessible-description",
                    new DBusVariant(e.NewValue?.ToString() ?? string.Empty));
            }
            else if (e.Property == TogglePatternIdentifiers.ToggleStateProperty)
            {
                var newState = e.NewValue is ToggleState ts ? ts : ToggleState.Off;
                eventHandler.EmitStateChangedSignal(
                    "checked", newState == ToggleState.On ? 1 : 0, new DBusVariant(0));
                eventHandler.EmitStateChangedSignal(
                    "indeterminate", newState == ToggleState.Indeterminate ? 1 : 0, new DBusVariant(0));
            }
            else if (e.Property == ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty)
            {
                var newState = e.NewValue is ExpandCollapseState ecs ? ecs : ExpandCollapseState.Collapsed;
                eventHandler.EmitStateChangedSignal(
                    "expanded", newState == ExpandCollapseState.Expanded ? 1 : 0, new DBusVariant(0));
                eventHandler.EmitStateChangedSignal(
                    "collapsed", newState == ExpandCollapseState.Collapsed ? 1 : 0, new DBusVariant(0));
            }
            else if (e.Property == ValuePatternIdentifiers.ValueProperty)
            {
                eventHandler.EmitPropertyChangeSignal(
                    "accessible-value",
                    new DBusVariant(e.NewValue?.ToString() ?? string.Empty));
            }
            else if (e.Property == SelectionPatternIdentifiers.SelectionProperty)
            {
                eventHandler.EmitSelectionChangedSignal();
            }
            else if (e.Property == AutomationElementIdentifiers.BoundingRectangleProperty)
            {
                eventHandler.EmitBoundsChangedSignal();
            }
        }

        private void OnPlainTextChanged(object? sender, TextChange e)
        {
            // Always advance the model's baseline so the next change is diffed against what was last
            // drawn, even while nobody listens.
            if (TextModel?.TakeChange(e.Inserted) is not { } change)
                return;

            if (Server.A11yConnection is null || !Server.HasEventListeners || EventObjectHandler is not { } eventHandler)
                return;

            // AT-SPI models a replacement as a delete followed by an insert, each signal carrying the
            // affected text (as drawn) so clients do not have to re-read the document. Offsets and
            // lengths are characters.
            if (change.Removed.Length > 0)
                eventHandler.EmitTextChangedSignal(
                    "delete", change.Offset, AtSpiTextModel.CodePoints(change.Removed), change.Removed);

            if (change.Inserted.Length > 0)
                eventHandler.EmitTextChangedSignal(
                    "insert", change.Offset, AtSpiTextModel.CodePoints(change.Inserted), change.Inserted);
        }

        // The last reported caret offset and whether a non-empty selection was last reported, so a
        // caret move is announced once and collapsing a selection still emits a final
        // text-selection-changed.
        private int _lastCaretOffset;
        private bool _hadTextSelection;

        private void OnTextSelectionChanged(object? sender, EventArgs e)
        {
            if (TextModel is not { } textModel)
                return;

            var caretOffset = textModel.ToOffset(textModel.Text.GetCaret().Start);
            var hasSelection = !textModel.Text.GetSelection().IsEmpty;
            var caretMoved = caretOffset != _lastCaretOffset;
            var selectionChanged = hasSelection || _hadTextSelection;
            _lastCaretOffset = caretOffset;
            _hadTextSelection = hasSelection;

            if (Server.A11yConnection is null || !Server.HasEventListeners || EventObjectHandler is not { } eventHandler)
                return;

            if (caretMoved)
                eventHandler.EmitTextCaretMovedSignal(caretOffset);

            if (selectionChanged)
                eventHandler.EmitTextSelectionChangedSignal();
        }
    }
}
