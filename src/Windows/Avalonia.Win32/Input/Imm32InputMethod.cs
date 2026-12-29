using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Input.TextInput;
using Avalonia.Logging;
using Avalonia.Threading;
using Avalonia.Win32.Input.Tsf;

using static Avalonia.Win32.Interop.UnmanagedMethods;

namespace Avalonia.Win32.Input
{
    /// <summary>
    /// A Windows input method editor based on Windows Input Method Manager (IMM32).
    /// </summary>
    internal class Imm32InputMethod : ITextInputMethodImpl
    {
        public IntPtr Hwnd { get; private set; }
        private IntPtr _currentHimc;
        private WindowImpl? _parent;

        private Imm32CaretManager _caretManager;

        private ushort _langId;
        private const int CaretMargin = 1;

        private bool _ignoreComposition;

        // How much text on each side of the selection a reconversion string carries.
        private const int ReconversionContextLength = 1024;

        // The client and scope the last reconversion string was written from and where the string starts in
        // that scope, so the range the IME confirms maps back to positions, and the target it confirmed,
        // held until the composition actually starts.
        private IStructuredTextInput? _reconversionClient;
        private ILinearTextScope? _reconversionScope;
        private int _reconversionOffset;
        private ITrackedTextRange? _pendingReconversion;
        private bool _isSensitive;
        private TextInputContentType _contentType;

        // The focused client is routed to the TSF text store instead of IMM.
        private bool _tsfOwnsFocus;
        private int? _compositionCursorPosition;

        public TextInputMethodClient? Client { get; private set; }

        [MemberNotNullWhen(true, nameof(Client))]
        public bool IsActive => Client != null;

        public bool IsComposing { get; set; }

        public bool ShowCompositionWindow => false;

        public string? Composition { get; internal set; }

        public void CreateCaret()
        {
            _caretManager.TryCreate(Hwnd);
        }

        public void EnableImm()
        {
            var himc = ImmGetContext(Hwnd);

            if(himc == IntPtr.Zero)
            {
                himc = ImmCreateContext();
            }

            if(himc != _currentHimc)
            {
                if(_currentHimc != IntPtr.Zero)
                {
                    DisableImm();
                }

                ImmAssociateContext(Hwnd, himc);

                ImmReleaseContext(Hwnd, himc);

                _currentHimc = himc;

                _caretManager.TryCreate(Hwnd);
            }
        }

        public void DisableImm()
        {
            _caretManager.TryDestroy();

            Reset();

            ImmAssociateContext(Hwnd, IntPtr.Zero);

            _caretManager.TryDestroy();

            _currentHimc = IntPtr.Zero;
        }

        public void SetLanguageAndWindow(WindowImpl parent, IntPtr hwnd, IntPtr HKL)
        {
            Hwnd = hwnd;
            _parent = parent;

            var langId = PRIMARYLANGID(LGID(HKL));

            // Under TSF ownership the window deliberately has no IMM context, so a layout
            // change must not re-associate one.
            if (IsActive && !_tsfOwnsFocus)
            {
                if (langId != _langId)
                {
                    DisableImm();
                    EnableImm();
                }
            }

            _langId = langId;
        }

        public void ClearLanguageAndWindow()
        {
            // The window is going away: release its TSF association (when one exists)
            // alongside the IMM context.
            TsfThreadManager.Existing?.NotifyWindowDestroyed(Hwnd);

            _tsfOwnsFocus = false;

            DisableImm();
            ClearReconversion();

            Hwnd = IntPtr.Zero;
            _parent = null;
            Client = null;
            _langId = 0;

            IsComposing = false;
            _compositionCursorPosition = null;
        }

        //Dependant on CurrentThread. When Avalonia will support Multiple Dispatchers -
        //every Dispatcher should have their own InputMethod.
        public static Imm32InputMethod Current { get; } = new();

