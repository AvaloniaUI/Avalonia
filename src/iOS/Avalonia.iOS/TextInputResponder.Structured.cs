using System;
using Avalonia.Input.TextInput;
using Avalonia.Media.TextFormatting;
using CoreGraphics;
using Foundation;
using UIKit;

namespace Avalonia.iOS;

partial class AvaloniaView
{
    // The structured half of the responder. UIKit positions and ranges wrap the client's own pointers
    // and ranges, so UIKit never computes an index the document does not have. The session decides what
    // UIKit's calls mean; this part only converts between its types and UIKit's.
    partial class TextInputResponder : IStructuredResponderHost
    {
        private sealed class PointerPosition : UITextPosition, INSCopying
        {
            public PointerPosition(ITextPointer pointer) => Pointer = pointer;

            public ITextPointer Pointer { get; }

            public NSObject Copy(NSZone? zone) => new PointerPosition(Pointer);
        }

        private sealed class PointerRange : UITextRange, INSCopying
        {
            private UITextPosition? _start;
            private UITextPosition? _end;

            public PointerRange(ITextRange range) => Range = range;

            public ITextRange Range { get; }

            public override bool IsEmpty => Range.IsEmpty;

            public override UITextPosition Start => _start ??= new PointerPosition(Range.Start);

            public override UITextPosition End => _end ??= new PointerPosition(Range.End);

            public NSObject Copy(NSZone? zone) => new PointerRange(Range);
        }

        private readonly IStructuredTextInput? _structured;
        private readonly StructuredResponderSession? _session;

        void IStructuredResponderHost.NotifyTextChanged() => NotifyDelegate(TextWillChange, TextDidChange);

        void IStructuredResponderHost.NotifySelectionChanged() =>
            NotifyDelegate(SelectionWillChange, SelectionDidChange);

        void IStructuredResponderHost.TypeText(string text) => TextInput(text);

        private void NotifyDelegate(IntPtr will, IntPtr did)
        {
            if (WeakInputDelegate == null)
            {
                return;
            }

            _inSurroundingTextUpdateEvent++;
            try
            {
                objc_msgSend(WeakInputDelegate.Handle.Handle, will, Handle.Handle);
                objc_msgSend(WeakInputDelegate.Handle.Handle, did, Handle.Handle);
            }
            finally
            {
                _inSurroundingTextUpdateEvent--;
            }
        }

        private static ITextRange? AsRange(UITextRange? range) => (range as PointerRange)?.Range;

        private static ITextPointer? AsPointer(UITextPosition? position) => (position as PointerPosition)?.Pointer;

        // UIKit expects nil where there is no position or range.
        private static UITextPosition ToPosition(ITextPointer? pointer) =>
            pointer is null ? null! : new PointerPosition(pointer);

        private static UITextRange ToRange(ITextRange? range) => range is null ? null! : new PointerRange(range);

        private static void StructuredSetMarkedText(StructuredResponderSession session, string? markedText,
            NSRange selectedRange)
        {
            if (selectedRange.Location == NSRange.NotFound)
            {
                session.SetMarkedText(markedText, null, 0);
            }
            else
            {
                session.SetMarkedText(markedText, selectedRange.Location, selectedRange.Length);
            }
        }

        private static UITextPosition StructuredGetPosition(StructuredResponderSession session, UITextPosition from,
            UITextLayoutDirection direction, nint offset)
        {
            if (AsPointer(from) is not { } pointer)
            {
                return null!;
            }

            if (offset == 0)
            {
                return new PointerPosition(pointer);
            }

            return ToPosition(direction switch
            {
                UITextLayoutDirection.Up => session.MoveByLines(pointer, -(long)offset),
                UITextLayoutDirection.Down => session.MoveByLines(pointer, offset),
                UITextLayoutDirection.Left => session.MoveByCharacters(pointer, -(long)offset),
                _ => session.MoveByCharacters(pointer, offset)
            });
        }

        private static NSComparisonResult StructuredComparePosition(UITextPosition first, UITextPosition second)
        {
            if (AsPointer(first) is not { } a || AsPointer(second) is not { } b)
            {
                return NSComparisonResult.Same;
            }

            var result = a.CompareTo(b);
            return result < 0 ? NSComparisonResult.Ascending
                : result > 0 ? NSComparisonResult.Descending
                : NSComparisonResult.Same;
        }

        private static UITextPosition StructuredGetPositionWithinRange(UITextRange range, UITextLayoutDirection direction)
        {
            if (range is not PointerRange pointerRange)
            {
                return null!;
            }

            return direction is UITextLayoutDirection.Right or UITextLayoutDirection.Down
                ? pointerRange.End
                : pointerRange.Start;
        }

        // The range from the position to the farthest extent of the document in that direction.
        private static UITextRange StructuredGetCharacterRange(StructuredResponderSession session,
            UITextPosition position, UITextLayoutDirection direction)
        {
            if (AsPointer(position) is not { } pointer)
            {
                return null!;
            }

            var document = session.Document;
            return new PointerRange(direction is UITextLayoutDirection.Left or UITextLayoutDirection.Up
                ? session.GetRange(document.Start, pointer)
                : session.GetRange(pointer, document.End));
        }

        private static UITextSelectionRect[] StructuredGetSelectionRects(IStructuredTextInput structured, UITextRange range)
        {
            if (AsRange(range) is not { } textRange)
            {
                return Array.Empty<UITextSelectionRect>();
            }

            // The first rectangle holds the start of the selection and the last its end, which is where
            // UIKit draws the grab handles.
            var rects = structured.GetBoundingRectangles(textRange);
            var result = new UITextSelectionRect[rects.Length];
            for (var i = 0; i < rects.Length; i++)
            {
                result[i] = new AvaloniaSelectionRect(rects[i], containsStart: i == 0, containsEnd: i == rects.Length - 1);
            }

            return result;
        }

        [Export("selectionAffinity")]
        public UITextStorageDirection SelectionAffinity
        {
            get => _session is { IsAffinityBackward: true }
                ? UITextStorageDirection.Backward
                : UITextStorageDirection.Forward;
            set
            {
                if (_session is not null)
                {
                    _session.IsAffinityBackward = value == UITextStorageDirection.Backward;
                }
            }
        }

        private static CGRect ToCGRect(Rect rect) => new(rect.X, rect.Y, rect.Width, rect.Height);
    }
}
