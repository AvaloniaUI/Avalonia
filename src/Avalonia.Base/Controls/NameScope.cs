using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.LogicalTree;
using Avalonia.Utilities;

namespace Avalonia.Controls
{
    /// <summary>
    /// Implements a name scope.
    /// </summary>
    public class NameScope : INameScope
    {
        /// <summary>
        /// Defines the NameScope attached property.
        /// </summary>
        public static readonly AttachedProperty<INameScope?> NameScopeProperty =
            AvaloniaProperty.RegisterAttached<NameScope, StyledElement, INameScope?>("NameScope");

        /// <inheritdoc/>
        public bool IsCompleted { get; private set; }
        
        private Dictionary<string, object>? _inner;

        private Dictionary<string, SynchronousCompletionAsyncResultSource<object?>>? _pendingSearches;
        
        /// <summary>
        /// Gets the value of the attached <see cref="NameScopeProperty"/> on a styled element.
        /// </summary>
        /// <param name="styled">The styled element.</param>
        /// <returns>The value of the NameScope attached property.</returns>
        public static INameScope? GetNameScope(StyledElement styled)
        {
            _ = styled ?? throw new ArgumentNullException(nameof(styled));

            return styled.GetValue(NameScopeProperty);
        }

        /// <summary>
        /// Sets the value of the attached <see cref="NameScopeProperty"/> on a styled element.
        /// </summary>
        /// <param name="styled">The styled element.</param>
        /// <param name="value">The value to set.</param>
        public static void SetNameScope(StyledElement styled, INameScope? value)
        {
            _ = styled ?? throw new ArgumentNullException(nameof(styled));

            styled.SetValue(NameScopeProperty, value);
        }

        /// <inheritdoc />
        public void Register(string name, object element)
        {
            if (IsCompleted)
                throw new InvalidOperationException("NameScope is completed, no further registrations are allowed");

            _ = name ?? throw new ArgumentNullException(nameof(name));
            _ = element ?? throw new ArgumentNullException(nameof(element));

            _inner ??= new();

            if (_inner.TryGetValue(name, out var existing))
            {
                if (existing != element)
                {
                    throw new ArgumentException($"Control with the name '{name}' already registered.");
                }
            }
            else
            {
                _inner.Add(name, element);
                if (_pendingSearches != null && _pendingSearches.Remove(name, out var tcs))
                {
                    tcs.SetResult(element);
                }
            }
        }

        public SynchronousCompletionAsyncResult<object?> FindAsync(string name)
        {
            var found = Find(name);
            if (found != null)
                return new SynchronousCompletionAsyncResult<object?>(found);
            if (IsCompleted)
                return new SynchronousCompletionAsyncResult<object?>((object?)null);

            _pendingSearches ??= new();

            if (!_pendingSearches.TryGetValue(name, out var tcs))
                // We are intentionally running continuations synchronously here
                _pendingSearches[name] = tcs = new SynchronousCompletionAsyncResultSource<object?>();

            return tcs.AsyncResult;
        }

        /// <inheritdoc />
        public object? Find(string name)
        {
            _ = name ?? throw new ArgumentNullException(nameof(name));

            return _inner != null && _inner.TryGetValue(name, out var result) ? result : null;
        }

        public void Complete()
        {
            IsCompleted = true;

            if (_pendingSearches is { } searches)
            {
                _pendingSearches = null;
                foreach (var search in searches)
                    search.Value.TrySetResult(null);
            }
        }

        
    }
}
