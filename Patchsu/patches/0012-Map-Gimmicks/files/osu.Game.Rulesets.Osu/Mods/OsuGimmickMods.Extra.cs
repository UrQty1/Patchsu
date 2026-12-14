// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Mods;
using osu.Game.Scoring;
using osu.Game.Utils;

namespace osu.Game.Rulesets.Osu.Mods
{
    // Patchsu (0012): the other mods of GimmickSection.Mods. Each is forced with its settings where the latest started section having it decides,
    // or removed where an Invert section has it, from players who selected it. createGated limits each mod to its periods.
    public static partial class OsuGimmickMods
    {
        private static readonly OsuRuleset osu_ruleset = new OsuRuleset();

        /// <summary>
        /// A mod of <see cref="GimmickSection.Mods"/> and where it applies, or the selected mod it replaces (Invert) with its periods.
        /// </summary>
        private readonly record struct ExtraMod(Mod Mod, List<Period> Periods, Mod? Selected);

        private static List<ExtraMod> extraMods(BeatmapGimmicks gimmicks, Mod[] mods)
        {
            var result = new List<ExtraMod>();
            var sections = gimmicks.Sections;

            // each section's mods with their JSON, which tells settings apart.
            var sectionMods = new (string Acronym, string Key, Online.API.APIMod Mod)[sections.Count][];
            var acronyms = new List<string>();

            for (int i = 0; i < sections.Count; i++)
            {
                sectionMods[i] = sections[i].ParsedMods.Where(m => canGate(m.Acronym)).Select(m => (m.Acronym, JsonConvert.SerializeObject(m), m)).ToArray();

                foreach (var (acronym, _, _) in sectionMods[i])
                {
                    if (!acronyms.Contains(acronym))
                        acronyms.Add(acronym);
                }
            }

            foreach (string acronym in acronyms)
            {
                var selected = mods.FirstOrDefault(m => m.Acronym == acronym);

                if (selected != null)
                {
                    if (!canInvert(acronym))
                        continue;

                    var kept = gimmicks.GetPeriods(t => !sectionsAt(t).Any(i => sections[i].RemoveSelectedMods && sectionMods[i].Any(m => m.Acronym == acronym)));

                    if (!isFullMap(kept))
                        result.Add(new ExtraMod(selected.DeepClone(), kept, selected));

                    continue;
                }

                foreach (var (_, key, apiMod) in sectionMods.SelectMany(m => m).Where(m => m.Acronym == acronym).DistinctBy(m => m.Key))
                {
                    var mod = apiMod.ToMod(osu_ruleset);
                    if (mod is UnknownMod || !canForce(mod, mods))
                        continue;

                    var periods = gimmicks.GetPeriods(t => keyAt(t) == key);
                    if (periods.Count > 0)
                        result.Add(new ExtraMod(mod, periods, null));
                }

                string? keyAt(double time)
                {
                    string? current = null;

                    foreach (int i in sectionsAt(time))
                    {
                        foreach (var m in sectionMods[i])
                        {
                            if (m.Acronym == acronym)
                                current = m.Key;
                        }
                    }

                    return current;
                }
            }

            return result;

            IEnumerable<int> sectionsAt(double time)
            {
                for (int i = 0; i < sections.Count && sections[i].StartTime <= time; i++)
                {
                    if (sections[i].Contains(time))
                        yield return i;
                }
            }
        }

        /// <summary>
        /// Adds the forced mods of <see cref="GimmickSection.Mods"/> to <paramref name="added"/>.
        /// </summary>
        /// <returns>The selected mods they replace (Invert).</returns>
        private static List<Mod>? applyExtraMods(BeatmapGimmicks gimmicks, Mod[] mods, List<Mod> added)
        {
            List<Mod>? replaced = null;

            foreach (var extra in extraMods(gimmicks, mods))
            {
                var tracker = new PeriodTracker(extra.Periods);

                added.Add(gateOf(extra.Mod.Acronym)!(extra.Mod, t => tracker.IsInAny(t), extra.Periods));

                if (extra.Selected != null)
                    (replaced ??= new List<Mod>()).Add(extra.Selected);
            }

            return replaced;
        }

        private static bool canGate(string acronym) => gateOf(acronym) != null;

        /// <summary>
        /// Whether a selected mod can be replaced by one limited to periods. Mods the player applies from its selected mods (e.g. fail overrides) can't.
        /// </summary>
        private static bool canInvert(string acronym) => false;

        /// <summary>
        /// Returns <paramref name="mod"/> (or a mod doing the same) limited to <paramref name="periods"/>; <paramref name="activeAt"/> tells whether a time is in them.
        /// </summary>
        private delegate Mod Gate(Mod mod, Func<double, bool> activeAt, IReadOnlyList<Period> periods);

        /// <summary>
        /// How a mod of <see cref="GimmickSection.Mods"/> is limited to its sections, or null if it can't be forced.
        /// The editor offers the same mods (<c>GimmickModSelectOverlay.IsExtraMod</c>).
        /// </summary>
        private static Gate? gateOf(string acronym) => acronym switch
        {
            _ => null,
        };
    }
}
