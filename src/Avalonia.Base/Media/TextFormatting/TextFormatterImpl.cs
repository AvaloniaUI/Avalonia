// ReSharper disable ForCanBeConvertedToForeach
using System;
using System.Buffers;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Avalonia.Media.TextFormatting.Unicode;
using Avalonia.Utilities;
using static Avalonia.Media.TextFormatting.FormattingObjectPool;

namespace Avalonia.Media.TextFormatting
{
    internal sealed class TextFormatterImpl : TextFormatter
    {
        private static readonly char[] s_empty = { ' ' };

        /// <summary>
        /// Stands in for each character of a run without text. It is neutral, so the run takes the
        /// direction of its surroundings instead of affecting them.
        /// </summary>
        private const char ObjectReplacementCharacter = '\uFFFC';

        private static readonly string s_defaultText =
            new string(ObjectReplacementCharacter, TextRun.DefaultTextSourceLength);

        [ThreadStatic] private static BidiData? t_bidiData;
        [ThreadStatic] private static BidiAlgorithm? t_bidiAlgorithm;

        /// <inheritdoc/>
        public override TextLine? FormatLine(ITextSource textSource, int firstTextSourceIndex, double paragraphWidth,
            TextParagraphProperties paragraphProperties, TextLineBreak? previousLineBreak = null)
        {
            return FormatLine(textSource, firstTextSourceIndex, paragraphWidth,
                paragraphProperties, previousLineBreak, null);
        }

        /// <inheritdoc/>
        public override TextLine? FormatLine(ITextSource textSource, int firstTextSourceIndex, double paragraphWidth,
            TextParagraphProperties paragraphProperties, TextLineBreak? previousLineBreak,
            TextRunCache? textRunCache)
        {
            TextLineBreak? nextLineBreak = null;
            var objectPool = FormattingObjectPool.Instance;
            var fontManager = FontManager.Current;
            var lineIndent = GetLineIndent(paragraphProperties, previousLineBreak);

            // we've wrapped the previous line and need to continue wrapping: ignore the textSource and do that instead
            if (previousLineBreak is WrappingTextLineBreak wrappingTextLineBreak
                && wrappingTextLineBreak.AcquireRemainingRuns() is { } remainingRuns
                && paragraphProperties.TextWrapping != TextWrapping.NoWrap)
            {
                return PerformTextWrapping(remainingRuns, true, firstTextSourceIndex, paragraphWidth, lineIndent,
                    paragraphProperties, previousLineBreak.FlowDirection, previousLineBreak, objectPool);
            }

            // Try to use cached shaped runs to avoid redundant shaping/bidi processing.
            if (textRunCache != null
                && textRunCache.TryGetShapedRuns(firstTextSourceIndex, out var cached))
            {
                return FormatLineFromCache(cached, firstTextSourceIndex, paragraphWidth, lineIndent,
                    paragraphProperties, objectPool);
            }

            RentedList<TextRun>? fetchedRuns = null;
            RentedList<TextRun>? shapedTextRuns = null;
            try
            {
                fetchedRuns = FetchTextRuns(textSource, firstTextSourceIndex, objectPool, out var textEndOfLine,
                    out var textSourceLength);

                if (fetchedRuns.Count == 0)
                {
                    return null;
                }

                shapedTextRuns = ShapeTextRuns(fetchedRuns, paragraphProperties, objectPool, fontManager,
                    out var resolvedFlowDirection);

                if (nextLineBreak == null && textEndOfLine != null)
                {
                    nextLineBreak = new TextLineBreak(textEndOfLine, resolvedFlowDirection);
                }

                // Store shaped runs in cache for reuse. The cache takes its own references;
                // the formatter keeps the fresh-from-shape references for the current line.
                if (textRunCache != null)
                {
                    textRunCache.Add(firstTextSourceIndex,
                        new CachedShapingResult(shapedTextRuns.ToArray(), resolvedFlowDirection,
                            textEndOfLine, textSourceLength));
                }

                switch (paragraphProperties.TextWrapping)
                {
                    case TextWrapping.NoWrap:
                        {
                            var lineRuns = shapedTextRuns.ToArray();

                            var textLine = new TextLineImpl(lineRuns, firstTextSourceIndex,
                                textSourceLength,
                                paragraphWidth, paragraphProperties, resolvedFlowDirection, nextLineBreak,
                                lineIndent: lineIndent);

                            textLine.FinalizeLine();

                            return textLine;
                        }
                    case TextWrapping.WrapWithOverflow:
                    case TextWrapping.Wrap:
                        {
                            return PerformTextWrapping(shapedTextRuns, false, firstTextSourceIndex, paragraphWidth,
                                lineIndent, paragraphProperties, resolvedFlowDirection, nextLineBreak, objectPool);
                        }
                    default:
                        throw new ArgumentOutOfRangeException(nameof(paragraphProperties.TextWrapping));
                }
            }
            finally
            {
                objectPool.TextRunLists.Return(ref shapedTextRuns);
                objectPool.TextRunLists.Return(ref fetchedRuns);
            }
        }

