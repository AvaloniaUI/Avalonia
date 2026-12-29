using System;
using System.Collections.Generic;
using Avalonia.Input.TextInput;

namespace Avalonia.Media.TextFormatting.Unicode
{
    /// <summary>
    /// Pure text segmentation over a <see cref="ReadOnlySpan{T}"/> of characters, with offsets in code units.
    /// </summary>
    /// <remarks>
    /// Besides the backspace rules, this holds the segmentation behind <see cref="ITextDocument"/>:
    /// grapheme-cluster (UAX-29) character stepping, UAX-29 word boundaries, heuristic sentence and
    /// logical-line bounds, move-by-unit, and contiguous-change diffing, so every document over a text
    /// store shares one implementation.
    /// </remarks>
    internal static class TextSegmentation
    {
        private const uint CarriageReturn = 0x000D;
        private const uint LineFeed = 0x000A;
        private const uint ZeroWidthJoiner = 0x200D;

        /// <summary>
        /// Gets the offset that backspace at <paramref name="offset"/> deletes back to.
        /// </summary>
        /// <remarks>
        /// Backspace deletes less than a grapheme cluster, so a cluster such as a consonant with vowel signs
        /// or an emoji with a skin tone modifier can be corrected one piece at a time. It deletes the
        /// codepoint before the offset, widened by the first matching rule:
        /// <list type="bullet">
        /// <item>BS1: CR LF is deleted as one unit, and no other rule extends a line break.</item>
        /// <item>BS2: A variation selector is deleted with the codepoint it modifies. A selector after a
        /// line break, a control, or a mark has nothing to modify and is deleted alone.</item>
        /// <item>BS3: A regional indicator that completes a flag is deleted with its partner.</item>
        /// <item>BS4: A tag character is deleted with the tag characters before it, which leaves the base
        /// of a tag sequence such as the black flag of a subdivision flag.</item>
        /// </list>
        /// Then:
        /// <list type="bullet">
        /// <item>BS5: A zero width joiner between two pictographs of an emoji zwj sequence is deleted with
        /// the pictograph after it. Elsewhere the joiner stays: in Indic scripts it selects a conjunct form,
        /// such as the half form in U+0915 U+094D U+200D U+0937, which must survive retyping the last
        /// consonant.</item>
        /// </list>
        /// Deleting only part of those sequences leaves text nobody typed on purpose: a text-style glyph, a
        /// lone regional indicator, or invisible tags and joiners that each take another press.
        /// </remarks>
        /// <param name="offset">The caret offset.</param>
        /// <param name="text">The text the caret is in.</param>
        /// <returns>The offset where the deletion starts.</returns>
        public static int BackspaceStart(int offset, ReadOnlySpan<char> text)
        {
            offset = Math.Min(offset, text.Length);

            if (offset <= 0)
            {
                return 0;
            }

            var start = PreviousCodepointStart(offset, text, out var deleted);

            // BS1
            if (deleted.Value == LineFeed)
            {
                return start > 0 && text[start - 1] == CarriageReturn ? start - 1 : start;
            }

            if (deleted.Value == CarriageReturn)
            {
                return start;
            }

            // The first codepoint of the deletion, which decides whether BS5 applies.
            var first = deleted;

            // BS2
            if (IsVariationSelector(deleted))
            {
                if (start > 0)
                {
                    var baseStart = PreviousCodepointStart(start, text, out var baseCodepoint);

                    if (CanTakeVariationSelector(baseCodepoint))
                    {
                        start = baseStart;
                        first = baseCodepoint;
                    }
                }
            }
            // BS3
            else if (IsRegionalIndicator(deleted) && CountRegionalIndicatorsBefore(start, text) % 2 == 1)
            {
                start = PreviousCodepointStart(start, text, out first);
            }
            // BS4
            else if (IsTag(deleted))
            {
                while (start > 0)
                {
                    var previousStart = PreviousCodepointStart(start, text, out var previous);

                    if (!IsTag(previous))
                    {
                        break;
                    }

                    start = previousStart;
                }
            }

            // BS5
            if (IsExtendedPictographic(first) && start > 0 && text[start - 1] == ZeroWidthJoiner &&
                EndsWithEmojiZwjElement(start - 1, text))
            {
                start--;
            }

            return start;
        }

