using System.Text;
using Avalonia.Input;
using Avalonia.Wayland.Clipboard;
using Xunit;

namespace Avalonia.Wayland.UnitTests;

public class WaylandClipboardMimeTests
{
    [Theory]
    [InlineData("text/plain", "text/plain;charset=utf-8")]
    [InlineData("text/plain;charset=utf-8", "text/plain")]
    public void Text_Prefers_Explicit_Utf8_Regardless_Of_Offer_Order(string first, string second)
    {
        var (formats, map) = WaylandDataTransfer.BuildFormatMap([first, second]);

        Assert.Equal(DataFormat.Text, Assert.Single(formats));
        Assert.Equal("text/plain;charset=utf-8", map[DataFormat.Text]);
    }

    [Theory]
    [InlineData("text/plain")]
    [InlineData("text/plain;charset=utf-8")]
    public void Text_Accepts_A_Single_Offered_Mime(string mime)
    {
        var (formats, map) = WaylandDataTransfer.BuildFormatMap([mime]);

        Assert.Equal(DataFormat.Text, Assert.Single(formats));
        Assert.Equal(mime, map[DataFormat.Text]);
    }

    [Fact]
    public void Text_Preference_Preserves_Other_Formats_And_Their_Order()
    {
        const string customMime = "application/x-avalonia-example";
        var custom = DataFormat.CreateBytesApplicationFormat("example");
        var (formats, map) = WaylandDataTransfer.BuildFormatMap(
            ["image/png", "text/plain", customMime, "text/uri-list",
                "text/plain;charset=utf-8", "image/png"]);

        Assert.Equal(new DataFormat[] { DataFormat.Bitmap, DataFormat.Text, custom, DataFormat.File }, formats);
        Assert.Equal("image/png", map[DataFormat.Bitmap]);
        Assert.Equal("text/plain;charset=utf-8", map[DataFormat.Text]);
        Assert.Equal(customMime, map[custom]);
        Assert.Equal("text/uri-list", map[DataFormat.File]);
        Assert.Equal(4, map.Count);
    }

    [Fact]
    public void Nontext_Mime_Remains_A_Platform_Format()
    {
        const string mime = "text/html";
        var format = DataFormat.CreateBytesPlatformFormat(mime);
        var (formats, map) = WaylandDataTransfer.BuildFormatMap([mime]);

        Assert.Equal(format, Assert.Single(formats));
        Assert.Equal(mime, map[format]);
        Assert.False(map.ContainsKey(DataFormat.Text));
    }

    [Fact]
    public void No_Offers_Produce_No_Formats()
    {
        var (formats, map) = WaylandDataTransfer.BuildFormatMap([]);

        Assert.Empty(formats);
        Assert.Empty(map);
    }

    [Theory]
    [InlineData("日本時間")]
    [InlineData("中文 한국어")]
    [InlineData("aй日🌍b")]
    [InlineData("hello\r\nworld")]
    [InlineData(@"\E6\97\A5")]
    public void Text_Decoding_Preserves_Original_Utf8_Content(string text)
    {
        var result = WaylandDataTransferItem.ConvertData(DataFormat.Text, Encoding.UTF8.GetBytes(text));

        Assert.Equal(text, Assert.IsType<string>(result));
    }

    [Fact]
    public void Text_Preference_Selects_Original_Bytes_Instead_Of_Escaped_Plain_Text()
    {
        var (_, map) = WaylandDataTransfer.BuildFormatMap(["text/plain", "text/plain;charset=utf-8"]);
        // Model a source that offers escaped ASCII and the original UTF-8 as separate payloads.
        var bytes = map[DataFormat.Text] == "text/plain"
            ? Encoding.ASCII.GetBytes(@"\E6\97\A5\E6\9C\AC\E6\99\82\E9\96\93")
            : Encoding.UTF8.GetBytes("日本時間");

        Assert.Equal("日本時間", Assert.IsType<string>(WaylandDataTransferItem.ConvertData(DataFormat.Text, bytes)));
    }
}
