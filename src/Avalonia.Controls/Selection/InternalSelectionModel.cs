using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Avalonia.Collections;
using Avalonia.Data;

namespace Avalonia.Controls.Selection
{
    internal class InternalSelectionModel : SelectionModel<object?>
    {
        private static readonly object s_nullItem = new object();
        private IList? _writableSelectedItems;
        private object?[]? _selectionBeforeSourceChange;
        private int _ignoreModelChanges;
        private bool _ignoreSelectedItemsChanges;
        private bool _skipSyncFromSelectedItems;
        private bool _syncToSelectedItemsAfterCommit;
        private bool _isResetting;

        public InternalSelectionModel()
        {
            SelectionChanged += OnSelectionChanged;
            SourceReset += OnSourceReset;
        }

        internal event Action? SelectionClearedOnReset;

        internal bool IsProcessingCollectionChange => IsSourceCollectionChanging && !_skipSyncFromSelectedItems;

        internal bool HasPendingSelectedItemsChange { get; private set; }

        [AllowNull]
        public IList WritableSelectedItems
        {
            get
            {
                if (_writableSelectedItems is null)
                {
                    _writableSelectedItems = new AvaloniaList<object?>();
                    SubscribeToSelectedItems();
                }

                return _writableSelectedItems;
            }
            set
            {
                value ??= new AvaloniaList<object?>();

                if (value.IsFixedSize)
                {
                    throw new NotSupportedException("Cannot assign fixed size selection to SelectedItems.");
                }

                if (_writableSelectedItems == value)
                    return;

                // A handler can assign the requested list while it observes the previous replacement.
                RaisePendingSelectedItemsChanged();
                if (_writableSelectedItems != value)
                {
                    UnsubscribeFromSelectedItems();
                    _writableSelectedItems = value;
                    if (ItemsView is null)
                    {
                        SetInitSelectedItems(value);
                    }

                    if (_skipSyncFromSelectedItems)
                        SubscribeToSelectedItems();
                    else
                        SyncAndNotifySelectedItems(isSourceUpdate: false);
                }
            }
        }

        internal void Update(IEnumerable? source, Optional<IList?> selectedItems)
        {
            EndCommittedOperation();
            if (selectedItems.HasValue && selectedItems.Value != _writableSelectedItems)
                RaisePendingSelectedItemsChanged();

            var previousSource = Source;
            var previousWritableSelectedItems = _writableSelectedItems;

            base.OnSourceCollectionChangeStarted();
            
            try
            {
                _skipSyncFromSelectedItems = true;
                SetSource(source);
                if (selectedItems.HasValue)
                    WritableSelectedItems = selectedItems.Value;
            }
            finally 
            { 
                _skipSyncFromSelectedItems = false;
            }

            // We skipped the sync from WritableSelectedItems before; do it now that both
            // the source and WritableSelectedItems are updated.
            if (previousWritableSelectedItems != _writableSelectedItems)
            {
                SyncAndNotifySelectedItems(isSourceUpdate: true);
            }
            else if (previousSource != Source)
            {
                SyncFromSelectedItems();
                base.OnSourceCollectionChangeFinished();
                SyncToEmptySelectedItems();
            }
            else
            {
                base.OnSourceCollectionChangeFinished();
            }
        }

        private void SyncAndNotifySelectedItems(bool isSourceUpdate)
        {
            HasPendingSelectedItemsChange = true;
            try
            {
                SyncFromSelectedItems(isReplacingSelection: isSourceUpdate);
                if (isSourceUpdate)
                {
                    var selectedItemsWereEmpty = _writableSelectedItems?.Count == 0;
                    base.OnSourceCollectionChangeFinished();
                    if (selectedItemsWereEmpty || _writableSelectedItems?.Count == 0)
                    {
                        SyncToSelectedItems();
                    }
                }
                else if (HasPendingSelectedItemsChange)
                {
                    SubscribeToSelectedItems();
                }

                RaisePendingSelectedItemsChanged();
            }
            finally
            {
                HasPendingSelectedItemsChange = false;
            }
        }

        private void RaisePendingSelectedItemsChanged()
        {
            if (HasPendingSelectedItemsChange)
            {
                HasPendingSelectedItemsChange = false;
                RaisePropertyChanged(nameof(WritableSelectedItems));
            }
        }