        /// <summary>
        /// Gets whether the text before <paramref name="offset"/> is a pictograph followed by any number of
        /// extending codepoints such as variation selectors, skin tone modifiers, or tags.
        /// </summary>
        private static bool EndsWithEmojiZwjElement(int offset, ReadOnlySpan<char> text)
        {
            while (offset > 0)
            {
                offset = PreviousCodepointStart(offset, text, out var codepoint);

                if (codepoint.GraphemeBreakClass != GraphemeBreakClass.Extend)
                {
                    return IsExtendedPictographic(codepoint);
                }
            }

            return false;
        }

        private static bool CanTakeVariationSelector(Codepoint codepoint)
            => codepoint.GraphemeBreakClass is not (GraphemeBreakClass.Control or GraphemeBreakClass.CR or
                GraphemeBreakClass.LF or GraphemeBreakClass.Extend or GraphemeBreakClass.ZWJ);

        private static bool IsExtendedPictographic(Codepoint codepoint)
            => codepoint.GraphemeBreakClass == GraphemeBreakClass.ExtendedPictographic;

        /// <summary>
        /// Gets the start of the codepoint that ends at <paramref name="offset"/>.
        /// </summary>
        private static int PreviousCodepointStart(int offset, ReadOnlySpan<char> text, out Codepoint codepoint)
        {
            // Reading at a low surrogate decodes the pair it closes; any other unit starts its own codepoint.
            codepoint = Codepoint.ReadAt(text, offset - 1, out var count);

            return char.IsLowSurrogate(text[offset - 1]) ? offset - count : offset - 1;
        }

        private static int CountRegionalIndicatorsBefore(int offset, ReadOnlySpan<char> text)
        {
            var count = 0;

            while (offset > 0)
            {
                offset = PreviousCodepointStart(offset, text, out var codepoint);

                if (!IsRegionalIndicator(codepoint))
                {
                    break;
                }

                count++;
            }

            return count;
        }

        // The Tags block: tag spec characters and the cancel tag.
        private static bool IsTag(Codepoint codepoint)
            => codepoint.Value is >= 0xE0020 and <= 0xE007F;

        private static bool IsRegionalIndicator(Codepoint codepoint)
            => codepoint.GraphemeBreakClass == GraphemeBreakClass.RegionalIndicator;

        // The Unicode Variation_Selector property: Mongolian free variation selectors, the standardized
        // and emoji presentation selectors, and the ideographic variation selectors.
        private static bool IsVariationSelector(Codepoint codepoint)
            => codepoint.Value is >= 0x180B and <= 0x180D or 0x180F or >= 0xFE00 and <= 0xFE0F
                or >= 0xE0100 and <= 0xE01EF;

        public static int NextGrapheme(int offset, ReadOnlySpan<char> text)
        {
            if (offset >= text.Length)
            {
                return text.Length;
            }

            var enumerator = new GraphemeEnumerator(text.Slice(offset));
            return enumerator.MoveNext(out var grapheme) ? offset + grapheme.Length : text.Length;
        }

        public static int PreviousGrapheme(int offset, ReadOnlySpan<char> text)
        {
            if (offset <= 0)
            {
                return 0;
            }

            var enumerator = new GraphemeEnumerator(text.Slice(0, offset));
            var start = 0;
            while (enumerator.MoveNext(out var grapheme))
            {
                start = grapheme.Offset;
            }

            return start;
        }

        public static int SnapToValid(int offset, ReadOnlySpan<char> text, bool forward)
        {
            if (SplitsSurrogatePair(text, offset))
            {
                return forward ? offset + 1 : offset - 1;
            }

            return offset;
        }

