using System;
using System.Collections.Generic;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Input.TextInput;
using Avalonia.Media.TextFormatting;

namespace Avalonia.Automation
{
    /// <summary>
    /// A mutable text-range cursor over an <see cref="IAccessibleText"/>, the range the platform
    /// accessibility backends (Win32 UIA TextPattern, AT-SPI) wrap for their protocol.
    /// </summary>
    /// <remarks>
    /// The endpoints are held as a tracked range, so a range a client keeps across edits goes on
    /// covering the same content. They take outward gravity: text typed at either edge joins the range,
    /// which keeps a document range covering the whole document. An empty range is an insertion point and
    /// stays empty and in front of text typed at it, unless it is the range of an empty document. Lines
    /// are the lines as laid out.
    /// </remarks>
    internal sealed class AutomationTextRange : ITextRangeProvider
    {
        private readonly IAccessibleText _text;
        private readonly ITextDocument _document;
        private ITrackedTextRange _range;
        private bool _isDocument;

        public AutomationTextRange(IAccessibleText text, ITextPointer start, ITextPointer end)
        {
            _text = text ?? throw new ArgumentNullException(nameof(text));
            _document = text.Document;

            if (start is null)
            {
                throw new ArgumentNullException(nameof(start));
            }

            if (end is null)
            {
                throw new ArgumentNullException(nameof(end));
            }

            _range = start.CompareTo(end) <= 0 ? Track(start, end) : Track(end, start);
        }

        private AutomationTextRange(IAccessibleText text, ITextPointer start, ITextPointer end, bool isDocument)
        {
            _text = text;
            _document = text.Document;
            _isDocument = isDocument;
            _range = Track(start, end);
        }

        /// <summary>Creates a range that goes on covering the whole document, even one that is empty now.</summary>
        public static AutomationTextRange ForDocument(IAccessibleText text)
            => new(text, text.Document.DocumentStart, text.Document.DocumentEnd, isDocument: true);

        private ITextPointer Start => _range.Start;

        private ITextPointer End => _range.End;

        /// <inheritdoc />
        public ITextRangeProvider Clone() => new AutomationTextRange(_text, Start, End, _isDocument);

        /// <inheritdoc />
        public bool Compare(ITextRangeProvider other)
            => other is AutomationTextRange range && Start.Equals(range.Start) && End.Equals(range.End);

        /// <inheritdoc />
        public int CompareEndpoints(TextRangeEndpoint endpoint, ITextRangeProvider other, TextRangeEndpoint otherEndpoint)
        {
            var range = Own(other);
            return Endpoint(endpoint).CompareTo(range.Endpoint(otherEndpoint));
        }

        /// <inheritdoc />
        public void ExpandToEnclosingUnit(TextUnit unit)
        {
            ExpandAt(Start, unit);
        }

        private void ExpandAt(ITextPointer position, TextUnit unit)
        {
            var enclosing = GetEnclosing(Probe(position), unit);
            var end = enclosing.End;

            // The document leaves the break out of a line, but endpoints step over it: without it here,
            // extending the range by one line would only add the break.
            if (unit is TextUnit.Line or TextUnit.Paragraph)
            {
                end = Max(end, MoveByUnit(Probe(enclosing.Start), unit, 1));
            }

            SetRange(enclosing.Start, end);
        }

        /// <inheritdoc />
        public string GetText(int maxLength)
        {
            // Bound the read by characters so a capped read of a large range does not materialize the
            // whole document. A character is at least one code unit and block separators only add
            // text, so the bounded read still yields at least maxLength characters when there are any.
            var end = End;
            if (maxLength >= 0)
            {
                var capped = MoveByUnit(Start, TextUnit.Character, maxLength);
                if (capped.CompareTo(end) < 0)
                {
                    end = capped;
                }
            }

            var text = _document.GetText(_document.GetRange(Start, end));
            return maxLength >= 0 && text.Length > maxLength ? text.Substring(0, maxLength) : text;
        }

        /// <inheritdoc />
        public int Move(TextUnit unit, int count)
        {
            if (count == 0)
            {
                return 0;
            }

            if (Start.Equals(End))
            {
                var (steps, position) = StepByUnit(Start, unit, count);
                SetRange(position, position);
                return steps;
            }

            // Normalize to the enclosing unit, then move whole units.
            ExpandToEnclosingUnit(unit);

            if (unit == TextUnit.Word)
            {
                return MoveByWords(count);
            }

            var (moved, target) = StepByUnit(Start, unit, count);

            // The last step forward can reach the document end, where no further unit starts.
            if (moved > 0 && GetEnclosing(Probe(target), unit).Start.CompareTo(target) < 0)
            {
                moved--;
            }

            ExpandAt(target, unit);

            return moved;
        }

