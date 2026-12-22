using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Avalonia.Data.Converters;
using Avalonia.Data.Core.ExpressionNodes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Logging;
using Avalonia.Threading;
using Avalonia.Utilities;

namespace Avalonia.Data.Core;

/// <summary>
/// A binding expression which accepts and produces (possibly boxed) object values.
/// </summary>
/// <remarks>
/// A <see cref="BindingExpression"/> represents a untyped binding which has been
/// instantiated on an object.
/// </remarks>
internal class BindingExpression : UntypedBindingExpressionBase, IDescription, IDisposable
{
    private static readonly List<ExpressionNode> s_emptyExpressionNodes = new();
    private readonly WeakReference<object?>? _source;
    private readonly BindingMode _mode;
    private readonly List<ExpressionNode> _nodes;
    private readonly TargetTypeConverter? _targetTypeConverter;
    private readonly UncommonFields? _uncommon;
    private int _updateTargetDepth;
    private bool _shouldUpdateOneTimeBindingTarget;
    // The value being written to the source, or DoNothing when no write is in progress.
    private object? _writingValue = BindingOperations.DoNothing;

    /// <summary>
    /// Initializes a new instance of the <see cref="BindingExpression"/> class.
    /// </summary>
    /// <param name="source">The source from which the value will be read.</param>
    /// <param name="nodes">The nodes representing the binding path.</param>
    /// <param name="fallbackValue">
    /// The fallback value. Pass <see cref="AvaloniaProperty.UnsetValue"/> for no fallback.
    /// </param>
    /// <param name="delay">The amount of time to wait before updating the binding source after the value on the target changes.</param>
    /// <param name="converter">The converter to use.</param>
    /// <param name="converterCulture">The converter culture to use.</param>
    /// <param name="converterParameter">The converter parameter.</param>
    /// <param name="enableDataValidation">
    /// Whether data validation should be enabled for the binding.
    /// </param>
    /// <param name="mode">The binding mode.</param>
    /// <param name="priority">The binding priority.</param>
    /// <param name="stringFormat">The format string to use.</param>
    /// <param name="targetProperty">The target property being bound to.</param>
    /// <param name="targetNullValue">The null target value.</param>
    /// <param name="targetTypeConverter">
    /// A final type converter to be run on the produced value.
    /// </param>
    /// <param name="updateSourceTrigger">The trigger for updating the source value.</param>
    public BindingExpression(
        object? source,
        List<ExpressionNode>? nodes,
        object? fallbackValue,
        TimeSpan delay = default,
        IValueConverter? converter = null,
        CultureInfo? converterCulture = null,
        object? converterParameter = null,
        bool enableDataValidation = false,
        BindingMode mode = BindingMode.OneWay,
        BindingPriority priority = BindingPriority.LocalValue,
        string? stringFormat = null,
        object? targetNullValue = null,
        AvaloniaProperty? targetProperty = null,
        TargetTypeConverter? targetTypeConverter = null,
        UpdateSourceTrigger updateSourceTrigger = UpdateSourceTrigger.PropertyChanged)
            : base(priority, targetProperty, enableDataValidation)
    {
        if (mode == BindingMode.Default)
            throw new ArgumentException("Binding mode cannot be Default.", nameof(mode));
        if (updateSourceTrigger == UpdateSourceTrigger.Default)
            throw new ArgumentException("UpdateSourceTrigger cannot be Default.", nameof(updateSourceTrigger));

        if (source == AvaloniaProperty.UnsetValue)
            source = null;

        _source = new(source);
        _mode = mode;
        _nodes = nodes ?? s_emptyExpressionNodes;
        _targetTypeConverter = targetTypeConverter;
        _shouldUpdateOneTimeBindingTarget = _mode == BindingMode.OneTime;

        if (delay != default ||
            converter is not null ||
            converterCulture is not null ||
            converterParameter is not null ||
            fallbackValue != AvaloniaProperty.UnsetValue ||
            !string.IsNullOrWhiteSpace(stringFormat) ||
            (targetNullValue is not null && targetNullValue != AvaloniaProperty.UnsetValue) ||
            updateSourceTrigger is not UpdateSourceTrigger.PropertyChanged)
        {
            _uncommon = new()
            {
                _delay = delay,
                _converter = converter,
                _converterCulture = converterCulture,
                _converterParameter = converterParameter,
                _fallbackValue = fallbackValue,
                _stringFormat = stringFormat switch
                {
                    string s when string.IsNullOrWhiteSpace(s) => null,
                    string s when !s.Contains('{') => $"{{0:{stringFormat}}}",
                    _ => stringFormat,
                },
                _targetNullValue = targetNullValue ?? AvaloniaProperty.UnsetValue,
                _updateSourceTrigger = updateSourceTrigger,
            };
        }

        IPropertyAccessorNode? leafAccessor = null;

        if (nodes is not null)
        {
            for (var i = 0; i < nodes.Count; ++i)
            {
                var node = nodes[i];
                node.SetOwner(this, i);
                if (node is IPropertyAccessorNode n)
                    leafAccessor = n;
            }
        }

        if (enableDataValidation)
            leafAccessor?.EnableDataValidation();
    }

