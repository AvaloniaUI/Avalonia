using System;
using System.Collections.Generic;
using Avalonia.Data;
using Avalonia.PropertyStore;

namespace Avalonia.Reactive
{
    internal class AvaloniaPropertyObservable<TSource,TResult> : LightweightObservableBase<TResult>, IDescription, IPropertyChangedObserver
    {
        private readonly WeakReference<AvaloniaObject> _target;
        private readonly AvaloniaProperty _property;
        private readonly Func<TSource, TResult>? _converter;
        private Optional<TResult> _value;

        public AvaloniaPropertyObservable(
            AvaloniaObject target,
            AvaloniaProperty property,
            Func<TSource,TResult>? converter = null)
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

            _value = default;
        }

        protected override void Subscribed(IObserver<TResult> observer, bool first)
        {
            if (_value.HasValue)
                observer.OnNext(_value.Value);
        }

        void IPropertyChangedObserver.OnPropertyChanged(AvaloniaObject sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (_converter is { } converter)
            {
                TSource newValueRaw;

                if (e is AvaloniaPropertyChangedEventArgs<TSource> typed)
                {
                    newValueRaw = AvaloniaObjectExtensions.GetValue(sender, typed.Property);
                }
                else
                {
                    newValueRaw = (TSource)sender.GetValue(e.Property)!;
                }

                PublishNewValue(converter(newValueRaw));
            }
            else
            {
                TResult newValue;

                if (e is AvaloniaPropertyChangedEventArgs<TResult> typed)
                {
                    newValue = AvaloniaObjectExtensions.GetValue(sender, typed.Property);
                }
                else
                {
                    newValue = (TResult)sender.GetValue(e.Property)!;
                }

                PublishNewValue(newValue);
            }
        }

        private void PublishNewValue(TResult newValue)
        {
            if (!_value.HasValue ||
                !EqualityComparer<TResult>.Default.Equals(newValue, _value.Value))
            {
                _value = newValue;
                PublishNext(_value.Value!);
            }
        }
    }
}
