using System;
using Avalonia.PropertyStore;

namespace Avalonia.Reactive
{
    internal class AvaloniaPropertyChangedObservable : 
        LightweightObservableBase<AvaloniaPropertyChangedEventArgs>,
        IDescription,
        IPropertyChangedObserver
    {
        private readonly WeakReference<AvaloniaObject> _target;
        private readonly AvaloniaProperty _property;

        public AvaloniaPropertyChangedObservable(
            AvaloniaObject target,
            AvaloniaProperty property)
        {
            _target = new WeakReference<AvaloniaObject>(target);
            _property = property;
        }

        public string Description => $"{_target.GetType().Name}.{_property.Name}";

        protected override void Initialize()
        {
            if (_target.TryGetTarget(out var target))
            {
                target.AddPropertyChangedObserver(_property, this);
            }
        }

        protected override void Deinitialize()
        {
            if (_target.TryGetTarget(out var target))
            {
                target.RemovePropertyChangedObserver(_property, this);
            }
        }

        void IPropertyChangedObserver.OnPropertyChanged(AvaloniaObject sender, AvaloniaPropertyChangedEventArgs e)
        {
            PublishNext(e);
        }
    }
}
