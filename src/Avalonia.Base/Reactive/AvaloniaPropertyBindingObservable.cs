using System;
using System.Collections.Generic;
using Avalonia.Data;
using Avalonia.PropertyStore;

namespace Avalonia.Reactive
{
    internal class AvaloniaPropertyBindingObservable<TSource,TResult> : LightweightObservableBase<BindingValue<TResult>>, IDescription, IPropertyChangedObserver
    {
        private readonly WeakReference<AvaloniaObject> _target;
        private readonly AvaloniaProperty _property;
        private readonly Func<TSource, TResult>? _converter;
        private BindingValue<TResult> _value = BindingValue<TResult>.Unset;

        public AvaloniaPropertyBindingObservable(
            AvaloniaObject target,
            AvaloniaProperty property,
            Func<TSource, TResult>? converter = null)
        {
            _target = new WeakReference<AvaloniaObject>(target);
            _property = property;
            _converter = converter;
        }

        public string Description => $"{_target.GetType().Name}.{_property.Name}";

        protected override void Initialize()
        {
            if (_target.TryGetTarget(out var target))
            {
                if (_converter is { } converter)
                {
                    var unconvertedValue = (TSource)target.GetValue(_property)!;
                    _value = converter(unconvertedValue);
                }
                else
                {
                    _value = (TResult)target.GetValue(_property)!;
                }

                target.AddPropertyChangedObserver(_property, this);
            }
        }

        protected override void Deinitialize()
        {
            if (_target.TryGetTarget(out var target))
                target.RemovePropertyChangedObserver(_property, this);
        }

        protected override void Subscribed(IObserver<BindingValue<TResult>> observer, bool first)
        {
            if (_value.Type != BindingValueType.UnsetValue)
            {
                observer.OnNext(_value);
            }
        }

        void IPropertyChangedObserver.OnPropertyChanged(AvaloniaObject sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (_converter is { } converter)
            {
                if (e is AvaloniaPropertyChangedEventArgs<TSource> typedArgs)
                {
                    PublishValue(converter(sender.GetValue<TSource>(typedArgs.Property)));
                }
                else
                {
                    var newValue = sender.GetValue(e.Property);

                    if (newValue is TSource source)
                    {
                        newValue = converter(source);
                    }

                    PublishUntypedValue(newValue);
                }
            }
            else if (e is AvaloniaPropertyChangedEventArgs<TResult> typedArgs)
            {
                PublishValue(sender.GetValue<TResult>(typedArgs.Property));
            }
            else
            {
                PublishUntypedValue(sender.GetValue(e.Property));
            }
        }

        private void PublishValue(TResult newValue)
        {
            if (!_value.HasValue || !EqualityComparer<TResult>.Default.Equals(newValue, _value.Value))
            {
                _value = newValue;
                PublishNext(_value);
            }
        }

        private void PublishUntypedValue(object? newValue)
        {
            if (!Equals(newValue, _value))
            {
                _value = (TResult)newValue!;
                PublishNext(_value);
            }
        }
    }
}