        // Words are walked one at a time to leave out whitespace that belongs to no word, such as line breaks.
        private int MoveByWords(int count)
        {
            var forward = count > 0;
            var target = Math.Abs((long)count);
            var moved = 0;

            while (moved < target && (forward ? MoveToNextWord() : MoveToPreviousWord()))
            {
                moved++;
            }

            return forward ? moved : -moved;
        }

        private bool MoveToNextWord()
        {
            var probe = End;
            while (true)
            {
                var enclosing = GetEnclosing(Probe(probe), TextUnit.Word);
                if (enclosing.End.CompareTo(probe) <= 0)
                {
                    return false; // document end
                }

                if (enclosing.Start.CompareTo(End) >= 0 && !IsWordGap(enclosing))
                {
                    SetRange(enclosing.Start, enclosing.End);
                    return true;
                }

                probe = enclosing.End;
            }
        }

        private bool MoveToPreviousWord()
        {
            var probe = Start;
            while (true)
            {
                // Backward gravity asks for the word in front of the position.
                var enclosing = GetEnclosing(
                    _document.WithGravity(probe, LogicalDirection.Backward), TextUnit.Word);
                if (enclosing.Start.CompareTo(probe) >= 0)
                {
                    return false; // document start
                }

                if (!IsWordGap(enclosing))
                {
                    SetRange(enclosing.Start, enclosing.End);
                    return true;
                }

                probe = enclosing.Start;
            }
        }

        private bool IsWordGap(ITextRange range) => string.IsNullOrWhiteSpace(_document.GetText(range));

        /// <inheritdoc />
        public int MoveEndpointByUnit(TextRangeEndpoint endpoint, TextUnit unit, int count)
        {
            var (moved, position) = StepByUnit(Endpoint(endpoint), unit, count);

            SetEndpoint(endpoint, position);

            return moved;
        }

        /// <inheritdoc />
        public void MoveEndpointByRange(TextRangeEndpoint endpoint, ITextRangeProvider other, TextRangeEndpoint otherEndpoint)
        {
            var range = Own(other);
            SetEndpoint(endpoint, range.Endpoint(otherEndpoint));
        }

        /// <inheritdoc />
        public void Select() => _text.SetSelection(new TextSelectionRange(Start, End));

        /// <inheritdoc />
        public void ScrollIntoView(bool alignToTop) => _text.ScrollIntoView(_document.GetRange(Start, End));

        /// <inheritdoc />
        public Rect[] GetBoundingRectangles()
        {
            var rects = _text.GetBoundingRectangles(_document.GetRange(Start, End));

            if (_text is not IAccessibleTextViewport text)
            {
                return rects;
            }

            if (text.GetViewport() is not { } viewport)
            {
                return Array.Empty<Rect>();
            }

            var visible = new List<Rect>(rects.Length);
            foreach (var rect in rects)
            {
                var clipped = rect.Intersect(viewport);
                if (clipped.Width > 0 && clipped.Height > 0)
                {
                    visible.Add(clipped);
                }
            }

            return visible.ToArray();
        }

        /// <inheritdoc />
        public object? GetAttributeValue(TextAttribute attribute, out bool isMixed)
        {
            isMixed = false;
            var end = End;
            var position = Probe(Start);
            var (attributes, run) = _text.GetTextAttributes(position);
            var isExposed = attributes.TryGetValue(attribute, out var value);

            // A run ends where any attribute changes, so this one can still be the same in the next run.
            while (run.End.CompareTo(end) < 0)
            {
                // A run can leave out the break that follows it, which takes a step of its own.
                var next = Probe(run.End.CompareTo(position) > 0
                    ? run.End
                    : MoveByUnit(position, TextUnit.Character, 1));

                if (next.CompareTo(position) <= 0 || next.CompareTo(end) >= 0)
                {
                    break;
                }

                position = next;
                (attributes, run) = _text.GetTextAttributes(position);

                if (attributes.TryGetValue(attribute, out var other) != isExposed || !Equals(value, other))
                {
                    isMixed = true;
                    return null;
                }
            }

            return value;
        }