    public override string Description
    {
        get
        {
            var b = new StringBuilder();
            LeafNode?.BuildString(b, _nodes);
            return b.ToString();
        }
    }

    public Type? SourceType => (LeafNode as ISettableNode)?.ValueType;
    public TimeSpan Delay => _uncommon?._delay ?? default;
    public IValueConverter? Converter => _uncommon?._converter;
    public CultureInfo ConverterCulture => _uncommon?._converterCulture ?? CultureInfo.CurrentCulture;
    public object? ConverterParameter => _uncommon?._converterParameter;
    public object? FallbackValue => _uncommon is not null ? _uncommon._fallbackValue : AvaloniaProperty.UnsetValue;
    public ExpressionNode? LeafNode => _nodes.Count > 0 ? _nodes[_nodes.Count - 1] : null;
    public string? StringFormat => _uncommon?._stringFormat;
    public object? TargetNullValue => _uncommon?._targetNullValue ?? AvaloniaProperty.UnsetValue;
    public UpdateSourceTrigger UpdateSourceTrigger => _uncommon?._updateSourceTrigger ?? UpdateSourceTrigger.PropertyChanged;

    public override void UpdateSource()
    {
        if (_mode is BindingMode.TwoWay or BindingMode.OneWayToSource)
            WriteTargetValueToSource();
    }

    public override void UpdateTarget()
    {
        if (_nodes.Count == 0)
            return;

        var source = _nodes[0].Source;

        ++_updateTargetDepth;

        try
        {
            for (var i = 0; i < _nodes.Count; ++i)
                _nodes[i].SetSource(AvaloniaProperty.UnsetValue, null);

            _nodes[0].SetSource(source, null);
        }
        finally
        {
            --_updateTargetDepth;
        }
    }

