// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Rulesets.Osu.Mods
{
    // Patchsu (0012): Flashlight periods and size changes.
    public static partial class OsuGimmickMods
    {
        /// <summary>
        /// Whether flashlight is active at each time when gimmick sections force or remove it, or null to use the selected mods.
        /// </summary>
        public static Func<double, bool>? FlashlightAt(IBeatmap beatmap, Mod[] mods)
        {
            if (beatmap.Gimmicks is not BeatmapGimmicks gimmicks)
                return null;

            bool selected = mods.Any(m => m is OsuModFlashlight);

            if (!gimmicks.Sections.Any(s => s.ForceFlashlight && (selected ? s.RemoveSelectedMods : canForce(new OsuModFlashlight(), mods))))
                return null;

            return t => levelWith(forcedAt(gimmicks, t, s => s.ForceFlashlight ? 1 : 0, selected), selected ? 1 : 0) > 0;
        }

        private static void applyFlashlight(BeatmapGimmicks gimmicks, Mod[] mods, List<Mod> added, double mapEnd)
        {
            var selected = mods.OfType<OsuModFlashlight>().FirstOrDefault();

            if (!gimmicks.Sections.Any(s => s.ForceFlashlight && (selected == null ? canForce(new OsuModFlashlight(), mods) : s.RemoveSelectedMods)))
                return;

            var periods = gimmicks.GetPeriods(t => levelWith(forcedAt(gimmicks, t, s => s.ForceFlashlight ? 1 : 0, selected != null), selected != null ? 1 : 0) > 0);

            // the selected flashlight keeps its size and fades.
            if (selected != null)
            {
                selected.ActivePeriods = periods.Select(p => (p, 0.0)).ToList();
                return;
            }

            var forced = new OsuModFlashlight
            {
                // fading in over the section starting the period.
                ActivePeriods = periods.Select(p => (p, gimmicks.Sections.FirstOrDefault(s => s.ForceFlashlight && s.FlashlightFadeIn && s.StartTime == p.Start) is GimmickSection fading
                                                     ? Math.Max((fading.EndTime < 0 ? mapEnd : fading.EndTime) - fading.StartTime, 0)
                                                     : 0)).ToList(),
                SizeChanges = sizeChanges(gimmicks, mapEnd),
            };

            // combo isn't passed to mods that aren't selected.
            forced.ComboBasedSize.Value = false;
            added.Add(forced);
        }

        /// <summary>
        /// The forced flashlight's size multiplier over time (<see cref="ModFlashlight.SizeChanges"/>), or null if no section sets it.
        /// </summary>
        private static List<(double, float, double)>? sizeChanges(BeatmapGimmicks gimmicks, double mapEnd)
        {
            if (!gimmicks.Sections.Any(s => s.ForceFlashlight && !float.IsNaN(s.FlashlightSize)))
                return null;

            var changes = new List<(double, float, double)>();
            float current = 1;

            foreach (var (start, end) in gimmicks.GetIntervals(mapEnd))
            {
                if (start == double.MinValue)
                    continue;

                double probe = BeatmapGimmicks.Probe(start, end);
                double rampEnd = end == double.MaxValue ? Math.Max(start, mapEnd) : end;
                float from = sizeAt(start);
                float to = sizeAt(rampEnd);

                // gradual sections go over the whole interval (from where the last one left off), steps take as long as the flashlight's fade.
                if (to != from)
                {
                    if (from != current)
                        changes.Add((start, from, 0));
                    changes.Add((start, to, rampEnd - start));
                }
                else if (from != current)
                    changes.Add((start, from, 200));

                current = to;

                float sizeAt(double t) => Math.Clamp(gimmicks.ValueAt(s => s.ForceFlashlight ? s.FlashlightSize : float.NaN, t, 1, mapEnd, probe), 0.1f, 4);
            }

            return changes;
        }
    }
}
