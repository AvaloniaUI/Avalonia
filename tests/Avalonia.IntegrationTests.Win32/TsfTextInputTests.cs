using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.Win32;
using Avalonia.Win32.Input;
using Avalonia.Win32.Input.Tsf;
using MicroCom.Runtime;
using Xunit;

namespace Avalonia.IntegrationTests.Win32;

/// <summary>
/// Drives a text box through the Text Services Framework of the system, with edit sessions like those of a text
/// service.
/// </summary>
public sealed class TsfTextInputTests : IDisposable
{
    private readonly Imm32InputMethod _inputMethod = new();
    private readonly List<string?> _inputs = [];
    private TextService? _service;
    private TextInputMethodClient? _client;
    private TextInputOptions _options = new();
    private Window? _window;

    public TsfTextInputTests() => Win32Platform.Options.UseTsfTextInput = true;

    public void Dispose()
    {
        _service?.Dispose();
        Focus(null, null);
        _window?.Close();
        TsfThreadManager.Existing?.Dispose();
        Win32Platform.Options.UseTsfTextInput = false;
    }

    [Theory]
    [InlineData(TextInputContentType.Password, false)]
    [InlineData(TextInputContentType.Pin, false)]
    [InlineData(TextInputContentType.Normal, true)]
    public async Task Sensitive_Text_Is_Not_Readable(TextInputContentType contentType, bool isSensitive)
    {
        var textBox = await CreateAsync(new TextBox { Text = "secret" });
        Focus(textBox, new TextInputOptions { ContentType = contentType, IsSensitive = isSensitive });

        Assert.Equal("", _service!.ReadDocument());
    }

    [Fact]
    public async Task Sensitive_Text_Stays_Unreadable_While_The_Focus_Moves()
    {
        var first = await CreateAsync(new TextBox { Text = "first" });
        var secret = AddSibling(first, new TextBox { Text = "secret" });
        var last = AddSibling(first, new TextBox { Text = "last" });

        Focus(first, new TextInputOptions());
        Assert.Equal("first", _service!.ReadDocument());

        Focus(secret, new TextInputOptions { ContentType = TextInputContentType.Password });
        Assert.Equal("", _service.ReadDocument());

        // The options of the next field arrive while the sensitive one is still attached.
        _inputMethod.SetOptions(new TextInputOptions());
        Assert.Equal("", _service.ReadDocument());

        Focus(last, new TextInputOptions());
        Assert.Equal("last", _service.ReadDocument());
    }

    [Fact]
    public async Task Text_Inserted_Without_A_Composition_Is_Text_Input()
    {
        var textBox = await CreateAndFocusAsync(new TextBox { Text = "ab", CaretIndex = 1 });

        _service!.Edit(ec => _service.InsertAtSelection(ec, "x"));

        Assert.Equal("axb", textBox.Text);
        Assert.Equal(["x"], _inputs);
        Assert.Equal(2, textBox.CaretIndex);
        Assert.Equal("axb", _service.ReadDocument());
        Assert.Null(((IStructuredTextInput)_client!).CompositionRange);
    }

    [Fact]
    public async Task Rejected_Insertion_Restores_The_Text()
    {
        var textBox = await CreateAndFocusAsync(new TextBox { Text = "abc" });
        textBox.SelectionStart = 1;
        textBox.SelectionEnd = 2;
        textBox.AddHandler(InputElement.TextInputEvent, (_, e) => e.Handled = true, RoutingStrategies.Tunnel);

        _service!.Edit(ec => _service.InsertAtSelection(ec, "x"));

        Assert.Equal("abc", textBox.Text);
        Assert.Equal("abc", _service.ReadDocument());
    }

    [Fact]
    public async Task Deleting_Without_A_Composition_Edits_The_Text()
    {
        var textBox = await CreateAndFocusAsync(new TextBox { Text = "abc" });

        _service!.Edit(ec => _service.SetText(ec, _service.CreateRange(ec, 1, 1), ""));

        Assert.Equal("ac", textBox.Text);
        Assert.Empty(_inputs);
    }

    [Fact]
    public async Task Composition_Over_Text_Inserted_In_The_Same_Session_Is_Raised_Once()
    {
        var textBox = await CreateAndFocusAsync(new TextBox());

        _service!.Edit(ec => _service.StartComposition(ec, _service.InsertAtSelection(ec, "a")));
        Assert.Empty(_inputs);
        _service.Edit(ec => _service.SetCompositionText(ec, "ab"));
        Assert.Empty(_inputs);
        Assert.Equal("ab", CompositionText());
        _service.Edit(_service.EndComposition);

        Assert.Equal("ab", textBox.Text);
        Assert.Equal(["ab"], _inputs);

        textBox.Undo();
        Assert.Equal("", textBox.Text ?? "");
    }