    /// <summary>
    /// Called by an <see cref="ExpressionNode"/> belonging to this binding when its
    /// <see cref="ExpressionNode.Value"/> changes.
    /// </summary>
    /// <param name="nodeIndex">The <see cref="ExpressionNode.Index"/>.</param>
    /// <param name="value">The <see cref="ExpressionNode.Value"/>.</param>
    /// <param name="dataValidationError">
    /// The data validation error associated with the current value, if any.
    /// </param>
    internal void OnNodeValueChanged(int nodeIndex, object? value, Exception? dataValidationError)
    {
        Debug.Assert(value is not BindingNotification);
        Debug.Assert(nodeIndex >= 0 && nodeIndex < _nodes.Count);

        if (nodeIndex == _nodes.Count - 1)
        {
            if (_mode == BindingMode.OneTime)
            {
                // In OneTime mode, only changing the data context updates the binding.
                if (!_shouldUpdateOneTimeBindingTarget && _nodes[nodeIndex] is not DataContextNodeBase)
                    return;

                _shouldUpdateOneTimeBindingTarget = false;
            }

            // The leaf node has changed. If the binding mode is not OneWayToSource, publish the
            // value to the target.
            if (_mode != BindingMode.OneWayToSource)
            {
                var error = dataValidationError is not null ?
                    new BindingError(dataValidationError, BindingErrorType.DataValidationError) :
                    null;

                // UpdateTarget must reapply the source value even if this expression already
                // has it cached: a two-way target may contain an uncommitted local value.
                // So must a value which the source reports in place of the one being written to it:
                // it can be the cached one, while the target still holds the written one (#18897).
                var forceUpdate = _mode == BindingMode.OneWay ||
                    _updateTargetDepth > 0 ||
                    IsReplacingWrittenValue(value);
                ConvertAndPublishValue(value, error, forceUpdate);
            }
            else if (IsDataValidationEnabled)
            {
                // In OneWayToSource mode the value must not be published to the target, but any
                // data validation error produced when writing to the source still has to be
                // published (or cleared) so that it can be displayed (issue #8235). Publishing
                // UnchangedValue leaves the target's value untouched.
                var error = dataValidationError is not null ?
                    new BindingError(dataValidationError, BindingErrorType.DataValidationError) :
                    null;

                PublishValue(UnchangedValue, error);
            }
        }
        else if (_mode == BindingMode.OneWayToSource && nodeIndex == _nodes.Count - 2 && value is not null)
        {
            // When the binding mode is OneWayToSource, we need to write the value to the source
            // when the object holding the source property changes; this is node before the leaf
            // node. First update the leaf node's source, then write the value to its property.
            _nodes[nodeIndex + 1].SetSource(value, dataValidationError);
            WriteTargetValueToSource();
        }
        else
        {
            if (_mode == BindingMode.OneTime && _nodes[nodeIndex] is DataContextNodeBase)
                _shouldUpdateOneTimeBindingTarget = true;

            _nodes[nodeIndex + 1].SetSource(value, dataValidationError);
        }
    }

    /// <summary>
    /// Called by an <see cref="ExpressionNode"/> belonging to this binding when a
    /// null-conditional operator applied to the node encounters a null source.
    /// </summary>
    /// <param name="nodeIndex">The <see cref="ExpressionNode.Index"/>.</param>
    /// <remarks>
    /// A null-conditional operator short-circuits the remainder of the binding path, just as it
    /// does in C#. The nodes after <paramref name="nodeIndex"/> are unsubscribed and their values
    /// set to null, and null is published as the value of the binding.
    /// </remarks>
    internal void OnNodeNullShortCircuit(int nodeIndex)
    {
        Debug.Assert(nodeIndex >= 0 && nodeIndex < _nodes.Count);

        for (var i = nodeIndex + 1; i < _nodes.Count; ++i)
            _nodes[i].PropagateNullShortCircuitValue();

        // Publish the null value as if it were produced by the leaf node.
        OnNodeValueChanged(_nodes.Count - 1, null, null);
    }

    /// <summary>
    /// Called by an <see cref="ExpressionNode"/> belonging to this binding when an error occurs
    /// reading its value.
    /// </summary>
    /// <param name="nodeIndex">
    /// The <see cref="ExpressionNode.Index"/> or -1 if the source is null.
    /// </param>
    /// <param name="error">The error message.</param>
    internal void OnNodeError(int nodeIndex, string error)
    {
        // Set the source of all nodes after the one that errored to unset. This needs to be done
        // for each node individually because setting the source to unset will not result in
        // OnNodeValueChanged or OnNodeError being called.
        for (var i = nodeIndex + 1; i < _nodes.Count; ++i)
            _nodes[i].SetSource(AvaloniaProperty.UnsetValue, null);

        if (_mode == BindingMode.OneWayToSource)
            return;

        var errorPoint = CalculateErrorPoint(nodeIndex);

        if (ShouldLogError(out var target))
            Log(target, error, errorPoint);

        // Clear the current value and publish the error.
        var bindingError = new BindingError(
            new BindingChainException(error, Description, errorPoint.ToString()),
            BindingErrorType.Error);
        ConvertAndPublishValue(AvaloniaProperty.UnsetValue, bindingError);
    }

