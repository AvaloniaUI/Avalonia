using System;
using System.Text;
using Avalonia.PropertyStore;

namespace Avalonia.Data.Core.ExpressionNodes;

internal sealed class TemplatedParentNode : SourceNode, IPropertyChangedObserver
{
    public override void BuildString(StringBuilder builder)
    {         
        builder.Append("$templatedParent");
    }

    public override object? SelectSource(object? source, object target, object? anchor)
    {
        if (source != AvaloniaProperty.UnsetValue)
            throw new NotSupportedException(
                "TemplatedParentNode is invalid in conjunction with a binding source.");
        if (target is StyledElement)
            return target;
        if (anchor is StyledElement)
            return anchor;
        throw new InvalidOperationException("Cannot find a StyledElement to get a TemplatedParent.");
    }

    protected override void OnSourceChanged(object? source, Exception? dataValidationError)
    {
        if (!ValidateNonNullSource(source))
            return;

        if (source is StyledElement newElement)
        {
            newElement.AddPropertyChangedObserver(StyledElement.TemplatedParentProperty, this);
            SetValue(newElement.TemplatedParent);
        }
        else
        {
            SetError($"Unable to read TemplatedParent from '{source.GetType()}'.");
        }
    }

    protected override void Unsubscribe(object oldSource)
    {
        if (oldSource is StyledElement oldElement)
            oldElement.RemovePropertyChangedObserver(StyledElement.TemplatedParentProperty, this);
    }

    void IPropertyChangedObserver.OnPropertyChanged(AvaloniaObject sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (sender == Source)
            SetValue(e.NewValue);
    }
}