        /// <summary>
        /// The bounds of the <paramref name="unit"/> containing <paramref name="offset"/>, with the
        /// boundary tie broken by <paramref name="gravity"/>: a backward-gravity position exactly at a
        /// unit start resolves to the preceding unit. Handles Character, Word, Sentence, Line and
        /// Paragraph (Line and Paragraph both map to the logical line here).
        /// </summary>
        public static (int Start, int End) UnitBounds(int offset, TextUnit unit, LogicalDirection gravity, ReadOnlySpan<char> text)
        {
            var bounds = UnitBoundsCore(offset, unit, text);

            if (gravity == LogicalDirection.Backward && offset > 0 && bounds.Start == offset)
            {
                bounds = unit == TextUnit.Character
                    ? (PreviousGrapheme(offset, text), offset)
                    : UnitBoundsCore(offset - 1, unit, text);
            }

            return bounds;
        }

        private static (int Start, int End) UnitBoundsCore(int offset, TextUnit unit, ReadOnlySpan<char> text)
            => unit switch
            {
                TextUnit.Character => CharacterBounds(offset, text),
                TextUnit.Word => WordBounds(offset, text),
                TextUnit.Sentence => SentenceBounds(offset, text),
                _ => LineBounds(offset, text),
            };

        // The grapheme cluster containing the offset; at the document end, the last one.
        public static (int Start, int End) CharacterBounds(int offset, ReadOnlySpan<char> text)
        {
            if (text.Length == 0)
            {
                return (0, 0);
            }

            offset = Math.Clamp(offset, 0, text.Length - 1);

            // A cluster always ends after a line feed, so the walk can start behind the previous one.
            var start = text.Slice(0, offset).LastIndexOf('\n') + 1;

            while (true)
            {
                var end = NextGrapheme(start, text);

                if (end > offset)
                {
                    return (start, end);
                }

                start = end;
            }
        }

        // UAX-29 word segmentation, enumerated from the closest position before the offset that is a unit
        // boundary whatever precedes it.
        // A word unit is the word together with its trailing spaces and tabs, the extent
        // both UIA ("word plus trailing whitespace") and AT-SPI define for the word unit, so
        // expanding inside a gap resolves to the preceding word and stepping stops once
        // per word. Line and paragraph separators never attach, and whitespace with no
        // word before it on its line (leading or isolated runs) stays a unit of its own.
        public static (int Start, int End) WordBounds(int offset, ReadOnlySpan<char> text)
        {
            if (text.Length == 0)
            {
                return (0, 0);
            }

            var clamped = Math.Clamp(offset, 0, text.Length);
            var origin = clamped;
            while (origin > 0 && !IsCertainWordBoundary(origin, text))
            {
                origin--;
            }

            var units = new WordUnitEnumerator(text.Slice(origin));
            while (units.MoveNext(out var start, out var end))
            {
                if (clamped < origin + end)
                {
                    return (origin + start, origin + end);
                }
            }

            return (text.Length, text.Length);
        }

        // Whether a word unit starts here no matter what the text further back is. That holds after a line
        // feed, and after a space or a character without a word break class (such as an ideograph) unless
        // the next one attaches to it: no UAX-29 rule joins across such a pair or looks back past it.
        private static bool IsCertainWordBoundary(int offset, ReadOnlySpan<char> text)
        {
            var previous = text[offset - 1];

            if (previous == '\n')
            {
                return true;
            }

            if (offset == text.Length || text[offset] is ' ' or '\t' || char.IsSurrogate(previous))
            {
                return false;
            }

            return new Codepoint(previous).WordBreakClass is WordBreakClass.WSegSpace or WordBreakClass.Other &&
                Codepoint.ReadAt(text, offset, out _).WordBreakClass is not (WordBreakClass.WSegSpace
                    or WordBreakClass.Extend or WordBreakClass.Format or WordBreakClass.ZWJ);
        }

        public static int WordBoundary(int offset, bool forward, ReadOnlySpan<char> text)
        {
            if (forward)
            {
                return offset < text.Length ? WordBounds(offset, text).End : text.Length;
            }

            return offset > 0 ? WordBounds(offset - 1, text).Start : 0;
        }

