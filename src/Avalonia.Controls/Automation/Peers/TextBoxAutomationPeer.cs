using System;
using System.Collections.Generic;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Input.TextInput;

namespace Avalonia.Automation.Peers
{
    public class TextBoxAutomationPeer : ControlAutomationPeer, IValueProvider, ITextProvider2
    {
        private readonly TextBoxTextView _textView;

        public TextBoxAutomationPeer(TextBox owner)
            : base(owner)
        {
            Owner.PropertyChanged += OwnerPropertyChanged;

            _textView = new TextBoxTextView(owner);
            _textView.Document.TextChanged += (_, _) => RaiseTextChangedEvent();
            _textView.SelectionChanged += (_, _) => RaiseTextSelectionChangedEvent();
        }

        public new TextBox Owner => (TextBox)base.Owner;
        public bool IsReadOnly => Owner.IsReadOnly;
        public string? Value => GetDisplayedText(Owner.Text, Owner.PasswordChar, Owner.RevealPassword);
        public void SetValue(string? value) => Owner.SetCurrentValue(TextBox.TextProperty, value);

        public SupportedTextSelection SupportedTextSelection => SupportedTextSelection.Single;

        public ITextRangeProvider DocumentRange
            => AutomationTextRange.ForDocument(_textView);

        public IReadOnlyList<ITextRangeProvider> GetSelection()
        {
            var selection = _textView.GetSelection();
            return new ITextRangeProvider[] { new AutomationTextRange(_textView, selection.Start, selection.End) };
        }

        public ITextRangeProvider? RangeFromPoint(Point point)
        {
            var position = _textView.GetPositionFromPoint(point);
            return position is null ? null : new AutomationTextRange(_textView, position, position);
        }

        public IReadOnlyList<ITextRangeProvider> GetVisibleRanges()
        {
            var visible = _textView.GetVisibleRange();
            return visible is null
                ? Array.Empty<ITextRangeProvider>()
                : new ITextRangeProvider[] { new AutomationTextRange(_textView, visible.Start, visible.End) };
        }

        // A plain TextBox has uniform text with no embedded automation elements.
        public ITextRangeProvider? RangeFromChild(AutomationPeer childElement) => null;

        public ITextRangeProvider? GetCaretRange(out bool isActive)
        {
            isActive = HasKeyboardFocus();

            var caret = _textView.GetCaret();
            return new AutomationTextRange(_textView, caret.Start, caret.End);
        }

        // AT-SPI reads the control through IAccessibleText, which the view implements.
        protected override object? GetProviderCore(Type providerType)
            => providerType == typeof(IAccessibleText) ? _textView : base.GetProviderCore(providerType);

        protected override AutomationControlType GetAutomationControlTypeCore()
        {
            return AutomationControlType.Edit;
        }

        protected override string? GetPlaceholderTextCore() => Owner.PlaceholderText;

        protected override bool IsPasswordCore() => IsMasked(Owner.PasswordChar, Owner.RevealPassword);

        protected virtual void OwnerPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            if(e.Property == TextBox.TextProperty)
            {
                RaisePropertyChangedEvent(
                    ValuePatternIdentifiers.ValueProperty,
                    GetDisplayedText((string?)e.OldValue, Owner.PasswordChar, Owner.RevealPassword),
                    GetDisplayedText((string?)e.NewValue, Owner.PasswordChar, Owner.RevealPassword));
            }
            else if (e.Property == TextBox.PasswordCharProperty)
            {
                RaisePropertyChangedEvent(
                    ValuePatternIdentifiers.ValueProperty,
                    GetDisplayedText(Owner.Text, e.GetOldValue<char>(), Owner.RevealPassword),
                    Value);
                RaiseIsPasswordChanged(IsMasked(e.GetOldValue<char>(), Owner.RevealPassword));
            }
            else if (e.Property == TextBox.RevealPasswordProperty)
            {
                RaisePropertyChangedEvent(
                    ValuePatternIdentifiers.ValueProperty,
                    GetDisplayedText(Owner.Text, Owner.PasswordChar, e.GetOldValue<bool>()),
                    Value);
                RaiseIsPasswordChanged(IsMasked(Owner.PasswordChar, e.GetOldValue<bool>()));
            }
        }

        private void RaiseIsPasswordChanged(bool oldValue)
        {
            var newValue = IsPassword();
            if (oldValue != newValue)
                RaisePropertyChangedEvent(AutomationElementIdentifiers.IsPasswordProperty, oldValue, newValue);
        }

        private static bool IsMasked(char passwordChar, bool revealPassword) =>
            passwordChar != default(char) && !revealPassword;

        // Expose the text as drawn so a masked password is not reported in clear.
        internal static string? GetDisplayedText(string? text, char passwordChar, bool revealPassword)
        {
            if (text is null || !IsMasked(passwordChar, revealPassword))
                return text;
            return new string(passwordChar, text.Length);
        }
    }
}
