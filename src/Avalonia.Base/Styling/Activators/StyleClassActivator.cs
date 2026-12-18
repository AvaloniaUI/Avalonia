using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Avalonia.Controls;

namespace Avalonia.Styling.Activators
{
    /// <summary>
    /// An <see cref="IStyleActivator"/> which is active when a set of classes match those on a
    /// control.
    /// </summary>
    internal sealed class StyleClassActivator : StyleActivatorBase, IClassesChangedListener
    {
        private readonly List<string> _match;
        private readonly Classes _classes;

        public StyleClassActivator(Classes classes, List<string> match)
        {
            _classes = classes;
            _match = match;
        }

        public static bool AreClassesMatching(Classes classes, List<string> toMatch)
        {
            // Spans and string equality avoid interface calls and shared generic code,
            // which ahead-of-time compiled code can't devirtualize.
            var controlClasses = classes.AsSpan();
            var match = CollectionsMarshal.AsSpan(toMatch);
            var remainingMatches = match.Length;

            // Early bail out - we can't match if control does not have enough classes.
            if (controlClasses.Length < remainingMatches)
            {
                return false;
            }

            foreach (var c in controlClasses)
            {
                if (Contains(match, c))
                {
                    --remainingMatches;

                    // Already matched so we can skip checking other classes.
                    if (remainingMatches == 0)
                    {
                        break;
                    }
                }
            }

            return remainingMatches == 0;
        }

        private static bool Contains(ReadOnlySpan<string> values, string value)
        {
            foreach (var v in values)
            {
                if (string.Equals(v, value))
                    return true;
            }

            return false;
        }

        void IClassesChangedListener.Changed() => ReevaluateIsActive();
        protected override bool EvaluateIsActive() => AreClassesMatching(_classes, _match);
        protected override void Initialize() => _classes.AddListener(this);
        protected override void Deinitialize() => _classes.RemoveListener(this);
    }
}
