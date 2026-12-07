using Avalonia.Controls;

namespace Avalonia.Automation.Peers
{
    public class TextBlockAutomationPeer : ControlAutomationPeer
    {
        public TextBlockAutomationPeer(TextBlock owner)
            : base(owner)
        {
            Owner.PropertyChanged += (a, e) =>
            {
                if (e.Property == TextBlock.TextProperty)
                {
                    RaisePropertyChangedEvent(
                        AutomationElementIdentifiers.NameProperty,
                        e.OldValue,
                        e.NewValue);
                }
            };
        }

        public new TextBlock Owner => (TextBlock)base.Owner;

        protected override AutomationControlType GetAutomationControlTypeCore()
        {
            return AutomationControlType.Text;
        }

        // Inlines.Text holds U+FFFC for each embedded control, to match the text layout offsets.
        protected override string? GetNameCore() => (Owner.Inlines?.Text ?? Owner.Text)?.Replace("\uFFFC", null);

        protected override bool IsControlElementCore()
        {
            // Return false if the control is part of a control template.
            return Owner.TemplatedParent is null && base.IsControlElementCore();
        }
    }
}
