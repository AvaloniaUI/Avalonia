using System;
using System.Linq;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Avalonia.Media;
using AAP = Avalonia.Automation.Provider;
using AvTextAttribute = Avalonia.Input.TextInput.TextAttribute;
using AvTextStyleId = Avalonia.Input.TextInput.TextStyleId;
using AvTextUnit = Avalonia.Input.TextInput.TextUnit;
using UIA = Avalonia.Win32.Automation.Interop;

namespace Avalonia.Win32.Automation
{
    /// <summary>
    /// Exposes the cross-platform <see cref="AAP.ITextRangeProvider"/> cursor as a UIA TextPattern
    /// range. Every call forwards to that cursor; this type converts between the UIA COM signatures
    /// and the cross-platform ones, and marshals onto the UI thread, since UIA calls arrive on its
    /// own thread.
    /// </summary>
    [GeneratedComClass]
    internal partial class AutomationTextRangeProvider : UIA.ITextRangeProvider
    {
        private readonly AutomationNode _owner;

        // A UIA client can keep a range long after its control leaves the tree, and the range references
        // the control. The handle keeps the range alive only for as long as the peer is.
        private DependentHandle _handle;

        public AutomationTextRangeProvider(AutomationNode owner, AAP.ITextRangeProvider range)
        {
            _owner = owner;
            _handle = new DependentHandle(owner.Peer, range);
        }

        ~AutomationTextRangeProvider() => _handle.Dispose();

        // Read on the UI thread only, as it checks the state of the control.
        private AAP.ITextRangeProvider Range
        {
            get
            {
                _owner.VerifyTextIsAvailable();
                var range = (AAP.ITextRangeProvider?)_handle.Dependent;
                GC.KeepAlive(this);
                return range ?? throw new COMException(null, UIA.UiaCoreTypesApi.UIA_E_ELEMENTNOTAVAILABLE);
            }
        }

        // UIA invokes these on its own thread; every call into the cross-platform range (which touches
        // Avalonia UI objects) is marshalled onto the UI thread via the owner's InvokeSync. Calls that
        // return nothing go through Invoke, so an exception (a range from another provider, say)
        // reaches UIA as an error instead of being lost on the dispatcher.
        private void Invoke(Action action) => _owner.InvokeSync(() =>
        {
            action();
            return true;
        });

        public UIA.ITextRangeProvider Clone()
            => _owner.InvokeSync<UIA.ITextRangeProvider>(() => new AutomationTextRangeProvider(_owner, Range.Clone()));

        public bool Compare(UIA.ITextRangeProvider range) => _owner.InvokeSync(() => Range.Compare(Unwrap(range)));

        public int CompareEndpoints(UIA.TextPatternRangeEndpoint endpoint, UIA.ITextRangeProvider targetRange,
            UIA.TextPatternRangeEndpoint targetEndpoint)
            => _owner.InvokeSync(() => Range.CompareEndpoints(Map(endpoint), Unwrap(targetRange), Map(targetEndpoint)));

        public void ExpandToEnclosingUnit(UIA.TextUnit unit)
            => Invoke(() => Range.ExpandToEnclosingUnit(Map(unit)));

        public UIA.ITextRangeProvider FindAttribute(int attribute, object value, bool backward)
            => _owner.InvokeSync<UIA.ITextRangeProvider>(() =>
            {
                // Attributes are uniform over a plain TextBox: the whole range matches iff its value
                // equals the query (a richer control would search for the sub-range carrying the value).
                var current = GetAttributeValueCore(attribute);
                return current.Equals(value)
                    ? new AutomationTextRangeProvider(_owner, Range.Clone())
                    : null!;
            });

        public UIA.ITextRangeProvider FindText(string text, bool backward, bool ignoreCase)
            => _owner.InvokeSync<UIA.ITextRangeProvider>(() =>
            {
                var match = Range.FindText(text, backward, ignoreCase);
                return match is null ? null! : new AutomationTextRangeProvider(_owner, match);
            });

        public object GetAttributeValue(int attribute) => _owner.InvokeSync(() => GetAttributeValueCore(attribute));

        private object GetAttributeValueCore(int attribute) => attribute switch
        {
            UiaTextAttributeFontName => Read<string>(AvTextAttribute.FontFamily, name => name),
            UiaTextAttributeFontSize => Read<double>(AvTextAttribute.FontSize, size => size * PointsPerPixel),
            UiaTextAttributeFontWeight => Read<FontWeight>(AvTextAttribute.FontWeight, weight => (int)weight),
            UiaTextAttributeIsItalic => Read<FontStyle>(AvTextAttribute.FontStyle, style => style != FontStyle.Normal),
            UiaTextAttributeForegroundColor => Read<Color>(AvTextAttribute.Foreground, color => ToColorRef(color)),
            UiaTextAttributeBackgroundColor => Read<Color>(AvTextAttribute.Background, color => ToColorRef(color)),
            UiaTextAttributeIsReadOnly => Read<bool>(AvTextAttribute.IsReadOnly, isReadOnly => isReadOnly),
            // UIA StyleId values are StyleId_Custom (70000) + ordinal, so Heading1 -> 70001, etc.
            UiaTextAttributeStyleId => Read<AvTextStyleId>(AvTextAttribute.StyleId, styleId => 70000 + (int)styleId),
            _ => UIA.UiaCoreProviderApi.GetReservedNotSupportedValue(),
        };

