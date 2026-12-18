namespace Avalonia.PropertyStore
{
    /// <summary>
    /// Observes changes to a single property of an <see cref="AvaloniaObject"/>.
    /// </summary>
    internal interface IPropertyChangedObserver
    {
        /// <summary>
        /// Called when the effective value of an observed property changes.
        /// </summary>
        /// <param name="sender">The object on which the property changed.</param>
        /// <param name="e">The event args. They may be reused after the call returns.</param>
        void OnPropertyChanged(AvaloniaObject sender, AvaloniaPropertyChangedEventArgs e);
    }
}
