using System;
using Avalonia.Data.Core;

namespace Avalonia.Data;

/// <summary>
/// Receives pushed values from an <see cref="IPushBindingSource"/> attached via <see cref="PushBinding"/>.
/// </summary>
public interface IPushBindingTarget
{
    /// <summary>
    /// Gets the bound target object, or <see langword="null"/> if it has been collected.
    /// </summary>
    AvaloniaObject? Target { get; }

    /// <summary>
    /// Gets the target <see cref="AvaloniaProperty"/> being bound to, if known.
    /// </summary>
    AvaloniaProperty? TargetProperty { get; }

    /// <summary>
    /// Gets the expected target CLR type for the bound property.
    /// </summary>
    Type TargetType { get; }

    /// <summary>
    /// Pushes a new value directly into the bound property store.
    /// </summary>
    /// <param name="value">
    /// The value to publish, <see cref="AvaloniaProperty.UnsetValue"/> to clear the binding value,
    /// or <see cref="BindingOperations.DoNothing"/> to ignore the push.
    /// </param>
    void PushValue(object? value);
}

/// <summary>
/// A lightweight value source for <see cref="PushBinding"/> that pushes updates directly to a
/// <see cref="IPushBindingTarget"/> without expression-tree or reflection-path overhead.
/// </summary>
public interface IPushBindingSource
{
    /// <summary>
    /// Subscribes the given <paramref name="target"/> and returns an optional <see cref="IDisposable"/>
    /// that will be disposed when the binding stops (for example when a style deactivates or the binding is disposed).
    /// Implementations should typically push the initial value synchronously before returning.
    /// </summary>
    IDisposable? Subscribe(IPushBindingTarget target);
}

/// <summary>
/// Optional two-way extension of <see cref="IPushBindingSource"/> allowing target writes to propagate back to the source.
/// </summary>
public interface IPushBindingTwoWaySource : IPushBindingSource
{
    /// <summary>
    /// Writes a value from the bound target back to the source.
    /// </summary>
    /// <returns><see langword="true"/> if the write was accepted; otherwise <see langword="false"/>.</returns>
    bool WriteValueToSource(AvaloniaObject target, object? value);
}

/// <summary>
/// A lightweight <see cref="BindingBase"/> that connects an <see cref="IPushBindingSource"/> directly to
/// Avalonia's property store without building expression-tree nodes, reflection paths, or converter wrappers.
/// Ideal for theme engines, localization providers, and high-fan-out reactive token bindings in styles and templates.
/// </summary>
public sealed class PushBinding : BindingBase
{
    private readonly IPushBindingSource _source;

    /// <summary>
    /// Initializes a new instance of the <see cref="PushBinding"/> class backed by an <see cref="IPushBindingSource"/>.
    /// </summary>
    /// <param name="source">The push source to subscribe when the binding attaches.</param>
    /// <param name="priority">The default binding priority when not overridden by a style setter.</param>
    public PushBinding(IPushBindingSource source, BindingPriority priority = BindingPriority.LocalValue)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        Priority = priority;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="PushBinding"/> class backed by a subscribe delegate.
    /// </summary>
    /// <param name="subscribe">A delegate invoked when the binding starts.</param>
    /// <param name="priority">The default binding priority when not overridden by a style setter.</param>
    public PushBinding(Func<IPushBindingTarget, IDisposable?> subscribe, BindingPriority priority = BindingPriority.LocalValue)
        : this(new DelegatePushBindingSource(subscribe ?? throw new ArgumentNullException(nameof(subscribe))), priority)
    {
    }

    /// <summary>
    /// Gets or sets the default binding priority.
    /// </summary>
    public BindingPriority Priority { get; set; }

    /// <summary>
    /// Gets the underlying push binding source.
    /// </summary>
    public IPushBindingSource Source => _source;

    internal override BindingExpressionBase CreateInstance(
        AvaloniaObject target,
        AvaloniaProperty? targetProperty,
        object? anchor)
    {
        return new PushBindingExpression(_source, Priority, targetProperty);
    }

    private sealed class DelegatePushBindingSource(Func<IPushBindingTarget, IDisposable?> subscribe) : IPushBindingSource
    {
        public IDisposable? Subscribe(IPushBindingTarget target) => subscribe(target);
    }
}

internal sealed class PushBindingExpression : UntypedBindingExpressionBase, IPushBindingTarget
{
    private readonly IPushBindingSource _source;
    private IDisposable? _subscription;

    public PushBindingExpression(
        IPushBindingSource source,
        BindingPriority defaultPriority,
        AvaloniaProperty? targetProperty)
        : base(defaultPriority, targetProperty)
    {
        _source = source;
    }

    public override string Description => "PushBinding";

    AvaloniaObject? IPushBindingTarget.Target => TryGetTarget(out var target) ? target : null;

    AvaloniaProperty? IPushBindingTarget.TargetProperty => TargetProperty;

    Type IPushBindingTarget.TargetType => TargetType;

    void IPushBindingTarget.PushValue(object? value)
    {
        if (ReferenceEquals(value, BindingOperations.DoNothing))
            return;

        if (value is BindingNotification notification)
        {
            var error = notification.Error is not null
                ? new BindingError(notification.Error, notification.ErrorType)
                : null;
            PublishValue(notification.Value, error);
            return;
        }

        PublishValue(value);
    }

    protected override void StartCore()
    {
        if (_source is IPushBindingTwoWaySource && TryGetTarget(out var target))
            target.PropertyChanged += OnTargetPropertyChanged;

        _subscription = _source.Subscribe(this);
    }

    protected override void StopCore()
    {
        if (_source is IPushBindingTwoWaySource && TryGetTarget(out var target))
            target.PropertyChanged -= OnTargetPropertyChanged;

        var sub = _subscription;
        _subscription = null;
        sub?.Dispose();
    }

    private void OnTargetPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == TargetProperty
            && !IsPublishingValue
            && _source is IPushBindingTwoWaySource twoWay
            && sender is AvaloniaObject target)
        {
            twoWay.WriteValueToSource(target, e.NewValue);
        }
    }

    internal override bool WriteValueToSource(object? value)
    {
        if (_source is IPushBindingTwoWaySource twoWay && TryGetTarget(out var target))
            return twoWay.WriteValueToSource(target, value);

        return false;
    }
}
