using Avalonia.UnitTests;

namespace Avalonia.Controls.UnitTests;

public class GridLengthParsingTests() : ParsableFormattableTestsBase<GridLength>(
    new(1.5, GridUnitType.Star), "1.5*", "1,5*", "", "2x", "-1", "NaN");

public class AutoGridLengthParsingTests() : ParsableFormattableTestsBase<GridLength>(GridLength.Auto, "Auto");

public class FlexBasisParsingTests() : ParsableFormattableTestsBase<FlexBasis>(
    new(0.125, FlexBasisKind.Relative), "12.5%", "12,5%", "", "%", "2x", "-1", "NaN");

public class AutoFlexBasisParsingTests() : ParsableFormattableTestsBase<FlexBasis>(FlexBasis.Auto, "Auto");
