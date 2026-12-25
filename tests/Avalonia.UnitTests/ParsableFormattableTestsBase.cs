using System;
using System.Globalization;
using Xunit;

namespace Avalonia.UnitTests;

/// <summary>
/// Tests the contract shared by all types that implement <see cref="IParsable{TSelf}"/>.
/// </summary>
/// <param name="text">A valid string.</param>
/// <param name="isExpected">Whether the parsed value is the one described by <paramref name="text"/>.</param>
/// <param name="invalid">Strings that must be rejected.</param>
public abstract class ParsableTestsBase<T>(string text, Func<T, bool> isExpected, params string[] invalid) : ScopedTestBase
    where T : IParsable<T>
{
    protected string Text => text;

    [Fact]
    public void Parses_Valid_String()
    {
        Assert.True(isExpected(T.Parse(text, null)));
        Assert.True(T.TryParse(text, null, out var result));
        Assert.True(isExpected(result));
    }

    [Fact]
    public void Rejects_Invalid_Strings()
    {
        Assert.False(T.TryParse(null, null, out _));
        Assert.Throws<ArgumentNullException>(() => T.Parse(null!, null));

        foreach (var s in invalid)
        {
            Assert.False(T.TryParse(s, null, out _), $"'{s}' was accepted.");
            Assert.Throws<FormatException>(() => T.Parse(s, null));
        }
    }
}

/// <summary>
/// Tests the contract shared by all primitives that implement <see cref="IParsable{TSelf}"/> and <see cref="IFormattable"/>.
/// </summary>
/// <param name="value">A sample value.</param>
/// <param name="invariantText">The text of <paramref name="value"/> in the invariant culture.</param>
/// <param name="germanText">The text in German, which has a decimal comma. Null if the type ignores the format provider.</param>
/// <param name="invalid">Strings that must be rejected.</param>
public abstract class ParsableFormattableTestsBase<T>(
    T value, string invariantText, string? germanText = null, params string[] invalid)
    : ParsableTestsBase<T>(invariantText, parsed => parsed.ToString(null, null) == invariantText, invalid)
    where T : IParsable<T>, IFormattable
{
    private static readonly CultureInfo s_german = CultureInfo.GetCultureInfo("de-DE");

    [Fact]
    public void Round_Trips_In_Invariant_Culture() => AssertRoundTrips(Text, CultureInfo.InvariantCulture);

    [Fact]
    public void Round_Trips_In_Culture_With_Decimal_Comma() => AssertRoundTrips(germanText ?? Text, s_german);

    [Fact]
    public void Null_Provider_Is_Invariant_Regardless_Of_Current_Culture()
    {
        var oldCulture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = s_german;

        try
        {
            AssertRoundTrips(Text, null);
            Assert.Equal(Text, value.ToString());
            Assert.Equal(Text, $"{value}");
        }
        finally
        {
            CultureInfo.CurrentCulture = oldCulture;
        }
    }

    [Fact]
    public void General_Format_Is_The_Default() =>
        Assert.Equal(Text, value.ToString("G", CultureInfo.InvariantCulture));

    private void AssertRoundTrips(string text, IFormatProvider? provider)
    {
        Assert.Equal(text, value.ToString(null, provider));
        AssertParsed(T.Parse(text, provider));
        Assert.True(T.TryParse(text, provider, out var result));
        AssertParsed(result);

        void AssertParsed(T parsed)
        {
            Assert.Equal(text, parsed.ToString(null, provider));

            // AvaloniaObjects have no value equality.
            if (parsed is not AvaloniaObject)
            {
                Assert.Equal(value, parsed);
            }
        }
    }
}
