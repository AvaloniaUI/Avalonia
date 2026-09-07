using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Win32.Input;
using Xunit;
using NativeMethods = Avalonia.Win32.Interop.UnmanagedMethods;

namespace Avalonia.IntegrationTests.Win32;

/// <summary>
/// Drives the input method with the messages an IME sends, against the client of a real text box. The composition
/// itself is scripted, because the system only holds one while an IME is active.
/// </summary>
public sealed class Imm32InputMethodTests : IDisposable
{
    private readonly ScriptedInputMethod _inputMethod = new();
    private Window? _window;

    public void Dispose()
    {
        _inputMethod.SetClient(null);
        _window?.Close();
    }

    [Theory]
    [InlineData(TextInputContentType.Password, false)]
    [InlineData(TextInputContentType.Pin, false)]
    [InlineData(TextInputContentType.Normal, true)]
    public async Task Sensitive_Text_Is_Not_Handed_To_The_Ime(TextInputContentType contentType, bool isSensitive)
    {
        var textBox = await CreateTextBoxAsync("secret");
        _inputMethod.SetOptions(new TextInputOptions { ContentType = contentType, IsSensitive = isSensitive });
        _inputMethod.SetClient(GetClient(textBox));

        Assert.False(_inputMethod.HandleImeRequest(NativeMethods.IMR_RECONVERTSTRING, IntPtr.Zero, out var reconvert));
        Assert.False(_inputMethod.HandleImeRequest(NativeMethods.IMR_DOCUMENTFEED, IntPtr.Zero, out var feed));
        Assert.Equal(IntPtr.Zero, reconvert);
        Assert.Equal(IntPtr.Zero, feed);
    }

    [Fact]
    public async Task Text_Is_Available_Again_After_Leaving_A_Sensitive_Field()
    {
        var textBox = await CreateTextBoxAsync("plain");
        _inputMethod.SetOptions(new TextInputOptions { IsSensitive = true });
        _inputMethod.SetOptions(new TextInputOptions());
        _inputMethod.SetClient(GetClient(textBox));

        Assert.Equal("plain", RequestReconversion().Text);
    }

    [Fact]
    public async Task Composition_Replaces_The_Confirmed_Reconversion_Target()
    {
        var textBox = await CreateTextBoxAsync("one two three");
        _inputMethod.SetClient(GetClient(textBox));
        textBox.CaretIndex = 5;

        Confirm(4, 3);
        Compose("2");

        Assert.Equal("one 2 three", textBox.Text);
    }

    [Fact]
    public async Task Asking_For_The_Document_Again_Keeps_The_Confirmed_Reconversion_Target()
    {
        var textBox = await CreateTextBoxAsync("one two three");
        _inputMethod.SetClient(GetClient(textBox));
        textBox.CaretIndex = 5;

        Confirm(4, 3);
        RequestReconversion();
        Compose("2");

        Assert.Equal("one 2 three", textBox.Text);
    }

    [Fact]
    public async Task Moving_The_Caret_Drops_The_Confirmed_Reconversion_Target()
    {
        var textBox = await CreateTextBoxAsync("one two three");
        _inputMethod.SetClient(GetClient(textBox));
        textBox.CaretIndex = 5;

        Confirm(4, 3);
        textBox.CaretIndex = 13;
        Compose("!");

        Assert.Equal("one two three!", textBox.Text);
    }

    [Fact]
    public async Task Changing_The_Text_Drops_The_Confirmed_Reconversion_Target()
    {
        var textBox = await CreateTextBoxAsync("one two three");
        _inputMethod.SetClient(GetClient(textBox));
        textBox.CaretIndex = 0;

        Confirm(4, 3);
        textBox.Text = "one two three four";
        Compose("!");

        Assert.Equal("!one two three four", textBox.Text);
    }

    [Fact]
    public async Task Confirming_After_The_Client_Changed_Is_Refused()
    {
        var first = await CreateTextBoxAsync("first");
        var second = new TextBox { Text = "second" };
        ((StackPanel)first.Parent!).Children.Add(second);
        second.ApplyTemplate();

        _inputMethod.SetClient(GetClient(first));
        RequestReconversion();
        _inputMethod.SetClient(GetClient(second));

        Assert.Equal(IntPtr.Zero, Confirm(0, 3, request: false));
        Compose("x");
        Assert.Equal("xsecond", second.Text);
    }