    [Theory]
    [InlineData("")]
    [InlineData("xyabc")]
    [InlineData("xabc")]
    [InlineData("abcxy")]
    [InlineData("abcy")]
    [InlineData("yabcx")]
    [InlineData("xabcy!")]
    public async Task Changing_The_Text_Ends_The_Composition_Of_The_Service(string text)
    {
        var textBox = await CreateAndFocusAsync(new TextBox { Text = "xy", CaretIndex = 1 });
        Compose("abc");
        Assert.True(_service!.HasComposition);

        textBox.Text = text;
        Dispatcher.UIThread.RunJobs();

        Assert.False(_service.HasComposition);
        Assert.Equal(text, textBox.Text ?? "");
        Assert.Null(CompositionText());
        Assert.Empty(_inputs);

        textBox.CaretIndex = 0;
        Compose("d");
        Assert.Equal("d" + text, textBox.Text);
        Assert.Equal("d", CompositionText());
    }

    [Theory]
    [InlineData("")]
    [InlineData("xabcy!")]
    public async Task Edit_Before_A_Requested_Reset_Does_Not_Bring_The_Composition_Back(string text)
    {
        var textBox = await CreateAndFocusAsync(new TextBox { Text = "xy", CaretIndex = 1 });
        Compose("abc");

        textBox.Text = text;
        _service!.TryEdit(ec => _service.SetCompositionText(ec, "abcd"));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(text, textBox.Text ?? "");
        Assert.Null(CompositionText());
        Assert.False(_service.HasComposition);
    }

    [Theory]
    [InlineData("")]
    [InlineData("other")]
    [InlineData("xabcy!")]
    public async Task Handler_That_Rewrites_The_Composed_Text_Ends_The_Composition(string text)
    {
        var textBox = await CreateAndFocusAsync(new TextBox { Text = "xy", CaretIndex = 1 });
        textBox.TextChanging += (_, _) =>
        {
            if (textBox.Text == "xabcy")
                textBox.Text = text;
        };

        Compose("abc");
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(text, textBox.Text ?? "");
        Assert.Null(CompositionText());
        Assert.False(_service!.HasComposition);
        Assert.Equal(text, _service.ReadDocument());
    }

    [Fact]
    public async Task Requested_Reset_Ends_The_Composition()
    {
        var textBox = await CreateAndFocusAsync(new TextBox { Text = "xy", CaretIndex = 1 });
        Compose("abc");

        OnResetRequested(null, EventArgs.Empty);
        Dispatcher.UIThread.RunJobs();

        Assert.Null(CompositionText());
        Assert.False(_service!.HasComposition);
        Assert.Equal(textBox.Text, _service.ReadDocument());
    }

    [Fact]
    public async Task Clause_Committed_Early_Is_Text_Input()
    {
        var textBox = await CreateAndFocusAsync(new TextBox { Text = "xy", CaretIndex = 1 });
        Compose("abcd");

        _service!.Edit(ec => _service.ShiftCompositionStart(ec, 3));

        Assert.Equal("xabcdy", textBox.Text);
        Assert.Equal(["ab"], _inputs);
        Assert.Equal("cd", CompositionText());

        _service.Edit(ec => _service.SetCompositionText(ec, "CD"));
        _service.Edit(_service.EndComposition);
        Assert.Equal("xabCDy", textBox.Text);
        Assert.Equal(["ab", "CD"], _inputs);
        Assert.Equal("xabCDy", _service.ReadDocument());
    }

    [Fact]
    public async Task Next_Composition_In_The_Same_Session_Starts_Behind_The_Committed_One()
    {
        var textBox = await CreateAndFocusAsync(new TextBox { Text = "xy", CaretIndex = 1 });
        Compose("ab");

        _service!.Edit(ec =>
        {
            _service.EndComposition(ec);
            _service.StartComposition(ec, _service.CreateRange(ec, 3, 0));
            _service.SetCompositionText(ec, "c");
        });

        Assert.Equal("xabcy", textBox.Text);
        Assert.Equal(["ab"], _inputs);
        Assert.Equal("c", CompositionText());
        Assert.Equal("c", _service.ReadComposition());

        _service.Edit(_service.EndComposition);
        Assert.Equal(["ab", "c"], _inputs);
        Assert.Equal("xabcy", textBox.Text);
    }

