using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Linq;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Utils;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Logging;
using Avalonia.Utilities;
using Avalonia.VisualTree;

namespace Avalonia.Controls
{
    /// <summary>
    /// Arranges and virtualizes content on a single line that is oriented either horizontally or vertically.
    /// </summary>
    /// <remarks>
    /// When hosted by an <see cref="IScrollAnchorProvider"/>, changes to the available size
    /// perpendicular to <see cref="Orientation"/> preserve the current scroll anchor.
    /// The sizes of unrealized items, and therefore the scroll extent, are estimated.
    /// </remarks>
    public class VirtualizingStackPanel : VirtualizingPanel, IScrollSnapPointsInfo
    {
        /// <summary>
        /// Defines the <see cref="Orientation"/> property.
        /// </summary>
        public static readonly StyledProperty<Orientation> OrientationProperty =
            StackPanel.OrientationProperty.AddOwner<VirtualizingStackPanel>();

        /// <summary>
        /// Defines the <see cref="AreHorizontalSnapPointsRegular"/> property.
        /// </summary>
        public static readonly StyledProperty<bool> AreHorizontalSnapPointsRegularProperty =
            AvaloniaProperty.Register<VirtualizingStackPanel, bool>(nameof(AreHorizontalSnapPointsRegular));

        /// <summary>
        /// Defines the <see cref="AreVerticalSnapPointsRegular"/> property.
        /// </summary>
        public static readonly StyledProperty<bool> AreVerticalSnapPointsRegularProperty =
            AvaloniaProperty.Register<VirtualizingStackPanel, bool>(nameof(AreVerticalSnapPointsRegular));

        /// <summary>
        /// Defines the <see cref="HorizontalSnapPointsChanged"/> event.
        /// </summary>
        public static readonly RoutedEvent<RoutedEventArgs> HorizontalSnapPointsChangedEvent =
            RoutedEvent.Register<VirtualizingStackPanel, RoutedEventArgs>(
                nameof(HorizontalSnapPointsChanged),
                RoutingStrategies.Bubble);

        /// <summary>
        /// Defines the <see cref="VerticalSnapPointsChanged"/> event.
        /// </summary>
        public static readonly RoutedEvent<RoutedEventArgs> VerticalSnapPointsChangedEvent =
            RoutedEvent.Register<VirtualizingStackPanel, RoutedEventArgs>(
                nameof(VerticalSnapPointsChanged),
                RoutingStrategies.Bubble);
        /// <summary>
        /// Defines the <see cref="CacheLength"/> property.
        /// </summary>
        public static readonly StyledProperty<double> CacheLengthProperty =
            AvaloniaProperty.Register<VirtualizingStackPanel, double>(nameof(CacheLength), 0.0,
                validate: v => v is >= 0 and <= 2);

        private static readonly AttachedProperty<object?> RecycleKeyProperty =
            AvaloniaProperty.RegisterAttached<VirtualizingStackPanel, Control, object?>("RecycleKey");

        private readonly Action<Control, int> _recycleElement;
        private readonly Action<Control> _recycleElementOnItemRemoved;
        private readonly Action<Control, int, int> _updateElementIndex;
        private int _scrollToIndex = -1;
        private Control? _scrollToElement;
        private bool _isInLayout;
        private bool _isWaitingForViewportUpdate;
        private double _lastEstimatedElementSizeU = 25;
        private RealizedStackElements? _measureElements;
        private RealizedStackElements? _realizedElements;
        // The first two samples track leading rows. The other two give us
        // information about data rows when the list starts with fixed headers.
        private const int InteriorSample = 2;
        private const int PredecessorSample = 3;
        private readonly (int Index, double Size, Size Constraint)?[] _prefixSamples = new (int, double, Size)?[4];
        private readonly (int Index, double Size)?[] _previousJumpSamples = new (int, double)?[2];
        private int _measuredPrefixSamples;
        private bool _prefixResized;
        private Size? _lastMeasureSize;
        private Orientation _lastMeasureOrientation;
        private bool _realizedElementsFromEmptyViewport;
        private bool _hasMeasuredViewport;
        private IScrollAnchorProvider? _scrollAnchorProvider;
        private Rect _viewport;
        private Dictionary<object, Stack<Control>>? _recyclePool;
        // Supplied controls stay logically owned while detached. Remember the
        // last index announced to each control for when it rejoins the window.
        private Dictionary<Control, int>? _ownContainers;
        private Control? _focusedElement;
        private int _focusedIndex = -1;
        private Control? _realizingElement;
        private int _realizingIndex = -1;
        private double _bufferFactor;

        private bool _hasReachedStart = false;
        private bool _hasReachedEnd = false;
        private Rect _lastMeasuredExtendedViewport;
        private Rect _lastKnownExtendedViewport;

        static VirtualizingStackPanel()
        {
            CacheLengthProperty.Changed.AddClassHandler<VirtualizingStackPanel>((x, e) => x.OnCacheLengthChanged(e));
        }

        public VirtualizingStackPanel()
        {
            _recycleElement = RecycleElement;
            _recycleElementOnItemRemoved = RecycleElementOnItemRemoved;
            _updateElementIndex = UpdateElementIndex;

            _bufferFactor = Math.Max(0, CacheLength);
            EffectiveViewportChanged += OnEffectiveViewportChanged;
        }

        /// <summary>
        /// Gets or sets the axis along which items are laid out.
        /// </summary>
        /// <value>
        /// One of the enumeration values that specifies the axis along which items are laid out.
        /// The default is Vertical.
        /// </value>
        public Orientation Orientation
        {
            get => GetValue(OrientationProperty);
            set => SetValue(OrientationProperty, value);
        }

        /// <summary>
        /// Occurs when the measurements for horizontal snap points change.
        /// </summary>
        public event EventHandler<RoutedEventArgs>? HorizontalSnapPointsChanged
        {
            add => AddHandler(HorizontalSnapPointsChangedEvent, value);
            remove => RemoveHandler(HorizontalSnapPointsChangedEvent, value);
        }

        /// <summary>
        /// Occurs when the measurements for vertical snap points change.
        /// </summary>
        public event EventHandler<RoutedEventArgs>? VerticalSnapPointsChanged
        {
            add => AddHandler(VerticalSnapPointsChangedEvent, value);
            remove => RemoveHandler(VerticalSnapPointsChangedEvent, value);
        }

        /// <summary>
        /// Gets or sets whether the horizontal snap points for the <see cref="VirtualizingStackPanel"/> are equidistant from each other.
        /// </summary>
        public bool AreHorizontalSnapPointsRegular
        {
            get => GetValue(AreHorizontalSnapPointsRegularProperty);
            set => SetValue(AreHorizontalSnapPointsRegularProperty, value);
        }

        /// <summary>
        /// Gets or sets whether the vertical snap points for the <see cref="VirtualizingStackPanel"/> are equidistant from each other.
        /// </summary>
        public bool AreVerticalSnapPointsRegular
        {
            get => GetValue(AreVerticalSnapPointsRegularProperty);
            set => SetValue(AreVerticalSnapPointsRegularProperty, value);
        }

        /// <summary>
        /// Gets or sets the CacheLength.
        /// </summary>
        /// <remarks>The factor determines how much additional space to maintain above and below the viewport.
        /// A value of 0.5 means half the viewport size will be buffered on each side (up-down or left-right)
        /// This uses more memory as more UI elements are realized, but greatly reduces the number of Measure-Arrange
        /// cycles which can cause heavy GC pressure depending on the complexity of the item layouts.
        /// </remarks>
        public double CacheLength
        {
            get => GetValue(CacheLengthProperty);
            set => SetValue(CacheLengthProperty, value);
        }

        /// <summary>
        /// Gets the index of the first realized element, or -1 if no elements are realized.
        /// </summary>
        public int FirstRealizedIndex => _realizedElements?.FirstIndex ?? -1;

        /// <summary>
        /// Gets the index of the last realized element, or -1 if no elements are realized.
        /// </summary>
        public int LastRealizedIndex => _realizedElements?.LastIndex ?? -1;

        /// <summary>
        /// Returns the viewport that contains any visible elements
        /// </summary>
        internal Rect ViewPort => _viewport;

        /// <summary>
        /// Returns the extended viewport that contains any visible elements and the additional elements for fast scrolling (viewport * CacheLength * 2)
        /// </summary>
        internal Rect LastMeasuredExtendedViewPort => _lastMeasuredExtendedViewport;