        public void Reset()
        {
            _compositionCursorPosition = null;

            Dispatcher.UIThread.Post(() =>
            {
                var himc = ImmGetContext(Hwnd);

                if (himc != IntPtr.Zero)
                {
                    if (IsComposing)
                    {
                        _ignoreComposition = true;
                    }

                    if (_parent != null)
                    {
                        _parent._ignoreWmChar = true;
                    }

                    ImmNotifyIME(himc, NI_COMPOSITIONSTR, CPS_COMPLETE, 0);

                    ImmReleaseContext(Hwnd, himc);

                    IsComposing = false;

                    Composition = null;
                    _compositionCursorPosition = null;
                }
            });
        }

        public void SetClient(TextInputMethodClient? client)
        {
            ClearReconversion();

            if(Client != null)
            {
                Composition = null;
                _compositionCursorPosition = null;

                Client.DeliverComposition(null, null);
            }

            Client = client;

            // The focus router: with the experimental TSF integration active, a structured
            // client is driven through the TSF text store and the window keeps no IMM
            // context, so CUAS cannot deliver the same composition a second time through
            // WM_IME_* messages. Every other client is routed to IMM, and so is one that
            // TSF could not take.
            var tsfOwnsFocus = false;

            if (TsfThreadManager.Current is { } tsfManager)
            {
                // Published before TSF gets the focus, because the text service looks at the scope then.
                // Any other client must not inherit the scope of a previous one (e.g. Password).
                TsfInputScope.Apply(
                    Hwnd, client is IStructuredTextInput ? _contentType : TextInputContentType.Normal);

                tsfOwnsFocus = tsfManager.NotifyClient(Hwnd, _parent, client, _isSensitive);
            }

            _tsfOwnsFocus = tsfOwnsFocus;

            Dispatcher.UIThread.Post(() =>
            {
                if (tsfOwnsFocus)
                {
                    // Completes any in-flight IMM composition (Reset inside) before the
                    // context is dropped, then TSF alone drives this focus.
                    DisableImm();
                }
                else if (IsActive)
                {
                    EnableImm();
                }
                else
                {
                    // A renderer process have moved its input focus to a password input
                    // when there is an ongoing composition, e.g. a user has clicked a
                    // mouse button and selected a password input while composing a text.
                    // For this case, we have to complete the ongoing composition and
                    // clean up the resources attached to this object BEFORE DISABLING THE IME.

                    DisableImm();
                }
            });
        }

        public void SetCursorRect(Rect rect)
        {
            var focused = GetActiveWindow() == Hwnd;

            if (!focused)
            {
                return;
            }

            if (_tsfOwnsFocus)
            {
                TsfThreadManager.Existing?.NotifyLayoutChange(Hwnd);
                return;
            }

            Dispatcher.UIThread.Post(() =>
            {
                var himc = ImmGetContext(Hwnd);

                if (himc == IntPtr.Zero)
                {
                    return;
                }

                MoveImeWindow(rect, himc);

                ImmReleaseContext(Hwnd, himc);
            });
        }
        
        // see: https://chromium.googlesource.com/experimental/chromium/src/+/bf09a5036ccfb77d2277247c66dc55daf41df3fe/chrome/browser/ime_input.cc
        // see: https://engine.chinmaygarde.com/window__win32_8cc_source.html
        private void MoveImeWindow(Rect rect, IntPtr himc)
        {
            var p1 = rect.TopLeft;
            var p2 = rect.BottomRight;
            var s = _parent?.DesktopScaling ?? 1;
            var (x1, y1, x2, y2) = ((int) (p1.X * s), (int) (p1.Y * s), (int) (p2.X * s), (int) (p2.Y * s));

            _caretManager.TryMove(x2, y2);

            if (ShowCompositionWindow)
            {
                ConfigureCompositionWindow(x1, y1, himc, y2 - y1);
                // Don't need to set the position of candidate window.
                return;
            }

            if (_langId == LANG_KO)
            {
                // Chinese IMEs and Japanese IMEs require the upper-left corner of
                // the caret to move the position of their candidate windows.
                // On the other hand, Korean IMEs require the lower-left corner of the
                // caret to move their candidate windows.
                y2 += CaretMargin;
            }


            // Chinese, Japanese, and Korean(CJK) IMEs also use the rectangle given to
            // ::ImmSetCandidateWindow() with its 'dwStyle' parameter CFS_EXCLUDE
            // to move their candidate windows when a user disables TSF and CUAS.
            // Therefore, we also set this parameter here.
            var excludeRectangle = new CANDIDATEFORM
            {
                dwIndex = 0,
                dwStyle = CFS_EXCLUDE,
                ptCurrentPos = new POINT {X = x1, Y = y1},
                rcArea = new RECT {left = x1, top = y1, right = x2, bottom = y2 + CaretMargin}
            };

            ImmSetCandidateWindow(himc, ref excludeRectangle);
        }