        // Enumerates word units over the UAX-29 segments: a word segment absorbs the
        // space/tab segments that follow it, separators and word-less whitespace runs
        // come through as their own units, and the units tile the text.
        private ref struct WordUnitEnumerator
        {
            private WordBreakEnumerator _segments;
            private readonly ReadOnlySpan<char> _text;
            private bool _hasPending;
            private int _pendingStart;
            private int _pendingEnd;
            private bool _pendingIsWord;

            public WordUnitEnumerator(ReadOnlySpan<char> text)
            {
                _segments = new WordBreakEnumerator(text);
                _text = text;
            }

            public bool MoveNext(out int start, out int end)
            {
                while (_segments.MoveNext(out var segment))
                {
                    var segmentStart = segment.Offset;
                    var segmentEnd = segment.Offset + segment.Length;
                    var isSpaceRun = IsSpaceTabRun(_text.Slice(segmentStart, segmentEnd - segmentStart));

                    if (_hasPending && _pendingIsWord && isSpaceRun)
                    {
                        _pendingEnd = segmentEnd;
                        continue;
                    }

                    var isWord = !isSpaceRun && !IsLineSeparator(_text[segmentStart]);

                    if (_hasPending)
                    {
                        start = _pendingStart;
                        end = _pendingEnd;
                        _pendingStart = segmentStart;
                        _pendingEnd = segmentEnd;
                        _pendingIsWord = isWord;
                        return true;
                    }

                    _hasPending = true;
                    _pendingStart = segmentStart;
                    _pendingEnd = segmentEnd;
                    _pendingIsWord = isWord;
                }

                if (_hasPending)
                {
                    _hasPending = false;
                    start = _pendingStart;
                    end = _pendingEnd;
                    return true;
                }

                start = _text.Length;
                end = _text.Length;
                return false;
            }
        }