    internal void OnDataValidationError(Exception error)
    {
        var bindingError = new BindingError(error, BindingErrorType.DataValidationError);
        PublishValue(UnchangedValue, bindingError);
    }

    internal override bool WriteValueToSource(object? value)
    {
        StopDelayTimer();

        if (_nodes.Count == 0 || LeafNode is not ISettableNode setter || setter.ValueType is not { } type)
            return false;

        // Invoke any converter on the value before writing it to the source. If the converter
        // returns an error then we don't write the value to the source and return false.
        if (!TryConvertBack(type, ref value))
            return false;

        // A converter may return DoNothing.
        if (value == BindingOperations.DoNothing)
            return true;

        // Use the target type converter to convert the value to the target type if necessary.
        if (_targetTypeConverter is not null)
        {
            if (_targetTypeConverter.TryConvert(value, type, ConverterCulture, out var converted))
            {
                value = converted;
            }
            else if (FallbackValue != AvaloniaProperty.UnsetValue)
            {
                value = FallbackValue;
            }
            else if (IsDataValidationEnabled)
            {
                var valueString = value?.ToString() ?? "(null)";
                var valueTypeName = value?.GetType().FullName ?? "null";
                var ex = new InvalidCastException(
                    $"Could not convert '{valueString}' ({valueTypeName}) to {type}.");
                OnDataValidationError(ex);
                return false;
            }
            else
            {
                return false;
            }
        }

        // Don't set the value if it's unchanged. If there is a binding error, we still have to set the value
        // in order to clear the error.
        if (TypeUtilities.IdentityEquals(LeafNode!.Value, value, type) && ErrorType == BindingErrorType.None)
            return true;

        var previousWritingValue = _writingValue;
        _writingValue = value;

        try
        {
            return setter.WriteValueToSource(value, _nodes);
        }
        catch
        {
            return false;
        }
        finally
        {
            _writingValue = previousWritingValue;
        }
    }

    private bool IsReplacingWrittenValue(object? value)
    {
        return _writingValue != BindingOperations.DoNothing &&
            !TypeUtilities.IdentityEquals(value, _writingValue, SourceType ?? typeof(object));
    }

    protected override bool ShouldLogError([NotNullWhen(true)] out AvaloniaObject? target)
    {
        if (!TryGetTarget(out target))
            return false;
        if (_nodes.Count > 0 && _nodes[0] is SourceNode sourceNode)
            return sourceNode.ShouldLogErrors(target);
        return true;
    }

    protected override void StartCore()
    {
        if (_source?.TryGetTarget(out var source) == true)
        {
            if (_nodes.Count > 0)
                _nodes[0].SetSource(source, null);
            else
                ConvertAndPublishValue(source, null);

            if (_mode is BindingMode.TwoWay or BindingMode.OneWayToSource &&
                TryGetTarget(out var target) &&
                TargetProperty is not null)
            {
                var trigger = UpdateSourceTrigger;

                if (trigger is UpdateSourceTrigger.PropertyChanged)
                    target.PropertyChanged += OnTargetPropertyChanged;
                else if (trigger is UpdateSourceTrigger.LostFocus && target is IInputElement ie)
                    ie.LostFocus += OnTargetLostFocus;
            }
        }
        else
        {
            OnNodeError(-1, "Binding Source is null.");
        }
    }

    protected override void StopCore()
    {
        StopDelayTimer();

        foreach (var node in _nodes)
            node.SetSource(AvaloniaProperty.UnsetValue, null);

        if (_mode is BindingMode.TwoWay or BindingMode.OneWayToSource &&
            TryGetTarget(out var target))
        {
            var trigger = UpdateSourceTrigger;

            if (trigger is UpdateSourceTrigger.PropertyChanged)
                target.PropertyChanged -= OnTargetPropertyChanged;
            else if (trigger is UpdateSourceTrigger.LostFocus && target is IInputElement ie)
                ie.LostFocus -= OnTargetLostFocus;
        }
    }

