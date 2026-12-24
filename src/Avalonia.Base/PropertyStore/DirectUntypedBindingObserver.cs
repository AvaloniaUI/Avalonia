using System;
using System.Diagnostics.CodeAnalysis;
using Avalonia.Data;
using Avalonia.Threading;

namespace Avalonia.PropertyStore
{
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = TrimmingMessages.ImplicitTypeConversionSupressWarningMessage)]
    internal class DirectUntypedBindingObserver<T> : IObserver<object?>,
        IDisposable
    {
        private readonly ValueStore _owner;
        private readonly bool _hasDataValidation;
        private IDisposable? _subscription;

        public DirectUntypedBindingObserver(ValueStore owner, DirectPropertyBase<T> property)
        {
            _owner = owner;
            _hasDataValidation = property.GetMetadata(owner.Owner).EnableDataValidation ?? false;
            Property = property;
        }

        public DirectPropertyBase<T> Property { get;}

        public void Start(IObservable<object?> source)
        {
            _subscription = source.Subscribe(this);
        }

        public void Dispose()
        {
            _subscription?.Dispose();
            _subscription = null;
            _owner.OnLocalValueBindingCompleted(Property, this);

            if (_hasDataValidation)
                _owner.Owner.OnUpdateDataValidation(Property, BindingValueType.UnsetValue, null);
        }

        public void OnCompleted() => _owner.OnLocalValueBindingCompleted(Property, this);
        public void OnError(Exception error) => OnCompleted();

        public void OnNext(object? value)
        {
            var typed = BindingValue<T>.FromUntyped(value);

            if (Dispatcher.UIThread.CheckAccess())
                _owner.Owner.SetDirectValueUnchecked<T>(Property, typed);
            else
                Post(_owner.Owner, Property, typed);
        }

        // A separate method, so the closure is allocated only when posting, not on every call.
        private static void Post(AvaloniaObject instance, DirectPropertyBase<T> property, BindingValue<T> value)
        {
            Dispatcher.UIThread.Post(() => instance.SetDirectValueUnchecked(property, value));
        }
    }
}
