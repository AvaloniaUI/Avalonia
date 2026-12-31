using System;
using System.Collections.Generic;
using Avalonia.Media.TextFormatting;
using Avalonia.Media.TextFormatting.Unicode;
using Avalonia.Metadata;

namespace Avalonia.Input.TextInput
{
    /// <summary>
    /// A document of plain text over an <see cref="ITextStore"/>. Use it with a <see cref="StringTextStore"/>, or
    /// implement the store over the control's own text buffer.
    /// </summary>
    /// <remarks>
    /// Every position has an offset, and a single linear scope covers the whole text.
    /// </remarks>
    [Unstable]
    public sealed class PlainTextDocument : ITextDocument
    {
        private const int MinTrackedRangesToPrune = 16;

        private readonly ITextStore _store;
        private readonly Scope _scope;
        // Weak, so a range a consumer drops without disposing (an automation range a client releases
        // through COM, say) stops costing work once it is collected.
        private readonly List<WeakReference<TrackedRange>> _trackedRanges = new();
        private int _pruneTrackedRangesAt = MinTrackedRangesToPrune;

        /// <summary>Creates a document over <paramref name="store"/>, whose changes it follows.</summary>
        public PlainTextDocument(ITextStore store)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _scope = new Scope(this);
            _store.Changed += OnStoreChanged;
        }

        /// <summary>The number of code units in the text.</summary>
        public int Length => _store.Length;

        /// <inheritdoc/>
        public ITextPointer DocumentStart => GetPosition(0);

        /// <inheritdoc/>
        public ITextPointer DocumentEnd => GetPosition(Length, LogicalDirection.Backward);

        /// <inheritdoc/>
        public ITextRange DocumentRange => GetRange(0, Length);

        /// <inheritdoc/>
        public long DocumentVersion { get; private set; }

        /// <inheritdoc/>
        public event EventHandler<TextChange>? TextChanged;

        internal int TrackedRangeCount => _trackedRanges.Count;

        /// <summary>The position at <paramref name="offset"/>, clamped to the text.</summary>
        public ITextPointer GetPosition(int offset, LogicalDirection gravity = LogicalDirection.Forward) =>
            new Position(this, Math.Clamp(offset, 0, Length), gravity);

        /// <summary>The range between two offsets, clamped to the text.</summary>
        public ITextRange GetRange(int start, int end) => GetRange(GetPosition(start), GetPosition(end));

        /// <summary>The offset of <paramref name="position"/>.</summary>
        /// <exception cref="ArgumentException">The position belongs to another document.</exception>
        public int GetOffset(ITextPointer position) => Math.Min(OwnPosition(position).Offset, Length);

        /// <summary>The start and end offsets of <paramref name="range"/>.</summary>
        public (int Start, int End) GetOffsets(ITextRange range)
        {
            var start = GetOffset(range.Start);
            var end = GetOffset(range.End);
            return start <= end ? (start, end) : (end, start);
        }

        /// <inheritdoc/>
        public ITextPointer GetPosition(ITextPointer origin, TextUnit unit, int count)
        {
            var offset = GetOffset(origin);

            if (count == 0)
            {
                return GetPosition(offset, origin.Gravity);
            }

            var forward = count > 0;
            var text = GetText();

            for (var remaining = Math.Abs((long)count); remaining > 0; remaining--)
            {
                var next = TextSegmentation.MoveByUnit(offset, unit, forward, text);

                if (next == offset)
                {
                    break;
                }

                offset = next;
            }

            return GetPosition(offset, forward ? LogicalDirection.Forward : LogicalDirection.Backward);
        }

        /// <inheritdoc/>
        public ITextPointer WithGravity(ITextPointer position, LogicalDirection gravity) =>
            GetPosition(GetOffset(position), gravity);

        /// <inheritdoc/>
        public ITextRange GetRangeEnclosing(ITextPointer position, TextUnit unit)
        {
            var offset = GetOffset(position);

            if (unit is TextUnit.Document or TextUnit.Page or TextUnit.Format)
            {
                return DocumentRange;
            }

            var (start, end) = TextSegmentation.UnitBounds(offset, unit, position.Gravity, GetText());
            return GetRange(start, end);
        }

        /// <inheritdoc/>
        public ITextRange GetRange(ITextPointer a, ITextPointer b)
        {
            var start = WithGravity(a, a.Gravity);
            var end = WithGravity(b, b.Gravity);
            return start.CompareTo(end) <= 0 ? new Range(start, end) : new Range(end, start);
        }

        /// <inheritdoc/>
        public ITrackedTextRange TrackRange(ITextRange range)
        {
            var ordered = GetRange(range.Start, range.End);
            var tracked = new TrackedRange(this, (Position)ordered.Start, (Position)ordered.End);

            // Doubling the limit keeps the cost per tracked range constant.
            if (_trackedRanges.Count >= _pruneTrackedRangesAt)
            {
                _trackedRanges.RemoveAll(r => !r.TryGetTarget(out var _));
                _pruneTrackedRangesAt = Math.Max(MinTrackedRangesToPrune, _trackedRanges.Count * 2);
            }

            _trackedRanges.Add(new WeakReference<TrackedRange>(tracked));
            return tracked;
        }

        /// <inheritdoc/>
        public string GetText(ITextRange range)
        {
            var (start, end) = GetOffsets(range);
            return _store.GetText(start, end - start);
        }

        /// <inheritdoc/>
        public ILinearTextScope GetLinearScope(ITextPointer position)
        {
            _ = OwnPosition(position);
            return _scope;
        }

        /// <summary>
        /// Reports that the store shows other characters in the same places, as when a password is masked or
        /// revealed. Tracked ranges stay where they are.
        /// </summary>
        internal void NotifyRedrawn() => RaiseTextChanged(new LinearTextChange(0, Length, Length));