    [Fact]
    public async Task Reconversion_Does_Not_Keep_A_Previous_Client_Alive()
    {
        var reference = await RequestReconversionOfTemporaryClientAsync();

        for (var i = 0; i < 10 && reference.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.False(reference.IsAlive);
    }

    [Fact]
    public async Task Starting_A_Composition_Keeps_The_Text_Of_An_Unfinished_One()
    {
        var textBox = await CreateTextBoxAsync("");
        _inputMethod.SetClient(GetClient(textBox));

        Compose("abc");
        Compose("d");

        Assert.Equal("abcd", textBox.Text);
    }

    [Fact]
    public async Task Clause_Attributes_Without_A_New_String_Update_The_Decorations()
    {
        var textBox = await CreateTextBoxAsync("");
        var client = GetClient(textBox);
        _inputMethod.SetClient(client);

        Compose("abcd", 2, 2, 2, 2);
        _inputMethod.Attributes = [1, 1, 2, 2];
        _inputMethod.HandleComposition(IntPtr.Zero, (IntPtr)NativeMethods.GCS.GCS_COMPATTR, 0);

        Assert.Equal(
            [TextInputDecorationKind.ConvertedTarget, TextInputDecorationKind.Converted],
            ((IStructuredTextInput)client).InputDecorations.Select(x => x.Kind));
    }

    [Fact]
    public async Task Clause_Decorations_End_With_A_Composition_Cut_By_The_Length_Limit()
    {
        var textBox = await CreateTextBoxAsync("tail");
        textBox.MaxLength = 6;
        var client = GetClient(textBox);
        var structured = (IStructuredTextInput)client;
        _inputMethod.SetClient(client);

        Compose("abcd", 1, 1, 2, 2);

        Assert.Equal("abtail", textBox.Text);
        var decoration = Assert.Single(structured.InputDecorations);
        Assert.Equal("ab", structured.Document.GetText(decoration.Range));
    }

    [Fact]
    public async Task Reconversion_Of_A_Long_Document_Hands_Over_The_Text_Around_The_Selection()
    {
        // Emoji on both sides put a surrogate pair on any cut, whichever parity it has.
        var before = string.Concat(Enumerable.Repeat("\U0001F600", 10_000)) + "x";
        var after = "y" + string.Concat(Enumerable.Repeat("\U0001F600", 10_000));
        var textBox = await CreateTextBoxAsync(before + "word" + after);
        _inputMethod.SetClient(GetClient(textBox));
        textBox.SelectionStart = before.Length;
        textBox.SelectionEnd = before.Length + 4;

        var (text, start, length) = RequestReconversion();

        Assert.InRange(text.Length, 5, 4096);
        Assert.Equal("word", text.Substring(start, length));
        Assert.False(char.IsLowSurrogate(text[0]));
        Assert.False(char.IsHighSurrogate(text[^1]));

        Confirm(start, length);
        Compose("W");
        Assert.Equal(before + "W" + after, textBox.Text);
    }

    private async Task<WeakReference> RequestReconversionOfTemporaryClientAsync()
    {
        var textBox = await CreateTextBoxAsync("text");
        var client = GetClient(textBox);
        _inputMethod.SetClient(client);
        Confirm(0, 4);
        _inputMethod.SetClient(null);
        _window!.Close();
        _window = null;
        return new WeakReference(client);
    }

    private async Task<TextBox> CreateTextBoxAsync(string text)
    {
        var textBox = new TextBox { Text = text };
        _window = new Window { Width = 300, Height = 150, Content = new StackPanel { Children = { textBox } } };
        _window.Show();
        await _window.WhenLoadedAsync();
        return textBox;
    }

    private static TextInputMethodClient GetClient(TextBox textBox)
    {
        var request = new TextInputMethodClientRequestedEventArgs
        {
            RoutedEvent = InputElement.TextInputMethodClientRequestedEvent
        };
        textBox.RaiseEvent(request);
        return request.Client!;
    }

    private void Compose(string text, params byte[] attributes)
    {
        _inputMethod.HandleCompositionStart();
        _inputMethod.Text = text;
        _inputMethod.Attributes = attributes;
        _inputMethod.HandleComposition(IntPtr.Zero, (IntPtr)NativeMethods.GCS.GCS_COMPSTR, 0);
    }

    private (string Text, int Start, int Length) RequestReconversion()
    {
        Assert.True(_inputMethod.HandleImeRequest(NativeMethods.IMR_RECONVERTSTRING, IntPtr.Zero, out var size));

        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.WriteInt32(buffer, (int)size);
            Assert.True(_inputMethod.HandleImeRequest(NativeMethods.IMR_RECONVERTSTRING, buffer, out _));

            var reconv = Marshal.PtrToStructure<NativeMethods.RECONVERTSTRING>(buffer);
            return (Marshal.PtrToStringUni(buffer + (int)reconv.dwStrOffset, (int)reconv.dwStrLen),
                (int)reconv.dwCompStrOffset / sizeof(char), (int)reconv.dwCompStrLen);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private IntPtr Confirm(int start, int length, bool request = true)
    {
        if (request)
            RequestReconversion();

        var buffer = Marshal.AllocHGlobal(Marshal.SizeOf<NativeMethods.RECONVERTSTRING>());
        try
        {
            Marshal.StructureToPtr(new NativeMethods.RECONVERTSTRING
            {
                dwStrLen = (uint)(start + length),
                dwCompStrOffset = (uint)(start * sizeof(char)),
                dwCompStrLen = (uint)length
            }, buffer, false);
            Assert.True(_inputMethod.HandleImeRequest(
                NativeMethods.IMR_CONFIRMRECONVERTSTRING, buffer, out var result));
            return result;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private sealed class ScriptedInputMethod : Imm32InputMethod
    {
        public string? Text { get; set; }

        public byte[]? Attributes { get; set; }

        public override string? GetCompositionString(NativeMethods.GCS flag) => Text;

        protected override byte[]? GetCompositionAttributes() => Attributes;
    }
}