    [Fact]
    public async Task Next_Composition_In_The_Same_Session_Can_Start_Elsewhere()
    {
        var textBox = await CreateAndFocusAsync(new TextBox { Text = "xy", CaretIndex = 1 });
        Compose("ab");

        _service!.Edit(ec =>
        {
            _service.EndComposition(ec);
            _service.StartComposition(ec, _service.CreateRange(ec, 0, 0));
            _service.SetCompositionText(ec, "c");
        });

        Assert.Equal("cxaby", textBox.Text);
        Assert.Equal(["ab"], _inputs);
        Assert.Equal("c", CompositionText());
    }

    [Fact]
    public async Task Marking_Existing_Text_Is_Not_Text_Input()
    {
        var textBox = await CreateAndFocusAsync(new TextBox { Text = "abcd" });

        _service!.Edit(ec => _service.StartComposition(ec, _service.CreateRange(ec, 0, 4)));
        _service.Edit(ec => _service.ShiftCompositionStart(ec, 2));
        Assert.Equal("cd", CompositionText());
        _service.Edit(_service.EndComposition);

        Assert.Equal("abcd", textBox.Text);
        Assert.Empty(_inputs);
    }

    [Fact]
    public async Task Failed_Association_Leaves_The_Client_To_Imm()
    {
        var textBox = await CreateAndFocusAsync(new TextBox { Text = "abc" });

        Assert.False(TsfThreadManager.Existing!.NotifyClient(IntPtr.Zero, null, _client, secure: false));
        Assert.False(TsfThreadManager.Existing!.NotifyClient(new IntPtr(0x7FFFFFF0), null, _client, secure: false));
    }

    [Fact]
    public async Task Rest_Of_A_Committed_Composition_Is_Text_Input_Without_Another_Edit()
    {
        var textBox = await CreateAndFocusAsync(new TextBox());
        Compose("abcd");

        _service!.Edit(ec => _service.ShiftCompositionStart(ec, 2));
        _service.Edit(_service.EndComposition);

        Assert.Equal("abcd", textBox.Text);
        Assert.Equal(["ab", "cd"], _inputs);
    }

    [Fact]
    public async Task Rejecting_A_Clause_Committed_Early_Keeps_The_Rest()
    {
        var textBox = await CreateAndFocusAsync(new TextBox { Text = "xy", CaretIndex = 1 });
        textBox.AddHandler(InputElement.TextInputEvent, (_, e) => e.Handled = e.Text == "ab", RoutingStrategies.Tunnel);
        Compose("abcd");

        _service!.Edit(ec => _service.ShiftCompositionStart(ec, 3));

        Assert.Equal("xcdy", textBox.Text);
        Assert.Equal("cd", CompositionText());
        Assert.Equal("xcdy", _service.ReadDocument());
        Assert.Equal("cd", _service.ReadComposition());
    }

    [Theory]
    [InlineData("ac")]
    [InlineData("cb")]
    [InlineData("ab")]
    [InlineData("abab")]
    public async Task Insertion_Answers_The_Range_Of_The_Inserted_Text(string text)
    {
        var textBox = await CreateAndFocusAsync(new TextBox { Text = "xaby" });
        textBox.SelectionStart = 1;
        textBox.SelectionEnd = 3;
        string? inserted = null;

        _service!.Edit(ec => inserted = _service.GetText(ec, _service.InsertAtSelection(ec, text)));

        Assert.Equal(text, inserted);
        Assert.Equal("x" + text + "y", textBox.Text);
    }

    [Fact]
    public async Task Moved_Text_Is_Reported_As_A_Layout_Change()
    {
        var textBox = await CreateAndFocusAsync(new TextBox { Text = "abc" });
        await Task.Delay(50, TestContext.Current.CancellationToken);
        var before = _service!.LayoutChanges;

        _window!.Position += new PixelVector(20, 10);
        Dispatcher.UIThread.RunJobs();
        Assert.True(_service.LayoutChanges > before);

        before = _service.LayoutChanges;
        _inputMethod.SetCursorRect(new Rect(1, 2, 3, 4));
        Dispatcher.UIThread.RunJobs();
        Assert.True(_service.LayoutChanges > before);
    }