        protected override Size MeasureOverride(Size availableSize)
        {
            var items = Items;

            if (items.Count == 0)
                return default;

            var orientation = Orientation;

            // If we're bringing an item into view, ignore any layout passes until we receive a new
            // effective viewport.
            if (_isWaitingForViewportUpdate)
                return EstimateDesiredSize(orientation, items.Count);

            _isInLayout = true;

            try
            {
                var preservedAnchor = ValidateStartU(availableSize, GetAnchorForConstraintChange(availableSize));
                _realizedElements ??= new();
                _measureElements ??= new();

                // We need to set the lastEstimatedElementSizeU before calling CalculateDesiredSize()
                _ = EstimateElementSizeU();

                // We handle horizontal and vertical layouts here so X and Y are abstracted to:
                // - Horizontal layouts: U = horizontal, V = vertical
                // - Vertical layouts: U = vertical, V = horizontal
                var viewport = CalculateMeasureViewport(orientation, items, preservedAnchor);

                // If the viewport is disjunct then we can recycle everything.
                if (viewport.viewportIsDisjunct)
                {
                    _realizedElements.RecycleAllElements(_recycleElement);
                    // Measure prefix samples while a recycled container is still
                    // available, before the new viewport consumes the entire pool.
                    if (viewport.anchorU <= viewport.viewportUStart)
                        MeasurePrefixSamples(viewport.anchorIndex, orientation, availableSize, true);
                }
                else if (viewport.recycleAfterIndex is { } recycleAfterIndex)
                    _realizedElements.RecycleElementsAfter(recycleAfterIndex, _recycleElement);

                // Do the measure, creating/recycling elements as necessary to fill the viewport. Don't
                // write to _realizedElements yet, only _measureElements.
                RealizeElements(items, availableSize, ref viewport);
                _realizedElementsFromEmptyViewport = _lastMeasuredExtendedViewport.Width <= 0 ||
                    _lastMeasuredExtendedViewport.Height <= 0;
                _hasMeasuredViewport |= !_realizedElementsFromEmptyViewport;

                // Now swap the measureElements and realizedElements collection.
                (_measureElements, _realizedElements) = (_realizedElements, _measureElements);
                _measureElements.ResetForReuse();

                // Remember a bounded sample of the prefix, without retaining containers.
                for (var i = 0; i < 2; ++i)
                {
                    var index = _prefixSamples[i]?.Index ?? i;
                    if (_realizedElements.GetElement(index) is { } element)
                        RememberMeasuredSize(i, index, element);
                }

                // Scrolling back moves the predecessor into view. Keep the interior
                // sample until we reach it, then halve its distance from the start.
                // This avoids building an offscreen predecessor on every step.
                MeasurePrefixSamples(_realizedElements.FirstIndex, orientation, availableSize, viewport.viewportIsDisjunct);

                // A source replacement reports Remove followed by Add. Restore the
                // active container only once the final indices are known.
                if (_focusedElement is null && _ownContainers is not null &&
                    KeyboardNavigation.GetTabOnceActiveElement(ItemsControl!) is Control { VisualParent: null } active)
                    UpdateTabOnceActiveElement(active);

                _focusedElement?.Measure(availableSize);

                return CalculateDesiredSize(orientation, items.Count, viewport);
            }
            finally
            {
                _isInLayout = false;
            }
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            if (_realizedElements is null)
                return default;

            _isInLayout = true;

            try
            {
                var orientation = Orientation;
                var u = _realizedElements!.StartU;

                // Collection changes before the realized range make its exact position unstable
                // until the next measure. ScrollIntoView can intentionally defer that measure
                // while waiting for an updated viewport, so use the same position estimate used
                // when realizing an element instead of arranging the range at NaN.
                if (double.IsNaN(u))
                    u = GetOrEstimateElementU(_realizedElements.FirstIndex);

                for (var i = 0; i < _realizedElements.Count; ++i)
                {
                    var e = _realizedElements.Elements[i];

                    if (e is not null)
                    {
                        var sizeU = _realizedElements.SizeU[i];
                        var rect = orientation == Orientation.Horizontal ?
                            new Rect(u, 0, sizeU, finalSize.Height) :
                            new Rect(0, u, finalSize.Width, sizeU);

                        e.Arrange(rect);

                        if (e.IsVisible && _viewport.Intersects(rect))
                        {
                            try
                            {
                                _scrollAnchorProvider?.RegisterAnchorCandidate(e);
                            }
                            catch (InvalidOperationException ex)
                            {
                                // Element might have been removed/reparented during virtualization; ignore but log for diagnostics.
                                Logger.TryGet(LogEventLevel.Verbose, LogArea.Layout)?.Log(this,
                                    "RegisterAnchorCandidate ignored for {Element}: not a descendant of ScrollAnchorProvider. {Message}",
                                    e, ex.Message);
                            }
                        }

                        u += orientation == Orientation.Horizontal ? rect.Width : rect.Height;
                    }
                }

                // Ensure that the focused element is in the correct position.
                if (_focusedElement is not null && _focusedIndex >= 0)
                {
                    var realizedEndU = u;
                    var sizeU = orientation == Orientation.Horizontal ?
                        _focusedElement.DesiredSize.Width :
                        _focusedElement.DesiredSize.Height;

                    u = GetOrEstimateElementU(_focusedIndex);

                    // The focused element's position is estimated as it's outside the realized
                    // range. A bad estimate must not place it over the realized elements in the
                    // viewport: an element before the realized range always ends at or before its
                    // start, and one after it always starts at or after its end.
                    if (_realizedElements.Count > 0 && !double.IsNaN(_realizedElements.StartU))
                    {
                        if (_focusedIndex < _realizedElements.FirstIndex)
                            u = Math.Min(u, _realizedElements.StartU - sizeU);
                        else if (_focusedIndex > _realizedElements.LastIndex)
                            u = Math.Max(u, realizedEndU);
                    }

                    var rect = orientation == Orientation.Horizontal ?
                        new Rect(u, 0, sizeU, finalSize.Height) :
                        new Rect(0, u, finalSize.Width, sizeU);

                    _focusedElement.Arrange(rect);
                }

                // New containers can already reflect a bulk resize while bindings
                // on the previous window still reported the old size in measure.
                if (_prefixResized)
                {
                    _prefixResized = false;
                    var previous = _lastEstimatedElementSizeU;
                    if (EstimateElementSizeU() != previous)
                    {
                        _realizedElements.InvalidateStartU();
                        InvalidateMeasure();
                    }
                }

                return finalSize;
            }
            finally
            {
                _isInLayout = false;

                RaiseEvent(new RoutedEventArgs(Orientation == Orientation.Horizontal ? HorizontalSnapPointsChangedEvent : VerticalSnapPointsChangedEvent));
            }
        }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            _scrollAnchorProvider = this.FindAncestorOfType<IScrollAnchorProvider>();
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnDetachedFromVisualTree(e);
            _scrollAnchorProvider = null;
        }

        protected override void OnItemsChanged(IReadOnlyList<object?> items, NotifyCollectionChangedEventArgs e)
        {
            Array.Clear(_previousJumpSamples);
            _measuredPrefixSamples = 0;
            var firstChangedIndex = e.Action switch
            {
                NotifyCollectionChangedAction.Add => e.NewStartingIndex,
                NotifyCollectionChangedAction.Move => Math.Min(e.OldStartingIndex, e.NewStartingIndex),
                NotifyCollectionChangedAction.Reset => -1,
                _ => e.OldStartingIndex,
            };
            for (var i = 0; i < _prefixSamples.Length; ++i)
            {
                if (_prefixSamples[i] is not { } sample || sample.Index < firstChangedIndex)
                    continue;

                var (index, size, constraint) = sample;
                _prefixSamples[i] = e.Action switch
                {
                    NotifyCollectionChangedAction.Add => (index + e.NewItems!.Count, size, constraint),
                    NotifyCollectionChangedAction.Remove when index >= e.OldStartingIndex + e.OldItems!.Count =>
                        (index - e.OldItems.Count, size, constraint),
                    NotifyCollectionChangedAction.Replace when index >= e.OldStartingIndex + e.OldItems!.Count =>
                        sample,
                    NotifyCollectionChangedAction.Move when index >= Math.Max(e.OldStartingIndex, e.NewStartingIndex) + e.OldItems!.Count =>
                        sample,
                    _ => null,
                };
            }
            InvalidateMeasure();

            // Always update special elements
            UpdateSpecialElementsOnItemsChanged(e);

            if (_realizedElements is null)
                return;

            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Add:
                    _realizedElements.ItemsInserted(e.NewStartingIndex, e.NewItems!.Count, _updateElementIndex);
                    break;
                case NotifyCollectionChangedAction.Remove:
                    if (e.OldStartingIndex + e.OldItems!.Count <= _realizedElements.FirstIndex)
                        UnregisterAnchorCandidates(_realizedElements);
                    _realizedElements.ItemsRemoved(e.OldStartingIndex, e.OldItems!.Count, _updateElementIndex, _recycleElementOnItemRemoved);
                    break;
                case NotifyCollectionChangedAction.Replace:
                    _realizedElements.ItemsReplaced(e.OldStartingIndex, e.OldItems!.Count, _recycleElementOnItemRemoved);
                    break;
                case NotifyCollectionChangedAction.Move:
                    if (e.OldStartingIndex < 0)
                    {
                        goto case NotifyCollectionChangedAction.Reset;
                    }

                    _realizedElements.ItemsRemoved(e.OldStartingIndex, e.OldItems!.Count, _updateElementIndex, _recycleElementOnItemRemoved);
                    var insertIndex = e.NewStartingIndex;

                    if (e.NewStartingIndex > e.OldStartingIndex)
                    {
                        insertIndex -= e.OldItems!.Count - 1;
                    }

                    _realizedElements.ItemsInserted(insertIndex, e.NewItems!.Count, _updateElementIndex);
                    break;
                case NotifyCollectionChangedAction.Reset:
                    _realizedElements.ItemsReset(_recycleElementOnItemRemoved);
                    break;
            }