        /// <summary>
        /// Formats a line from cached shaped runs, skipping shaping and bidi processing.
        /// </summary>
        private static TextLine FormatLineFromCache(CachedShapingResult cached, int firstTextSourceIndex,
            double paragraphWidth, double lineIndent, TextParagraphProperties paragraphProperties,
            FormattingObjectPool objectPool)
        {
            var resolvedFlowDirection = cached.ResolvedFlowDirection;

            TextLineBreak? nextLineBreak = null;

            if (cached.TextEndOfLine != null)
            {
                nextLineBreak = new TextLineBreak(cached.TextEndOfLine, resolvedFlowDirection);
            }

            switch (paragraphProperties.TextWrapping)
            {
                case TextWrapping.NoWrap:
                    {
                        var lineRuns = AddRefShapedRuns(cached.ShapedRuns);

                        var textLine = new TextLineImpl(lineRuns, firstTextSourceIndex,
                            cached.TextSourceLength,
                            paragraphWidth, paragraphProperties, resolvedFlowDirection, nextLineBreak,
                            lineIndent: lineIndent);

                        textLine.FinalizeLine();

                        return textLine;
                    }
                case TextWrapping.WrapWithOverflow:
                case TextWrapping.Wrap:
                    {
                        var runs = new List<TextRun>(cached.ShapedRuns.Length);

                        for (var i = 0; i < cached.ShapedRuns.Length; i++)
                        {
                            runs.Add(cached.ShapedRuns[i] is ShapedTextRun shaped
                                ? shaped.AddRef()
                                : cached.ShapedRuns[i]);
                        }

                        return PerformTextWrapping(runs, false, firstTextSourceIndex,
                            paragraphWidth, lineIndent, paragraphProperties, resolvedFlowDirection,
                            nextLineBreak, objectPool);
                    }
                default:
                    throw new ArgumentOutOfRangeException(nameof(paragraphProperties.TextWrapping));
            }
        }

        /// <summary>
        /// Produces an array of text runs for a line, adding an extra reference to each
        /// <see cref="ShapedTextRun"/> so that the caller owns a disposable reference.
        /// </summary>
        private static TextRun[] AddRefShapedRuns(IReadOnlyList<TextRun> runs)
        {
            var result = new TextRun[runs.Count];

            for (var i = 0; i < runs.Count; i++)
            {
                result[i] = runs[i] is ShapedTextRun shaped ? shaped.AddRef() : runs[i];
            }

            return result;
        }

        /// <summary>
        /// Split a sequence of runs into two segments at specified length.
        /// </summary>
        /// <param name="textRuns">The text run's.</param>
        /// <param name="length">The length to split at.</param>
        /// <param name="objectPool">A pool used to get reusable formatting objects.</param>
        /// <returns>The split text runs.</returns>
        internal static SplitResult<RentedList<TextRun>> SplitTextRuns(IReadOnlyList<TextRun> textRuns, int length,
            FormattingObjectPool objectPool)
            => SplitTextRuns(textRuns, length, objectPool, out _);

        /// <summary>
        /// Split a sequence of runs into two segments at specified length. The actual
        /// length of the first segment (which may differ from <paramref name="length"/>
        /// when the split lands on a cluster boundary) is returned via
        /// <paramref name="firstLength"/>. This lets the wrap caller avoid a separate
        /// second pass to sum run lengths.
        /// </summary>
        internal static SplitResult<RentedList<TextRun>> SplitTextRuns(IReadOnlyList<TextRun> textRuns, int length,
            FormattingObjectPool objectPool, out int firstLength)
        {
            if(length == 0)
            {
                var second = objectPool.TextRunLists.Rent();

                for (var i = 0; i < textRuns.Count; i++)
                {
                    second.Add(textRuns[i]);
                }

                firstLength = 0;
                return new SplitResult<RentedList<TextRun>>(null, second);
            }

            var first = objectPool.TextRunLists.Rent();
            var currentLength = 0;

            for (var i = 0; i < textRuns.Count; i++)
            {
                var currentRun = textRuns[i];
                var currentRunLength = currentRun.Length;

                if (currentLength + currentRunLength < length)
                {
                    currentLength += currentRunLength;

                    continue;
                }

                var firstCount = currentRunLength >= 1 ? i + 1 : i;

                if (firstCount > 1)
                {
                    for (var j = 0; j < i; j++)
                    {
                        first.Add(textRuns[j]);
                    }
                }

                var secondCount = textRuns.Count - firstCount;

                if (currentLength + currentRunLength == length)
                {
                    var second = secondCount > 0 ? objectPool.TextRunLists.Rent() : null;

                    if (second != null)
                    {
                        var offset = currentRunLength >= 1 ? 1 : 0;

                        for (var j = 0; j < secondCount; j++)
                        {
                            second.Add(textRuns[i + j + offset]);
                        }
                    }

                    first.Add(currentRun);

                    firstLength = currentLength + currentRunLength;
                    return new SplitResult<RentedList<TextRun>>(first, second);
                }
                else
                {
                    secondCount++;

                    var second = objectPool.TextRunLists.Rent();
                    var addedFirstLength = 0;
                    int trailingLoopStart;

                    if (currentRun is ShapedTextRun shapedTextCharacters)
                    {
                        var split = shapedTextCharacters.Split(length - currentLength);

                        if(split.First is not null)
                        {
                            first.Add(split.First);
                            addedFirstLength = split.First.Length;
                        }

                        if (split.Second != null)
                        {
                            second.Add(split.Second);
                        }

                        // The split produced fresh ShapedTextRuns for each half, so the
                        // caller's reference to the original is no longer needed — release it.
                        shapedTextCharacters.Dispose();

                        // currentRun is consumed by the split; the trailing loop adds the
                        // runs *after* it.
                        trailingLoopStart = 1;
                    }
                    else if (currentLength == 0)
                    {
                        // Non-splittable run at the very start of the list, asked to split
                        // strictly inside it. Snapping before would leave first empty and
                        // the wrap caller would loop forever — same situation as the wrap
                        // algorithm's "include at least one cluster" overflow rule. Place
                        // currentRun in first and let the line overflow.
                        first.Add(currentRun);
                        addedFirstLength = currentRunLength;
                        trailingLoopStart = 1;
                    }
                    else
                    {
                        // Non-splittable run at the split point. Snap the boundary BEFORE
                        // it: currentRun goes into second along with the remaining runs,
                        // first ends at currentLength (shorter than requested but
                        // content-preserving). Without this branch the run would be
                        // dropped from both halves.
                        trailingLoopStart = 0;
                    }

                    for (var j = trailingLoopStart; j < secondCount; j++)
                    {
                        second.Add(textRuns[i + j]);
                    }

                    firstLength = currentLength + addedFirstLength;
                    return new SplitResult<RentedList<TextRun>>(first, second);
                }
            }

            for (var i = 0; i < textRuns.Count; i++)
            {
                first.Add(textRuns[i]);
            }

            firstLength = currentLength;
            return new SplitResult<RentedList<TextRun>>(first, null);
        }