    [Fact]
    public async Task Composition_In_A_Masked_Box_Can_Be_Read_Back()
    {
        var textBox = await CreateAndFocusAsync(new MaskedTextBox { Mask = "0000", Text = "", CaretIndex = 0 });

        Compose("1");
        Assert.Equal("1", _service!.ReadComposition());
        Assert.Equal("1___", textBox.Text);

        _service.Edit(ec => _service.SetCompositionText(ec, "12"));
        Assert.Equal("12", _service.ReadComposition());
        Assert.Equal("12__", textBox.Text);
        Assert.Equal("12__", _service.ReadDocument());

        _service.Edit(ec => _service.SetCompositionText(ec, "3"));
        Assert.Equal("3", _service.ReadComposition());
        Assert.Equal("3___", textBox.Text);

        _service.Edit(_service.EndComposition);
        Assert.Equal("3___", textBox.Text);
        Assert.Equal(1, textBox.CaretIndex);
        Assert.False(_service.HasComposition);
    }

    [Fact]
    public async Task Composition_Cut_By_The_Length_Limit_Is_Reported()
    {
        var textBox = await CreateAndFocusAsync(new TextBox { Text = "tail", MaxLength = 6, CaretIndex = 0 });

        Compose("abcd");

        Assert.Equal("abtail", textBox.Text);
        Assert.Equal("abtail", _service!.ReadDocument());
        Assert.Equal("ab", _service.ReadComposition());
    }

    private string? CompositionText()
    {
        var client = (IStructuredTextInput)_client!;
        return client.CompositionRange is { } range ? client.Document.GetText(range) : null;
    }

    private void Compose(string text) => _service!.Edit(ec =>
    {
        _service.StartComposition(ec, _service.GetSelection(ec));
        _service.SetCompositionText(ec, text);
    });

    private async Task<T> CreateAsync<T>(T textBox) where T : TextBox
    {
        textBox.AddHandler(InputElement.TextInputEvent, (_, e) => _inputs.Add(e.Text), RoutingStrategies.Tunnel);
        _window = new Window { Width = 300, Height = 150, Content = new StackPanel { Children = { textBox } } };
        _window.Show();
        await _window.WhenLoadedAsync();
        _inputMethod.SetLanguageAndWindow((WindowImpl)_window.PlatformImpl!, _window.TryGetPlatformHandle()!.Handle, 0);
        return textBox;
    }

    private async Task<T> CreateAndFocusAsync<T>(T textBox) where T : TextBox
    {
        await CreateAsync(textBox);
        Focus(textBox, new TextInputOptions());
        return textBox;
    }

    private static TextBox AddSibling(TextBox textBox, TextBox sibling)
    {
        ((StackPanel)textBox.Parent!).Children.Add(sibling);
        sibling.ApplyTemplate();
        return sibling;
    }

    // Does what the input method manager does when the focus changes.
    private void Focus(TextBox? textBox, TextInputOptions? options)
    {
        if (_client is not null)
        {
            _client.ResetRequested -= OnResetRequested;
            _inputMethod.Reset();
        }

        _client = null;

        if (textBox is null)
        {
            _inputMethod.SetClient(null);
            return;
        }

        var request = new TextInputMethodClientRequestedEventArgs
        {
            RoutedEvent = InputElement.TextInputMethodClientRequestedEvent
        };
        textBox.RaiseEvent(request);
        _client = request.Client!;
        _client.ResetRequested += OnResetRequested;
        _options = options!;
        _inputMethod.SetOptions(_options);
        _inputMethod.SetClient(_client);
        Dispatcher.UIThread.RunJobs();
        _service ??= new TextService();
    }

    private void OnResetRequested(object? sender, EventArgs e)
    {
        _inputMethod.Reset();
        _inputMethod.SetOptions(_options);
        _inputMethod.SetClient(_client);
    }

    /// <summary>The part of a text service that edits the focused document.</summary>
    private sealed unsafe class TextService : IDisposable
    {
        private static readonly Guid s_insertAtSelectionId = new("55ce16ba-3014-41c1-9ceb-fade1446ac6c");
        private static readonly Guid s_layoutSinkId = new("2af2d06a-dd5b-4927-a0b4-54f19c91fade");

        private const uint SyncRead = 0x1 | 0x2;
        private const uint SyncReadWrite = 0x1 | 0x6;

        private readonly ITfThreadMgr _threadManager;
        private readonly ITfContext _context;
        private readonly uint _clientId;
        private readonly CallbackObject _layoutSink;
        private readonly CallbackObject _compositionSink = new((_, _) => { });
        private readonly uint _layoutSinkCookie;
        private IntPtr _composition;