        private protected override void SetSource(IEnumerable? value)
        {
            if (Source == value)
            {
                return;
            }

            object?[]? oldSelection = null;

            if (Source is object && value is object)
            {
                oldSelection = new object?[WritableSelectedItems.Count];
                WritableSelectedItems.CopyTo(oldSelection, 0);
            }

            var previousSnapshot = _selectionBeforeSourceChange;
            var ignoreSelectedItemsChanges = _ignoreSelectedItemsChanges;
            var ignoreModelChanges = _ignoreModelChanges;
            try
            {
                _selectionBeforeSourceChange = oldSelection;
                _ignoreSelectedItemsChanges = true;
                ++_ignoreModelChanges;
                base.SetSource(value);
            }
            finally
            {
                _ignoreModelChanges = ignoreModelChanges;
                _ignoreSelectedItemsChanges = ignoreSelectedItemsChanges;
                _selectionBeforeSourceChange = previousSnapshot;
            }

            if (oldSelection is null)
            {
                SyncToSelectedItems();
            }
            else if (IsSourceCollectionChanging || SelectedIndex == -1)
            {
                SyncFromSelectedItems();
            }
            else if (Source == value && HasNewSelection(oldSelection))
            {
                // A SelectionChanged handler can edit the list after the source update commits.
                if (!SequenceEqual(WritableSelectedItems, base.SelectedItems))
                    SyncFromSelectedItems();
            }
            else
            {
                // A handler can replace the bound selection before the model restores the old items.
                foreach (var item in oldSelection)
                {
                    var index = IndexOf(Source, item);
                    if (index >= 0)
                    {
                        var sameFirstItem = _writableSelectedItems is { Count: > 0 } &&
                            ReferenceEquals(_writableSelectedItems[0], item);
                        SyncFromSelectedItems(firstItemIndex: sameFirstItem ? index : null);
                        return;
                    }
                }

                SyncToSelectedItems();
            }
        }

        private protected override void OnSourceChanged()
        {
            base.OnSourceChanged();

            // Apply the handler's selection before LostSelection can select the first item.
            if (SelectedIndex == -1 && !IsSourceCollectionChanging &&
                _selectionBeforeSourceChange is { } previous && HasNewSelection(previous))
            {
                SyncFromSelectedItems(isReplacingSelection: true);

                // Subsequent selection changes from event handlers must update the list.
                --_ignoreModelChanges;
            }
        }

        private bool HasNewSelection(object?[] previous) =>
            WritableSelectedItems.Count > 0 && !SequenceEqual(WritableSelectedItems, previous);

        private void SyncToSelectedItems()
        {
            if (_writableSelectedItems is object &&
                !SequenceEqual(_writableSelectedItems, base.SelectedItems))
            {
                try
                {
                    _ignoreSelectedItemsChanges = true;
                    _writableSelectedItems.Clear();

                    if (base.SelectedItems is [var item])
                    {
                        _writableSelectedItems.Add(item);
                    }
                    else
                    {
                        foreach (var i in base.SelectedItems)
                        {
                            _writableSelectedItems.Add(i);
                        }
                    }
                }
                finally
                {
                    _ignoreSelectedItemsChanges = false;
                }
            }
        }

        private void SyncFromSelectedItems(bool isReplacingSelection = false, int? firstItemIndex = null)
        {
            if (_skipSyncFromSelectedItems || Source is null || _writableSelectedItems is null)
            {
                return;
            }

            try
            {
                ++_ignoreModelChanges;

                using (var update = BatchUpdate())
                {
                    if (isReplacingSelection)
                        update.Operation.SelectedItemsUpdate = SelectedItemsUpdateKind.Replacement;

                    Clear();

                    for (var i = 0; i < _writableSelectedItems.Count; ++i)
                    {
                        var index = i == 0 && firstItemIndex.HasValue ?
                            firstItemIndex.Value :
                            IndexOf(Source, _writableSelectedItems[i]);

                        if (index != -1)
                        {
                            Select(index);
                        }
                        else
                        {
                            _writableSelectedItems.RemoveAt(i);
                            --i;
                        }
                    }
                }
            }
            finally
            {
                --_ignoreModelChanges;
            }

            SyncToEmptySelectedItems();
        }

        private void SubscribeToSelectedItems()
        {
            if (_writableSelectedItems is INotifyCollectionChanged incc)
            {
                incc.CollectionChanged += OnSelectedItemsCollectionChanged;
            }
        }

        private void UnsubscribeFromSelectedItems()
        {
            if (_writableSelectedItems is INotifyCollectionChanged incc)
            {
                incc.CollectionChanged -= OnSelectedItemsCollectionChanged;
            }
        }

        private void OnSelectionChanged(object? sender, SelectionModelSelectionChangedEventArgs e)
        {
            if (_ignoreModelChanges > 0 || e.SelectedItemsUpdate == SelectedItemsUpdateKind.Replacement)
            {
                return;
            }

            try
            {
                var items = WritableSelectedItems;
                _ignoreSelectedItemsChanges = true;

                if (e.SelectedItemsUpdate == SelectedItemsUpdateKind.CollectionChange)
                {
                    ApplyDeferredSelection(items);
                    return;
                }

                var deselected = e.DeselectedItems as object?[] ?? e.DeselectedItems.ToArray();
                var selected = e.SelectedItems as object?[] ?? e.SelectedItems.ToArray();

                foreach (var i in deselected)
                {
                    items.Remove(i);
                }

                foreach (var i in selected)
                {
                    items.Add(i);
                }
            }
            finally
            {
                _ignoreSelectedItemsChanges = false;
            }
        }

