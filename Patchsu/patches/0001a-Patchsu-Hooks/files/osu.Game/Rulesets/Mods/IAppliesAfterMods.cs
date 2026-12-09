// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;

namespace osu.Game.Rulesets.Mods
{
    /// <summary>
    /// Patchsu: marks a mod that must run before other mods of the same stage, whatever order they were selected in.
    /// </summary>
    public interface IAppliesBeforeMods
    {
    }

    /// <summary>
    /// Patchsu: a mod that has to be applied after some other mods of the same stage, whatever order they were selected in.
    /// Only a selection that holds such a pair is reordered; every other selection keeps its order.
    /// </summary>
    public interface IAppliesAfterMods
    {
        bool AppliesAfter(Mod other);

        static IEnumerable<T> InApplicationOrder<T>(IReadOnlyList<Mod> mods)
            where T : class
        {
            if (!mods.Any(static m => m is (IAppliesAfterMods or IAppliesBeforeMods) and T))
                return mods.OfType<T>();

            var ordered = mods.Where(static m => m is T).ToList();

            // Move IAppliesBeforeMods mods stably to the front before applying IAppliesAfterMods rules.
            int frontInsert = 0;

            for (int i = 0; i < ordered.Count; i++)
            {
                if (ordered[i] is not IAppliesBeforeMods)
                    continue;

                if (i != frontInsert)
                {
                    var moved = ordered[i];
                    ordered.RemoveAt(i);
                    ordered.Insert(frontInsert, moved);
                }

                frontInsert++;
            }

            // Move each such mod right after the last mod it has to follow. Bounded, in case two mods ask to follow each other.
            for (int i = 0, moves = 0; i < ordered.Count && moves <= ordered.Count * ordered.Count; i++)
            {
                if (ordered[i] is not IAppliesAfterMods mod)
                    continue;

                int last = ordered.FindLastIndex(other => mod.AppliesAfter(other));
                if (last <= i)
                    continue;

                var moved = ordered[i];
                ordered.RemoveAt(i);
                ordered.Insert(last, moved);
                moves++;
                i--;
            }

            return ordered.Cast<T>();
        }
    }
}