        public TextService()
        {
            Assert.Equal(0, TF_GetThreadMgr(out var threadManager));
            _threadManager = MicroComRuntime.CreateProxyFor<ITfThreadMgr>(threadManager, true);

            uint clientId;
            Check(Slot(_threadManager, 3, &clientId));
            _clientId = clientId;

            using var document = _threadManager.Focus;
            _context = document.Top;

            _layoutSink = new CallbackObject((_, _) => LayoutChanges++);
            using var sink = MicroComRuntime.CreateProxyFor<IUnknown>(_layoutSink.Pointer, false);
            using var source = _context.QueryInterface<ITfSource>();
            var sinkId = s_layoutSinkId;
            _layoutSinkCookie = source.AdviseSink(&sinkId, sink);
        }

        public int LayoutChanges { get; private set; }

        public bool HasComposition
        {
            get
            {
                using var compositions = _context.QueryInterface<ITfContextComposition>();
                void* enumerator;
                compositions.EnumCompositions(new IntPtr(&enumerator));
                void* view = null;
                uint fetched = 0;
                ((delegate* unmanaged[Stdcall]<void*, uint, void**, uint*, int>)(*(void***)enumerator)[4])(
                    enumerator, 1, &view, &fetched);
                Release(view);
                Release(enumerator);
                return fetched != 0;
            }
        }

        public void Dispose()
        {
            ReleaseComposition();

            using (var source = _context.QueryInterface<ITfSource>())
                source.UnadviseSink(_layoutSinkCookie);

            _context.Dispose();
            _threadManager.Deactivate();
            _threadManager.Dispose();
        }

        public void Edit(Action<uint> edit) => Check(TryEdit(edit));

        // Runs an edit session, and returns what its edit failed with.
        public Exception? TryEdit(Action<uint> edit) => RunSession(edit, SyncReadWrite);

        private void Read(Action<uint> read) => Check(RunSession(read, SyncRead));

        private static void Check(Exception? error)
        {
            if (error is not null)
                throw new InvalidOperationException("The edit session failed.", error);
        }

        private Exception? RunSession(Action<uint> edit, uint flags)
        {
            Exception? error = null;
            var session = new CallbackObject((cookie, _) =>
            {
                try
                {
                    edit((uint)cookie);
                }
                catch (Exception exception)
                {
                    error = exception;
                }
            });

            int result;
            _context.RequestEditSession(_clientId, session.Pointer, flags, new IntPtr(&result));
            return error ?? Marshal.GetExceptionForHR(result);
        }

        public string ReadDocument()
        {
            string? text = null;
            Read(ec => text = GetText(ec, CreateRange(ec, 0, 1000)));
            return text!;
        }

        public string ReadComposition()
        {
            string? text = null;
            Read(ec => text = GetText(ec, GetCompositionRange()));
            return text!;
        }

        public ITfRange CreateRange(uint ec, int start, int length)
        {
            var range = _context.GetStart(ec);
            int moved;
            range.ShiftEnd(ec, start + length, new IntPtr(&moved), IntPtr.Zero);
            range.ShiftStart(ec, start, new IntPtr(&moved), IntPtr.Zero);
            return range;
        }

        public ITfRange GetSelection(uint ec)
        {
            var selection = default(Selection);
            uint fetched;
            _context.GetSelection(ec, TsfConstants.TF_DEFAULT_SELECTION, 1, new IntPtr(&selection), new IntPtr(&fetched));
            Assert.Equal(1u, fetched);
            return MicroComRuntime.CreateProxyFor<ITfRange>(selection.Range, true);
        }

        public string GetText(uint ec, ITfRange range)
        {
            using var copy = range.Clone();
            var buffer = stackalloc char[1000];
            uint length;
            copy.GetText(ec, 0, new IntPtr(buffer), 1000, new IntPtr(&length));
            return new string(buffer, 0, (int)length);
        }

        public void SetText(uint ec, ITfRange range, string text)
        {
            fixed (char* chars = text)
                range.SetText(ec, 0, new IntPtr(chars), text.Length);
        }

        public ITfRange InsertAtSelection(uint ec, string text)
        {
            var id = s_insertAtSelectionId;
            void* service;
            Check(Slot(_context, 0, &id, &service));
            void* range = null;
            fixed (char* chars = text)
            {
                var result = ((delegate* unmanaged[Stdcall]<void*, uint, uint, char*, int, void**, int>)(*(void***)service)[3])(
                    service, ec, 0, chars, text.Length, &range);
                Release(service);
                Check(result);
            }

            return MicroComRuntime.CreateProxyFor<ITfRange>(range, true);
        }