        private void ApplyDeferredSelection(IList items)
        {
            // The collection handler has already applied part of the batch to the bound list.
            if (SequenceEqual(items, base.SelectedItems))
                return;

            if (items.Count == 0 && base.SelectedItems is [var single])
            {
                items.Add(single);
                return;
            }

            // Match each occurrence once without reordering items already in the list.
            var remaining = new Dictionary<object, int>(items.Count);
            foreach (var item in items)
            {
                var key = item ?? s_nullItem;
                remaining.TryGetValue(key, out var count);
                remaining[key] = count + 1;
            }

            List<object?>? missing = null;
            foreach (var item in base.SelectedItems)
            {
                var key = item ?? s_nullItem;
                if (remaining.TryGetValue(key, out var count) && count > 0)
                    remaining[key] = count - 1;
                else
                    (missing ??= new List<object?>()).Add(item);
            }

            for (var i = items.Count - 1; i >= 0; --i)
            {
                var key = items[i] ?? s_nullItem;
                if (remaining[key] > 0)
                {
                    --remaining[key];
                    items.RemoveAt(i);
                }
            }

            if (missing is not null)
            {
                foreach (var item in missing)
                    items.Add(item);
            }
        }

        protected override void OnSourceCollectionChanged(NotifyCollectionChangedEventArgs e)
        {
            if (e.Action == NotifyCollectionChangedAction.Reset)
            {
                ++_ignoreModelChanges;
                _isResetting = true;
            }

            base.OnSourceCollectionChanged(e);
        }

        protected override void OnSourceCollectionChangeFinished()
        {
            if (!_isResetting)
            {
                base.OnSourceCollectionChangeFinished();
                return;
            }

            _isResetting = false;
            try
            {
                FinishSourceCollectionChange(NotifySelectionCleared);
            }
            finally
            {
                --_ignoreModelChanges;
            }

            SyncToEmptySelectedItems();
        }

        private void SyncToEmptySelectedItems()
        {
            // A LostSelection handler can select an item while model changes are ignored.
            if (!IsSourceCollectionChanging && _writableSelectedItems?.Count == 0 && Count > 0)
            {
                SyncToSelectedItems();
            }
        }

        private void NotifySelectionCleared()
        {
            // The reset suppresses writes to the bound list. Selections made by handlers still update it.
            --_ignoreModelChanges;
            try
            {
                SelectionClearedOnReset?.Invoke();
            }
            finally
            {
                ++_ignoreModelChanges;
            }
        }

        private void OnSourceReset(object? sender, EventArgs e) => SyncFromSelectedItems();

        private void OnSelectedItemsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (_ignoreSelectedItemsChanges)
            {
                return;
            }

            if (_writableSelectedItems == null)
            {
                throw new AvaloniaInternalException("CollectionChanged raised but we don't have items.");
            }

            void Remove()
            {
                foreach (var i in e.OldItems!)
                {
                    var index = IndexOf(Source, i);

                    if (index != -1)
                    {
                        Deselect(index);
                    }
                }
            }

            try
            {
                ++_ignoreModelChanges;

                // ObservableCollection rejects reentrant writes when more than one handler is attached.
                _syncToSelectedItemsAfterCommit |= HasPendingSelectionChanged;

                using var update = BatchUpdate();

                // The batch can also include changes made through the selection model.
                if (IsSourceCollectionChanging && !update.Operation.IsSourceUpdate)
                    update.Operation.SelectedItemsUpdate = SelectedItemsUpdateKind.CollectionChange;

                switch (e.Action)
                {
                    case NotifyCollectionChangedAction.Add:
                        Add(e.NewItems!);
                        break;
                    case NotifyCollectionChangedAction.Remove:
                        Remove();
                        break;
                    case NotifyCollectionChangedAction.Replace:
                        Remove();
                        Add(e.NewItems!);
                        break;
                    case NotifyCollectionChangedAction.Reset:
                        Clear();
                        Add(_writableSelectedItems);
                        break;
                }
            }
            finally
            {
                --_ignoreModelChanges;
            }
        }

        private protected override void OnOperationCommitted()
        {
            if (_syncToSelectedItemsAfterCommit && _ignoreModelChanges == 0)
            {
                _syncToSelectedItemsAfterCommit = false;
                SyncToSelectedItems();
            }
        }

        private void Add(IList newItems)
        {
            foreach (var i in newItems)
            {
                var index = IndexOf(Source, i);

                if (index != -1)
                {
                    Select(index);
                }
            }
        }

        private static int IndexOf(object? source, object? item)
        {
            if (source is IList l)
            {
                return l.IndexOf(item);
            }
            else if (source is ItemsSourceView v)
            {
                return v.IndexOf(item);
            }

            return -1;
        }

        private static bool SequenceEqual(IList first, IReadOnlyList<object?> second)
        {
            var count = first.Count;
            if (count != second.Count)
                return false;
            if (count == 0)
                return true;
            if (count == 1)
                return Equals(first[0], second[0]);

            if (first is IEnumerable<object?> e)
            {
                return e.SequenceEqual(second);
            }

            var comparer = EqualityComparer<object?>.Default;
            var e1 = first.GetEnumerator();
            using var e2 = second.GetEnumerator();

            while (e1.MoveNext())
            {
                if (!(e2.MoveNext() && comparer.Equals(e1.Current, e2.Current)))
                {
                    return false;
                }
            }

            return !e2.MoveNext();
        }
    }
}