        private static bool IsSpaceTabRun(ReadOnlySpan<char> segment)
        {
            if (segment.IsEmpty)
            {
                return false;
            }

            foreach (var c in segment)
            {
                if (c != ' ' && c != '\t')
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsLineSeparator(char c)
            => c == '\r' || c == '\n' || c == (char)0x000B || c == (char)0x000C
                || c == (char)0x0085 || c == (char)0x2028 || c == (char)0x2029;

        // Logical line: bounded by UAX-14 mandatory breaks via LineBreakEnumerator (so CRLF is one
        // break), with the terminator trimmed from the content but trailing spaces kept. This is not
        // the visual wrapped line, which needs layout. The position after a trailing break is an empty
        // line of its own. O(offset), matching the UAX-29 word path.
        public static (int Start, int End) LineBounds(int offset, ReadOnlySpan<char> text)
        {
            var length = text.Length;
            if (length == 0)
            {
                return (0, 0);
            }

            if (offset >= length && IsMandatoryBreak(text[length - 1]))
            {
                return (length, length);
            }

            offset = Math.Clamp(offset, 0, length - 1);

            var start = 0;
            var enumerator = new LineBreakEnumerator(text);

            while (enumerator.MoveNext(out var lineBreak))
            {
                if (!lineBreak.Required)
                {
                    continue;
                }

                // PositionWrap is the start of the next line, past the break sequence.
                if (lineBreak.PositionWrap <= offset)
                {
                    start = lineBreak.PositionWrap;
                    continue;
                }

                // First hard break after the offset: end the content before the terminator
                // characters, but keep any trailing spaces that precede them.
                var end = lineBreak.PositionWrap;
                while (end > start && IsMandatoryBreak(text[end - 1]))
                {
                    end--;
                }

                return (start, end);
            }

            return (start, length);
        }

        // The start of the next logical line, or of the previous one. Unlike the content bounds, the
        // starts skip the terminators, so stepping stops once per line.
        public static int LineBoundary(int offset, bool forward, ReadOnlySpan<char> text)
        {
            var previous = 0;
            var enumerator = new LineBreakEnumerator(text);

            while (enumerator.MoveNext(out var lineBreak))
            {
                if (!lineBreak.Required)
                {
                    continue;
                }

                if (forward ? lineBreak.PositionWrap > offset : lineBreak.PositionWrap >= offset)
                {
                    return forward ? lineBreak.PositionWrap : previous;
                }

                previous = lineBreak.PositionWrap;
            }

            return forward ? text.Length : previous;
        }

        // Heuristic sentence bounds; there is no UAX-29 sentence segmenter in the tree.
        public static (int Start, int End) SentenceBounds(int offset, ReadOnlySpan<char> text)
        {
            var length = text.Length;
            if (length == 0)
            {
                return (0, 0);
            }

            var position = Math.Clamp(offset, 0, length - 1);

            var start = position;
            while (start > 0 && !IsSentenceEnd(start - 1, text))
            {
                start--;
            }

            var end = position;
            while (end < length && !IsSentenceEnd(end, text))
            {
                end++;
            }

            if (end < length)
            {
                end++;
            }

            return (start, end);
        }

        public static int MoveByUnit(int offset, TextUnit unit, bool forward, ReadOnlySpan<char> text)
        {
            switch (unit)
            {
                case TextUnit.Document:
                case TextUnit.Page:
                case TextUnit.Format:
                    return forward ? text.Length : 0;

                case TextUnit.Character:
                    return forward ? NextGrapheme(offset, text) : PreviousGrapheme(offset, text);

                case TextUnit.Word:
                    return WordBoundary(offset, forward, text);

                case TextUnit.Sentence:
                    if (forward)
                    {
                        return offset < text.Length ? SentenceBounds(offset, text).End : text.Length;
                    }

                    return offset > 0 ? SentenceBounds(offset - 1, text).Start : 0;

                default:
                    return LineBoundary(offset, forward, text);
            }
        }

        /// <summary>
        /// Moves by <paramref name="count"/> units, with the result of that many <see cref="MoveByUnit"/>
        /// calls. The text is segmented once per call, not once per unit.
        /// </summary>
        public static int MoveByUnits(int offset, TextUnit unit, int count, ReadOnlySpan<char> text)
        {
            var forward = count > 0;
            var steps = Math.Abs((long)count);

            if (steps > 1)
            {
                switch (unit)
                {
                    case TextUnit.Character when !forward:
                        return MoveBackwardByGraphemes(offset, steps, text);

                    case TextUnit.Word:
                    case TextUnit.Line:
                    case TextUnit.Paragraph:
                        return MoveByBoundaries(offset, steps, forward, GetUnitEnds(unit, text), text.Length);
                }
            }

            for (; steps > 0; steps--)
            {
                var next = MoveByUnit(offset, unit, forward, text);

                if (next == offset)
                {
                    break;
                }

                offset = next;
            }

            return offset;
        }

        // Graphemes can only be enumerated forward. A line feed always ends one, so each line is enumerated
        // on its own, going back from the offset.
        private static int MoveBackwardByGraphemes(int offset, long steps, ReadOnlySpan<char> text)
        {
            while (steps > 0 && offset > 0)
            {
                var lineStart = text.Slice(0, offset - 1).LastIndexOf('\n') + 1;
                var line = text.Slice(lineStart, offset - lineStart);

                var length = 0L;
                var counter = new GraphemeEnumerator(line);
                while (counter.MoveNext(out _))
                {
                    length++;
                }

                if (length <= steps)
                {
                    steps -= length;
                    offset = lineStart;
                    continue;
                }

                var enumerator = new GraphemeEnumerator(line);
                for (var remaining = length - steps; remaining > 0; remaining--)
                {
                    enumerator.MoveNext(out var grapheme);
                    lineStart += grapheme.Length;
                }

                return lineStart;
            }

            return offset;
        }

        private static List<int> GetUnitEnds(TextUnit unit, ReadOnlySpan<char> text)
        {
            var ends = new List<int>();

            if (unit == TextUnit.Word)
            {
                var words = new WordUnitEnumerator(text);
                while (words.MoveNext(out _, out var end))
                {
                    ends.Add(end);
                }

                return ends;
            }

            var lineBreaks = new LineBreakEnumerator(text);
            while (lineBreaks.MoveNext(out var lineBreak))
            {
                if (lineBreak.Required)
                {
                    ends.Add(lineBreak.PositionWrap);
                }
            }

            return ends;
        }

        private static int MoveByBoundaries(int offset, long steps, bool forward, List<int> boundaries, int textLength)
        {
            var index = boundaries.BinarySearch(offset);

            if (forward)
            {
                var target = (index < 0 ? ~index : index + 1) + steps - 1;
                return target < boundaries.Count ? boundaries[(int)target] : textLength;
            }
            else
            {
                var target = (index < 0 ? ~index : index) - steps;
                return target >= 0 ? boundaries[(int)target] : 0;
            }
        }

        /// <summary>
        /// The single contiguous change between two texts, as the common prefix and suffix leave it.
        /// </summary>
        /// <remarks>
        /// Inserting or removing text that repeats its surroundings can be described at several offsets:
        /// "ab ab" becomes "ab ab ab" by an insertion at 0, 3 or 5. <paramref name="editStart"/> picks the
        /// one where the edit was made; without it, or when it does not describe the change, the last one
        /// is returned.
        /// </remarks>
        public static (int Offset, int OldLength, int NewLength) ComputeChange(
            ReadOnlySpan<char> oldText,
            ReadOnlySpan<char> newText,
            int? editStart = null)
        {
            var min = Math.Min(oldText.Length, newText.Length);

            var prefix = 0;
            while (prefix < min && oldText[prefix] == newText[prefix])
            {
                prefix++;
            }

            var suffix = CommonSuffix(oldText, newText, min - prefix);

            if (editStart is { } start && start >= 0 && start < prefix)
            {
                var suffixAtEdit = CommonSuffix(oldText, newText, min - start);

                if (start + suffixAtEdit == prefix + suffix)
                {
                    prefix = start;
                    suffix = suffixAtEdit;
                }
            }

            // Many emoji share a surrogate, and a change must not start or end inside a pair.
            if (SplitsSurrogatePair(oldText, prefix) || SplitsSurrogatePair(newText, prefix))
            {
                prefix--;
            }

            if (SplitsSurrogatePair(oldText, oldText.Length - suffix) ||
                SplitsSurrogatePair(newText, newText.Length - suffix))
            {
                suffix--;
            }

            return (prefix, oldText.Length - prefix - suffix, newText.Length - prefix - suffix);
        }

        private static int CommonSuffix(ReadOnlySpan<char> a, ReadOnlySpan<char> b, int max)
        {
            var length = 0;
            while (length < max && a[a.Length - 1 - length] == b[b.Length - 1 - length])
            {
                length++;
            }

            return length;
        }

        private static bool SplitsSurrogatePair(ReadOnlySpan<char> text, int offset)
            => offset > 0 && offset < text.Length &&
                char.IsLowSurrogate(text[offset]) && char.IsHighSurrogate(text[offset - 1]);

        // CR LF ends a sentence once, after the line feed.
        private static bool IsSentenceEnd(int index, ReadOnlySpan<char> text)
            => IsSentenceBoundary(text[index]) &&
                !(text[index] == '\r' && index + 1 < text.Length && text[index + 1] == '\n');

        private static bool IsSentenceBoundary(char c) => c is '.' or '!' or '?' or '\n' or '\r';

        // A UAX-14 mandatory (hard) line break character: LF, CR, NEL, and the BK class - which covers
        // VT, FF, U+2028 LINE SEPARATOR and U+2029 PARAGRAPH SEPARATOR. Used only to trim the terminator
        // from a line's content; LineBreakEnumerator decides where lines break. All are BMP, so one
        // UTF-16 unit suffices.
        private static bool IsMandatoryBreak(char c) => new Codepoint(c).LineBreakClass switch
        {
            LineBreakClass.MandatoryBreak => true,
            LineBreakClass.LineFeed => true,
            LineBreakClass.CarriageReturn => true,
            LineBreakClass.NextLine => true,
            _ => false,
        };
    }
}
