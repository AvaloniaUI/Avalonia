using System;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Data.Core;
using Avalonia.Logging;
using Avalonia.PropertyStore;

namespace Avalonia.Data;

internal class TemplateBindingExpression : UntypedBindingExpressionBase, IPropertyChangedObserver
{
    private IValueConverter? _converter;
    private CultureInfo? _converterCulture;
    private object? _converterParameter;
    private BindingMode _mode;
    private readonly AvaloniaProperty? _property;
    private bool _hasPublishedValue;

    public TemplateBindingExpression(
        AvaloniaProperty? property,
        IValueConverter? converter,
        CultureInfo? converterCulture,
        object? converterParameter,
        BindingMode mode)
        : base(BindingPriority.Template)
    {
        _property = property;
        _converter = converter;
        _converterCulture = converterCulture;
        _converterParameter = converterParameter;
        _mode = mode;
    }

    public override string Description => $"{{TemplateBinding {_property}}}";

    private bool WritesToSource => _mode is BindingMode.TwoWay or BindingMode.OneWayToSource;

    protected override void StartCore()
    {
        _hasPublishedValue = false;
        OnTemplatedParentChanged();

        if (TryGetTarget(out var target))
        {
            target.AddPropertyChangedObserver(StyledElement.TemplatedParentProperty, this);

            if (WritesToSource && TargetProperty is { } targetProperty)
                target.AddPropertyChangedObserver(targetProperty, this);
        }
    }

    protected override void StopCore()
    {
        if (TryGetTarget(out var target))
        {
            if (_property is not null &&
                target is StyledElement { TemplatedParent: { } templatedParent })
            {
                templatedParent.RemovePropertyChangedObserver(_property, this);
            }

            target.RemovePropertyChangedObserver(StyledElement.TemplatedParentProperty, this);

            if (WritesToSource && TargetProperty is { } targetProperty)
                target.RemovePropertyChangedObserver(targetProperty, this);
        }
    }

    void IPropertyChangedObserver.OnPropertyChanged(AvaloniaObject sender, AvaloniaPropertyChangedEventArgs e)
    {
        // The target and the templated parent can change the same property, so tell them apart by sender.
        if (TryGetTarget(out var target) && ReferenceEquals(sender, target))
            OnTargetPropertyChanged(e);
        else if (e.Property == _property)
            PublishValue();
    }

    internal override bool WriteValueToSource(object? value)
    {
        if (_property is not null && TryGetTemplatedParent(out var templatedParent))
        {
            if (_converter is not null)
                value = ConvertBack(_converter, _converterCulture, _converterParameter, value, TargetType);

            if (value != BindingOperations.DoNothing)
                templatedParent.SetCurrentValue(_property, value);

            return true;
        }

        return false;
    }

    private object? ConvertToTargetType(object? value)
    {
        var converter = TargetTypeConverter.GetDefaultConverter();

        if (converter.TryConvert(value, TargetType, CultureInfo.InvariantCulture, out var result))
        {
            return result;
        }
        else
        {
            if (TryGetTarget(out var target))
            {
                var valueString = value?.ToString() ?? "(null)";
                var valueTypeName = value?.GetType().FullName ?? "null";
                var message = $"Could not convert '{valueString}' ({valueTypeName}) to '{TargetType}'.";
                Log(target, message, LogEventLevel.Warning);
            }

            return AvaloniaProperty.UnsetValue;
        }
    }

    private void PublishValue()
    {
        if (_mode == BindingMode.OneWayToSource)
            return;

        if (TryGetTemplatedParent(out var templatedParent))
        {
            var value = _property is not null ?
                templatedParent.GetValue(_property) :
                templatedParent;
            BindingError? error = null;

            if (_converter is not null)
                value = Convert(_converter, _converterCulture, _converterParameter, value, TargetType, ref error);

            value = ConvertToTargetType(value);
            PublishValue(value, error);
            _hasPublishedValue = true;

            if (_mode == BindingMode.OneTime)
                Stop();
        }
        else if (_hasPublishedValue)
        {
            PublishValue(AvaloniaProperty.UnsetValue);
        }
    }

    private void OnTemplatedParentChanged()
    {
        if (_property is not null && TryGetTemplatedParent(out var templatedParent))
            templatedParent.AddPropertyChangedObserver(_property, this);

        PublishValue();
    }

    private void OnTargetPropertyChanged(AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == StyledElement.TemplatedParentProperty)
        {
            if (_property is not null && e.OldValue is AvaloniaObject oldValue)
                oldValue.RemovePropertyChangedObserver(_property, this);

            OnTemplatedParentChanged();
        }
        else if (WritesToSource && e.Property == TargetProperty)
        {
            WriteValueToSource(e.NewValue);
        }
    }

    private bool TryGetTemplatedParent([NotNullWhen(true)] out AvaloniaObject? result)
    {
        if (TryGetTarget(out var target) &&
            target is StyledElement targetElement &&
            targetElement.TemplatedParent is { } templatedParent)
        {
            result = templatedParent;
            return true;
        }

        result = null;
        return false;
    }
}