        // An empty VARIANT means neither "not supported" nor "mixed" to a client, UIA has a reserved
        // object for each.
        private object Read<T>(AvTextAttribute attribute, Func<T, object> convert)
        {
            var value = Range.GetAttributeValue(attribute, out var isMixed);

            if (isMixed)
                return UIA.UiaCoreProviderApi.GetReservedMixedAttributeValue();

            return value is T typed ? convert(typed) : UIA.UiaCoreProviderApi.GetReservedNotSupportedValue();
        }

        public double[] GetBoundingRectangles()
            => _owner.InvokeSync(() => _owner.PointsToScreen(Range.GetBoundingRectangles()));

        public UIA.IRawElementProviderSimple GetEnclosingElement()
            => _owner.InvokeSync<UIA.IRawElementProviderSimple>(() =>
                (Range.GetEnclosingElement() is { } enclosing ? AutomationNode.GetOrCreate(enclosing) : null) ?? _owner);

        public string GetText(int maxLength) => _owner.InvokeSync(() => Range.GetText(maxLength));

        public int Move(UIA.TextUnit unit, int count) => _owner.InvokeSync(() => Range.Move(Map(unit), count));

        public int MoveEndpointByUnit(UIA.TextPatternRangeEndpoint endpoint, UIA.TextUnit unit, int count)
            => _owner.InvokeSync(() => Range.MoveEndpointByUnit(Map(endpoint), Map(unit), count));

        public void MoveEndpointByRange(UIA.TextPatternRangeEndpoint endpoint, UIA.ITextRangeProvider targetRange,
            UIA.TextPatternRangeEndpoint targetEndpoint)
            => Invoke(() => Range.MoveEndpointByRange(Map(endpoint), Unwrap(targetRange), Map(targetEndpoint)));

        public void Select() => Invoke(() => Range.Select());

        // The shared range can only replace the selection, so a selection of several ranges cannot be built.
        // InvalidOperationException reaches the client as UIA_E_INVALIDOPERATION.
        public void AddToSelection() => throw new InvalidOperationException();
        public void RemoveFromSelection() => throw new InvalidOperationException();

        public void ScrollIntoView(bool alignToTop) => Invoke(() => Range.ScrollIntoView(alignToTop));

        public UIA.IRawElementProviderSimple[] GetChildren()
            => _owner.InvokeSync(() => Range.GetChildren()
                .Select(peer => (UIA.IRawElementProviderSimple?)AutomationNode.GetOrCreate(peer))
                .OfType<UIA.IRawElementProviderSimple>()
                .ToArray());

        // Well-known UIA_*AttributeId values (UIAutomationTextPattern.h; text attribute ids are the
        // 40000 range - 30000 is the property-id family, which clients never use here).
        private const int UiaTextAttributeBackgroundColor = 40001;
        private const int UiaTextAttributeFontName = 40005;
        private const int UiaTextAttributeFontSize = 40006;
        private const int UiaTextAttributeFontWeight = 40007;
        private const int UiaTextAttributeForegroundColor = 40008;
        private const int UiaTextAttributeIsItalic = 40014;
        private const int UiaTextAttributeIsReadOnly = 40015;
        private const int UiaTextAttributeStyleId = 40034;

        // UIA font sizes are in points, of which there are 72 to an inch of 96 device-independent pixels.
        private const double PointsPerPixel = 72d / 96d;

        // UIA colour attributes are a COLORREF (0x00BBGGRR).
        private static int ToColorRef(Color color) => color.R | (color.G << 8) | (color.B << 16);

        private static AAP.ITextRangeProvider Unwrap(UIA.ITextRangeProvider range)
            => range is AutomationTextRangeProvider wrapper
                ? wrapper.Range
                : throw new ArgumentException("The range was not produced by this provider.", nameof(range));

        private static AAP.TextRangeEndpoint Map(UIA.TextPatternRangeEndpoint endpoint)
            => endpoint == UIA.TextPatternRangeEndpoint.End ? AAP.TextRangeEndpoint.End : AAP.TextRangeEndpoint.Start;

        private static AvTextUnit Map(UIA.TextUnit unit) => unit switch
        {
            UIA.TextUnit.Character => AvTextUnit.Character,
            UIA.TextUnit.Format => AvTextUnit.Format,
            UIA.TextUnit.Word => AvTextUnit.Word,
            UIA.TextUnit.Line => AvTextUnit.Line,
            UIA.TextUnit.Paragraph => AvTextUnit.Paragraph,
            UIA.TextUnit.Page => AvTextUnit.Page,
            UIA.TextUnit.Document => AvTextUnit.Document,
            _ => AvTextUnit.Character,
        };
    }
}
