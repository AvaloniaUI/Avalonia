using System;
using Avalonia.PropertyStore;

namespace Avalonia.Data.Core.ExpressionNodes;

/// <summary>
/// A node in an <see cref="BindingExpression"/> which selects the value of the visual
/// parent's DataContext.
/// </summary>
internal sealed class ParentDataContextNode : DataContextNodeBase, IPropertyChangedObserver
{
    private static readonly AvaloniaObject s_unset = new();
    private AvaloniaObject? _parent = s_unset;

    protected override void OnSourceChanged(object? source, Exception? dataValidationError)
    {
        if (!ValidateNonNullSource(source))
            return;

        if (source is AvaloniaObject newElement)
            newElement.AddPropertyChangedObserver(Visual.VisualParentProperty, this);

        if (source is Visual v)
            SetParent(v.GetValue(Visual.VisualParentProperty));
        else
            SetParent(null);
    }

    protected override void Unsubscribe(object oldSource)
    {
        if (oldSource is AvaloniaObject oldElement)
            oldElement.RemovePropertyChangedObserver(Visual.VisualParentProperty, this);
    }

    private void SetParent(AvaloniaObject? parent)
    {
        if (parent == _parent)
            return;

        Unsubscribe();
        _parent = parent;

        if (_parent is IDataContextProvider)
        {
            _parent.AddPropertyChangedObserver(StyledElement.DataContextProperty, this);
            SetValue(_parent.GetValue(StyledElement.DataContextProperty));
        }
        else
        {
            SetValue(null);
        }
    }

    private void Unsubscribe()
    {
        if (_parent is not null)
            _parent.RemovePropertyChangedObserver(StyledElement.DataContextProperty, this);
    }

    void IPropertyChangedObserver.OnPropertyChanged(AvaloniaObject sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Visual.VisualParentProperty)
            SetParent(e.NewValue as AvaloniaObject);
        else
            SetValue(e.NewValue);
    }
}
