// ReSharper disable once CheckNamespace

using System;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Avalonia.Metadata;

namespace Avalonia.Media;

[TypeConverter(typeof(EffectConverter))]
[NotClientImplementable]
public interface IEffect : IParsable<IEffect>
{
    static IEffect IParsable<IEffect>.Parse(string s, IFormatProvider? provider) => Effect.Parse(s, provider);

    static bool IParsable<IEffect>.TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, [MaybeNullWhen(false)] out IEffect result) =>
        Effect.TryParse(s, provider, out result);
}

public interface IMutableEffect : IEffect
{
    /// <summary>
    /// Creates an immutable clone of the effect.
    /// </summary>
    /// <returns>The immutable clone.</returns>
    internal IImmutableEffect ToImmutable();
}

public interface IImmutableEffect : IEffect, IEquatable<IEffect>
{
    
}