        private static void ConfigureCompositionWindow(int x1, int y1, IntPtr himc, int height)
        {
            var compForm = new COMPOSITIONFORM
            {
                dwStyle = CFS_POINT,
                ptCurrentPos = new POINT {X = x1, Y = y1},
            };

            ImmSetCompositionWindow(himc, ref compForm);

            var logFont = new LOGFONT()
            {
                lfHeight = height,
                lfQuality = 5 //CLEARTYPE_QUALITY
            };

            ImmSetCompositionFont(himc, ref logFont);
        }
        
        public void SetOptions(TextInputOptions options)
        {
            // IMM has no use for the options themselves, but the text of a sensitive field must not reach the IME.
            _isSensitive = options.IsSensitive ||
                options.ContentType is TextInputContentType.Password or TextInputContentType.Pin;

            // The options arrive before the client they belong to, so TSF gets them together with it.
            _contentType = options.ContentType;
        }

        // Sink-gated diagnostics for the whole IMM conversation; enable the TextInput log
        // area to see which messages an IME actually sends (candidate navigation, clause
        // updates, reconversion probes) next to the client-side trace. Typed overloads so
        // the values reach the sink individually instead of boxed into one array.
        private void TraceIme(string message)
            => Logger.TryGet(LogEventLevel.Debug, LogArea.TextInput)?.Log(this, message);

        private void TraceIme<T0>(string template, T0 value0)
            => Logger.TryGet(LogEventLevel.Debug, LogArea.TextInput)?.Log(this, template, value0);

        private void TraceIme<T0, T1>(string template, T0 value0, T1 value1)
            => Logger.TryGet(LogEventLevel.Debug, LogArea.TextInput)?.Log(this, template, value0, value1);

        private void TraceIme<T0, T1, T2>(string template, T0 value0, T1 value1, T2 value2)
            => Logger.TryGet(LogEventLevel.Debug, LogArea.TextInput)?.Log(this, template, value0, value1, value2);

        /// <summary>Traces WM_IME_NOTIFY; the message itself stays system-handled.</summary>
        public void HandleNotify(IntPtr wParam)
        {
            TraceIme("WM_IME_NOTIFY {Code}", (int)wParam switch
            {
                0x0003 => "IMN_CHANGECANDIDATE",
                0x0004 => "IMN_CLOSECANDIDATE",
                0x0005 => "IMN_OPENCANDIDATE",
                0x0006 => "IMN_SETCONVERSIONMODE",
                0x0007 => "IMN_SETSENTENCEMODE",
                0x0008 => "IMN_SETOPENSTATUS",
                0x000B => "IMN_SETCOMPOSITIONWINDOW",
                0x000F => "IMN_PRIVATE",
                var other => $"0x{other:X4}",
            });
        }

