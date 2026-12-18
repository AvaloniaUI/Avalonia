using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Utilities;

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

        // Concrete types avoid interface calls, which ahead-of-time compiled code can't devirtualize.
        public static bool AreClassesMatching(Classes classes, List<string> toMatch)
        {
            int remainingMatches = toMatch.Count;
            int classesCount = classes.Count;

            // Early bail out - we can't match if control does not have enough classes.
            if (classesCount < remainingMatches)
            {
                return false;
            }

            for (var i = 0; i < classesCount; i++)
            {
                if (StringListHelpers.ContainsOrdinal(toMatch, classes[i]))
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

        void IClassesChangedListener.Changed() => ReevaluateIsActive();
        protected override bool EvaluateIsActive() => AreClassesMatching(_classes, _match);
        protected override void Initialize() => _classes.AddListener(this);
        protected override void Deinitialize() => _classes.RemoveListener(this);
    }
}