        /// <inheritdoc />
        public ITextRangeProvider? FindText(string text, bool backward, bool ignoreCase)
        {
            if (string.IsNullOrEmpty(text))
            {
                return null;
            }

            var comparison = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            var start = Start;
            var end = End;
            ITextRange? match = null;

            // The plain text inside one scope lines up with that scope's offsets, so a match is mapped
            // back scope by scope. A match spanning two blocks is not found.
            var position = start;
            while (true)
            {
                var scope = _document.GetLinearScope(position);
                var from = Max(start, scope.Range.Start);
                var to = Min(end, scope.Range.End);

                if (from.CompareTo(to) < 0)
                {
                    var haystack = _document.GetText(_document.GetRange(from, to));
                    var index = backward ? haystack.LastIndexOf(text, comparison) : haystack.IndexOf(text, comparison);

                    if (index >= 0)
                    {
                        match = scope.GetRange(scope.GetOffset(from) + index, text.Length);

                        if (!backward)
                        {
                            break;
                        }
                    }
                }

                if (scope.Range.End.CompareTo(end) >= 0)
                {
                    break;
                }

                var next = MoveByUnit(scope.Range.End, TextUnit.Character, 1);
                if (next.CompareTo(scope.Range.End) <= 0)
                {
                    break;
                }

                position = next;
            }

            return match is null ? null : new AutomationTextRange(_text, match.Start, match.End);
        }

        /// <inheritdoc />
        public IReadOnlyList<AutomationPeer> GetChildren()
            => _text is ITextEmbeddedObjects embedded
                ? embedded.GetEmbeddedObjects(_document.GetRange(Start, End))
                : Array.Empty<AutomationPeer>();

        /// <inheritdoc />
        public AutomationPeer? GetEnclosingElement()
            => _text is ITextEmbeddedObjects embedded
                ? embedded.GetEnclosingElement(_document.GetRange(Start, End))
                : null;

        private ITextRange GetEnclosing(ITextPointer position, TextUnit unit)
            => unit == TextUnit.Line ? _text.GetLine(position) : _document.GetRangeEnclosing(position, unit);

        private ITextPointer MoveByUnit(ITextPointer origin, TextUnit unit, int count)
            => unit == TextUnit.Line ? _text.MoveByLine(origin, count) : _document.GetPosition(origin, unit, count);

        private ITextPointer Endpoint(TextRangeEndpoint endpoint) => endpoint == TextRangeEndpoint.Start ? Start : End;

        // UIA ranges carry no gravity, so enclosing queries use forward probes: a boundary tie always
        // resolves to the following unit, whichever endpoint the probe came from.
        private ITextPointer Probe(ITextPointer position) => _document.WithGravity(position, LogicalDirection.Forward);

        private ITrackedTextRange Track(ITextPointer start, ITextPointer end)
        {
            var isInsertionPoint = !_isDocument && start.Equals(end);

            return _document.TrackRange(_document.GetRange(
                _document.WithGravity(start, LogicalDirection.Backward),
                _document.WithGravity(end, isInsertionPoint ? LogicalDirection.Backward : LogicalDirection.Forward)));
        }

        private void SetRange(ITextPointer start, ITextPointer end)
        {
            var previous = _range;
            _isDocument = false;
            _range = Track(start, end);
            previous.Dispose();
        }

        // Moves an endpoint; if it passes the other endpoint the range collapses (UIA semantics).
        private void SetEndpoint(TextRangeEndpoint endpoint, ITextPointer position)
        {
            var start = Start;
            var end = End;

            if (endpoint == TextRangeEndpoint.Start)
            {
                start = position;
                if (start.CompareTo(end) > 0)
                {
                    end = start;
                }
            }
            else
            {
                end = position;
                if (end.CompareTo(start) < 0)
                {
                    start = end;
                }
            }

            SetRange(start, end);
        }

        private (int Moved, ITextPointer Position) StepByUnit(ITextPointer origin, TextUnit unit, int count)
        {
            var target = MoveByUnit(origin, unit, count);
            if (target.Equals(origin))
            {
                return (0, origin);
            }

            var direction = Math.Sign(count);
            var steps = Math.Abs((long)count);

            // The move falls short only at the edge of the document. The units it did cross are the smallest
            // count that gets there, which a binary search finds without stepping through every unit.
            if (steps > 1 && MoveByUnit(target, unit, direction).Equals(target))
            {
                var low = 1L;
                while (low < steps)
                {
                    var middle = low + (steps - low) / 2;

                    if (MoveByUnit(origin, unit, (int)(direction * middle)).Equals(target))
                    {
                        steps = middle;
                    }
                    else
                    {
                        low = middle + 1;
                    }
                }
            }

            // int.MinValue steps are possible backward only, so the signed result always fits.
            return ((int)(direction * steps), target);
        }

        private AutomationTextRange Own(ITextRangeProvider other)
            => other is AutomationTextRange range && ReferenceEquals(range._text, _text)
                ? range
                : throw new ArgumentException("The range was not produced by this provider.", nameof(other));

        private static ITextPointer Max(ITextPointer a, ITextPointer b) => a.CompareTo(b) >= 0 ? a : b;

        private static ITextPointer Min(ITextPointer a, ITextPointer b) => a.CompareTo(b) <= 0 ? a : b;
    }
}