        /// <summary>
        /// Shape specified text runs with specified paragraph embedding.
        /// </summary>
        /// <param name="textRuns">The text runs to shape.</param>
        /// <param name="paragraphProperties">The default paragraph properties.</param>
        /// <param name="resolvedFlowDirection">The resolved flow direction.</param>
        /// <param name="objectPool">A pool used to get reusable formatting objects.</param>
        /// <param name="fontManager">The font manager to use.</param>
        /// <returns>
        /// A list of shaped text characters.
        /// </returns>
        private static RentedList<TextRun> ShapeTextRuns(IReadOnlyList<TextRun> textRuns,
            TextParagraphProperties paragraphProperties, FormattingObjectPool objectPool,
            FontManager fontManager, out FlowDirection resolvedFlowDirection)
        {
            var flowDirection = paragraphProperties.FlowDirection;
            var shapedRuns = objectPool.TextRunLists.Rent();

            if (textRuns.Count == 0)
            {
                resolvedFlowDirection = flowDirection;
                return shapedRuns;
            }

            var bidiData = t_bidiData ??= new();
            bidiData.Reset();
            bidiData.ParagraphEmbeddingLevel = (sbyte)flowDirection;

            for (var i = 0; i < textRuns.Count; ++i)
            {
                var textRun = textRuns[i];

                ReadOnlySpan<char> text;
                if (!textRun.Text.IsEmpty)
                    text = textRun.Text.Span;
                else if (textRun.Length == TextRun.DefaultTextSourceLength)
                    text = s_defaultText.AsSpan();
                else
                {
                    text = new string(ObjectReplacementCharacter, textRun.Length).AsSpan();
                }

                bidiData.Append(text);
            }

            var bidiAlgorithm = t_bidiAlgorithm ??= new();
            bidiAlgorithm.Process(bidiData);

            var resolvedEmbeddingLevel = bidiAlgorithm.ResolveEmbeddingLevel(bidiData.Classes);

            resolvedFlowDirection =
                (resolvedEmbeddingLevel & 1) == 0 ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;

            var processedRuns = objectPool.TextRunLists.Rent();
            var groupedRuns = objectPool.UnshapedTextRunLists.Rent();

            try
            {
                CoalesceLevels(textRuns, bidiAlgorithm.ResolvedLevels.Span, fontManager, processedRuns);

                bidiData.Reset();
                bidiAlgorithm.Reset();


                var textShaper = TextShaper.Current;

                for (var index = 0; index < processedRuns.Count; index++)
                {
                    var currentRun = processedRuns[index];

                    switch (currentRun)
                    {
                        case UnshapedTextRun shapeableRun:
                            {
                                groupedRuns.Clear();
                                groupedRuns.Add(shapeableRun);

                                var text = shapeableRun.Text;
                                var properties = shapeableRun.Properties;
                                var script = shapeableRun.Script;

                                while (index + 1 < processedRuns.Count)
                                {
                                    if (processedRuns[index + 1] is not UnshapedTextRun nextRun)
                                    {
                                        break;
                                    }

                                    if (shapeableRun.BidiLevel == nextRun.BidiLevel
                                        && TryJoinContiguousMemories(text, nextRun.Text, out var joinedText)
                                        && CanShapeTogether(properties, nextRun.Properties)
                                        && TryJoinScripts(script, nextRun.Script, out script))
                                    {
                                        groupedRuns.Add(nextRun);
                                        index++;
                                        shapeableRun = nextRun;
                                        text = joinedText;
                                        continue;
                                    }

                                    break;
                                }

                                var shaperOptions = new TextShaperOptions(
                                    properties.CachedGlyphTypeface,
                                    properties.FontRenderingEmSize,
                                    shapeableRun.BidiLevel,
                                    properties.CultureInfo,
                                    paragraphProperties.DefaultIncrementalTab,
                                    paragraphProperties.LetterSpacing,
                                    properties.FontFeatures);

                                ShapeTogether(groupedRuns, text, shaperOptions, textShaper, shapedRuns);

                                break;
                            }
                        default:
                            {
                                shapedRuns.Add(currentRun);

                                break;
                            }
                    }
                }
            }
            finally
            {
                objectPool.TextRunLists.Return(ref processedRuns);
                objectPool.UnshapedTextRunLists.Return(ref groupedRuns);
            }

            return shapedRuns;
        }