        public void CompositionChanged(string? composition, int? cursorPosition)
        {
            Composition = composition;
            _compositionCursorPosition = cursorPosition;

            // Lengths only: the composition may be a password or other sensitive input.
            TraceIme("CompositionChanged length={Length} cursor={Cursor} structured={Structured}",
                composition?.Length ?? 0, cursorPosition, Client is IStructuredTextInput);

            if (!IsActive || !Client.SupportsPreedit)
            {
                return;
            }

            Client.DeliverComposition(composition, cursorPosition);
        }
        
        public virtual string? GetCompositionString(GCS flag)
        {
            if (!IsComposing)
            {
                return null;
            }

            var himc = ImmGetContext(Hwnd);

            return ImmGetCompositionString(himc, flag);
        }

        private int? GetCompositionCursorPosition()
        {
            if (!IsComposing)
            {
                return null;
            }

            var himc = ImmGetContext(Hwnd);

            if (himc == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                var cursorPosition = ImmGetCompositionString(himc, GCS.GCS_CURSORPOS, IntPtr.Zero, 0);

                return cursorPosition >= 0 ? cursorPosition : null;
            }
            finally
            {
                ImmReleaseContext(Hwnd, himc);
            }
        }

        public void HandleCompositionStart()
        {
            TraceIme("WM_IME_STARTCOMPOSITION structured={Structured}", Client is IStructuredTextInput);

            Composition = null;
            _compositionCursorPosition = null;

            if (IsActive)
            {
                // A structured client composes over the reconversion target the IME confirmed, which
                // the first update then replaces in place; a fresh composition replaces the selection
                // itself on the first SetCompositionText. The target is applied only now, once the IME
                // has really opened a composition, so a reconversion it declined arms nothing.
                if (Client is IStructuredTextInput structured)
                {
                    // The IME can restart without ending its composition, for example when the keyboard layout
                    // changes. That text stays, as it does when the composition ends on its own.
                    if (structured.CompositionRange is not null)
                    {
                        structured.CommitComposition(null);
                    }

                    if (_pendingReconversion is { } target)
                    {
                        // Detached first, because starting the composition can report a caret or text change,
                        // which would dispose the target.
                        _pendingReconversion = null;
                        structured.CompositionRange = target;
                        target.Dispose();
                    }

                    ClearReconversion();

                    IsComposing = true;
                    return;
                }

                Client.DeliverComposition(null, null);
                ClearCompositionDecorations();

                if (Client.SupportsSurroundingText && Client.Selection.Start != Client.Selection.End)
                {
                    KeyPress(Key.Delete, PhysicalKey.Delete);
                }
            }

            IsComposing = true;
        }

        public void HandleCompositionEnd(uint timestamp)
        {
            TraceIme("WM_IME_ENDCOMPOSITION pending={Length}", Composition?.Length ?? 0);

            //Cleanup composition state.
            IsComposing = false;

            if (IsActive && Client is IStructuredTextInput structured)
            {
                // In-document composition: whatever sits in the composition range stays in
                // the document as the committed result (the focus-loss implicit commit);
                // re-raising it as text input would insert it a second time.
                structured.CommitComposition(null);
                ClearCompositionDecorations();

                Composition = null;
                _compositionCursorPosition = null;
                return;
            }

            if (_parent != null && !string.IsNullOrEmpty(Composition))
            {
                var e = new RawTextInputEventArgs(WindowsKeyboardDevice.Instance, timestamp, _parent.Owner, Composition);

                if (_parent.Input != null)
                {
                    _parent.Input(e);

                    _parent._ignoreWmChar = true;
                }
            }

            Composition = null;
            _compositionCursorPosition = null;

            if (IsActive)
            {
                Client.DeliverComposition(null, null);
                ClearCompositionDecorations();
            }
        }