        private string GetText() => _store.GetText(0, Length);

        private Position OwnPosition(ITextPointer position) =>
            position is Position own && own.Owner == this
                ? own
                : throw new ArgumentException("The position was not produced by this document.", nameof(position));

        private void OnStoreChanged(object? sender, LinearTextChange change)
        {
            for (var i = _trackedRanges.Count - 1; i >= 0; i--)
            {
                if (_trackedRanges[i].TryGetTarget(out var tracked))
                {
                    tracked.Apply(change);
                }
                else
                {
                    _trackedRanges.RemoveAt(i);
                }
            }

            RaiseTextChanged(change);
        }

        private void RaiseTextChanged(LinearTextChange change)
        {
            DocumentVersion++;
            TextChanged?.Invoke(this, new TextChange(GetRange(change.Start, change.Start + change.NewLength)));
            _scope.RaiseTextChanged(change);
        }

        private static int Track(int position, LogicalDirection gravity, LinearTextChange change)
        {
            var (offset, oldLength, newLength) = change;
            var removedEnd = offset + oldLength;

            if (position > removedEnd)
            {
                return position - oldLength + newLength;
            }

            if (position < offset)
            {
                return position;
            }

            if (oldLength > 0)
            {
                // Replaced content keeps the endpoints at its edges on their side, so a range that
                // covered the old content covers its replacement.
                if (position == offset)
                {
                    return offset;
                }

                if (position == removedEnd)
                {
                    return offset + newLength;
                }
            }

            // An insertion exactly at the endpoint, or an endpoint inside removed content: gravity
            // picks the side of the new content.
            return gravity == LogicalDirection.Forward ? offset + newLength : offset;
        }

        /// <summary>The whole text. It has no neighbor to be merged with, so it stays valid.</summary>
        private sealed class Scope : ILinearTextScope
        {
            private readonly PlainTextDocument _owner;

            public Scope(PlainTextDocument owner) => _owner = owner;

            public ITextRange Range => _owner.DocumentRange;

            public int Length => _owner.Length;

            public bool IsValid => true;

            public event EventHandler<LinearTextChange>? TextChanged;

            public event EventHandler? Invalidated
            {
                add { }
                remove { }
            }

            public int GetOffset(ITextPointer position) => _owner.GetOffset(position);

            public ITextPointer GetPosition(int offset, LogicalDirection gravity)
            {
                var text = _owner.GetText();
                return _owner.GetPosition(
                    TextSegmentation.SnapToValid(
                        Math.Clamp(offset, 0, text.Length), text, gravity == LogicalDirection.Forward),
                    gravity);
            }

            public ITextRange GetRange(int start, int length)
            {
                var (from, to) = ClampSpan(start, length);
                var first = GetPosition(from, LogicalDirection.Forward);
                var last = GetPosition(to, LogicalDirection.Backward);

                // Inside a surrogate pair the two snap away from each other.
                return new Range(
                    first,
                    last.CompareTo(first) < 0 ? _owner.WithGravity(first, LogicalDirection.Backward) : last);
            }

            public string GetText(int start, int length)
            {
                var (from, to) = ClampSpan(start, length);
                return _owner._store.GetText(from, to - from);
            }

            public void RaiseTextChanged(LinearTextChange change) => TextChanged?.Invoke(this, change);

            private (int From, int To) ClampSpan(int start, int length)
            {
                var from = Math.Clamp(start, 0, Length);
                var to = (int)Math.Clamp((long)start + Math.Max(0, length), from, Length);
                return (from, to);
            }
        }

        private sealed class TrackedRange : ITrackedTextRange
        {
            private readonly PlainTextDocument _owner;
            private Position _start;
            private Position _end;
            private bool _disposed;

            public TrackedRange(PlainTextDocument owner, Position start, Position end)
            {
                _owner = owner;
                _start = start;
                _end = end;
            }

            public ITextPointer Start => _start;

            public ITextPointer End => _end;

            public bool IsEmpty => _start.Equals(_end);

            public void Apply(LinearTextChange change)
            {
                var start = Track(_start.Offset, _start.Gravity, change);
                var end = Math.Max(start, Track(_end.Offset, _end.Gravity, change));

                if (start != _start.Offset)
                {
                    _start = new Position(_owner, start, _start.Gravity);
                }

                if (end != _end.Offset)
                {
                    _end = new Position(_owner, end, _end.Gravity);
                }
            }

            public void Dispose()
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                _owner._trackedRanges.RemoveAll(r => !r.TryGetTarget(out var target) || target == this);
            }
        }

        // Compares by the offsets the positions were created with: clamping them to a text that has shrunk
        // since would make different positions equal and change their hash codes.
        private sealed class Position : ITextPointer
        {
            public Position(PlainTextDocument owner, int offset, LogicalDirection gravity)
            {
                Owner = owner;
                Offset = offset;
                Gravity = gravity;
            }

            public PlainTextDocument Owner { get; }

            public int Offset { get; }

            public LogicalDirection Gravity { get; }

            public int CompareTo(ITextPointer? other) =>
                other is null ? 1 : Offset.CompareTo(Owner.OwnPosition(other).Offset);

            public bool Equals(ITextPointer? other) =>
                other is Position position && position.Owner == Owner && position.Offset == Offset;

            public override bool Equals(object? obj) => obj is ITextPointer other && Equals(other);

            public override int GetHashCode() => Offset;
        }

        private sealed class Range : ITextRange
        {
            public Range(ITextPointer start, ITextPointer end)
            {
                Start = start;
                End = end;
            }

            public ITextPointer Start { get; }

            public ITextPointer End { get; }

            public bool IsEmpty => Start.Equals(End);
        }
    }
}