        /// <summary>
        /// Tries to join two potnetially contiguous memory regions.
        /// </summary>
        /// <param name="x">The first memory region.</param>
        /// <param name="y">The second memory region.</param>
        /// <param name="joinedMemory">On success, a memory region representing the union of the two regions.</param>
        /// <returns>true if the two regions were contigous; false otherwise.</returns>
        private static bool TryJoinContiguousMemories(ReadOnlyMemory<char> x, ReadOnlyMemory<char> y,
            out ReadOnlyMemory<char> joinedMemory)
        {
            if (MemoryMarshal.TryGetString(x, out var xString, out var xStart, out var xLength))
            {
                if (MemoryMarshal.TryGetString(y, out var yString, out var yStart, out var yLength)
                    && ReferenceEquals(xString, yString)
                    && TryGetContiguousStart(xStart, xLength, yStart, yLength, out var joinedStart))
                {
                    joinedMemory = xString.AsMemory(joinedStart, xLength + yLength);
                    return true;
                }
            }

            else if (MemoryMarshal.TryGetArray(x, out var xSegment))
            {
                if (MemoryMarshal.TryGetArray(y, out var ySegment)
                    && ReferenceEquals(xSegment.Array, ySegment.Array)
                    && TryGetContiguousStart(xSegment.Offset, xSegment.Count, ySegment.Offset, ySegment.Count, out var joinedStart))
                {
                    joinedMemory = xSegment.Array.AsMemory(joinedStart, xSegment.Count + ySegment.Count);
                    return true;
                }
            }

            else if (MemoryMarshal.TryGetMemoryManager(x, out MemoryManager<char>? xManager, out xStart, out xLength))
            {
                if (MemoryMarshal.TryGetMemoryManager(y, out MemoryManager<char>? yManager, out var yStart, out var yLength)
                    && ReferenceEquals(xManager, yManager)
                    && TryGetContiguousStart(xStart, xLength, yStart, yLength, out var joinedStart))
                {
                    joinedMemory = xManager.Memory.Slice(joinedStart, xLength + yLength);
                    return true;
                }
            }

            joinedMemory = default;
            return false;

            static bool TryGetContiguousStart(int xStart, int xLength, int yStart, int yLength, out int joinedStart)
            {
                var xRange = (Start: xStart, Length: xLength);
                var yRange = (Start: yStart, Length: yLength);

                var (firstRange, secondRange) = xStart <= yStart ? (xRange, yRange) : (yRange, xRange);
                if (firstRange.Start + firstRange.Length == secondRange.Start)
                {
                    joinedStart = firstRange.Start;
                    return true;
                }

                joinedStart = default;
                return false;
            }
        }

        /// <summary>
        /// Joins the scripts of two neighbouring runs. Runs of two different scripts must not share a
        /// buffer: the shaper picks one script for the whole buffer, so the other one would be shaped
        /// without its complex-script rules.
        /// </summary>
        private static bool TryJoinScripts(Script x, Script y, out Script joined)
        {
            if (x == y || y is Script.Common or Script.Unknown)
            {
                joined = x;
                return true;
            }

            if (x is Script.Common or Script.Unknown)
            {
                joined = y;
                return true;
            }

            joined = x;
            return false;
        }

        private static bool CanShapeTogether(TextRunProperties x, TextRunProperties y)
            => MathUtilities.AreClose(x.FontRenderingEmSize, y.FontRenderingEmSize)
               && x.Typeface == y.Typeface
               && x.BaselineAlignment == y.BaselineAlignment;

        private static void ShapeTogether(IReadOnlyList<UnshapedTextRun> textRuns, ReadOnlyMemory<char> text,
            TextShaperOptions options, TextShaper textShaper, RentedList<TextRun> results)
        {
            var shapedBuffer = textShaper.ShapeText(text, options);

            var previousLength = 0;

            for (var i = 0; i < textRuns.Count; i++)
            {
                var currentRun = textRuns[i];

                var splitResult = shapedBuffer.Split(previousLength + currentRun.Length);

                // Both halves hold their own references to the pooled arrays, so the split buffer
                // can go. Split returns the buffer itself when there is nothing to split.
                if (splitResult.First != shapedBuffer && splitResult.Second != shapedBuffer)
                {
                    shapedBuffer.Dispose();
                }

                // Split by text, not by glyph count: a run can legitimately shape to no glyphs at
                // all and still own its characters. Shapers drop default ignorables that the font
                // cannot hide behind a space glyph, so a run holding nothing but a line break can
                // come back empty. Skipping it there would delete its characters from the line and
                // leave the caller stuck at the same text position.
                if (splitResult.First is null || splitResult.First.Text.Length == 0)
                {
                    previousLength += currentRun.Length;
                }
                else
                {
                    previousLength = 0;

                    results.Add(new ShapedTextRun(splitResult.First, currentRun.Properties));
                }
              
                if(splitResult.Second is null)
                {
                    return;
                }

                shapedBuffer = splitResult.Second;
            }
        }

        /// <summary>
        /// Coalesces ranges of the same bidi level to form <see cref="UnshapedTextRun"/>
        /// </summary>
        /// <param name="textCharacters">The text characters to form <see cref="UnshapedTextRun"/> from.</param>
        /// <param name="levels">The bidi levels.</param>
        /// <param name="fontManager">The font manager to use.</param>
        /// <param name="processedRuns">A list that will be filled with the processed runs.</param>
        /// <returns></returns>
        private static void CoalesceLevels(IReadOnlyList<TextRun> textCharacters, ReadOnlySpan<sbyte> levels,
            FontManager fontManager, RentedList<TextRun> processedRuns)
        {
            if (levels.Length == 0)
            {
                return;
            }

            var levelIndex = 0;
            var runLevel = levels[0];

            TextRunProperties? previousProperties = null;
            TextCharacters? currentRun = null;
            ReadOnlyMemory<char> runText = default;

            for (var i = 0; i < textCharacters.Count; i++)
            {
                var j = 0;
                currentRun = textCharacters[i] as TextCharacters;

                if (currentRun == null)
                {
                    var drawableRun = textCharacters[i];

                    processedRuns.Add(drawableRun);

                    levelIndex += drawableRun.Length;

                    if (levelIndex < levels.Length)
                    {
                        runLevel = levels[levelIndex];
                    }

                    continue;
                }

                runText = currentRun.Text;
                var runTextSpan = runText.Span;

                for (; j < runTextSpan.Length;)
                {
                    Codepoint.ReadAt(runTextSpan, j, out var count);

                    if (levelIndex + 1 == levels.Length)
                    {
                        break;
                    }

                    levelIndex++;
                    j += count;

                    if (j == runTextSpan.Length)
                    {
                        currentRun.GetShapeableCharacters(runText.Slice(0, j), runLevel, fontManager,
                            ref previousProperties, processedRuns);

                        runLevel = levels[levelIndex];

                        continue;
                    }

                    if (levels[levelIndex] == runLevel)
                    {
                        continue;
                    }

                    // End of this run
                    currentRun.GetShapeableCharacters(runText.Slice(0, j), runLevel, fontManager,
                        ref previousProperties, processedRuns);

                    runText = runText.Slice(j);
                    runTextSpan = runText.Span;

                    j = 0;

                    // Move to next run
                    runLevel = levels[levelIndex];
                }
            }

            if (currentRun is null || runText.IsEmpty)
            {
                return;
            }

            currentRun.GetShapeableCharacters(runText, runLevel, fontManager, ref previousProperties, processedRuns);
        }