        public void HandleComposition(IntPtr wParam, IntPtr lParam, uint timestamp)
        {
            if (_ignoreComposition)
            {
                _ignoreComposition = false;
                TraceIme("WM_IME_COMPOSITION ignored (self-inflicted)");

                return;
            }

            var flags = (GCS)ToInt32(lParam);
            TraceIme("WM_IME_COMPOSITION flags={Flags}", flags);
            var resultChanged = (flags & GCS.GCS_RESULTSTR) != 0;

            if (flags == 0)
            {
                CompositionChanged("", null);
                ClearCompositionDecorations();
            }

            if (resultChanged)
            {
                var resultString = GetCompositionString(GCS.GCS_RESULTSTR);

                Composition = null;
                _compositionCursorPosition = null;

                // A structured client replaces its composition with the result in one change. The WM_CHAR
                // messages the IME sends for the result next would insert it a second time.
                var committedInDocument = IsActive && Client.CommitComposition(resultString);
                if (committedInDocument && _parent != null && !string.IsNullOrEmpty(resultString))
                {
                    _parent._ignoreWmChar = true;
                }

                ClearCompositionDecorations();

                if (!committedInDocument && _parent != null && !string.IsNullOrEmpty(resultString))
                {
                    var e = new RawTextInputEventArgs(WindowsKeyboardDevice.Instance, timestamp, _parent.Owner, resultString);

                    if (_parent.Input != null)
                    {
                        _parent.Input(e);

                        _parent._ignoreWmChar = true;
                    }
                }
            }

            var compositionChanged = (flags & GCS.GCS_COMPSTR) != 0;
            var cursorPositionChanged = (flags & GCS.GCS_CURSORPOS) != 0;

            if (compositionChanged || (cursorPositionChanged && !resultChanged))
            {
                var compositionString = compositionChanged
                    ? GetCompositionString(GCS.GCS_COMPSTR)
                    : Composition;

                var cursorPosition = cursorPositionChanged
                    ? GetCompositionCursorPosition()
                    : _compositionCursorPosition;

                CompositionChanged(compositionString, cursorPosition);

                // Feed the per-clause composition attributes (GCS_COMPATTR) to a structured client so the IME
                // chooses the clause highlighting instead of the framework hard-coding a preedit underline.
                UpdateCompositionDecorations();
            }
            else if ((flags & GCS.GCS_COMPATTR) != 0)
            {
                // Moving between clauses can change the attributes alone.
                UpdateCompositionDecorations();
            }
        }

        // GCS_COMPATTR clause attribute bytes (immdev.h ATTR_*), one per composition WCHAR.
        private const byte ATTR_TARGET_CONVERTED = 0x01;
        private const byte ATTR_CONVERTED = 0x02;
        private const byte ATTR_TARGET_NOTCONVERTED = 0x03;
        private const byte ATTR_INPUT_ERROR = 0x04;

        // Reads GCS_COMPATTR (per-character clause attributes), groups it into contiguous clause runs, and
        // reports them to a structured client as transient decorations over the composition range. Any other
        // client draws its own preedit underline and is skipped.
        private void UpdateCompositionDecorations()
        {
            if (!IsActive || Client is not IStructuredTextInput structured)
            {
                return;
            }

            var range = structured.CompositionRange;
            if (range is null || range.IsEmpty)
            {
                structured.SetInputDecorations(Array.Empty<TextInputDecoration>());
                return;
            }

            var attributes = GetCompositionAttributes();
            if (attributes is null || attributes.Length == 0)
            {
                structured.SetInputDecorations(Array.Empty<TextInputDecoration>());
                return;
            }

            // The document can hold less than the IME composed, for example at a length limit, and a clause
            // must not reach into the text behind the composition.
            var scope = structured.Document.GetLinearScope(range.Start);
            var end = range.End.CompareTo(scope.Range.End) <= 0 ? scope.GetOffset(range.End) : scope.Length;
            var length = Math.Min(attributes.Length, end - scope.GetOffset(range.Start));

            var decorations = BuildCompositionDecorations(structured, range.Start, attributes.AsSpan(0, length));
            structured.SetInputDecorations(decorations);
        }

        private void ClearCompositionDecorations()
        {
            if (IsActive && Client is IStructuredTextInput structured)
            {
                structured.SetInputDecorations(Array.Empty<TextInputDecoration>());
            }
        }