    private string CalculateErrorPoint(int nodeIndex)
    {
        // Build a string describing the binding chain up to the node that errored.
        var result = new StringBuilder();

        if (nodeIndex >= 0)
            _nodes[nodeIndex].BuildString(result);
        else
            result.Append("(source)");

        return result.ToString();
    }

    private void Log(AvaloniaObject target, string error, string errorPoint, LogEventLevel level = LogEventLevel.Warning)
    {
        if (!Logger.TryGet(level, LogArea.Binding, out var log))
            return;

        log.Log(
            target,
            "An error occurred binding {Property} to {Expression} at {ExpressionErrorPoint}: {Message}",
            (object?)TargetProperty ?? "(unknown)",
            Description,
            errorPoint,
            error);
    }

    private void ConvertAndPublishValue(object? value, BindingError? error, bool forceUpdate = false)
    {
        var isTargetNullValue = false;

        // All values other than UnsetValue and DoNothing should be passed to the converter.
        if (Converter is { } converter &&
            value != AvaloniaProperty.UnsetValue &&
            value != BindingOperations.DoNothing)
        {
            value = Convert(converter, ConverterCulture, ConverterParameter, value, TargetType, ref error);
        }

        // Check this here as the converter may return DoNothing.
        if (value == BindingOperations.DoNothing)
            return;

        // TargetNullValue only applies when the value is null: UnsetValue indicates that there
        // was a binding error so we don't want to use TargetNullValue in that case.
        if (value is null && TargetNullValue != AvaloniaProperty.UnsetValue)
        {
            value = ConvertFallback(TargetNullValue, nameof(TargetNullValue));
            isTargetNullValue = true;
        }

        // If we have a value, try to convert it to the target type.
        if (value != AvaloniaProperty.UnsetValue)
        {
            if (StringFormat is { } stringFormat &&
                (TargetType == typeof(object) || TargetType == typeof(string)) &&
                !isTargetNullValue)
            {
                // The string format applies if we're targeting a type that can accept a string
                // and the value isn't the TargetNullValue.
                value = string.Format(ConverterCulture, stringFormat, value);
            }
            else if (_targetTypeConverter is not null)
            {
                // Otherwise, if we have a target type converter, convert the value to the target type.
                value = ConvertFrom(_targetTypeConverter, value, ref error);
            }
        }

        // FallbackValue applies if the result from the binding, converter or target type converter
        // is UnsetValue.
        if (value == AvaloniaProperty.UnsetValue && FallbackValue != AvaloniaProperty.UnsetValue)
            value = ConvertFallback(FallbackValue, nameof(FallbackValue));

        // Publish the value.
        PublishValue(value, error, forceUpdate);
    }

    private void WriteTargetValueToSource()
    {
        Debug.Assert(_mode is BindingMode.TwoWay or BindingMode.OneWayToSource);

        StopDelayTimer();

        if (TryGetTarget(out var target) &&
            TargetProperty is not null)
        {
            WriteValueToSource(target.GetValue(TargetProperty));
        }
    }

    private void OnTargetLostFocus(object? sender, RoutedEventArgs e)
    {
        Debug.Assert(UpdateSourceTrigger is UpdateSourceTrigger.LostFocus);

        WriteTargetValueToSource();
    }

    private void OnTargetPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        Debug.Assert(_mode is BindingMode.TwoWay or BindingMode.OneWayToSource);
        Debug.Assert(UpdateSourceTrigger is UpdateSourceTrigger.PropertyChanged);

        if (e.Property != TargetProperty)
            return;

        // Don't write a value that this binding has just published back to the source: the
        // converter may not round-trip it (#22673). This includes UnsetValue, for which the target
        // falls back to its default value. A value changed by the target, e.g. through coercion,
        // differs from the published value and is still written back.
        if (IsPublishingValue && IsPublishedValue(e.Property))
            return;