        /// <summary>
        /// Fetches text runs.
        /// </summary>
        /// <param name="textSource">The text source.</param>
        /// <param name="firstTextSourceIndex">The first text source index.</param>
        /// <param name="objectPool">A pool used to get reusable formatting objects.</param>
        /// <param name="endOfLine">On return, the end of line, if any.</param>
        /// <param name="textSourceLength">On return, the processed text source length.</param>
        /// <returns>
        /// The formatted text runs.
        /// </returns>
        private static RentedList<TextRun> FetchTextRuns(ITextSource textSource, int firstTextSourceIndex,
            FormattingObjectPool objectPool, out TextEndOfLine? endOfLine, out int textSourceLength)
        {
            textSourceLength = 0;

            endOfLine = null;

            var textRuns = objectPool.TextRunLists.Rent();

            var textRunEnumerator = new TextRunEnumerator(textSource, firstTextSourceIndex);

            while (textRunEnumerator.MoveNext())
            {
                TextRun textRun = textRunEnumerator.Current!;

                if (textRun is TextEndOfLine textEndOfLine)
                {
                    endOfLine = textEndOfLine;

                    textSourceLength += textEndOfLine.Length;

                    textRuns.Add(textRun);

                    break;
                }

                switch (textRun)
                {
                    case TextCharacters textCharacters:
                        {
                            if (TryGetLineBreak(textCharacters, out var runLineBreak))
                            {
                                var splitResult = new TextCharacters(textCharacters.Text.Slice(0, runLineBreak.PositionWrap),
                                    textCharacters.Properties);

                                textRuns.Add(splitResult);

                                textSourceLength += runLineBreak.PositionWrap;

                                return textRuns;
                            }

                            textRuns.Add(textCharacters);

                            break;
                        }
                    default:
                        {
                            textRuns.Add(textRun);
                            break;
                        }
                }

                textSourceLength += textRun.Length;
            }

            return textRuns;
        }

        private static bool TryGetLineBreak(TextRun textRun, out LineBreak lineBreak)
        {
            lineBreak = default;

            var text = textRun.Text;

            if (text.IsEmpty)
            {
                return false;
            }

            var lineBreakEnumerator = new LineBreakEnumerator(text.Span);

            while (lineBreakEnumerator.MoveNext(out lineBreak))
            {
                if (!lineBreak.Required)
                {
                    continue;
                }

                return lineBreak.PositionWrap >= textRun.Length || true;
            }

            return false;
        }

        private static int MeasureLength(IReadOnlyList<TextRun> textRuns, double paragraphWidth)
        {
            var measuredLength = 0;
            var currentWidth = 0.0;
            var runIndex = 0;

            for (; runIndex < textRuns.Count; ++runIndex)
            {
                var currentRun = textRuns[runIndex];

                switch (currentRun)
                {
                    case ShapedTextRun shapedTextCharacters:
                        {
                            // cluster-width prefix sum lets us answer "how much fits"
                            // in O(log clusters) instead of walking every glyph. The total
                            // advance and the per-cluster start char are cached on the
                            // ShapedBuffer (which lives in the run cache), so the first
                            // layout pays the O(glyphs) cost and every subsequent layout
                            // is constant-time.
                            var buffer = shapedTextCharacters.ShapedBuffer;

                            if (buffer.Length == 0)
                            {
                                break;
                            }

                            var remaining = paragraphWidth - currentWidth;
                            var bufferWidth = buffer.TotalGlyphAdvance;

                            if (!MathUtilities.GreaterThan(bufferWidth, remaining))
                            {
                                // Whole buffer fits consume it and continue to the next run.
                                currentWidth += bufferWidth;
                                measuredLength += currentRun.Length;
                                break;
                            }

                            // Some part of the buffer overflows: find the cluster boundary.
                            var runLength = buffer.FindLeadingCharCountWithinWidth(remaining);

                            // "Include at least one cluster" rule preserves the existing
                            // contract that the caller always advances by at least one
                            // grapheme even when the first cluster overflows the line.
                            if (runLength == 0 && measuredLength == 0)
                            {
                                runLength = buffer.FirstClusterCharLength;
                            }

                            measuredLength += runLength;

                            if (runIndex < textRuns.Count - 1 && runLength == currentRun.Length &&
                                textRuns[runIndex + 1] is TextEndOfLine endOfLine)
                            {
                                measuredLength += endOfLine.Length;
                            }

                            return measuredLength;
                        }

                    case DrawableTextRun drawableTextRun:
                        {
                            if (MathUtilities.GreaterThan(currentWidth + drawableTextRun.Size.Width, paragraphWidth))
                            {
                                return measuredLength;
                            }

                            measuredLength += currentRun.Length;
                            currentWidth += drawableTextRun.Size.Width;

                            break;
                        }
                    default:
                        {
                            measuredLength += currentRun.Length;

                            break;
                        }
                }
            }

            return measuredLength;
        }

