#nullable enable

using System;
using System.Collections.Generic;
using System.Text;
using Avalonia.Input.TextInput;
using Xunit;

namespace Avalonia.Base.UnitTests.Input.TextInput;

public class TextDocumentTests
{
    [Fact]
    public void Plain_Document_Follows_Its_Store()
    {
        var store = new StringTextStore("Hello world");
        var document = new PlainTextDocument(store);
        using var world = document.TrackRange(document.GetRange(6, 11));
        string? inserted = null;
        document.TextChanged += (_, e) => inserted = document.GetText(e.Inserted);

        store.Replace(0, 5, "Goodbye");

        Assert.Equal("Goodbye", inserted);
        Assert.Equal("Goodbye world", document.GetText(document.DocumentRange));
        Assert.Equal("world", document.GetText(world));
        Assert.Equal((8, 13), document.GetOffsets(world));
    }

    [Fact]
    public void Plain_Document_Works_Over_A_Custom_Store()
    {
        var store = new BuilderStore("one two");
        var document = new PlainTextDocument(store);
        var scope = document.GetLinearScope(document.DocumentStart);
        var changes = new List<LinearTextChange>();
        scope.TextChanged += (_, e) => changes.Add(e);

        store.Insert(3, " and");

        Assert.Equal([new LinearTextChange(3, 0, 4)], changes);
        Assert.Equal(4, document.GetOffset(document.GetPosition(document.DocumentStart, TextUnit.Word, 1)));
        Assert.Equal("and ", document.GetText(document.GetRangeEnclosing(document.GetPosition(5), TextUnit.Word)));
    }

    [Fact]
    public void Two_Views_Can_Share_A_Document()
    {
        var document = new PlainTextDocument(new StringTextStore("abc"));

        Assert.Same(document.GetLinearScope(document.DocumentStart), document.GetLinearScope(document.DocumentEnd));
        Assert.Equal(document.GetPosition(1), document.GetPosition(1));
    }

    [Theory]
    [InlineData(TextUnit.Document)]
    [InlineData(TextUnit.Page)]
    [InlineData(TextUnit.Format)]
    public void Units_Above_The_Paragraph_Cover_The_Whole_Text(TextUnit unit)
    {
        var document = new PlainTextDocument(new StringTextStore("one\ntwo\nthree"));

        Assert.Equal((0, 13), document.GetOffsets(document.GetRangeEnclosing(document.GetPosition(5), unit)));
        Assert.Equal(13, document.GetOffset(document.GetPosition(document.GetPosition(5), unit, 1)));
        Assert.Equal(0, document.GetOffset(document.GetPosition(document.GetPosition(5), unit, -1)));
    }

    private sealed class BuilderStore(string text) : ITextStore
    {
        private readonly StringBuilder _text = new(text);

        public int Length => _text.Length;

        public event EventHandler<LinearTextChange>? Changed;

        public string GetText(int start, int length) => _text.ToString(start, length);

        public void Insert(int offset, string text)
        {
            _text.Insert(offset, text);
            Changed?.Invoke(this, new LinearTextChange(offset, 0, text.Length));
        }
    }
}
