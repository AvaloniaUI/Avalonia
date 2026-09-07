using System;
using System.Threading.Tasks;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Input.TextInput;
using Avalonia.Logging;
using Avalonia.Media.TextFormatting.Unicode;
using Tmds.DBus.Protocol;
using Avalonia.FreeDesktop.DBusIme.IBus.DBus;


namespace Avalonia.FreeDesktop.DBusIme.IBus
{
    internal class IBusX11TextInputMethod : DBusTextInputMethodBase
    {
        private Service? _service;
        private InputContext? _context;
        private string _preeditText = "";
        private int _preeditCursor;
        private bool _preeditVisible;
        private TextInputMethodClient? _preeditClient;
        // What the client was last given, or null when it may show something else by now.
        private string? _deliveredPreedit;
        private int _insideReset;

        public IBusX11TextInputMethod(DBusConnection connection) : base(connection, "org.freedesktop.portal.IBus") { }

        protected override async Task<bool> Connect(string name)
        {
            var portal = new Portal(Connection, name, "/org/freedesktop/IBus");
            var path = await portal.CreateInputContextAsync(GetAppName());
            _service = new Service(Connection, name, path);
            _context = new InputContext(Connection, name, path);
            AddDisposable(await _context.WatchCommitTextAsync(OnCommitText));
            AddDisposable(await _context.WatchForwardKeyEventAsync(OnForwardKey));
            AddDisposable(await _context.WatchUpdatePreeditTextAsync(OnUpdatePreedit));
            AddDisposable(await _context.WatchShowPreeditTextAsync(OnShowPreedit));
            AddDisposable(await _context.WatchHidePreeditTextAsync(OnHidePreedit));
            Enqueue(() => _context.SetCapabilitiesAsync((uint)IBusCapability.CapFocus));
            return true;
        }

        internal void OnHidePreedit()
        {
            _preeditVisible = false;
            DeliverPreedit();
        }

        internal void OnShowPreedit()
        {
            _preeditVisible = true;
            DeliverPreedit();
        }

        // The engine keeps a hidden preedit and can show it again without sending it again.
        private void DeliverPreedit()
        {
            ForgetPreeditOfOtherClient();

            var preedit = _preeditVisible ? _preeditText : "";

            if (Client is null || preedit == _deliveredPreedit)
            {
                return;
            }

            _deliveredPreedit = preedit;
            DeliverComposition(preedit, preedit.Length > 0 ? _preeditCursor : 0);
        }

        private void ForgetPreeditOfOtherClient()
        {
            if (ReferenceEquals(_preeditClient, Client))
            {
                return;
            }

            _preeditClient = Client;
            _preeditText = "";
            _deliveredPreedit = "";
        }

        internal void OnUpdatePreedit((VariantValue Text, uint CursorPos, bool Visible) preeditComponents)
        {
            string? preeditText;
            
            if (preeditComponents.Text is { Type: VariantValueType.Struct, Count: >= 3 } structItem && structItem.GetItem(2) is { Type: VariantValueType.String} stringItem)
            {
                preeditText = stringItem.GetString();
            }
            else
            {
                preeditText = "";
            }

            ForgetPreeditOfOtherClient();

            _preeditText = preeditText;

            _preeditCursor = !string.IsNullOrEmpty(_preeditText) ?
                Utf16Utils.CharacterOffsetToStringOffset(_preeditText,
                    (int)Math.Min(preeditComponents.CursorPos, int.MaxValue), false) :
                0;

            _preeditVisible = preeditComponents.Visible;
            DeliverPreedit();
        }

        private void OnForwardKey((uint keyval, uint keycode, uint state) k)
        {
            var state = (IBusModifierMask)k.state;
            KeyModifiers mods = default;
            if (state.HasAllFlags(IBusModifierMask.ControlMask))
                mods |= KeyModifiers.Control;
            if (state.HasAllFlags(IBusModifierMask.Mod1Mask))
                mods |= KeyModifiers.Alt;
            if (state.HasAllFlags(IBusModifierMask.ShiftMask))
                mods |= KeyModifiers.Shift;
            if (state.HasAllFlags(IBusModifierMask.Mod4Mask))
                mods |= KeyModifiers.Meta;
            FireForward(new X11InputMethodForwardedKey
            {
                KeyVal = (int)k.keyval,
                Type = state.HasAllFlags(IBusModifierMask.ReleaseMask) ? RawKeyEventType.KeyUp : RawKeyEventType.KeyDown,
                Modifiers = mods
            });
        }

        internal void OnCommitText(VariantValue variantItem)
        {
            if (_insideReset > 0)
            {
                // For some reason iBus can trigger a CommitText while being reset.
                // Thankfully the signal is sent _during_ Reset call processing,
                // so it arrives on-the-wire before Reset call result, so we can
                // check if we have any pending Reset calls and ignore the signal here
                return;
            }

            // The commit ends the composition, so the same text is a new preedit when it comes again.
            _preeditText = "";
            _deliveredPreedit = null;

            if (variantItem.Count >= 3 && variantItem.GetItem(2) is { Type: VariantValueType.String } stringItem)
                FireCommit(stringItem.GetString());
        }

        protected override Task DisconnectAsync() => _service?.DestroyAsync() ?? Task.CompletedTask;

        protected override void OnDisconnected()
        {
            _service = null;
            _context = null;
            base.OnDisconnected();
        }

        protected override Task SetCursorRectCore(PixelRect rect)
            => _context?.SetCursorLocationAsync(rect.X, rect.Y, rect.Width, rect.Height)
            ?? Task.CompletedTask;

        protected override Task SetActiveCore(bool active)
            => (active ? _context?.FocusInAsync() : _context?.FocusOutAsync())
                ?? Task.CompletedTask;

        protected override async Task ResetContextCore()
        {
            if (_context == null)
                return;
            if (_context == null)
                return;

            try
            {
                _insideReset++;
                await _context.ResetAsync();
            }
            finally
            {
                _insideReset--;
            }
        }

        protected override Task<bool> HandleKeyCore(RawKeyEventArgs args, int keyVal, int keyCode)
        {
            IBusModifierMask state = default;
            if (args.Modifiers.HasAllFlags(RawInputModifiers.Control))
                state |= IBusModifierMask.ControlMask;
            if (args.Modifiers.HasAllFlags(RawInputModifiers.Alt))
                state |= IBusModifierMask.Mod1Mask;
            if (args.Modifiers.HasAllFlags(RawInputModifiers.Shift))
                state |= IBusModifierMask.ShiftMask;
            if (args.Modifiers.HasAllFlags(RawInputModifiers.Meta))
                state |= IBusModifierMask.Mod4Mask;

            if (args.Type == RawKeyEventType.KeyUp)
                state |= IBusModifierMask.ReleaseMask;

            // IBus expects evdev keycodes, which are X11 keycodes minus 8.
            return _context is not null
                ? _context.ProcessKeyEventAsync((uint)keyVal, (uint)(keyCode - 8), (uint)state)
                : Task.FromResult(false);
        }

        public override void SetOptions(TextInputOptions options)
        {
            // No-op, because ibus
        }

        protected override async Task SetCapabilitiesCore(bool supportsPreedit, bool supportsSurroundingText)
        {
            var caps = IBusCapability.CapFocus;
            if (supportsPreedit)
                caps |= IBusCapability.CapPreeditText;
            if (_context != null)
                await _context.SetCapabilitiesAsync((uint)caps);
        }
    }
}