        /// <summary>
        /// Gets the distance from the leading edge of the paragraph at which a line starts.
        /// </summary>
        /// <remarks>
        /// Every line is offset by <see cref="TextParagraphProperties.ParagraphIndent"/>. The first line of a
        /// paragraph is offset by <see cref="TextParagraphProperties.Indent"/> as well. A line is the first one
        /// when <see cref="TextParagraphProperties.FirstLineInParagraph"/> is set and nothing precedes it or the
        /// preceding line ended the paragraph. A line after a wrap or a hard line break continues the paragraph:
        /// the preceding line reports a <see cref="TextLineBreak"/> for both, a newline character included.
        /// A negative first-line indent makes the first line hang past the leading edge.
        /// </remarks>
        /// <param name="paragraphProperties">The paragraph properties.</param>
        /// <param name="previousLineBreak">The line break of the preceding line, if any.</param>
        /// <returns>The indent of the line.</returns>
        internal static double GetLineIndent(TextParagraphProperties paragraphProperties, TextLineBreak? previousLineBreak)
        {
            var lineIndent = SanitizeIndent(paragraphProperties.ParagraphIndent);

            var isFirstLine = paragraphProperties.FirstLineInParagraph
                && (previousLineBreak is null || previousLineBreak.TextEndOfLine is TextEndOfParagraph);

            if (isFirstLine)
            {
                lineIndent += SanitizeIndent(paragraphProperties.Indent);
            }

            return lineIndent;

            static double SanitizeIndent(double value) => double.IsNaN(value) || double.IsInfinity(value) ? 0 : value;
        }

        /// <summary>
        /// Creates an empty text line.
        /// </summary>
        /// <param name="firstTextSourceIndex">The text source index of the line.</param>
        /// <param name="paragraphWidth">The paragraph width.</param>
        /// <param name="paragraphProperties">The text paragraph properties.</param>
        /// <param name="lineIndent">The indent of the line, see <see cref="GetLineIndent"/>.</param>
        /// <returns>The empty text line.</returns>
        public static TextLineImpl CreateEmptyTextLine(int firstTextSourceIndex, double paragraphWidth,
            TextParagraphProperties paragraphProperties, double lineIndent = 0)
        {
            var flowDirection = paragraphProperties.FlowDirection;
            var properties = paragraphProperties.DefaultTextRunProperties;
            var glyphTypeface = properties.CachedGlyphTypeface;
            var glyph = glyphTypeface.CharacterToGlyphMap[s_empty[0]];

            var shapedBuffer = new ShapedBuffer(s_empty.AsMemory(), 1, glyphTypeface,
                properties.FontRenderingEmSize, (sbyte)flowDirection);
            shapedBuffer[0] = new GlyphInfo(glyph, firstTextSourceIndex, 0.0);

            var textRuns = new TextRun[] { new ShapedTextRun(shapedBuffer, properties) };

            var line = new TextLineImpl(textRuns, firstTextSourceIndex, 0, paragraphWidth, paragraphProperties, flowDirection,
                lineIndent: lineIndent);

            line.FinalizeLine();

            return line;
        }

        /// <summary>
        /// The number of characters past the fitting length that are searched for a break opportunity.
        /// A word that overflows the line by more than this has no opportunity in reach and is broken
        /// at the fitting length instead, just like a word that does not fit with <see cref="TextWrapping.Wrap"/>.
        /// </summary>
        private const int MaxBreakLookahead = 4096;

        /// <summary>
        /// Creates an enumerator that stops searching for break opportunities beyond the reach of the current line.
        /// Enumerating the whole run would scan all remaining text for every line of a long unbroken run.
        /// </summary>
        /// <param name="text">The text of the run.</param>
        /// <param name="preceding">
        /// The end context of the previous run's enumerator, which the rules see before the first character of
        /// the run, or <c>default</c> if the run starts the text.
        /// </param>
        /// <param name="following">
        /// The first code point of the next run, which decides whether the end of the run is an opportunity,
        /// or <c>null</c> if the end of the run is the end of text.
        /// </param>
        /// <param name="measuredLength">
        /// The number of characters of the run that fit the line. It is negative for a run past the fitting
        /// length, which then has only what is left of the lookahead shared by all runs of the line.
        /// </param>
        private static LineBreakEnumerator CreateLineBreakEnumerator(ReadOnlySpan<char> text,
            LineBreakEnumerator.LineBreakContext preceding, Codepoint? following, int measuredLength)
        {
            var limit = Math.Max((long)measuredLength + MaxBreakLookahead, 0);
            var textLimit = limit < text.Length ? (int)limit : int.MaxValue;

            return new LineBreakEnumerator(text, preceding, following, textLimit);
        }

        /// <summary>
        /// Finds where the whitespace that ends the text starts, so whitespace continued from a previous run
        /// is measured as hanging whitespace of the line.
        /// </summary>
        /// <returns>The index of the first trailing space, or the text length if the text does not end in a space.</returns>
        private static int FindTrailingWhitespaceStart(ReadOnlySpan<char> text)
        {
            var position = text.Length;

            while (position > 0)
            {
                var codepoint = Codepoint.ReadAt(text, position - 1, out var count);

                if (codepoint.LineBreakClass != LineBreakClass.Space)
                {
                    break;
                }

                position -= count;
            }

            return position;
        }


