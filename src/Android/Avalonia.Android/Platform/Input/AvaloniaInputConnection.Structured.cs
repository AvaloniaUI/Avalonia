using Android.Text;
using Android.Views.InputMethods;

namespace Avalonia.Android.Platform.Input
{
    // The structured half of the connection: it converts between Android's types and the session, which
    // holds the logic.
    internal partial class AvaloniaInputConnection : IStructuredInputHost
    {
        // Set when the connection was created for a structured client, and kept after it was detached: the
        // session then ignores what the IME still sends.
        private readonly StructuredInputSession? _session;
        private bool _detached;

        // Whether the edited field accepts multiple lines (from TextInputOptions.Multiline).
        public bool IsMultiline { get; set; }

        /// <summary>
        /// Whether the field is a password or other sensitive input, whose text the IME reads as mask
        /// characters.
        /// </summary>
        public bool IsSecure
        {
            get => _session?.IsSecure ?? false;
            set
            {
                if (_session is not null)
                {
                    _session.IsSecure = value;
                }
            }
        }

        /// <summary>The selection inside the scope, for the editor info the connection is created with.</summary>
        public (int Anchor, int Active) InitialSelection => _session?.InitialSelection ?? (-1, -1);

        // A detached connection must not touch or read the client that is active now.
        private bool IsActive => !_detached && InputMethod.IsActive;

        /// <summary>
        /// Stops serving the client: the connection was closed or replaced, so it neither listens to the
        /// document nor reports to the IME again.
        /// </summary>
        public void Detach()
        {
            _detached = true;
            _session?.Detach();
        }

        /// <summary>
        /// Starts the delivery of a key event to the control; <see cref="EndKey"/> ends it.
        /// </summary>
        /// <param name="endsComposition">Whether the key acts on the text, so that a composition ends.</param>
        public void BeginKey(bool endsComposition) => _session?.BeginKey(endsComposition);

        public void EndKey() => _session?.EndBatchEdit();

        void IStructuredInputHost.RestartInput()
        {
            AndroidImeTrace.Event(this, "Rescope");

            _detached = true;
            InputMethod.RestartInput();
        }

        void IStructuredInputHost.UpdateSelection(int anchor, int active, int compositionStart, int compositionEnd)
        {
            InputMethod.IMM.UpdateSelection(InputMethod.View, anchor, active, compositionStart, compositionEnd);

            AndroidImeTrace.Event(this, "UpdateSelection sel=[{Anchor},{Active}] comp=[{CompStart},{CompEnd}]",
                anchor, active, compositionStart, compositionEnd);
        }

        void IStructuredInputHost.UpdateExtractedText(in StructuredExtract extract)
        {
            InputMethod.IMM.UpdateExtractedText(InputMethod.View, ExtractedTextToken, ToExtractedText(extract));

            AndroidImeTrace.Event(this, "UpdateExtractedText start={Start} partial=[{PartialStart},{PartialEnd}) len={Length}",
                extract.StartOffset, extract.PartialStart, extract.PartialEnd, extract.Text.Length);
        }

        private ExtractedText GetExtractedText(StructuredInputSession session, ExtractedTextRequest? request, bool monitor)
        {
            using var _ = AndroidImeTrace.BeginSection("Ime.GetExtractedText");

            var extract = session.GetExtractedText(request?.HintMaxChars ?? 0, monitor);

            AndroidImeTrace.Event(this, "GetExtractedText monitor={Monitor} token={Token} start={Start} len={Length}",
                monitor, ExtractedTextToken, extract.StartOffset, extract.Text.Length);

            return ToExtractedText(extract);
        }

        private ExtractedText ToExtractedText(in StructuredExtract extract) => new()
        {
            // SingleLine is a property of the field, not the text: a multi-line box holding one line is
            // still multi-line, and a window may omit a line break the scope has.
            Flags = IsMultiline ? 0 : ExtractedTextFlags.SingleLine,
            StartOffset = extract.StartOffset,
            PartialStartOffset = extract.PartialStart,
            PartialEndOffset = extract.PartialEnd,
            SelectionStart = extract.SelectionStart,
            SelectionEnd = extract.SelectionEnd,
            Text = new Java.Lang.String(extract.Text)
        };
    }
}
