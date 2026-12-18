using System;
using Avalonia.PropertyStore;

namespace Avalonia.Data.Core.ExpressionNodes;

internal sealed class DataContextNode : DataContextNodeBase, IPropertyChangedObserver
{
    protected override void OnSourceChanged(object? source, Exception? dataValidationError)
    {
        if (!ValidateNonNullSource(source))
            return;

        if (source is IDataContextProvider && source is AvaloniaObject ao)
        {
            ao.AddPropertyChangedObserver(StyledElement.DataContextProperty, this);
            SetValue(ao.GetValue(StyledElement.DataContextProperty));
        }
        else
        {
            SetError($"Unable to read DataContext from '{source.GetType()}'.");
        }
    }

    protected override void Unsubscribe(object oldSource)
    {
        if (oldSource is AvaloniaObject oldElement)
            oldElement.RemovePropertyChangedObserver(StyledElement.DataContextProperty, this);
    }

    void IPropertyChangedObserver.OnPropertyChanged(AvaloniaObject sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (sender == Source)
            SetValue(e.NewValue);
    }
}
