// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Rulesets.Osu.Mods
{
    // Patchsu (0012): Single tap and Alternate.
    public static partial class OsuGimmickMods
    {
        private static void applyInput(BeatmapGimmicks gimmicks, Mod[] mods, List<Mod> added)
        {
            var selected = mods.OfType<InputBlockingMod>().FirstOrDefault();
            int selectedLevel = level(selected);

            if (selected == null && !canForce(new OsuModAlternate(), mods))
                return;

            if (!gimmicks.Sections.Any(s => inputLevel(s) > 0 && (selected == null || s.RemoveSelectedMods || inputLevel(s) != selectedLevel)))
                return;

            // forced Single tap / Alternate replace each other and a selected one.
            Func<double, int> levelAt = t =>
            {
                int forced = forcedAt(gimmicks, t, inputLevel, selected != null, selectedLevel);
                return forced < 0 ? 0 : forced > 0 ? forced : selectedLevel;
            };

            if (selected != null)
                selected.ActivePeriods = gimmicks.GetPeriods(t => levelAt(t) == selectedLevel);

            foreach (InputBlockingMod mod in new InputBlockingMod[] { new OsuModSingleTap(), new OsuModAlternate() })
            {
                int modLevel = level(mod);
                if (modLevel == selectedLevel)
                    continue;

                var periods = gimmicks.GetPeriods(t => levelAt(t) == modLevel);

                if (periods.Count > 0)
                {
                    mod.ActivePeriods = periods;
                    added.Add(mod);
                }
            }

            static int inputLevel(GimmickSection s) => s.ForceAlternate ? 2 : s.ForceSingleTap ? 1 : 0;

            static int level(InputBlockingMod? mod) => mod switch
            {
                OsuModAlternate => 2,
                OsuModSingleTap => 1,
                _ => 0
            };
        }
    }
}