        public void StartComposition(uint ec, ITfRange range)
        {
            ReleaseComposition();
            using var compositions = _context.QueryInterface<ITfContextComposition>();
            void* composition = null;
            compositions.StartComposition(ec, range, _compositionSink.Pointer, new IntPtr(&composition));
            Assert.True(composition != null, "The composition was refused.");
            _composition = new IntPtr(composition);
        }

        public void SetCompositionText(uint ec, string text) => SetText(ec, GetCompositionRange(), text);

        public void ShiftCompositionStart(uint ec, int position)
        {
            using var range = CreateRange(ec, position, 0);
            Check(((delegate* unmanaged[Stdcall]<void*, uint, void*, int>)Method(_composition, 4))(
                (void*)_composition, ec, (void*)MicroComRuntime.GetNativeIntPtr(range)));
        }

        public void EndComposition(uint ec)
        {
            Check(((delegate* unmanaged[Stdcall]<void*, uint, int>)Method(_composition, 6))((void*)_composition, ec));
            ReleaseComposition();
        }

        private ITfRange GetCompositionRange()
        {
            void* range;
            Check(((delegate* unmanaged[Stdcall]<void*, void**, int>)Method(_composition, 3))((void*)_composition, &range));
            return MicroComRuntime.CreateProxyFor<ITfRange>(range, true);
        }

        private void ReleaseComposition()
        {
            Release((void*)_composition);
            _composition = IntPtr.Zero;
        }

        private static void* Method(IntPtr instance, int slot) => (*(void***)instance)[slot];

        private static int Slot(IUnknown unknown, int slot, void* argument)
        {
            var pointer = (void*)MicroComRuntime.GetNativeIntPtr(unknown);
            return ((delegate* unmanaged[Stdcall]<void*, void*, int>)(*(void***)pointer)[slot])(pointer, argument);
        }

        private static int Slot(IUnknown unknown, int slot, void* first, void* second)
        {
            var pointer = (void*)MicroComRuntime.GetNativeIntPtr(unknown);
            return ((delegate* unmanaged[Stdcall]<void*, void*, void*, int>)(*(void***)pointer)[slot])(pointer, first, second);
        }

        private static void Release(void* unknown)
        {
            if (unknown != null)
                Marshal.Release(new IntPtr(unknown));
        }

        private static void Check(int result) => Marshal.ThrowExceptionForHR(result);

        [DllImport("msctf.dll", ExactSpelling = true)]
        private static extern int TF_GetThreadMgr(out IntPtr threadManager);

        [StructLayout(LayoutKind.Sequential)]
        private struct Selection
        {
            public IntPtr Range;
            public TS_SELECTIONSTYLE Style;
        }
    }

    /// <summary>
    /// A COM object with a single method after those of IUnknown, which is what an edit session, a layout
    /// sink and a composition sink are. It lives as long as the process.
    /// </summary>
    private sealed unsafe class CallbackObject
    {
        private readonly Action<IntPtr, IntPtr> _callback;

        public CallbackObject(Action<IntPtr, IntPtr> callback)
        {
            _callback = callback;

            var memory = (void**)NativeMemory.Alloc(6, (nuint)sizeof(void*));
            memory[0] = memory + 2;
            memory[1] = (void*)GCHandle.ToIntPtr(GCHandle.Alloc(this));
            memory[2] = (delegate* unmanaged[Stdcall]<void*, Guid*, void**, int>)&QueryInterface;
            memory[3] = (delegate* unmanaged[Stdcall]<void*, uint>)&AddRef;
            memory[4] = (delegate* unmanaged[Stdcall]<void*, uint>)&AddRef;
            memory[5] = (delegate* unmanaged[Stdcall]<void*, IntPtr, IntPtr, IntPtr, int>)&Invoke;
            Pointer = new IntPtr(memory);
        }

        public IntPtr Pointer { get; }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int QueryInterface(void* self, Guid* id, void** result)
        {
            *result = self;
            return 0;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static uint AddRef(void* self) => 1;

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static int Invoke(void* self, IntPtr first, IntPtr second, IntPtr third)
        {
            ((CallbackObject)GCHandle.FromIntPtr(new IntPtr(((void**)self)[1])).Target!)._callback(first, second);
            return 0;
        }
    }
}
