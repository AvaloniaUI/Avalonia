using System;
using System.Diagnostics.CodeAnalysis;
using Avalonia.Animation;
using Avalonia.Animation.Animators;
using Avalonia.Reactive;
using Avalonia.Rendering.Composition.Expressions;
using Avalonia.Utilities;

// ReSharper disable once CheckNamespace
namespace Avalonia.Media;

public class Effect : Animatable, IAffectsRender
{
    /// <summary>
    /// Marks a property as affecting the brush's visual representation.
    /// </summary>
    /// <param name="properties">The properties.</param>
    /// <remarks>
    /// After a call to this method in a brush's static constructor, any change to the
    /// property will cause the <see cref="Invalidated"/> event to be raised on the brush.
    /// </remarks>
    protected static void AffectsRender<T>(params AvaloniaProperty[] properties)
        where T : Effect
    {
        var invalidateObserver = new AnonymousObserver<AvaloniaPropertyChangedEventArgs>(
            static e => (e.Sender as T)?.RaiseInvalidated(EventArgs.Empty));

        foreach (var property in properties)
        {
            property.Changed.Subscribe(invalidateObserver);
        }
    }

    /// <summary>
    /// Raises the <see cref="Invalidated"/> event.
    /// </summary>
    /// <param name="e">The event args.</param>
    protected void RaiseInvalidated(EventArgs e) => Invalidated?.Invoke(this, e);

    /// <inheritdoc />
    public event EventHandler? Invalidated;


    public static IEffect Parse(string s) => Parse(s, null);

    /// <summary>
    /// Parses an <see cref="IEffect"/>. The provider is ignored.
    /// </summary>
    public static IEffect Parse(string s, IFormatProvider? provider)
    {
        if (s is null)
        {
            throw new ArgumentNullException(nameof(s));
        }

        return TryParse(s, provider, out var result) ? result : throw new FormatException("Unable to parse effect: " + s);
    }

    /// <summary>
    /// Tries to parse an <see cref="IEffect"/>. The provider is ignored.
    /// </summary>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, [MaybeNullWhen(false)] out IEffect result)
    {
        result = null;

        if (s is null)
        {
            return false;
        }

        var span = s.AsSpan();
        var r = new TokenParser(span);
        if (r.TryConsume("blur"))
        {
            if (!r.TryConsume('(') || !r.TryParseDouble(out var radius) || !r.TryConsume(')') || !r.IsEofWithWhitespace())
                return false;
            result = new ImmutableBlurEffect(radius);
            return true;
        }

       
        if (r.TryConsume("drop-shadow"))
        {
            if (!r.TryConsume('(') || !r.TryParseDouble(out var offsetX)
                                   || !r.TryParseDouble(out var offsetY))
                return false;
            double blurRadius = 0;
            var color = Colors.Black;
            if (!r.TryConsume(')'))
            {
                if (!r.TryParseDouble(out blurRadius) || blurRadius < 0)
                    return false;
                if (!r.TryConsume(')'))
                {
                    var endOfExpression = s.LastIndexOf(")", StringComparison.Ordinal);
                    if (endOfExpression == -1)
                        return false;

                    if (!new TokenParser(span.Slice(endOfExpression + 1)).IsEofWithWhitespace())
                        return false;

                    if (!Color.TryParse(span.Slice(r.Position, endOfExpression - r.Position).TrimEnd(), out color))
                        return false;
                    result = new ImmutableDropShadowEffect(offsetX, offsetY, blurRadius, color, 1);
                    return true;
                }
            }
            if (!r.IsEofWithWhitespace())
                return false;
            result = new ImmutableDropShadowEffect(offsetX, offsetY, blurRadius, color, 1);
            return true;
        }

        return false;
    }

    static Effect()
    {
        EffectAnimator.EnsureRegistered();
    }

    internal Effect()
    {
        
    }
}