        /// <summary>
        /// Performs text wrapping returns a list of text lines.
        /// </summary>
        /// <param name="textRuns"></param>
        /// <param name="canReuseTextRunList">Whether <see cref="TextRun"/> can be reused to store the split runs.</param>
        /// <param name="firstTextSourceIndex">The first text source index.</param>
        /// <param name="paragraphWidth">The paragraph width.</param>
        /// <param name="lineIndent">The indent of the line, which narrows the width the line wraps against.</param>
        /// <param name="paragraphProperties">The text paragraph properties.</param>
        /// <param name="resolvedFlowDirection"></param>
        /// <param name="currentLineBreak">The current line break if the line was explicitly broken.</param>
        /// <param name="objectPool">A pool used to get reusable formatting objects.</param>
        /// <returns>The wrapped text line.</returns>
        private static TextLineImpl PerformTextWrapping(List<TextRun> textRuns, bool canReuseTextRunList,
            int firstTextSourceIndex, double paragraphWidth, double lineIndent, TextParagraphProperties paragraphProperties,
            FlowDirection resolvedFlowDirection, TextLineBreak? currentLineBreak, FormattingObjectPool objectPool)
        {
            if (textRuns.Count == 0)
            {
                return CreateEmptyTextLine(firstTextSourceIndex, paragraphWidth, paragraphProperties, lineIndent);
            }

            var measuredLength = MeasureLength(textRuns, paragraphWidth - lineIndent);

            if(measuredLength == 0)
            {
                if(paragraphProperties.TextWrapping == TextWrapping.NoWrap)
                {
                    for (int i = 0; i < textRuns.Count; i++)
                    {
                        measuredLength += textRuns[i].Length;
                    }
                }
                else
                {
                    var firstRun = textRuns[0];

                    if(firstRun is ShapedTextRun)
                    {
                        var graphemeEnumerator = new GraphemeEnumerator(firstRun.Text.Span);

                        if(graphemeEnumerator.MoveNext(out var grapheme))
                        {
                            measuredLength = grapheme.Length;
                        }
                        else
                        {
                            measuredLength = 1;
                        }
                    }
                    else
                    {
                        measuredLength = firstRun.Length;
                    }
                }
            }

            var currentLength = 0;

            var lastWrapPosition = 0;

            var currentPosition = 0;

            // Where the whitespace that ends the previous runs starts, and the line break state they end with.
            var whitespaceStart = 0;
            var precedingContext = default(LineBreakEnumerator.LineBreakContext);

            var wrappingMode = paragraphProperties.TextWrapping;
            var runCount = textRuns.Count;

            for (var index = 0; index < runCount; index++)
            {
                var breakFound = false;

                var currentRun = textRuns[index];
                var currentRunLength = currentRun.Length;

                switch (currentRun)
                {
                    case ShapedTextRun:
                        {
                            // Shaping splits runs at every script change, which in Japanese text happens
                            // between nearly every Han and kana character. The enumeration continues from the
                            // state the previous run ended with, and sees the next run's first code point, so a
                            // break at the end of the run is a real opportunity rather than the end of text,
                            // decided by the characters on both sides.
                            Codepoint? following = null;

                            if (index < runCount - 1 && textRuns[index + 1] is ShapedTextRun nextRun &&
                                !nextRun.Text.IsEmpty)
                            {
                                following = Codepoint.ReadAt(nextRun.Text.Span, 0, out _);
                            }

                            var endIsOpportunity = following.HasValue;

                            var lineBreaker = CreateLineBreakEnumerator(
                                currentRun.Text.Span, precedingContext, following, measuredLength - currentLength);

                            while (lineBreaker.MoveNext(out var lineBreak))
                            {
                                // Whitespace from the start of the run continues the whitespace of the previous runs.
                                var measurePosition = lineBreak.PositionMeasure == 0
                                    ? whitespaceStart
                                    : currentLength + lineBreak.PositionMeasure;

                                if (lineBreak.Required && measurePosition <= measuredLength)
                                {
                                    //Explicit break found
                                    breakFound = true;

                                    currentPosition = currentLength + lineBreak.PositionWrap;

                                    break;
                                }

                                if (measurePosition > measuredLength)
                                {
                                    if (wrappingMode == TextWrapping.WrapWithOverflow)
                                    {
                                        if (lastWrapPosition > 0)
                                        {
                                            currentPosition = lastWrapPosition;

                                            breakFound = true;

                                            break;
                                        }

                                        //Find next possible wrap position (overflow)
                                        if (index < runCount - 1)
                                        {
                                            if (endIsOpportunity || lineBreak.PositionWrap != currentRunLength)
                                            {
                                                //We already found the next possible wrap position.
                                                breakFound = true;

                                                currentPosition = currentLength + lineBreak.PositionWrap;

                                                break;
                                            }

                                            while (lineBreaker.MoveNext(out lineBreak))
                                            {
                                                currentPosition += lineBreak.PositionWrap;

                                                if (lineBreak.PositionWrap != currentRunLength)
                                                {
                                                    break;
                                                }

                                                index++;

                                                if (index >= runCount)
                                                {
                                                    break;
                                                }

                                                currentRun = textRuns[index];
                                                currentRunLength = currentRun.Length;

                                                lineBreaker = new LineBreakEnumerator(currentRun.Text.Span);
                                            }
                                        }
                                        else
                                        {
                                            currentPosition = currentLength + lineBreak.PositionWrap;
                                        }

                                        if (currentPosition == 0 && measuredLength > 0)
                                        {
                                            currentPosition = measuredLength;
                                        }

                                        breakFound = true;

                                        break;
                                    }

                                    //We overflowed so we use the last available wrap position.
                                    currentPosition = lastWrapPosition == 0 ? measuredLength : lastWrapPosition;

                                    breakFound = true;

                                    break;
                                }

                                if (endIsOpportunity || lineBreak.PositionMeasure != lineBreak.PositionWrap ||
                                    lineBreak.PositionWrap != currentRunLength)
                                {
                                    lastWrapPosition = currentLength + lineBreak.PositionWrap;
                                }
                            }

                            if (!breakFound && lineBreaker.LimitReached)
                            {
                                //No opportunity within reach of the line: use the last one or break at the fitting length.
                                currentPosition = lastWrapPosition == 0 ? measuredLength : lastWrapPosition;

                                breakFound = true;
                            }

                            // Empty unless the enumeration reached the next run's first code point.
                            precedingContext = lineBreaker.EndContext;

                            break;
                        }

                    default:
                        {
                            precedingContext = default;

                            break;
                        }
                }

                if (!breakFound)
                {
                    if (currentRun is ShapedTextRun)
                    {
                        var trailingWhitespaceStart = FindTrailingWhitespaceStart(currentRun.Text.Span);

                        // A run of only whitespace leaves the whitespace start of the previous runs in place.
                        if (trailingWhitespaceStart > 0)
                        {
                            whitespaceStart = currentLength + trailingWhitespaceStart;
                        }
                    }
                    else
                    {
                        whitespaceStart = currentLength + currentRunLength;
                    }

                    currentLength += currentRunLength;

                    continue;
                }

                measuredLength = currentPosition;

                break;
            }

            var (preSplitRuns, postSplitRuns) = SplitTextRuns(textRuns, measuredLength, objectPool, out var splitLength);

            try
            {
                TextLineBreak? textLineBreak;
                if (postSplitRuns?.Count > 0)
                {
                    List<TextRun> remainingRuns;
                    var postSplitCount = postSplitRuns.Count;

                    // reuse the list as much as possible:
                    // if canReuseTextRunList == true it's coming from previous remaining runs
                    if (canReuseTextRunList)
                    {
                        remainingRuns = textRuns;
                        remainingRuns.Clear();
                        // ensure capacity up front so List<T>.Add does not resize
                        // mid-loop (each resize is an Array.Copy of the backing array).
                        if (remainingRuns.Capacity < postSplitCount)
                        {
                            remainingRuns.Capacity = postSplitCount;
                        }
                    }
                    else
                    {
                        remainingRuns = new List<TextRun>(postSplitCount);
                    }

                    for (var i = 0; i < postSplitCount; ++i)
                    {
                        remainingRuns.Add(postSplitRuns[i]);
                    }

                    textLineBreak = new WrappingTextLineBreak(null, resolvedFlowDirection, remainingRuns);
                }
                else if (currentLineBreak?.TextEndOfLine is { } textEndOfLine)
                {
                    textLineBreak = new TextLineBreak(textEndOfLine, resolvedFlowDirection);
                }
                else
                {
                    textLineBreak = null;
                }

                if(preSplitRuns is null)
                {
                    return CreateEmptyTextLine(firstTextSourceIndex, paragraphWidth, paragraphProperties, lineIndent);
                }

                if (postSplitRuns?.Count > 0)
                {
                    ResetTrailingWhitespaceBidiLevels(preSplitRuns, paragraphProperties.FlowDirection, objectPool);
                }

                // SplitTextRuns has already computed the actual length of the first
                // segment (the cluster boundary may land slightly off the requested
                // length), so we just need to materialise the run array for TextLineImpl
                // no second-pass length sum required.
                var preSplitCount = preSplitRuns.Count;
                var remainingTextRuns = new TextRun[preSplitCount];

                for (var i = 0; i < preSplitCount; i++)
                {
                    remainingTextRuns[i] = preSplitRuns[i];
                }

                var textLine = new TextLineImpl(remainingTextRuns, firstTextSourceIndex, splitLength,
                    paragraphWidth, paragraphProperties, resolvedFlowDirection,
                    textLineBreak, lineIndent: lineIndent);

                textLine.FinalizeLine();

                return textLine;
            }
            finally
            {
                objectPool.TextRunLists.Return(ref preSplitRuns);
                objectPool.TextRunLists.Return(ref postSplitRuns);
            }
        }

