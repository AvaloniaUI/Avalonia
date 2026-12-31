using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Avalonia.SourceGenerator;

namespace Avalonia.Animation.Easings
{
    /// <summary>
    /// Base class for all Easing classes.
    /// </summary>
    [TypeConverter(typeof(EasingTypeConverter))]
    public abstract partial class Easing : IEasing, IParsable<Easing>
    {
        /// <inheritdoc/>
        public abstract double Ease(double progress);

        private const string Namespace = "Avalonia.Animation.Easings";

        [SubtypesFactory(typeof(Easing), Namespace)]
        private static partial bool TryCreateEasingInstance(string type, [NotNullWhen(true)] out Easing? instance);

        /// <summary>
        /// Parses a Easing type string.
        /// </summary>
        /// <param name="e">The Easing type string.</param>
        /// <returns>Returns the instance of the parsed type.</returns>
        public static Easing Parse(string e) => Parse(e, null);

        /// <inheritdoc/>
        /// <summary>
        /// Parses an <see cref="Easing"/>. The provider is ignored.
        /// </summary>
        public static Easing Parse(string s, IFormatProvider? provider)
        {
            if (s is null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            return TryParse(s, provider, out var result) ? result : throw new FormatException($"Easing \"{s}\" was not found in {Namespace} namespace.");
        }

        /// <inheritdoc/>
        /// <summary>
        /// Tries to parse an <see cref="Easing"/>. The provider is ignored.
        /// </summary>
        public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, [MaybeNullWhen(false)] out Easing result)
        {
            result = null;

            if (s is null)
            {
                return false;
            }

            if (s.Contains(','))
            {
                if (!KeySpline.TryParse(s, CultureInfo.InvariantCulture, out var spline))
                {
                    return false;
                }

                result = new SplineEasing(spline);
                return true;
            }

            return TryCreateEasingInstance(s, out result);
        }
    }
}