        private static IReadOnlyList<TextInputDecoration> BuildCompositionDecorations(
            IStructuredTextInput structured, ITextPointer compositionStart, ReadOnlySpan<byte> attributes)
        {
            var decorations = new List<TextInputDecoration>();

            var runStart = 0;
            for (var i = 1; i <= attributes.Length; i++)
            {
                if (i < attributes.Length && attributes[i] == attributes[runStart])
                {
                    continue;
                }

                var kind = MapAttribute(attributes[runStart]);
                decorations.Add(structured.Document.CreateClauseDecoration(compositionStart, runStart, i - runStart, kind));
                runStart = i;
            }

            return decorations;
        }

        private static TextInputDecorationKind MapAttribute(byte attribute) => attribute switch
        {
            ATTR_TARGET_CONVERTED => TextInputDecorationKind.ConvertedTarget,
            ATTR_CONVERTED => TextInputDecorationKind.Converted,
            ATTR_TARGET_NOTCONVERTED => TextInputDecorationKind.TargetNotConverted,
            ATTR_INPUT_ERROR => TextInputDecorationKind.InputError,
            _ => TextInputDecorationKind.Input
        };

        protected virtual byte[]? GetCompositionAttributes()
        {
            if (!IsComposing)
            {
                return null;
            }

            var himc = ImmGetContext(Hwnd);
            if (himc == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                var size = ImmGetCompositionString(himc, GCS.GCS_COMPATTR, IntPtr.Zero, 0);
                if (size <= 0)
                {
                    return null;
                }

                var buffer = Marshal.AllocHGlobal(size);
                try
                {
                    var written = ImmGetCompositionString(himc, GCS.GCS_COMPATTR, buffer, (uint)size);
                    if (written <= 0)
                    {
                        return null;
                    }

                    var attributes = new byte[written];
                    Marshal.Copy(buffer, attributes, 0, written);
                    return attributes;
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }
            finally
            {
                ImmReleaseContext(Hwnd, himc);
            }
        }

        /// <summary>
        /// Handles a WM_IME_REQUEST message. Returns <c>true</c> when the request was handled and
        /// <paramref name="result"/> holds the value to return to the IME; otherwise the caller should
        /// fall back to the default window procedure.
        /// </summary>
        public bool HandleImeRequest(IntPtr wParam, IntPtr lParam, out IntPtr result)
        {
            TraceIme("WM_IME_REQUEST {Code}", (int)wParam switch
            {
                0x0004 => "IMR_RECONVERTSTRING",
                0x0005 => "IMR_CONFIRMRECONVERTSTRING",
                0x0006 => "IMR_QUERYCHARPOSITION",
                0x0007 => "IMR_DOCUMENTFEED",
                var other => $"0x{other:X4}",
            });

            result = IntPtr.Zero;

            if (!IsActive || !Client.SupportsSurroundingText || _isSensitive)
            {
                return false;
            }

            switch (ToInt32(wParam))
            {
                case IMR_RECONVERTSTRING:
                    result = WriteReconvertString(lParam);
                    return true;
                case IMR_DOCUMENTFEED:
                    // TSF based IMEs (modern Microsoft IME, Google Japanese Input) reconvert through
                    // the CUAS bridge, which asks for the document via IMR_DOCUMENTFEED first and only
                    // follows up with IMR_RECONVERTSTRING once it gets an answer. Feed it the text around
                    // the selection while there is no active composition; during composition the default
                    // handling is left alone, exactly as for ordinary typing.
                    if (IsComposing)
                    {
                        return false;
                    }
                    result = WriteReconvertString(lParam);
                    return true;
                case IMR_CONFIRMRECONVERTSTRING:
                    result = HandleConfirmReconvertString(lParam);
                    return true;
                default:
                    // Composition window/font, candidate window and char-position requests are left
                    // to the default window procedure.
                    return false;
            }
        }

        // The text the IME reconverts and the selection inside it. A structured client answers with the
        // selection and a limited stretch of the linear scope around it, because the scope can be a whole
        // document and the IME asks for it repeatedly; any other client answers from its surrounding text.
        private (string Text, int Start, int Length) GetReconversionDocument()
        {
            // A target the IME has confirmed already survives being asked for the document again.
            ClearReconversionScope();

            if (Client is IStructuredTextInput structured)
            {
                var selection = structured.GetSelection();
                var scope = structured.Document.GetLinearScope(selection.Start);
                var start = scope.GetOffset(selection.Start);
                var end = selection.End.CompareTo(scope.Range.End) <= 0 ? scope.GetOffset(selection.End) : scope.Length;

                var contextStart = Math.Max(0, start - ReconversionContextLength);
                var contextEnd = Math.Min(scope.Length, end + ReconversionContextLength);
                var text = scope.GetText(contextStart, contextEnd - contextStart);

                // A cut inside a surrogate pair drops the half that is left.
                if (contextStart > 0 && char.IsLowSurrogate(text[0]))
                {
                    text = text.Substring(1);
                    contextStart++;
                }

                if (contextEnd < scope.Length && char.IsHighSurrogate(text[text.Length - 1]))
                {
                    text = text.Substring(0, text.Length - 1);
                }

                _reconversionClient = structured;
                _reconversionScope = scope;
                _reconversionOffset = contextStart;
                structured.SelectionChanged += OnReconversionCaretMoved;
                structured.Document.TextChanged += OnReconversionTextChanged;

                return (text, start - contextStart, end - start);
            }

            var legacy = Client!.Selection;
            return (Client.SurroundingText, Math.Min(legacy.Start, legacy.End), Math.Abs(legacy.End - legacy.Start));
        }

        // Writes the document the IME reconverts: the text around the selection as the string and the
        // selection as the composition/target range. Serves IMR_RECONVERTSTRING and IMR_DOCUMENTFEED.
        private IntPtr WriteReconvertString(IntPtr lParam)
        {
            var (text, start, length) = GetReconversionDocument();
            return (IntPtr)Imm32ReconversionHelper.Write(lParam, text.AsSpan(), start, length);
        }

        // The IME echoes back the range it settled on (it may snap to word boundaries). Record it as
        // the reconversion target so the following composition replaces exactly that text.
        private IntPtr HandleConfirmReconvertString(IntPtr lParam)
        {
            if (!Imm32ReconversionHelper.ReadCompRange(lParam, out var start, out var length))
            {
                return IntPtr.Zero;
            }

            return SetReconversionTarget(start, length) ? new IntPtr(1) : IntPtr.Zero;
        }

        // The composition the IME opens next replaces exactly this range, given in the offsets of the
        // reconversion string. A structured client keeps it as a tracked range in the scope the string
        // came from and makes it the composition when the composition starts. Overlay clients keep the
        // selection sync - their composition replaces the selection. Returns false when the document has
        // changed since the string was written, so the offsets no longer describe it.
        private bool SetReconversionTarget(int start, int length)
        {
            if (Client is IStructuredTextInput structured)
            {
                ClearPendingReconversion();

                if (_reconversionScope is not { IsValid: true } scope)
                {
                    return false;
                }

                _pendingReconversion = structured.Document.TrackRange(scope.GetRange(_reconversionOffset + start, length));
                return true;
            }

            Client!.Selection = new TextSelection(start, start + length);
            return true;
        }

        // An IME can confirm a target and then open no composition. Once the caret has moved, the next
        // composition belongs at the caret and not over that target.
        private void OnReconversionCaretMoved(object? sender, EventArgs e) => ClearPendingReconversion();

        private void OnReconversionTextChanged(object? sender, TextChange e) => ClearReconversion();

        private void ClearReconversion()
        {
            ClearPendingReconversion();
            ClearReconversionScope();
        }

        private void ClearReconversionScope()
        {
            if (_reconversionClient is { } client)
            {
                client.SelectionChanged -= OnReconversionCaretMoved;
                client.Document.TextChanged -= OnReconversionTextChanged;
            }

            _reconversionClient = null;
            _reconversionScope = null;
            _reconversionOffset = 0;
        }

        private void ClearPendingReconversion()
        {
            _pendingReconversion?.Dispose();
            _pendingReconversion = null;
        }

        /// <summary>
        /// Starts reconversion of the current selection without waiting for the IME to ask. Used for
        /// gestures the IME does not own (e.g. Ctrl+Backspace): we push the selected text into the IME
        /// with <c>SCS_SETRECONVERTSTRING</c>. Returns <c>true</c> when reconversion was started.
        /// </summary>
        public bool TryReconvert()
        {
            if (!IsActive || !Client.SupportsSurroundingText || _isSensitive ||
                Client is IStructuredTextInput { IsReadOnly: true })
            {
                return false;
            }

            var (text, start, length) = GetReconversionDocument();

            // Only take over the key when the user actually selected text to reconvert; otherwise leave
            // the gesture to its normal handling (e.g. delete word).
            if (length == 0)
            {
                return false;
            }

            var himc = ImmGetContext(Hwnd);

            if (himc == IntPtr.Zero)
            {
                return false;
            }

            try
            {
                if (!ImmGetOpenStatus(himc))
                {
                    return false;
                }

                // Bail unless the active IME accepts an application-supplied reconvert string.
                var caps = ImmGetProperty(GetKeyboardLayout(0), IGP_SETCOMPSTR);

                if ((caps & SCS_CAP_SETRECONVERTSTRING) == 0)
                {
                    return false;
                }

                var size = Imm32ReconversionHelper.GetRequiredSize(text.Length);
                var buffer = Marshal.AllocHGlobal(size);

                try
                {
                    // Set dwSize so the helper fills the buffer we own.
                    Marshal.WriteInt32(buffer, 0, size);
                    Imm32ReconversionHelper.Write(buffer, text.AsSpan(), start, length);

                    // Let the IME snap the range to its dictionary boundaries, then record the target
                    // so the composition that follows replaces exactly that text.
                    ImmSetCompositionString(himc, SCS_QUERYRECONVERTSTRING, buffer, (uint)size, IntPtr.Zero, 0);

                    if (Imm32ReconversionHelper.ReadCompRange(buffer, out var compStart, out var compLength))
                    {
                        SetReconversionTarget(compStart, compLength);
                    }

                    if (ImmSetCompositionString(himc, SCS_SETRECONVERTSTRING, buffer, (uint)size, IntPtr.Zero, 0))
                    {
                        return true;
                    }

                    // The IME declined, so no composition follows to consume the target.
                    ClearPendingReconversion();
                    return false;
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }
            finally
            {
                ImmReleaseContext(Hwnd, himc);
            }
        }

        private static int ToInt32(IntPtr ptr)
        {
            if (IntPtr.Size == 4)
                return ptr.ToInt32();

            return (int)(ptr.ToInt64() & 0xffffffff);
        }

        private void KeyPress(Key key, PhysicalKey physicalKey)
        {
            if (_parent?.Input != null)
            {
                _parent.Input(new RawKeyEventArgs(KeyboardDevice.Instance!, (ulong)DateTime.Now.Ticks, _parent.Owner,
                RawKeyEventType.KeyDown, key, RawInputModifiers.None, physicalKey, null));

                _parent.Input(new RawKeyEventArgs(KeyboardDevice.Instance!, (ulong)DateTime.Now.Ticks, _parent.Owner,
                RawKeyEventType.KeyUp, key, RawInputModifiers.None, physicalKey, null));

            }
        }

        ~Imm32InputMethod()
        {
            _caretManager.TryDestroy();
        }
    }
}