            // Replacing ItemsSource reports a removal against the new source.
            // Release only controls that actually left, including detached ones.
            if (_ownContainers is { Count: > 0 } &&
                e.Action is NotifyCollectionChangedAction.Remove or NotifyCollectionChangedAction.Replace or NotifyCollectionChangedAction.Reset)
            {
                HashSet<object?>? remaining = null;
                var candidates = e.OldItems?.OfType<Control>() ?? _ownContainers.Keys.ToArray();
                foreach (var control in candidates)
                {
                    if (!_ownContainers.ContainsKey(control))
                        continue;
                    var retained = e.OldItems?.Count == 1 ? ItemsControl!.ItemsView.IndexOf(control) >= 0 :
                        (remaining ??= new(items, ReferenceEqualityComparer.Instance)).Contains(control);
                    if (!retained)
                    {
                        _ownContainers.Remove(control);
                        if (KeyboardNavigation.GetTabOnceActiveElement(ItemsControl!) == control)
                            KeyboardNavigation.SetTabOnceActiveElement(ItemsControl!, null);
                        ItemsControl!.RemoveLogicalChild(control);
                    }
                }
            }
        }

        private void UpdateSpecialElementsOnItemsChanged(NotifyCollectionChangedEventArgs e)
        {
            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Add:
                    if (_focusedElement is not null && e.NewStartingIndex <= _focusedIndex)
                    {
                        var oldIndex = _focusedIndex;
                        _focusedIndex += e.NewItems!.Count;
                        _updateElementIndex(_focusedElement, oldIndex, _focusedIndex);
                    }
                    if (_scrollToElement is not null && e.NewStartingIndex <= _scrollToIndex)
                    {
                        _scrollToIndex += e.NewItems!.Count;
                    }
                    break;
                case NotifyCollectionChangedAction.Remove:
                    if (_focusedElement is not null)
                    {
                        if (e.OldStartingIndex <= _focusedIndex && _focusedIndex < e.OldStartingIndex + e.OldItems!.Count)
                        {
                            RecycleFocusedElement();
                        }
                        else if (e.OldStartingIndex < _focusedIndex)
                        {
                            var oldIndex = _focusedIndex;
                            _focusedIndex -= e.OldItems!.Count;
                            _updateElementIndex(_focusedElement, oldIndex, _focusedIndex);
                        }
                    }
                    if (_scrollToElement is not null)
                    {
                        if (e.OldStartingIndex <= _scrollToIndex && _scrollToIndex < e.OldStartingIndex + e.OldItems!.Count)
                        {
                            RecycleScrollToElement();
                        }
                        else if (e.OldStartingIndex < _scrollToIndex)
                        {
                            _scrollToIndex -= e.OldItems!.Count;
                        }
                    }
                    break;
                case NotifyCollectionChangedAction.Replace:
                    if (_focusedElement is not null && e.OldStartingIndex <= _focusedIndex && _focusedIndex < e.OldStartingIndex + e.OldItems!.Count)
                    {
                        RecycleFocusedElement();
                    }
                    if (_scrollToElement is not null && e.OldStartingIndex <= _scrollToIndex && _scrollToIndex < e.OldStartingIndex + e.OldItems!.Count)
                    {
                        RecycleScrollToElement();
                    }
                    break;
                case NotifyCollectionChangedAction.Move:
                    if (e.OldStartingIndex < 0)
                    {
                        goto case NotifyCollectionChangedAction.Reset;
                    }

                    if (_focusedElement is not null)
                    {
                        if (e.OldStartingIndex <= _focusedIndex && _focusedIndex < e.OldStartingIndex + e.OldItems!.Count)
                        {
                            var oldIndex = _focusedIndex;
                            _focusedIndex = e.NewStartingIndex + (_focusedIndex - e.OldStartingIndex);
                            _updateElementIndex(_focusedElement, oldIndex, _focusedIndex);
                        }
                        else
                        {
                            var newFocusedIndex = _focusedIndex;

                            if (e.OldStartingIndex < _focusedIndex)
                            {
                                newFocusedIndex -= e.OldItems!.Count;
                            }

                            if (e.NewStartingIndex <= newFocusedIndex)
                            {
                                newFocusedIndex += e.NewItems!.Count;
                            }

                            if (newFocusedIndex != _focusedIndex)
                            {
                                var oldIndex = _focusedIndex;
                                _focusedIndex = newFocusedIndex;
                                _updateElementIndex(_focusedElement, oldIndex, _focusedIndex);
                            }
                        }
                    }

                    if (_scrollToElement is not null)
                    {
                        if (e.OldStartingIndex <= _scrollToIndex && _scrollToIndex < e.OldStartingIndex + e.OldItems!.Count)
                        {
                            _scrollToIndex = e.NewStartingIndex + (_scrollToIndex - e.OldStartingIndex);
                        }
                        else
                        {
                            var newScrollToIndex = _scrollToIndex;

                            if (e.OldStartingIndex < _scrollToIndex)
                            {
                                newScrollToIndex -= e.OldItems!.Count;
                            }

                            if (e.NewStartingIndex <= newScrollToIndex)
                            {
                                newScrollToIndex += e.NewItems!.Count;
                            }

                            _scrollToIndex = newScrollToIndex;
                        }
                    }
                    break;
                case NotifyCollectionChangedAction.Reset:
                    if (_focusedElement is not null)
                    {
                        RecycleFocusedElement();
                    }
                    if (_scrollToElement is not null)
                    {
                        RecycleScrollToElement();
                    }
                    break;
            }
        }

        protected override void OnItemsControlChanged(ItemsControl? oldValue)
        {
            base.OnItemsControlChanged(oldValue);

            Array.Clear(_prefixSamples);
            Array.Clear(_previousJumpSamples);
            _measuredPrefixSamples = 0;
            _prefixResized = false;
            _lastMeasureSize = null;
            _realizedElementsFromEmptyViewport = false;
            _hasMeasuredViewport = false;
            _realizedElements?.ResetForReuse();
            _measureElements?.ResetForReuse();
            _focusedElement = null;
            _scrollToElement = null;
            _focusedIndex = _scrollToIndex = -1;

            if (oldValue is not null)
            {
                oldValue.PropertyChanged -= OnItemsControlPropertyChanged;
                var active = KeyboardNavigation.GetTabOnceActiveElement(oldValue);
                foreach (var child in Children)
                {
                    if (_ownContainers?.ContainsKey(child) == true)
                        continue;
                    if (child == active)
                        KeyboardNavigation.SetTabOnceActiveElement(oldValue, null);
                    oldValue.ItemContainerGenerator.ClearItemContainer(child);
                    oldValue.RemoveLogicalChild(child);
                }
                if (_ownContainers is not null && oldValue.ItemsSource is not null)
                {
                    foreach (var control in _ownContainers.Keys)
                        oldValue.RemoveLogicalChild(control);
                }
                _ownContainers = null;
                _recyclePool = null;
            }
            if (ItemsControl is not null)
                ItemsControl.PropertyChanged += OnItemsControlPropertyChanged;
        }

        protected override IInputElement? GetControl(NavigationDirection direction, IInputElement? from, bool wrap)
        {
            var count = Items.Count;
            var fromControl = from as Control;

            if (count == 0 ||
                (fromControl is null && direction is not NavigationDirection.First and not NavigationDirection.Last))
                return null;

            var horiz = Orientation == Orientation.Horizontal;
            var fromIndex = fromControl != null ? IndexFromContainer(fromControl) : -1;
            var toIndex = fromIndex;

            switch (direction)
            {
                case NavigationDirection.First:
                    toIndex = 0;
                    break;
                case NavigationDirection.Last:
                    toIndex = count - 1;
                    break;
                case NavigationDirection.Next:
                    ++toIndex;
                    break;
                case NavigationDirection.Previous:
                    --toIndex;
                    break;
                case NavigationDirection.Left:
                    if (horiz)
                        --toIndex;
                    break;
                case NavigationDirection.Right:
                    if (horiz)
                        ++toIndex;
                    break;
                case NavigationDirection.Up:
                    if (!horiz)
                        --toIndex;
                    break;
                case NavigationDirection.Down:
                    if (!horiz)
                        ++toIndex;
                    break;
                default:
                    return null;
            }

            if (fromIndex == toIndex)
                return from;

            if (wrap)
            {
                if (toIndex < 0)
                    toIndex = count - 1;
                else if (toIndex >= count)
                    toIndex = 0;
            }

            return ScrollIntoView(toIndex);
        }

        protected internal override IEnumerable<Control>? GetRealizedContainers()
        {
            return _realizedElements?.Elements.Where(x => x is not null)!;
        }

        protected internal override Control? ContainerFromIndex(int index)
        {
            if (index < 0 || index >= Items.Count)
                return null;
            if (_scrollToIndex == index)
                return _scrollToElement;
            if (_focusedIndex == index)
                return _focusedElement;
            if (index == _realizingIndex)
                return _realizingElement;
            if (GetRealizedElement(index) is { } realized)
                return realized;
            if (_ownContainers is not null && Items[index] is Control c && _ownContainers.ContainsKey(c))
                return c;
            return null;
        }

        protected internal override int IndexFromContainer(Control container)
        {
            if (container == _scrollToElement)
                return _scrollToIndex;
            if (container == _focusedElement)
                return _focusedIndex;
            if (container == _realizingElement)
                return _realizingIndex;
            var index = _realizedElements?.GetIndex(container) ?? -1;
            if (index < 0 && _ownContainers?.TryGetValue(container, out var previous) == true)
                return previous < Items.Count && ReferenceEquals(Items[previous], container) ?
                    previous : ItemsControl!.ItemsView.IndexOf(container);
            return index;
        }

        protected internal override Control? ScrollIntoView(int index)
        {
            var items = Items;

            if (_isInLayout || index < 0 || index >= items.Count || _realizedElements is null || !IsEffectivelyVisible)
                return null;

            if (GetRealizedElement(index) is Control element)
            {
                element.BringIntoView();
                return element;
            }
            else if (this.GetLayoutRoot() is { } root)
            {
                // Create and measure the element to be brought into view. Store it in a field so that
                // it can be re-used in the layout pass.
                var scrollToElement = GetOrCreateElement(items, index);

                scrollToElement.Measure(Size.Infinity);

                // Get the expected position of the element and put it in place.
                var anchorU = GetOrEstimateElementU(index);
                var rect = Orientation == Orientation.Horizontal ?
                    new Rect(anchorU, 0, scrollToElement.DesiredSize.Width, scrollToElement.DesiredSize.Height) :
                    new Rect(0, anchorU, scrollToElement.DesiredSize.Width, scrollToElement.DesiredSize.Height);
                scrollToElement.Arrange(rect);

                // Store the element and index so that they can be used in the layout pass.
                _scrollToElement = scrollToElement;
                _scrollToIndex = index;

                // If the item being brought into view was added since the last layout pass then
                // our bounds won't be updated, so any containing scroll viewers will not have an
                // updated extent. Do a layout pass to ensure that the containing scroll viewers
                // will be able to scroll the new item into view.
                if (!Bounds.Contains(rect) && !_viewport.Contains(rect))
                {
                    _isWaitingForViewportUpdate = true;
                    root.LayoutManager.ExecuteLayoutPass();
                    _isWaitingForViewportUpdate = false;
                }

                // Try to bring the item into view.
                scrollToElement.BringIntoView();

                // If the viewport does not contain the item to scroll to, set _isWaitingForViewportUpdate:
                // this should cause the following chain of events:
                // - Measure is first done with the old viewport (which will be a no-op, see MeasureOverride)
                // - The viewport is then updated by the layout system which invalidates our measure
                // - Measure is then done with the new viewport.
                _isWaitingForViewportUpdate = !_viewport.Contains(rect);
                root.LayoutManager.ExecuteLayoutPass();

                // If for some reason the layout system didn't give us a new viewport during the layout, we
                // need to do another layout pass as the one that took place was a no-op.
                if (_isWaitingForViewportUpdate)
                {
                    _isWaitingForViewportUpdate = false;
                    InvalidateMeasure();
                    root.LayoutManager.ExecuteLayoutPass();
                }

                // During the previous BringIntoView, the scroll width extent might have been out of date if
                // elements have different widths. Because of that, the ScrollViewer might not scroll to the correct offset.
                // After the previous BringIntoView, Y offset should be correct and an extra layout pass has been executed,
                // hence the width extent should be correct now, and we can try to scroll again.
                scrollToElement.BringIntoView();

                // A layout pass normally adopts the temporary element into the realized range and
                // clears _scrollToElement. If it cannot (for example, because the containing pane
                // has no usable width), the element remains an internal child. Recycle only the
                // temporary element created by this call so it cannot remain visible and unindexed.
                if (ReferenceEquals(_scrollToElement, scrollToElement))
                {
                    var scrollToIndex = _scrollToIndex;
                    _scrollToElement = null;
                    _scrollToIndex = -1;
                    RecycleElement(scrollToElement, scrollToIndex);
                    return null;
                }

                return scrollToElement;
            }

            return null;
        }

        internal IReadOnlyList<Control?> GetRealizedElements()
        {
            return _realizedElements?.Elements ?? Array.Empty<Control>();
        }

        private MeasureViewport CalculateMeasureViewport(
            Orientation orientation,
            IReadOnlyList<object?> items,
            (int Index, double Position)? preservedAnchor)
        {
            Debug.Assert(_realizedElements is not null);

            // Use the extended viewport for calculations
            var viewport = _lastMeasuredExtendedViewport;

            // Get the viewport in the orientation direction.
            var viewportStart = orientation == Orientation.Horizontal ? viewport.X : viewport.Y;
            var viewportEnd = orientation == Orientation.Horizontal ? viewport.Right : viewport.Bottom;

            // Get or estimate the anchor element from which to start realization. If we are
            // scrolling to an element, use that as the anchor element. Otherwise, estimate the
            // anchor element based on the current viewport.
            int anchorIndex;
            double anchorU;

            if (_scrollToIndex >= 0 && _scrollToElement is not null)
            {
                anchorIndex = _scrollToIndex;
                anchorU = orientation == Orientation.Horizontal ? _scrollToElement.Bounds.Left : _scrollToElement.Bounds.Top;
            }
            else if (preservedAnchor is { } anchor)
            {
                anchorIndex = anchor.Index;
                anchorU = anchor.Position;
            }
            else
            {
                GetOrEstimateAnchorElementForViewport(
                    viewportStart,
                    viewportEnd,
                    items.Count,
                    out anchorIndex,
                    out anchorU);
            }

            // Check if the anchor element is not within the currently realized elements.
            var disjunct = anchorIndex < _realizedElements.FirstIndex ||
                anchorIndex > _realizedElements.LastIndex;

            // A forced start anchor can precede realized elements that still intersect the viewport.
            int? recycleAfterIndex = null;
            if (disjunct && MathUtilities.IsZero(viewportStart) &&
                !(_scrollToIndex >= 0 && _scrollToElement is not null) && _realizedElements.Count > 0)
            {
                var start = _realizedElements.StartU;
                var end = start;
                var sizes = _realizedElements.SizeU;
                int? lastOverlappingIndex = null;

                for (var i = 0; i < sizes.Count; ++i)
                {
                    if (end >= viewportEnd && lastOverlappingIndex is null)
                        lastOverlappingIndex = _realizedElements.FirstIndex + i - 1;

                    end += sizes[i];
                }

                disjunct = !(double.IsFinite(end) && start < viewportEnd && end > viewportStart);
                if (!disjunct)
                {
                    // Reuse the old tail for missing items at the start. Measure from zero to place all items.
                    recycleAfterIndex = lastOverlappingIndex;
                }
            }

            // An insertion before the viewport can put the estimated anchor
            // just before the old window. Keep rows that may still overlap.
            var gap = _realizedElements.FirstIndex - anchorIndex;
            if (gap > 0 && double.IsNaN(_realizedElements.StartU) && _scrollToIndex < 0 &&
                _lastEstimatedElementSizeU > 0 && anchorU + gap * _lastEstimatedElementSizeU < viewportEnd)
            {
                UnregisterAnchorCandidates(_realizedElements);
                disjunct = false;
            }

            return new MeasureViewport
            {
                anchorIndex = anchorIndex,
                anchorU = anchorU,
                viewportUStart = viewportStart,
                viewportUEnd = viewportEnd,
                viewportIsDisjunct = disjunct,
                recycleAfterIndex = recycleAfterIndex,
            };
        }

        // Re-estimating the origin after a prefix edit already accounts for the
        // changed indices. Tracking the old bounds too would shift the offset.
        // Arrange registers the surviving rows at their new positions.
        private void UnregisterAnchorCandidates(RealizedStackElements realized)
        {
            if (_scrollAnchorProvider is not { } provider)
                return;

            foreach (var element in realized.Elements)
            {
                if (element is not null)
                    provider.UnregisterAnchorCandidate(element);
            }
        }

        private Size CalculateDesiredSize(Orientation orientation, int itemCount, in MeasureViewport viewport)
        {
            var sizeU = 0.0;
            var sizeV = viewport.measuredV;

            if (viewport.lastIndex >= 0)
            {
                var remaining = itemCount - viewport.lastIndex - 1;
                sizeU = viewport.realizedEndU + (remaining * _lastEstimatedElementSizeU);
            }

            return orientation == Orientation.Horizontal ? new(sizeU, sizeV) : new(sizeV, sizeU);
        }

        private Size EstimateDesiredSize(Orientation orientation, int itemCount)
        {
            if (_scrollToIndex >= 0 && _scrollToElement is not null)
            {
                // We have an element to scroll to, so we can estimate the desired size based on the
                // element's position and the remaining elements.
                var remaining = itemCount - _scrollToIndex - 1;
                var u = orientation == Orientation.Horizontal ?
                    _scrollToElement.Bounds.Right :
                    _scrollToElement.Bounds.Bottom;
                var sizeU = u + (remaining * _lastEstimatedElementSizeU);
                return orientation == Orientation.Horizontal ?
                    new(sizeU, DesiredSize.Height) :
                    new(DesiredSize.Width, sizeU);
            }

            return DesiredSize;
        }

        private bool CrossAxisConstraintChanged(Size availableSize) =>
            _lastMeasureOrientation == Orientation && _lastMeasureSize is { } previous &&
            (Orientation == Orientation.Vertical ? previous.Width != availableSize.Width :
                previous.Height != availableSize.Height);

        private (int Index, double Position)? GetAnchorForConstraintChange(Size availableSize)
        {
            if (_scrollToIndex >= 0 || !CrossAxisConstraintChanged(availableSize) ||
                _realizedElements is not { } realized || double.IsNaN(realized.StartU))
                return null;

            // An insertion or replacement can leave a gap before the anchor.
            // Estimate only the gaps so the remaining positions stay usable.
            double GetSize(int offset)
            {
                var size = realized.SizeU[offset];
                return double.IsNaN(size) ? _lastEstimatedElementSizeU : size;
            }

            // Ask the provider before measuring can change or recycle its candidate.
            if (_scrollAnchorProvider?.CurrentAnchor is { IsVisible: true } anchor)
            {
                var index = realized.GetIndex(anchor);
                if (index >= 0)
                {
                    var position = realized.StartU;
                    for (var i = 0; i < index - realized.FirstIndex; ++i)
                        position += GetSize(i);
                    if (double.IsFinite(position))
                        return (index, position);
                }
            }

            // A standalone panel may not have an anchor provider. Use the first visible
            // realized item without examining any unrealized prefix.
            var start = Orientation == Orientation.Horizontal ? _viewport.Left : _viewport.Top;
            var end = Orientation == Orientation.Horizontal ? _viewport.Right : _viewport.Bottom;
            var u = realized.StartU;
            for (var i = 0; i < realized.Count; ++i)
            {
                var size = GetSize(i);
                if (realized.Elements[i] is { IsVisible: true } && u < end && u + size > start)
                    return (realized.FirstIndex + i, u);
                u += size;
            }
            return null;
        }

        private (int Index, double Position)? ValidateStartU(
            Size availableSize, (int Index, double Position)? preservedAnchor)
        {
            var orientation = Orientation;
            var previousSize = _lastMeasureSize;
            var constraintsChanged = previousSize != availableSize;

            if (_lastMeasureOrientation != orientation)
            {
                Array.Clear(_prefixSamples);
                Array.Clear(_previousJumpSamples);
                _realizedElements?.InvalidateStartU();
            }

            _lastMeasureSize = availableSize;
            _lastMeasureOrientation = orientation;

            if (_realizedElements is not { } realized)
                return null;

            var resized = realized.MeasureElements(orientation, availableSize);
            if (resized || constraintsChanged)
                Array.Clear(_previousJumpSamples);

            if (preservedAnchor is { } anchor && realized.GetElement(anchor.Index) is { } element)
            {
                _prefixResized = false;
                var horizontal = orientation == Orientation.Horizontal;
                var size = horizontal ? element.DesiredSize.Width : element.DesiredSize.Height;
                if (size <= 0)
                    preservedAnchor = null;
                else if (!resized)
                    return preservedAnchor;
                else if (previousSize is { } oldSize)
                {
                    // The new constraint has flushed pending changes in the anchor's
                    // subtree. Only refresh offscreen samples if its data also changed.
                    element.Measure(oldSize);
                    var oldSizeU = horizontal ? element.DesiredSize.Width : element.DesiredSize.Height;
                    element.Measure(availableSize);
                    if (oldSizeU == realized.SizeU[anchor.Index - realized.FirstIndex])
                        return preservedAnchor;
                }
            }
            else if (_prefixResized && resized)
                realized.InvalidateStartU();

            var needsBaseline = (realized.FirstIndex > 0 && _prefixSamples[0] is null) ||
                (realized.FirstIndex > 1 && _prefixSamples[1] is null);
            if (!resized && !constraintsChanged && !needsBaseline)
                return null;

            // Compare the prefix to distinguish a local edit from a collection-wide resize.
            // Refresh it even if the origin is already invalid so that a later local
            // edit is compared against the current sizes and constraints.
            _measuredPrefixSamples = 0;
            for (var i = 0; i < _prefixSamples.Length; ++i)
            {
                // Replacements and resets can remove every sample. Establish the new
                // baseline from preceding items, rather than from the visible range.
                var previous = _prefixSamples[i];
                var index = previous?.Index ?? GetSampleIndex(i, realized.FirstIndex);
                if (index < 0 || index >= Items.Count)
                    continue;

                // Keep measurements made at the origin before realization can recycle
                // them. A formerly collapsed range may only have one measured row.
                if (index >= realized.FirstIndex)
                {
                    RememberMeasuredSize(i, index, realized.GetElement(index));
                    continue;
                }

                // Compare at the original constraint so wrapping since the last
                // sample cannot be mistaken for a collection-wide data change.
                var constraint = constraintsChanged ? availableSize : previous?.Constraint ?? availableSize;
                var size = MeasurePrefixElement(index, orientation, constraint);
                if (preservedAnchor is null && previous is { } sample && size != sample.Size)
                {
                    _prefixResized |= !resized;
                    realized.InvalidateStartU();
                }

                _prefixSamples[i] = (index, size, constraint);
                _measuredPrefixSamples |= 1 << i;
            }
            return preservedAnchor;
        }

        // Sample inside the prefix as well as at its edges. Fixed headers and
        // a fixed predecessor can otherwise conceal a resize of all data rows.
        private static int GetSampleIndex(int slot, int firstIndex) => slot switch
        {
            0 or 1 => slot,
            InteriorSample => firstIndex >= 5 ? (firstIndex - 1) / 2 : -1,
            _ => firstIndex - 1,
        };

        private void MeasurePrefixSamples(int firstIndex, Orientation orientation, Size availableSize, bool disjoint)
        {
            if (disjoint || _prefixSamples[InteriorSample] is not { } interior || interior.Index >= firstIndex)
                MeasureSample(InteriorSample);
            if (disjoint)
                MeasureSample(PredecessorSample);

            void MeasureSample(int slot)
            {
                var index = GetSampleIndex(slot, firstIndex);
                if (index < 0 || _prefixSamples[slot]?.Index == index)
                    return;

                // Keep just the last jump's two measurements so going back doesn't
                // build offscreen templates again. Never retain their containers.
                ref var previous = ref _previousJumpSamples[slot - InteriorSample];
                var size = previous is { } cached && cached.Index == index ?
                    cached.Size : MeasurePrefixElement(index, orientation, availableSize);
                previous = _prefixSamples[slot] is { } current && current.Constraint == availableSize &&
                    (_measuredPrefixSamples & (1 << slot)) != 0 ? (current.Index, current.Size) : null;
                _prefixSamples[slot] = (index, size, availableSize);
                _measuredPrefixSamples |= 1 << slot;
            }
        }

        private double MeasurePrefixElement(int index, Orientation orientation, Size availableSize)
        {
            // Reuse measurements until a resize, constraint change, or collection edit
            // requires revalidation. Viewport updates can span multiple measure passes.
            for (var i = 0; i < _prefixSamples.Length; ++i)
            {
                if ((_measuredPrefixSamples & (1 << i)) != 0 && _prefixSamples[i] is { } sample &&
                    sample.Index == index && sample.Constraint == availableSize)
                    return sample.Size;
            }

            var element = index == _focusedIndex ? _focusedElement :
                index == _scrollToIndex ? _scrollToElement : null;
            var owner = ItemsControl!;
            var temporary = element is null;
            var generated = false;
            var hadLogicalParent = false;
            object? recycleKey = null;
            _realizingIndex = index;

            try
            {
                if (element is null)
                {
                    // Completing preparation publishes selection, tab stops and
                    // container events. A size sample is never a displayed row.
                    var item = Items[index];
                    generated = ItemContainerGenerator!.NeedsContainer(item, index, out recycleKey);
                    element = generated ? TakeOrCreateContainer(item, index, recycleKey) : (Control)item!;
                    hadLogicalParent = element.Parent == owner;
                    if (generated)
                        owner.PrepareContainerForMeasure(element, item, index);
                    else if (_ownContainers?.ContainsKey(element) != true)
                        owner.ApplyItemContainerTheme(element);
                    AddInternalChild(element);
                }
                _realizingElement = element;
                element.Measure(availableSize);
                return orientation == Orientation.Horizontal ?
                    element.DesiredSize.Width : element.DesiredSize.Height;
            }
            finally
            {
                _realizingIndex = -1;
                _realizingElement = null;

                if (temporary && element is not null)
                {
                    if (generated)
                        owner.ClearContainerForItemOverride(element);
                    if (hadLogicalParent)
                        Children.Remove(element);
                    else
                        RemoveInternalChild(element);
                    if (generated && recycleKey is not null)
                        PushToRecyclePool(recycleKey, element);
                }
            }
        }

        private double EstimateElementSizeU()
        {
            // An empty viewport can temporarily realize just the first item while the
            // ScrollViewer coerces its offset after an extent reduction. That item is
            // not a representative sample (for example, after hiding alternate rows).
            if (_realizedElements is null ||
                (_realizedElementsFromEmptyViewport && _hasMeasuredViewport && _lastEstimatedElementSizeU > 0))
                return _lastEstimatedElementSizeU;

            var orientation = Orientation;
            var total = 0.0;
            var divisor = 0.0;

            // Average the desired size of the realized, measured elements.
            foreach (var element in _realizedElements.Elements)
            {
                if (element is null || !element.IsMeasureValid)
                    continue;
                var sizeU = orientation == Orientation.Horizontal ?
                    element.DesiredSize.Width :
                    element.DesiredSize.Height;
                total += sizeU;
                ++divisor;
            }

            // Check we have enough information on which to base our estimate.
            if (divisor == 0)
                return _lastEstimatedElementSizeU;

            if (total == 0)
            {
                // When every item was measured at zero, preserve that empty extent
                // through the temporary empty viewport used while coercing the offset.
                if (_realizedElements.FirstIndex == 0 && _realizedElements.LastIndex == Items.Count - 1)
                    _lastEstimatedElementSizeU = 0;
                return _lastEstimatedElementSizeU;
            }

            // Store and return the estimate.
            return _lastEstimatedElementSizeU = total / divisor;
        }

        private void GetOrEstimateAnchorElementForViewport(
            double viewportStartU,
            double viewportEndU,
            int itemCount,
            out int index,
            out double position)
        {
            // We have no elements, or we're at the start of the viewport.
            if (itemCount <= 0 || MathUtilities.IsZero(viewportStartU) || _lastEstimatedElementSizeU <= 0)
            {
                index = 0;
                position = 0;
                return;
            }

            var horizontal = Orientation == Orientation.Horizontal;
            var viewportEnd = horizontal ? _viewport.Right : _viewport.Bottom;

            // A vanished realized range cannot locate the viewport using the previous
            // nonzero average. If its origin also changed, restart at the collection
            // origin so an entirely hidden list can report an empty extent.
            if (_realizedElements is { Count: > 0 } collapsed && double.IsNaN(collapsed.StartU))
            {
                var hasSize = false;
                foreach (var element in collapsed.Elements)
                {
                    if (element is not null &&
                        (horizontal ? element.DesiredSize.Width : element.DesiredSize.Height) > 0)
                    {
                        hasSize = true;
                        break;
                    }
                }
                if (!hasSize)
                {
                    index = 0;
                    position = 0;
                    return;
                }
            }

            if (!_hasReachedEnd && MathUtilities.GreaterThanOrClose(
                viewportEnd,
                horizontal ? Bounds.Width : Bounds.Height))
            {
                index = itemCount - 1;
                position = viewportEnd - EstimateElementSizeU();
                return;
            }

            // If we have realised elements and a valid StartU then try to use this information to
            // get the anchor element.
            if (_realizedElements?.StartU is { } u && !double.IsNaN(u))
            {
                var orientation = Orientation;

                for (var i = 0; i < _realizedElements.Elements.Count; ++i)
                {
                    if (_realizedElements.Elements[i] is not { } element)
                        continue;

                    var sizeU = orientation == Orientation.Horizontal ?
                        element.DesiredSize.Width :
                        element.DesiredSize.Height;
                    var endU = u + sizeU;

                    if (endU > viewportStartU && u < viewportEndU)
                    {
                        index = _realizedElements.FirstIndex + i;
                        position = u;
                        return;
                    }

                    u = endU;
                }
            }

            // We don't have any realized elements in the requested viewport, or can't rely on
            // StartU being valid. Estimate the index using only the estimated element size.
            var estimatedSize = EstimateElementSizeU();

            // Estimate the element at the start of the viewport.
            var startIndex = Math.Min((int)(viewportStartU / estimatedSize), itemCount - 1);
            index = startIndex;
            position = startIndex * estimatedSize;
        }

        private double GetOrEstimateElementU(int index)
        {
            // Return the position of the existing element if realized.
            var u = _realizedElements?.GetElementU(index) ?? double.NaN;

            if (!double.IsNaN(u))
                return u;

            // Estimate the element size.
            var estimatedSize = EstimateElementSizeU();

            // If we have a valid StartU, use it to anchor estimates relative to the realized range.
            if (_realizedElements is { } realized && !double.IsNaN(realized.StartU))
            {
                var first = realized.FirstIndex;
                var last = realized.LastIndex;

                if (index < first)
                {
                    // Interpolate between the known panel origin and the first realized item.
                    // Using the realized items' average size to extrapolate backwards can place
                    // the target before the panel origin.
                    return realized.StartU * index / first;
                }

                if (index > last)
                {
                    var sizes = realized.SizeU;
                    var realizedSpan = 0.0;

                    for (var i = 0; i < sizes.Count; ++i)
                    {
                        var sizeU = sizes[i];
                        realizedSpan += double.IsNaN(sizeU) ? estimatedSize : sizeU;
                    }

                    return realized.StartU + realizedSpan + ((index - last - 1) * estimatedSize);
                }
            }

            return index * estimatedSize;
        }

        private void RealizeElements(
            IReadOnlyList<object?> items,
            Size availableSize,
            ref MeasureViewport viewport)
        {
            Debug.Assert(_measureElements is not null);
            Debug.Assert(_realizedElements is not null);
            Debug.Assert(items.Count > 0);

            var index = viewport.anchorIndex;
            var horizontal = Orientation == Orientation.Horizontal;
            var u = viewport.anchorU;
            var viewportEnd = horizontal ? _viewport.Right : _viewport.Bottom;

            var anchorAtEnd = !_hasReachedEnd && index == items.Count - 1 &&
                !MathUtilities.IsZero(viewport.viewportUStart) &&
                MathUtilities.GreaterThanOrClose(viewportEnd, horizontal ? Bounds.Width : Bounds.Height);

            // Reset boundary flags
            _hasReachedStart = false;
            _hasReachedEnd = false;

            // If the anchor element is at the beginning of, or before, the start of the viewport
            // then we can recycle all elements before it.
            if (u <= viewport.viewportUStart)
            {
                RememberMeasuredPredecessor(viewport.anchorIndex);
                _realizedElements.RecycleElementsBefore(viewport.anchorIndex, _recycleElement);
            }

            // Start at the anchor element and move forwards, realizing elements.
            do
            {
                _realizingIndex = index;
                var e = GetOrCreateElement(items, index);
                _realizingElement = e;

                e.Measure(availableSize);

                var sizeU = horizontal ? e.DesiredSize.Width : e.DesiredSize.Height;
                var sizeV = horizontal ? e.DesiredSize.Height : e.DesiredSize.Width;

                if (anchorAtEnd && index == viewport.anchorIndex)
                {
                    u = viewportEnd - sizeU;
                    viewport.anchorU = u;
                }

                _measureElements!.Add(index, e, u, sizeU);
                viewport.measuredV = Math.Max(viewport.measuredV, sizeV);

                u += sizeU;
                ++index;
                _realizingIndex = -1;
                _realizingElement = null;
                // A collapsed first row gives the panel no cross-axis size, so
                // it may never receive a non-empty initial effective viewport.
            } while (index < items.Count && (u < viewport.viewportUEnd ||
                (!_hasMeasuredViewport && u == 0 && viewport.measuredV == 0)));

            // Check if we reached the end of the collection
            _hasReachedEnd = index >= items.Count;

            // Store the last index and end U position for the desired size calculation.
            viewport.lastIndex = index - 1;
            viewport.realizedEndU = u;

            // We can now recycle elements after the last element.
            _realizedElements.RecycleElementsAfter(viewport.lastIndex, _recycleElement);

            // Next move backwards from the anchor element, realizing elements.
            index = viewport.anchorIndex - 1;
            u = viewport.anchorU;

            while (u > viewport.viewportUStart && index >= 0)
            {
                var e = GetOrCreateElement(items, index);

                e.Measure(availableSize);
                var sizeU = horizontal ? e.DesiredSize.Width : e.DesiredSize.Height;
                var sizeV = horizontal ? e.DesiredSize.Height : e.DesiredSize.Width;
                u -= sizeU;

                // Keep coordinates nonnegative and place item 0 at the panel origin.
                // Let the scroll provider track any shift of the preserved anchor.
                if (u < 0 || (index == 0 && u > 0))
                {
                    viewport.anchorU -= u;
                    viewport.realizedEndU -= u;
                    u = 0;
                }

                _measureElements!.Add(index, e, u, sizeU);
                viewport.measuredV = Math.Max(viewport.measuredV, sizeV);
                --index;
            }

            // Check if we reached the start of the collection
            _hasReachedStart = index < 0;

            // We can now recycle elements before the first element.
            RememberMeasuredPredecessor(index + 1);
            _realizedElements.RecycleElementsBefore(index + 1, _recycleElement);
        }

        private void RememberMeasuredPredecessor(int firstIndex)
        {
            // ValidateStartU already measured the old realized range. Save the size
            // before recycling clears bindings or destroys a non-recycling template.
            var index = firstIndex - 1;
            if (_realizedElements?.GetElement(index) is { IsMeasureValid: true } element)
            {
                // As the prefix grows, keep the interior sample beyond its first
                // quarter so it doesn't stay among fixed headers indefinitely.
                if (_prefixSamples[PredecessorSample] is { Index: >= 2 } previous && previous.Index < index &&
                    (_prefixSamples[InteriorSample] is not { } interior || interior.Index < index / 4))
                    _prefixSamples[InteriorSample] = previous;
                RememberMeasuredSize(PredecessorSample, index, element);
            }
        }

        private void RememberMeasuredSize(int slot, int index, Control? element)
        {
            // A generated container can have a local size set by ContainerPrepared.
            // Temporary measurements skip that callback, so establish their own
            // baseline instead of comparing it with the displayed size.
            var sizeProperty = Orientation == Orientation.Horizontal ? WidthProperty : HeightProperty;
            if (element is not { IsMeasureValid: true } ||
                (element.IsSet(sizeProperty) && _ownContainers?.ContainsKey(element) != true &&
                 BindingOperations.GetBindingExpressionBase(element, sizeProperty) is null))
            {
                _prefixSamples[slot] = null;
                _measuredPrefixSamples &= ~(1 << slot);
                return;
            }

            _prefixSamples[slot] = (index, Orientation == Orientation.Horizontal ?
                element.DesiredSize.Width : element.DesiredSize.Height, _lastMeasureSize!.Value);
            _measuredPrefixSamples |= 1 << slot;
        }

        private Control GetOrCreateElement(IReadOnlyList<object?> items, int index)
        {
            Debug.Assert(ItemContainerGenerator is not null);

            if ((GetRealizedElement(index) ??
                 GetRealizedElement(index, ref _focusedIndex, ref _focusedElement) ??
                 GetRealizedElement(index, ref _scrollToIndex, ref _scrollToElement)) is { } realized)
                return realized;

            var item = items[index];
            var generator = ItemContainerGenerator!;

            if (generator.NeedsContainer(item, index, out var recycleKey))
            {
                var container = TakeOrCreateContainer(item, index, recycleKey);
                generator.PrepareItemContainer(container, item, index);
                AddInternalChild(container);
                generator.ItemContainerPrepared(container, item, index);
                return container;
            }
            else
            {
                return GetItemAsOwnContainer(item, index);
            }
        }

        private Control? GetRealizedElement(int index)
        {
            return _realizedElements?.GetElement(index);
        }

        private static Control? GetRealizedElement(
            int index,
            ref int specialIndex,
            ref Control? specialElement)
        {
            if (specialIndex == index)
            {
                Debug.Assert(specialElement is not null);

                var result = specialElement;
                specialIndex = -1;
                specialElement = null;
                return result;
            }

            return null;
        }

        private Control GetItemAsOwnContainer(object? item, int index)
        {
            Debug.Assert(ItemContainerGenerator is not null);

            var controlItem = (Control)item!;
            var generator = ItemContainerGenerator!;
            _ownContainers ??= new(ReferenceEqualityComparer.Instance);
            var needsPreparation = !_ownContainers.TryGetValue(controlItem, out var previous);

            if (needsPreparation)
                generator.PrepareItemContainer(controlItem, controlItem, index);

            if (controlItem.GetVisualParent() != this)
            {
                // A virtualized supplied item normally still belongs to the owner.
                // Avoid searching all previously visited logical children on return.
                if (!needsPreparation && controlItem.Parent == ItemsControl)
                    Children.Add(controlItem);
                else
                    AddInternalChild(controlItem);
            }

            if (needsPreparation)
            {
                _ownContainers.Add(controlItem, index);
                generator.ItemContainerPrepared(controlItem, item, index);
            }
            else if (previous != index)
                UpdateElementIndex(controlItem, previous, index);

            return controlItem;
        }

        private Control TakeOrCreateContainer(object? item, int index, object? recycleKey)
        {
            Debug.Assert(ItemContainerGenerator is not null);

            if (recycleKey is not null && _recyclePool?.TryGetValue(recycleKey, out var pool) == true &&
                pool.Count > 0)
            {
                var recycled = pool.Pop();
                // A local visibility override belongs to the previous item. Let
                // styles and bindings determine visibility for the next one.
                if (!recycled.IsVisible && BindingOperations.GetBindingExpressionBase(recycled, IsVisibleProperty) is null)
                    recycled.ClearValue(IsVisibleProperty);
                return recycled;
            }

            var container = ItemContainerGenerator.CreateContainer(item, index, recycleKey);
            container.SetValue(RecycleKeyProperty, recycleKey);
            return container;
        }

        private void RecycleElement(Control element, int index)
        {
            Debug.Assert(ItemsControl is not null);
            if (KeyboardNavigation.GetTabOnceActiveElement(ItemsControl) == element)
            {
                _scrollAnchorProvider?.UnregisterAnchorCandidate(element);
                _focusedElement = element;
                _focusedIndex = index;
            }
            else
                RecycleElementOnItemRemoved(element);
        }

        private void RecycleElementOnItemRemoved(Control element)
        {
            Debug.Assert(ItemContainerGenerator is not null);

            _scrollAnchorProvider?.UnregisterAnchorCandidate(element);

            if (_ownContainers?.ContainsKey(element) == true)
            {
                Children.Remove(element);
            }
            else
            {
                // A removed generated row may be reused immediately for an
                // unrelated item. It can no longer be the owner's tab stop.
                if (KeyboardNavigation.GetTabOnceActiveElement(ItemsControl!) == element)
                    KeyboardNavigation.SetTabOnceActiveElement(ItemsControl!, null);
                ItemContainerGenerator!.ClearItemContainer(element);
                if (element.GetValue(RecycleKeyProperty) is { } recycleKey)
                    PushToRecyclePool(recycleKey, element);
                RemoveInternalChild(element);
            }
        }

        private void RecycleFocusedElement()
        {
            // Clearing the active tab stop can synchronously re-enter the panel.
            var element = _focusedElement;
            _focusedElement = null;
            _focusedIndex = -1;
            if (element is not null)
                RecycleElementOnItemRemoved(element);
        }

        private void RecycleScrollToElement()
        {
            if (_scrollToElement != null)
            {
                RecycleElementOnItemRemoved(_scrollToElement);
            }
            _scrollToElement = null;
            _scrollToIndex = -1;
        }

        private void PushToRecyclePool(object recycleKey, Control element)
        {
            _recyclePool ??= new();

            if (!_recyclePool.TryGetValue(recycleKey, out var pool))
            {
                pool = new();
                _recyclePool.Add(recycleKey, pool);
            }

            pool.Push(element);
        }

        private void UpdateElementIndex(Control element, int oldIndex, int newIndex)
        {
            Debug.Assert(ItemContainerGenerator is not null);

            if (_ownContainers?.ContainsKey(element) == true)
                _ownContainers[element] = newIndex;
            ItemContainerGenerator.ItemContainerIndexChanged(element, oldIndex, newIndex);
        }

        private Rect CalculateExtendedViewport(bool vertical, double viewportSize, double bufferSize)
        {

            var extendedViewportStart = vertical ?
                Math.Max(0, _viewport.Top - bufferSize) :
                Math.Max(0, _viewport.Left - bufferSize);

            var extendedViewportEnd = vertical ?
                Math.Min(Bounds.Height, _viewport.Bottom + bufferSize) :
                Math.Min(Bounds.Width, _viewport.Right + bufferSize);

            // If we are at the start of the list, append 2 * CacheLength additional items
            // If we are at the end of the list, prepend 2 * CacheLength additional items
            // - this way we always maintain "2 * CacheLength * element" items.
            if (vertical)
            {
                var spaceAbove = _viewport.Top - bufferSize;
                var spaceBelow = Bounds.Height - (_viewport.Bottom + bufferSize);

                if (spaceAbove < 0 && spaceBelow >= 0)
                    extendedViewportEnd = Math.Min(Bounds.Height, extendedViewportEnd + Math.Abs(spaceAbove));
                if (spaceAbove >= 0 && spaceBelow < 0)
                    extendedViewportStart = Math.Max(0, extendedViewportStart - Math.Abs(spaceBelow));
            }
            else
            {
                var spaceLeft = _viewport.Left - bufferSize;
                var spaceRight = Bounds.Width - (_viewport.Right + bufferSize);

                if (spaceLeft < 0 && spaceRight >= 0)
                    extendedViewportEnd = Math.Min(Bounds.Width, extendedViewportEnd + Math.Abs(spaceLeft));
                if (spaceLeft >= 0 && spaceRight < 0)
                    extendedViewportStart = Math.Max(0, extendedViewportStart - Math.Abs(spaceRight));
            }

            if (vertical)
            {
                return new Rect(
                    _viewport.X,
                    extendedViewportStart,
                    _viewport.Width,
                    extendedViewportEnd - extendedViewportStart);
            }
            else
            {
                return new Rect(
                    extendedViewportStart,
                    _viewport.Y,
                    extendedViewportEnd - extendedViewportStart,
                    _viewport.Height);
            }
        }

        private void OnEffectiveViewportChanged(object? sender, EffectiveViewportChangedEventArgs e)
        {
            var vertical = Orientation == Orientation.Vertical;
            var oldViewportStart = vertical ? _viewport.Top : _viewport.Left;
            var oldViewportEnd = vertical ? _viewport.Bottom : _viewport.Right;
            var oldExtendedViewportStart = vertical ? _lastMeasuredExtendedViewport.Top : _lastMeasuredExtendedViewport.Left;
            var oldExtendedViewportEnd = vertical ? _lastMeasuredExtendedViewport.Bottom : _lastMeasuredExtendedViewport.Right;

            // Update current viewport
            _viewport = e.EffectiveViewport.Intersect(new(Bounds.Size));
            _isWaitingForViewportUpdate = false;

            // Calculate buffer sizes based on viewport dimensions
            var viewportSize = vertical ? _viewport.Height : _viewport.Width;
            var bufferSize = viewportSize * _bufferFactor;

            var extendedViewPort = CalculateExtendedViewport(vertical, viewportSize, bufferSize);

            // Determine if we need a new measure
            var newViewportStart = vertical ? _viewport.Top : _viewport.Left;
            var newViewportEnd = vertical ? _viewport.Bottom : _viewport.Right;
            var newExtendedViewportStart = vertical ? extendedViewPort.Top : extendedViewPort.Left;
            var newExtendedViewportEnd = vertical ? extendedViewPort.Bottom : extendedViewPort.Right;

            var needsMeasure = false;

            // Case 1: Viewport has changed significantly
            if (!MathUtilities.AreClose(oldViewportStart, newViewportStart) ||
                !MathUtilities.AreClose(oldViewportEnd, newViewportEnd))
            {
                // Case 1a: The new viewport exceeds the old extended viewport
                if (newViewportStart < oldExtendedViewportStart ||
                    newViewportEnd > oldExtendedViewportEnd)
                {
                    needsMeasure = true;
                }
                // Case 1b: The extended viewport has changed significantly
                else if (!MathUtilities.AreClose(oldExtendedViewportStart, newExtendedViewportStart) ||
                         !MathUtilities.AreClose(oldExtendedViewportEnd, newExtendedViewportEnd))
                {
                    // Check if we're about to scroll into an area where we don't have realized elements
                    // This would be the case if we're near the edge of our current extended viewport
                    var nearingEdge = false;

                    if (_realizedElements != null)
                    {
                        var firstRealizedElementU = _realizedElements.StartU;
                        var lastRealizedElementU = _realizedElements.StartU;

                        for (var i = 0; i < _realizedElements.Count; i++)
                        {
                            lastRealizedElementU += _realizedElements.SizeU[i];
                        }

                        // If scrolling up/left and nearing the top/left edge of realized elements
                        if (newViewportStart < oldViewportStart &&
                            newViewportStart - newExtendedViewportStart < bufferSize)
                        {
                            // Edge case: We're at item 0 with excess measurement space.
                            // Skip re-measuring since we're at the list start and it won't change the result.
                            // This prevents redundant Measure-Arrange cycles when at list beginning.
                            nearingEdge = !_hasReachedStart;
                        }

                        // If scrolling down/right and nearing the bottom/right edge of realized elements
                        if (newViewportEnd > oldViewportEnd &&
                            newExtendedViewportEnd - newViewportEnd < bufferSize)
                        {
                            // Edge case: We're at the last item with excess measurement space.
                            // Skip re-measuring since we're at the list end and it won't change the result.
                            // This prevents redundant Measure-Arrange cycles when at list beginning.
                            nearingEdge = !_hasReachedEnd;
                        }
                    }
                    else
                    {
                        nearingEdge = true;
                    }

                    needsMeasure = nearingEdge;
                }
            }

            // Supplementary check: detect viewport growth after a previous shrink.
            // The main comparison (Cases 1a/1b) uses _extendedViewport which only updates
            // on measure. When the viewport shrinks (e.g. ComboBox popup during filtering),
            // _extendedViewport stays stale-large, masking subsequent growth. Compare against
            // _lastKnownExtendedViewport (always updated) to catch this case.
            if (!needsMeasure)
            {
                var lastKnownStart = vertical ? _lastKnownExtendedViewport.Top : _lastKnownExtendedViewport.Left;
                var lastKnownEnd = vertical ? _lastKnownExtendedViewport.Bottom : _lastKnownExtendedViewport.Right;
                if (newViewportStart < lastKnownStart || newViewportEnd > lastKnownEnd)
                {
                    needsMeasure = true;
                }
            }

            _lastKnownExtendedViewport = extendedViewPort;

            if (needsMeasure)
            {
                // Only update the measure viewport when triggering a measure. This keeps the
                // wider realization range available for externally-triggered measures (e.g. from
                // OnItemsChanged), ensuring enough items are realized.
                _lastMeasuredExtendedViewport = extendedViewPort;
                InvalidateMeasure();
            }
        }

        private void OnItemsControlPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (e.Property == KeyboardNavigation.TabOnceActiveElementProperty)
                UpdateTabOnceActiveElement(e.GetNewValue<IInputElement?>());
        }

        private void UpdateTabOnceActiveElement(IInputElement? tabStop)
        {
            if (_focusedElement is not null && tabStop != _focusedElement)
            {
                // TabOnceActiveElement has moved away from _focusedElement so we can recycle it.
                RecycleElement(_focusedElement, _focusedIndex);
                _focusedElement = null;
                _focusedIndex = -1;
            }

            // Selection can also make an already virtualized item the tab stop.
            if (ItemsControl is { } owner && !owner.ItemsView.IsCollectionChanging &&
                KeyboardNavigation.GetTabNavigation(owner) == KeyboardNavigationMode.Once &&
                tabStop is Control { VisualParent: null } active &&
                active.Parent == owner && _ownContainers?.ContainsKey(active) == true &&
                owner.ItemsView.IndexOf(active) is var index && index >= 0)
            {
                _focusedElement = GetItemAsOwnContainer(active, index);
                _focusedIndex = index;
                InvalidateMeasure();
            }
        }

        private void OnCacheLengthChanged(AvaloniaPropertyChangedEventArgs e)
        {
            var newValue = e.GetNewValue<double>();
            _bufferFactor = newValue;

            // Force a recalculation of the extended viewport on the next layout pass
            InvalidateMeasure();
        }

        /// <inheritdoc/>
        public IReadOnlyList<double> GetIrregularSnapPoints(Orientation orientation, SnapPointsAlignment snapPointsAlignment)
        {
            if (_realizedElements == null)
                return new List<double>();

            return new VirtualizingSnapPointsList(_realizedElements, ItemsControl?.ItemsSource?.Count() ?? 0, orientation, Orientation, snapPointsAlignment, EstimateElementSizeU());
        }

        /// <inheritdoc/>
        public double GetRegularSnapPoints(Orientation orientation, SnapPointsAlignment snapPointsAlignment, out double offset)
        {
            offset = 0f;
            var firstRealizedChild = _realizedElements?.Elements.FirstOrDefault();

            if (firstRealizedChild == null)
            {
                return 0;
            }

            double snapPoint = 0;

            switch (Orientation)
            {
                case Orientation.Horizontal:
                    if (!AreHorizontalSnapPointsRegular)
                        throw new InvalidOperationException();

                    snapPoint = firstRealizedChild.Bounds.Width;
                    switch (snapPointsAlignment)
                    {
                        case SnapPointsAlignment.Near:
                            offset = 0;
                            break;
                        case SnapPointsAlignment.Center:
                            offset = (firstRealizedChild.Bounds.Right - firstRealizedChild.Bounds.Left) / 2;
                            break;
                        case SnapPointsAlignment.Far:
                            offset = firstRealizedChild.Bounds.Width;
                            break;
                    }
                    break;
                case Orientation.Vertical:
                    if (!AreVerticalSnapPointsRegular)
                        throw new InvalidOperationException();
                    snapPoint = firstRealizedChild.Bounds.Height;
                    switch (snapPointsAlignment)
                    {
                        case SnapPointsAlignment.Near:
                            offset = 0;
                            break;
                        case SnapPointsAlignment.Center:
                            offset = (firstRealizedChild.Bounds.Bottom - firstRealizedChild.Bounds.Top) / 2;
                            break;
                        case SnapPointsAlignment.Far:
                            offset = firstRealizedChild.Bounds.Height;
                            break;
                    }
                    break;
            }

            return snapPoint;
        }

        private struct MeasureViewport
        {
            public int anchorIndex;
            public double anchorU;
            public double viewportUStart;
            public double viewportUEnd;
            public double measuredV;
            public double realizedEndU;
            public int lastIndex;
            public bool viewportIsDisjunct;
            public int? recycleAfterIndex;
        }
    }
}