        if (_uncommon?._delay is not { Ticks: > 0 } delay)
        {
            // The value must be read from the target object instead of using the value from the event
            // because the value may have changed again between the time the event was raised and now.
            WriteTargetValueToSource();
            return;
        }

        if (_uncommon!._delayTimer is { } delayTimer)
            delayTimer.Stop();
        else
            delayTimer = _uncommon._delayTimer = new DispatcherTimer(delay, DispatcherPriority.Normal, OnDelayTimerTick) { Tag = this };

        delayTimer.Start();
    }

    private bool IsPublishedValue(AvaloniaProperty property)
    {
        // The binding can be stopped by a handler of the change it is publishing.
        if (!IsRunning)
            return false;

        var value = GetValue();

        return value == AvaloniaProperty.UnsetValue ||
            (TryGetTarget(out var target) &&
             TypeUtilities.IdentityEquals(target.GetValue(property), value, TargetType));
    }

    // This is a static method so that the same delegate object can be reused by all expression instances
    private static void OnDelayTimerTick(object? sender, EventArgs e)
    {
        var expression = (BindingExpression)((DispatcherTimer)sender!).Tag!;
        expression.WriteTargetValueToSource();
    }

    private void StopDelayTimer() => _uncommon?._delayTimer?.Stop();

    private object? ConvertFallback(object? fallback, string fallbackName)
    {
        if (_targetTypeConverter is null || TargetType == typeof(object) || fallback == AvaloniaProperty.UnsetValue)
            return fallback;

        if (_targetTypeConverter.TryConvert(fallback, TargetType, ConverterCulture, out var result))
            return result;

        if (TryGetTarget(out var target))
            Log(target, $"Could not convert {fallbackName} '{fallback}' to '{TargetType}'.", LogEventLevel.Error);

        return AvaloniaProperty.UnsetValue;
    }

    private object? ConvertFrom(TargetTypeConverter? converter, object? value, ref BindingError? error)
    {
        if (converter is null)
            return value;

        if (converter.TryConvert(value, TargetType, ConverterCulture, out var result))
            return result;

        var valueString = value?.ToString() ?? "(null)";
        var valueTypeName = value?.GetType().FullName ?? "null";
        var message = $"Could not convert '{valueString}' ({valueTypeName}) to '{TargetType}'.";

        if (ShouldLogError(out var target))
            Log(target, message, LogEventLevel.Warning);

        error = new(new InvalidCastException(message), BindingErrorType.Error);
        return AvaloniaProperty.UnsetValue;
    }

    private bool TryConvertBack(Type valueType, ref object? value)
    {
        if (Converter is { } converter &&
            value != AvaloniaProperty.UnsetValue &&
            value != BindingOperations.DoNothing)
        {
            value = ConvertBack(converter, ConverterCulture, ConverterParameter, value, valueType);

            if (value is BindingNotification notification)
            {
                if (notification.Error is { } error)
                {
                    switch (notification.ErrorType)
                    {
                        case BindingErrorType.DataValidationError:
                            if (IsDataValidationEnabled)
                                OnDataValidationError(notification.Error);
                            break;
                        default:
                            if (ShouldLogError(out var target))
                                Log(target, error.Message);
                            PublishValue(UnchangedValue, new(error, BindingErrorType.Error));
                            break;
                    }

                    return false;
                }

                value = notification.Value;
            }
        }

        return true;
    }

    /// <summary>
    /// Uncommonly used fields are separated out to reduce memory usage.
    /// </summary>
    private class UncommonFields
    {
        public TimeSpan _delay;
        public DispatcherTimer? _delayTimer;
        public IValueConverter? _converter;
        public object? _converterParameter;
        public CultureInfo? _converterCulture;
        public object? _fallbackValue;
        public string? _stringFormat;
        public object? _targetNullValue;
        public UpdateSourceTrigger _updateSourceTrigger;
    }
}
