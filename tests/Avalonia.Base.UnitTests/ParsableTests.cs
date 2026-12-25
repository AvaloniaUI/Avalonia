using System.Linq;
using Avalonia.Media;
using Avalonia.UnitTests;

namespace Avalonia.Base.UnitTests;

public class FontFamilyParsingTests() : ParsableTestsBase<FontFamily>(
    "Courier New", x => x.Name == "Courier New", "");

public class TextTrimmingParsingTests() : ParsableTestsBase<TextTrimming>(
    "wordEllipsis", x => x == TextTrimming.WordEllipsis, "", "unknown");

public class TextDecorationCollectionParsingTests() : ParsableTestsBase<TextDecorationCollection>(
    "Underline, Strikethrough",
    x => x.Select(d => d.Location).SequenceEqual([TextDecorationLocation.Underline, TextDecorationLocation.Strikethrough]),
    "unknown", "Underline,", "Underline,Underline");

public class FontFeatureCollectionParsingTests() : ParsableTestsBase<FontFeatureCollection>(
    "aalt=2, -kern", x => x.SequenceEqual([FontFeature.Parse("aalt=2"), FontFeature.Parse("-kern")]));