        private static void ResetTrailingWhitespaceBidiLevels(RentedList<TextRun> lineTextRuns, FlowDirection paragraphFlowDirection, FormattingObjectPool objectPool)
        {
            if (lineTextRuns.Count == 0)
            {
                return;
            }

            var lastTextRunIndex = lineTextRuns.Count - 1;

            var lastTextRun = lineTextRuns[lastTextRunIndex];

            if (lastTextRun is not ShapedTextRun shapedText)
            {
                return;
            }

            var paragraphEmbeddingLevel = (sbyte)paragraphFlowDirection;

            if (shapedText.BidiLevel == paragraphEmbeddingLevel)
            {
                return;
            }

            var trailingWhitespaceLength = shapedText.GlyphRun.Metrics.TrailingWhitespaceLength;

            if (trailingWhitespaceLength == 0)
            {
                return;
            }

            var splitIndex = shapedText.Length - trailingWhitespaceLength;

            var (textRuns, trailingWhitespaceRuns) = SplitTextRuns([shapedText], splitIndex, objectPool);

            try
            {
                if (trailingWhitespaceRuns != null)
                {
                    for (var i = 0; i < trailingWhitespaceRuns.Count; i++)
                    {
                        if (trailingWhitespaceRuns[i] is ShapedTextRun shapedTextRun)
                        {
                            var newBuffer = shapedTextRun.ShapedBuffer.WithBidiLevel(paragraphEmbeddingLevel);

                            if (!ReferenceEquals(newBuffer, shapedTextRun.ShapedBuffer))
                            {
                                trailingWhitespaceRuns[i] = new ShapedTextRun(newBuffer, shapedTextRun.Properties);
                                shapedTextRun.Dispose();
                            }
                        }
                    }

                    lineTextRuns.RemoveAt(lastTextRunIndex);

                    if(textRuns is not null)
                    {
                        lineTextRuns.AddRange(textRuns);
                    }

                    lineTextRuns.AddRange(trailingWhitespaceRuns);
                }
            }
            finally
            {
                objectPool.TextRunLists.Return(ref textRuns);
                objectPool.TextRunLists.Return(ref trailingWhitespaceRuns);
            }
        }

        private struct TextRunEnumerator
        {
            private readonly ITextSource _textSource;
            private int _pos;

            public TextRunEnumerator(ITextSource textSource, int firstTextSourceIndex)
            {
                _textSource = textSource;
                _pos = firstTextSourceIndex;
                Current = null;
            }

            // ReSharper disable once MemberHidesStaticFromOuterClass
            public TextRun? Current { get; private set; }

            public bool MoveNext()
            {
                Current = _textSource.GetTextRun(_pos);

                if (Current is null)
                {
                    return false;
                }

                if (Current.Length == 0)
                {
                    return false;
                }

                _pos += Current.Length;

                return true;
            }
        }
    }
}
