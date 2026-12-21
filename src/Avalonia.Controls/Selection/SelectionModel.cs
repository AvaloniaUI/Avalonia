using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace Avalonia.Controls.Selection
{
    public class SelectionModel<T> : SelectionNodeBase<T>, ISelectionModel, ISelectionModelCommit
    {
        private bool _singleSelect = true;
        private int _anchorIndex = -1;
        private int _selectedIndex = -1;
        private Operation? _operation;
        private SelectedIndexes<T>? _selectedIndexes;
        private SelectedItems<T>? _selectedItems;
        private SelectedItems<T>.Untyped? _selectedItemsUntyped;
        private EventHandler<SelectionModelSelectionChangedEventArgs>? _untypedSelectionChanged;
        private IList? _initSelectedItems;
        private bool _isSourceCollectionChanging;
        private SelectionModelSelectionChangedEventArgs<T>? _pendingSelectionChanged;

        public SelectionModel()
        {
        }

        public SelectionModel(IEnumerable<T>? source)
        {
            Source = source;
        }

        public new IEnumerable? Source
        {
            get => base.Source;
            set
            {
                // A removal handler can detach the source before its final collection notification.
                if (base.Source != value && _operation is { IsCommitted: true })
                    _isSourceCollectionChanging = false;

                EndCommittedOperation();
                SetSource(value);
            }
        }

        public bool SingleSelect 
        {
            get => _singleSelect;
            set
            {
                if (_singleSelect != value)
                {
                    if (value == true)
                    {
                        using var update = BatchUpdate();
                        var selectedIndex = SelectedIndex;
                        Clear();
                        SelectedIndex = selectedIndex;
                    }

                    _singleSelect = value;
                    RangesEnabled = !value;

                    if (RangesEnabled && _selectedIndex >= 0)
                    {
                        CommitSelect(_selectedIndex, _selectedIndex);
                    }

                    RaisePropertyChanged(nameof(SingleSelect));
               }
            }
        }

        public int SelectedIndex 
        {
            get => _selectedIndex;
            set
            {
                if (_operation is not null && _operation.UpdateCount == 0)
                {
                    // An operation is in the process of being committed. In this case, if the new
                    // value for SelectedIndex is unchanged then we need to ignore it. It could be
                    // the result of a two-way binding to SelectedIndex writing back to the
                    // property. The binding system should really be fixed to ensure that it's not
                    // writing back the same value, but this is a workaround until the binding
                    // refactor is complete. See #13676.
                    if (value == _selectedIndex)
                        return;
                }

                using var update = BatchUpdate();
                Clear();
                Select(value);
            }
        }

        public IReadOnlyList<int> SelectedIndexes => _selectedIndexes ??= new SelectedIndexes<T>(this);

        public T? SelectedItem
        {
            get
            {
                if (ItemsView is not null)
                {
                    return GetItemAt(_selectedIndex);
                }
                else if (_initSelectedItems is object && _initSelectedItems.Count > 0)
                {
                    return (T?)_initSelectedItems[0];
                }

                return default;
            }
            set
            {
                if (ItemsView is not null)
                {
                    var index = ItemsView.IndexOf(value!);

                    // Handlers of a pending SelectionChanged can move the item: raise it before the lookup.
                    if (index != _selectedIndex && _operation is { IsCommitted: true })
                    {
                        EndCommittedOperation();
                        SelectedItem = value;
                    }
                    else
                    {
                        SelectedIndex = index;
                    }
                }
                else
                {
                    Clear();
                    SetInitSelectedItems(new T[] { value! });
                }
            }
        }

        public IReadOnlyList<T?> SelectedItems
        {
            get
            {
                if (ItemsView is null && _initSelectedItems is object)
                {
                    return _initSelectedItems is IReadOnlyList<T> i ?
                        i : _initSelectedItems.Cast<T>().ToList();
                }

                return _selectedItems ??= new SelectedItems<T>(this);
            }
        }

        public int AnchorIndex 
        {
            get => _anchorIndex;
            set
            {
                using var update = BatchUpdate();
                var index = CoerceIndex(value);
                update.Operation.AnchorIndex = index;
            }
        }

        public int Count
        {
            get
            {
                if (SingleSelect)
                {
                    return _selectedIndex >= 0 ? 1 : 0;
                }
                else
                {
                    return IndexRange.GetCount(Ranges);
                }
            }
        }

        private protected bool IsSourceCollectionChanging => _isSourceCollectionChanging;

        IEnumerable? ISelectionModel.Source 
        {
            get => Source;
            set => Source = value;
        }

        object? ISelectionModel.SelectedItem
        {
            get => SelectedItem;
            set
            {
                if (value is T t)
                {
                    SelectedItem = t;
                }
                else
                {
                    SelectedIndex = -1;
                }
            }
                
        }

        IReadOnlyList<object?> ISelectionModel.SelectedItems 
        {
            get => _selectedItemsUntyped ??= new SelectedItems<T>.Untyped(SelectedItems);
        }

        public event EventHandler<SelectionModelIndexesChangedEventArgs>? IndexesChanged;
        public event EventHandler<SelectionModelSelectionChangedEventArgs<T>>? SelectionChanged;
        public event EventHandler? LostSelection;
        public event EventHandler? SourceReset;
        public event PropertyChangedEventHandler? PropertyChanged;

        private event Action<ISelectionModel>? SelectionCommitted;

        event Action<ISelectionModel>? ISelectionModelCommit.SelectionCommitted
        {
            add => SelectionCommitted += value;
            remove => SelectionCommitted -= value;
        }

        event EventHandler<SelectionModelSelectionChangedEventArgs>? ISelectionModel.SelectionChanged
        {
            add => _untypedSelectionChanged += value;
            remove => _untypedSelectionChanged -= value;
        }

        public BatchUpdateOperation BatchUpdate() => new BatchUpdateOperation(this);

        public void BeginBatchUpdate()
        {
            EndCommittedOperation();
            _operation ??= new Operation(this);

            // A nested batch update inherits SkipLostSelection.
            if (_operation.UpdateCount == 0)
            {
                _operation.SkipLostSelection = false;
            }

            ++_operation.UpdateCount;
        }

        public void EndBatchUpdate()
        {
            if (_operation is null || _operation.UpdateCount == 0)
            {
                throw new InvalidOperationException("No batch update in progress.");
            }

            if (--_operation.UpdateCount == 0)
            {
                // If the collection is currently changing, commit the update when the
                // collection change finishes.
                if (!_isSourceCollectionChanging)
                {
                    CommitOperation(_operation);
                }
            }
        }

        public bool IsSelected(int index)
        {
            if (index < 0)
            {
                return false;
            }
            else if (SingleSelect)
            {
                return _selectedIndex == index;
            }
            else
            {
                return IndexRange.Contains(Ranges, index);
            }
        }

        public void Select(int index) => SelectRange(index, index, false, true);

        public void Deselect(int index) => DeselectRange(index, index);

        public void SelectRange(int start, int end) => SelectRange(start, end, false, false);

        public void DeselectRange(int start, int end)
        {
            using var update = BatchUpdate();
            var o = update.Operation;
            var range = new IndexRange(Math.Max(0, start), end);

            if (RangesEnabled)
            {
                var selected = Ranges.ToList();
                var deselected = new List<IndexRange>();
                var operationDeselected = new List<IndexRange>();

                o.DeselectedRanges ??= new List<IndexRange>();
                IndexRange.Remove(o.SelectedRanges, range, operationDeselected);
                IndexRange.Remove(selected, range, deselected);
                IndexRange.Add(o.DeselectedRanges, deselected);

                if (IndexRange.Contains(deselected, o.SelectedIndex) ||
                    IndexRange.Contains(operationDeselected, o.SelectedIndex))
                {
                    o.SelectedIndex = GetFirstSelectedIndexFromRanges(except: deselected);
                }
            }
            else if(range.Contains(_selectedIndex))
            {
                o.SelectedIndex = -1;
            }

            _initSelectedItems = null;
        }

        public void SelectAll() => SelectRange(0, int.MaxValue);
        public void Clear() => DeselectRange(0, int.MaxValue);

        protected void RaisePropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        private protected virtual void SetSource(IEnumerable? value)
        {
            if (base.Source != value)
            {
                if (_operation?.UpdateCount > 0)
                {
                    throw new InvalidOperationException("Cannot change source while update is in progress.");
                }

                var replacesSource = base.Source is not null && value is not null;

                if (replacesSource)
                {
                    using var update = BatchUpdate();
                    update.Operation.SkipLostSelection = true;
                    Clear();

                    // Handlers of the clear see the new source: copy the deselected items first.
                    if (SelectedIndex != -1 &&
                        (HasNotificationHandlers || SelectionChanged is not null || _untypedSelectionChanged is not null))
                    {
                        update.Operation.DeselectedItems = (RangesEnabled ?
                            CopyItems(Ranges, ItemsView) :
                            SelectedItems.ToArray())!;
                        update.Operation.DeselectedItemRanges = RangesEnabled ? Ranges.ToArray() : null;
                    }

                    base.Source = value;
                }

                // A handler of the clear set another source.
                if (replacesSource && base.Source != value)
                {
                    return;
                }

                base.Source = value;

                using (var update = BatchUpdate())
                {
                    update.Operation.IsSourceUpdate = true;

                    if (_initSelectedItems is object && ItemsView is not null)
                    {
                        foreach (T i in _initSelectedItems)
                        {
                            Select(ItemsView.IndexOf(i));
                        }

                        _initSelectedItems = null;
                    }
                    else
                    {
                        TrimInvalidSelections(update.Operation);
                    }

                    RaisePropertyChanged(nameof(Source));
                }
            }
        }

        protected override void OnIndexesChanged(int shiftIndex, int shiftDelta)
        {
            IndexesChanged?.Invoke(this, new SelectionModelIndexesChangedEventArgs(shiftIndex, shiftDelta));
        }

        protected override void OnSourceCollectionChangeStarted()
        {
            // The change of a commit handler starts a new operation.
            if (_operation is { IsCommitted: true })
            {
                _operation = null;
            }

            base.OnSourceCollectionChangeStarted();
            _isSourceCollectionChanging = true;
        }

        protected override void OnSourceReset()
        {
            _selectedIndex = _anchorIndex = -1;
            CommitDeselect(0, int.MaxValue);

            if (SourceReset is not null)
            {
                SourceReset.Invoke(this, EventArgs.Empty);
            }
            else
            {
                //Logger.TryGet(LogEventLevel.Warning, LogArea.Control)?.Log(
                //    this,
                //    "SelectionModel received Reset but no SourceReset handler was registered to handle it. " +
                //    "Selection may be out of sync.",
                //    typeof(SelectionModel));
            }
        }

        protected override void OnSelectionRemoved(int index, int count, IReadOnlyList<T> deselectedItems)
        {
            // Note: We're *not* putting this in a using scope. A collection update is still in progress
            // so the operation won't get committed by normal means: we have to commit it manually.
            var update = BatchUpdate();

            update.Operation.DeselectedItems = deselectedItems;

            if (_selectedIndex == -1 && LostSelection is not null)
            {
                LostSelection(this, EventArgs.Empty);
            }

            // Don't raise PropertyChanged events here as the OnSourceCollectionChanged event that
            // let to this method being called will raise them if necessary.
            CommitOperation(update.Operation, raisePropertyChanged: false, isCollectionChange: true);
            CommitSelectionAfterRemoval();
        }

        void ISelectionModelCommit.CommitSelectionAfterRemoval() => CommitSelectionAfterRemoval();

        private void CommitSelectionAfterRemoval()
        {
            // A removal handler can select an item by index. Apply that choice before the next
            // notification can invalidate the index. Source updates finish their own batch.
            if (_isSourceCollectionChanging &&
                _operation is { UpdateCount: 0, IsSourceUpdate: false, IsCommitted: false } pending)
            {
                _isSourceCollectionChanging = false;
                CommitOperation(pending, isCollectionChange: true);
            }
        }

        protected override CollectionChangeState OnItemsAdded(int index, IList items)
        {
            var count = items.Count;
            var shifted = SelectedIndex >= index;
            var shiftCount = shifted ? count : 0;

            _selectedIndex += shiftCount;
            _anchorIndex += shiftCount;

            var baseResult = base.OnItemsAdded(index, items);
            shifted |= baseResult.ShiftDelta != 0;

            return new CollectionChangeState
            {
                ShiftIndex = index,
                ShiftDelta = shifted ? count : 0,
            };
        }

        private protected override CollectionChangeState OnItemsRemoved(int index, IList items)
        {
            var count = items.Count;
            var removedRange = new IndexRange(index, index + count - 1);
            var shifted = false;
            List<T>? removed;

            var baseResult = base.OnItemsRemoved(index, items);
            shifted |= baseResult.ShiftDelta != 0;
            removed = baseResult.RemovedItems;

            if (removedRange.Contains(SelectedIndex))
            {
                if (SingleSelect)
                {
                    removed = new List<T> { (T)items[SelectedIndex - index]! };
                }

                _selectedIndex = GetFirstSelectedIndexFromRanges();
            }
            else if (SelectedIndex >= index)
            {
                _selectedIndex -= count;
                shifted = true;
            }

            if (removedRange.Contains(AnchorIndex))
            {
                _anchorIndex = GetFirstSelectedIndexFromRanges();
            }
            else if (AnchorIndex >= index)
            {
                _anchorIndex -= count;
                shifted = true;
            }

            return new CollectionChangeState
            {
                ShiftIndex = index,
                ShiftDelta = shifted ? -count : 0,
                RemovedItems = removed,
            };
        }

        protected override void OnSourceCollectionChanged(NotifyCollectionChangedEventArgs e)
        {
            if (_operation?.UpdateCount > 0)
            {
                throw new InvalidOperationException("Source collection was modified during selection update.");
            }

            var oldAnchorIndex = _anchorIndex;
            var oldSelectedIndex = _selectedIndex;

            base.OnSourceCollectionChanged(e);

            if (oldSelectedIndex != _selectedIndex)
            {
                RaisePropertyChanged(nameof(SelectedIndex));
            }

            if ((e.Action == NotifyCollectionChangedAction.Remove && e.OldStartingIndex <= oldSelectedIndex) ||
                (e.Action == NotifyCollectionChangedAction.Replace && e.OldStartingIndex == oldSelectedIndex) ||
                (e.Action == NotifyCollectionChangedAction.Move && e.OldStartingIndex == oldSelectedIndex) ||
                e.Action == NotifyCollectionChangedAction.Reset)
            {
                RaisePropertyChanged(nameof(SelectedItem));
            }

            if (oldAnchorIndex != _anchorIndex)
            {
                RaisePropertyChanged(nameof(AnchorIndex));
            }
        }

        private protected void SetInitSelectedItems(IList items)
        {
            if (Source is object)
            {
                throw new InvalidOperationException("Cannot set init selected items when Source is set.");
            }

            _initSelectedItems = items;
        }

        private protected override bool IsValidCollectionChange(NotifyCollectionChangedEventArgs e)
        {
            if (!base.IsValidCollectionChange(e))
            {
                return false;
            }

            if (ItemsView is object && e.Action == NotifyCollectionChangedAction.Add)
            {
                if (e.NewStartingIndex <= _selectedIndex)
                {
                    return _selectedIndex + e.NewItems!.Count < ItemsView.Count;
                }

                if (e.NewStartingIndex <= _anchorIndex)
                {
                    return _anchorIndex + e.NewItems!.Count < ItemsView.Count;
                }
            }

            return true;
        }

        protected override void OnSourceCollectionChangeFinished() => FinishSourceCollectionChange(null);

        private protected void FinishSourceCollectionChange(Action? onSelectionCleared)
        {
            _isSourceCollectionChanging = false;

            try
            {
                RaisePendingSelectionChanged();
                if (_selectedIndex < 0 && (_operation is null || _operation.SelectedIndex < 0))
                {
                    onSelectionCleared?.Invoke();
                }
            }
            catch
            {
                // A handler that throws discards the selection that the change of the collection deferred.
                _operation = null;
                throw;
            }

            if (_operation is not null)
            {
                CommitOperation(_operation);
            }
        }

        private int GetFirstSelectedIndexFromRanges(List<IndexRange>? except = null)
        {
            if (RangesEnabled)
            {
                var count = IndexRange.GetCount(Ranges);
                var index = 0;

                while (index < count)
                {
                    var result = IndexRange.GetAt(Ranges, index++);

                    if (!IndexRange.Contains(except, result))
                    {
                        return result;
                    }
                }
            }

            return -1;
        }

        private void SelectRange(
            int start,
            int end,
            bool forceSelectedIndex,
            bool forceAnchorIndex)
        {
            // Handlers of a pending SelectionChanged can change the source and SingleSelect.
            EndCommittedOperation();

            if (SingleSelect && start != end)
            {
                throw new InvalidOperationException("Cannot select range with single selection.");
            }

            var range = CoerceRange(start, end);

            if (range.Begin == -1)
            {
                return;
            }

            using var update = BatchUpdate();
            var o = update.Operation;
            var selected = new List<IndexRange>();

            if (RangesEnabled)
            {
                o.SelectedRanges ??= new List<IndexRange>();
                IndexRange.Remove(o.DeselectedRanges, range);
                IndexRange.Add(o.SelectedRanges, range);
                IndexRange.Remove(o.SelectedRanges, Ranges);

                if (o.SelectedIndex == -1 || forceSelectedIndex)
                {
                    o.SelectedIndex = range.Begin;
                }

                if (o.AnchorIndex == -1 || forceAnchorIndex)
                {
                    o.AnchorIndex = range.Begin;
                }
            }
            else
            {
                o.SelectedIndex = o.AnchorIndex = start;
            }

            _initSelectedItems = null;
        }

        [return: MaybeNull]
        private T GetItemAt(int index)
        {
            if (ItemsView is null || index < 0 || index >= ItemsView.Count)
            {
                return default;
            }

            return ItemsView[index];
        }

        private int CoerceIndex(int index)
        {
            index = Math.Max(index, -1);

            if (ItemsView is not null && index >= ItemsView.Count)
            {
                index = -1;
            }

            return index;
        }

        private IndexRange CoerceRange(int start, int end)
        {
            var max = ItemsView is not null ? ItemsView.Count - 1 : int.MaxValue;

            if (start > max || (start < 0 && end < 0))
            {
                return new IndexRange(-1);
            }

            start = Math.Max(start, 0);
            end = Math.Min(end, max);

            return new IndexRange(start, end);
        }

        private void TrimInvalidSelections(Operation operation)
        {
            if (ItemsView is null)
            {
                return;
            }

            var max = ItemsView.Count - 1;

            if (operation.SelectedIndex > max)
            {
                operation.SelectedIndex = GetFirstSelectedIndexFromRanges();
            }

            if (operation.AnchorIndex > max)
            {
                operation.AnchorIndex = GetFirstSelectedIndexFromRanges();
            }

            if (RangesEnabled && Ranges.Count > 0)
            {
                var selected = Ranges.ToList();
                
                if (max < 0)
                {
                    operation.DeselectedRanges = selected;
                }
                else
                {
                    var valid = new IndexRange(0, max);
                    var removed = new List<IndexRange>();
                    IndexRange.Intersect(selected, valid, removed);
                    operation.DeselectedRanges = removed;
                }
            }
        }

        private void CommitOperation(Operation operation, bool raisePropertyChanged = true, bool isCollectionChange = false)
        {
            try
            {
                // The SelectionChanged of an earlier commit comes first.
                RaisePendingSelectionChanged();

                var oldAnchorIndex = _anchorIndex;
                var oldSelectedIndex = _selectedIndex;
                var indexesChanged = false;

                if (operation.SelectedIndex == -1 && LostSelection is not null && !operation.SkipLostSelection)
                {
                    // Bump the update count so that any selection change made by a LostSelection
                    // handler is batched into the current operation. Decrement it again afterwards
                    // so that the rest of the commit (in particular the SelectionChanged event) runs
                    // with an update count of 0, allowing handlers to change the source (see #7536).
                    operation.UpdateCount++;
                    LostSelection?.Invoke(this, EventArgs.Empty);
                    operation.UpdateCount--;
                }

                _selectedIndex = operation.SelectedIndex;
                _anchorIndex = operation.AnchorIndex;

                var selectedIndex = _selectedIndex;

                if (operation.SelectedRanges is not null)
                {
                    foreach (var range in operation.SelectedRanges)
                    {
                        indexesChanged |= CommitSelect(range.Begin, range.End) > 0;
                    }
                }

                if (operation.DeselectedRanges is not null)
                {
                    foreach (var range in operation.DeselectedRanges)
                    {
                        indexesChanged |= CommitDeselect(range.Begin, range.End) > 0;
                    }
                }
                
                operation.IsCommitted = true;

                // Handlers of the notifications below can change the collection and subscribe to SelectionChanged.
                var notifiesHandlers = HasNotificationHandlers;

                if (notifiesHandlers || SelectionChanged is not null || _untypedSelectionChanged is not null)
                {
                    IReadOnlyList<IndexRange>? deselected = operation.DeselectedRanges;
                    IReadOnlyList<IndexRange>? selected = operation.SelectedRanges;

                    // The operation replaced the source: the selected indexes refer to new items.
                    var replacedSource = operation.IsSourceUpdate && operation.DeselectedItems is not null;

                    if (SingleSelect && (oldSelectedIndex != _selectedIndex || replacedSource))
                    {
                        if (oldSelectedIndex != -1)
                        {
                            deselected = new[] { new IndexRange(oldSelectedIndex) };
                        }

                        if (_selectedIndex != -1)
                        {
                            selected = new[] { new IndexRange(_selectedIndex) };
                        }
                    }
                    else if (replacedSource)
                    {
                        deselected = operation.DeselectedItemRanges;
                        selected = Ranges.ToArray();
                    }

                    if (deselected?.Count > 0 || selected?.Count > 0 || operation.DeselectedItems is not null)
                    {
                        // A source update reports its deselected items as nulls.
                        var deselectedSource = operation.IsSourceUpdate ? null : ItemsView;

                        // DeselectedItems of a collection change include every deselected item.
                        var deselectedItems = (IReadOnlyList<T?>?)operation.DeselectedItems;
                        var selectedSource = Source is not null ? ItemsView : null;
                        IReadOnlyList<T?>? selectedItems;

                        if (notifiesHandlers)
                        {
                            deselectedItems ??= CopyItems(deselected, deselectedSource);
                            selectedItems = CopyItems(selected, selectedSource);
                        }
                        else
                        {
                            deselectedItems ??= SelectedItems<T>.Create(deselected, deselectedSource);
                            selectedItems = SelectedItems<T>.Create(selected, selectedSource);
                        }

                        _pendingSelectionChanged = new SelectionModelSelectionChangedEventArgs<T>(
                            SelectedIndexes<T>.Create(deselected),
                            SelectedIndexes<T>.Create(selected),
                            deselectedItems,
                            selectedItems)
                        {
                            FromSelectedItems = operation.FromSelectedItems,
                            IsSourceChange = operation.IsSourceUpdate || operation.SkipLostSelection || isCollectionChange,
                        };

                        // A property handler can reset the source before SelectionChanged is raised.
                        SelectionCommitted?.Invoke(this);
                    }
                }

                if (raisePropertyChanged)
                {
                    if (oldSelectedIndex != _selectedIndex)
                    {
                        indexesChanged = true;
                        RaisePropertyChanged(nameof(SelectedIndex));
                    }

                    // A handler of SelectedIndex can move the index back to its previous value.
                    if (oldSelectedIndex != selectedIndex || operation.IsSourceUpdate)
                    {
                        RaisePropertyChanged(nameof(SelectedItem));
                    }

                    if (oldAnchorIndex != _anchorIndex)
                    {
                        indexesChanged = true;
                        RaisePropertyChanged(nameof(AnchorIndex));
                    }

                    if (indexesChanged)
                    {
                        RaisePropertyChanged(nameof(SelectedIndexes));
                        _selectedIndexes?.RaiseCollectionReset();
                    }

                    if (indexesChanged || operation.IsSourceUpdate)
                    {
                        RaisePropertyChanged(nameof(SelectedItems));
                        _selectedItems?.RaiseCollectionReset();
                    }
                }

                RaisePendingSelectionChanged();
            }
            finally
            {
                if (_operation == operation)
                {
                    _operation = null;
                }

                _pendingSelectionChanged = null;
            }

            OnOperationCommitted();
        }

        private protected bool HasPendingSelectionChanged => _pendingSelectionChanged is not null;

        private protected virtual void OnOperationCommitted()
        {
        }

        private protected void EndCommittedOperation()
        {
            // A handler of the commit starts a change: raise SelectionChanged first.
            if (_operation is { IsCommitted: true })
            {
                _operation = null;
                RaisePendingSelectionChanged();
            }
        }

        private bool HasNotificationHandlers =>
            PropertyChanged is not null ||
            _selectedIndexes?.HasCollectionChangedHandlers == true ||
            _selectedItems?.HasCollectionChangedHandlers == true;

        private static IReadOnlyList<T?>? CopyItems(IReadOnlyList<IndexRange>? ranges, ItemsSourceView<T>? items)
        {
            // Without a source, a range can be unbounded: keep it lazy.
            if (ranges is null || items is null)
            {
                return SelectedItems<T>.Create(ranges, items);
            }

            var result = new T?[IndexRange.GetCount(ranges)];
            var i = 0;

            for (var r = 0; r < ranges.Count; ++r)
            {
                var range = ranges[r];

                for (var index = range.Begin; index <= range.End; ++index)
                {
                    // A handler of the source can shrink it before the model removes the index.
                    result[i++] = index < items.Count ? items[index] : default;
                }
            }

            return result;
        }

        private void RaisePendingSelectionChanged()
        {
            if (_pendingSelectionChanged is { } e)
            {
                _pendingSelectionChanged = null;
                SelectionChanged?.Invoke(this, e);
                _untypedSelectionChanged?.Invoke(this, e);
            }
        }

        public record struct BatchUpdateOperation : IDisposable
        {
            private readonly SelectionModel<T> _owner;
            private bool _isDisposed;

            public BatchUpdateOperation(SelectionModel<T> owner)
            {
                _owner = owner;
                _isDisposed = false;
                owner.BeginBatchUpdate();
            }

            internal Operation Operation => _owner._operation!;

            public void Dispose()
            {
                if (!_isDisposed)
                {
                    _owner?.EndBatchUpdate();
                    _isDisposed = true;
                }
            }
        }

        internal class Operation
        {
            public Operation(SelectionModel<T> owner)
            {
                AnchorIndex = owner.AnchorIndex;
                SelectedIndex = owner.SelectedIndex;
            }

            public int UpdateCount { get; set; }
            public bool IsSourceUpdate { get; set; }
            public bool IsCommitted { get; set; }
            public bool FromSelectedItems { get; set; }
            public bool SkipLostSelection { get; set; }
            public int AnchorIndex { get; set; }
            public int SelectedIndex { get; set; }
            public List<IndexRange>? SelectedRanges { get; set; }
            public List<IndexRange>? DeselectedRanges { get; set; }
            public IReadOnlyList<T>? DeselectedItems { get; set; }
            public IReadOnlyList<IndexRange>? DeselectedItemRanges { get; set; }
        }
    }
}
