// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using osu.Game.Beatmaps;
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
        /// A mod of <see cref="GimmickSection.Mods"/> and where it applies, or a copy of the selected mod it replaces (Invert) with where it's kept.
        /// Section ends belong to sections, so a replaced mod is active where the removing sections (<paramref name="Removed"/>) aren't.
        /// </summary>
        private readonly record struct ExtraMod(Mod Mod, List<Period> Periods, Mod? Selected = null, List<Period>? Removed = null);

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
                    // clashing mods are removed even where Invert can't (Easy).
                    Func<double, bool> removedAt = t => sectionsAt(t).Any(i => sections[i].RemoveSelectedMods && (canInvert(acronym) || sections[i] is ClashRemoval)
                                                                              && sectionMods[i].Any(m => m.Acronym == acronym));
                    var removed = gimmicks.GetPeriods(removedAt);

                    if (removed.Count > 0)
                        result.Add(new ExtraMod(selected.DeepClone(), gimmicks.GetPeriods(t => !removedAt(t)), selected, removed));

                    continue;
                }

                foreach (var (_, key, apiMod) in sectionMods.SelectMany(m => m).Where(m => m.Acronym == acronym).DistinctBy(m => m.Key))
                {
                    var mod = apiMod.ToMod(osu_ruleset);
                    if (mod is UnknownMod)
                        continue;

                    var periods = gimmicks.GetPeriods(t => keyAt(t) == key);
                    if (periods.Count > 0)
                        result.Add(new ExtraMod(mod, periods));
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
                Func<double, bool> activeAt;

                if (extra.Removed != null)
                {
                    var removed = new PeriodTracker(extra.Removed);
                    activeAt = t => !removed.IsInAny(t);
                }
                else
                {
                    var tracker = new PeriodTracker(extra.Periods);
                    activeAt = t => tracker.IsInAny(t);
                }

                added.Add(gateOf(extra.Mod.Acronym)!(extra.Mod, activeAt, extra.Periods));

                if (extra.Selected != null)
                    (replaced ??= new List<Mod>()).Add(extra.Selected);
            }

            return replaced;
        }

        /// <summary>
        /// Where forced Relax / Autopilot play the objects, so they give no difficulty (and PP), or null.
        /// </summary>
        public static Func<double, bool>? NoDifficultyAt(IBeatmap beatmap, Mod[] mods)
        {
            if (beatmap.Gimmicks is not BeatmapGimmicks gimmicks || !gimmicks.Sections.Any(s => s.Mods.Length > 0))
                return null;

            var forced = extraMods(resolveClashes(gimmicks, mods), mods).Where(e => e.Selected == null && e.Mod.Acronym is "RX" or "AP").SelectMany(e => e.Periods).ToArray();
            if (forced.Length == 0)
                return null;

            // merged, the tracker needs periods that don't overlap.
            var periods = gimmicks.GetPeriods(t => forced.Any(p => t >= p.Start && t <= p.End));

            var tracker = new PeriodTracker(periods);
            return t => tracker.IsInAny(t);
        }

        // forced Easy with any settings (they're only its extra lives).
        private static Func<double, bool>? easyAtOf(GimmickEasy[] easies)
        {
            if (easies.Length == 0)
                return null;

            return t =>
            {
                for (int i = 0; i < easies.Length; i++)
                {
                    if (easies[i].ActiveAt(t))
                        return true;
                }

                return false;
            };
        }

        private static T withSettings<T>(T gated, Mod mod)
            where T : Mod
        {
            gated.CopyCommonSettingsFrom(mod);
            return gated;
        }

        private static bool canGate(string acronym) => gateOf(acronym) != null;

        /// <summary>
        /// Whether a selected mod can be replaced by one limited to periods. Mods the player applies from its selected mods (fail overrides),
        /// or which change the whole beatmap's difficulty, can't.
        /// </summary>
        private static bool canInvert(string acronym) => acronym is not ("NF" or "EZ");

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
            // beatmap changing mods.
            "MR" or "DY" or "RS" or "SL" or "SA" or "SP" => (mod, activeAt, _) => new GimmickSectionMod(mod, activeAt),
            // visibility mods, per object.
            "TR" or "WG" or "SI" or "GR" or "DF" => (mod, activeAt, _) =>
            {
                ((ModWithVisibilityAdjustment)mod).ActiveAt = activeAt;
                return mod;
            },

            // drawable / per-frame mods, through subclasses deciding per object or frame.
            "SO" => (_, activeAt, _) => new GimmickSpunOut { ActiveAt = activeAt },
            "RX" => (_, activeAt, _) => new GimmickRelax { ActiveAt = activeAt },
            "AP" => (_, activeAt, _) => new GimmickAutopilot { ActiveAt = activeAt },
            "NF" => (_, activeAt, _) => new GimmickNoFail { ActiveAt = activeAt },
            "EZ" => (_, activeAt, _) => new GimmickEasy { ActiveAt = activeAt },
            "BL" => (_, _, periods) => new GimmickBlinds { Periods = new GimmickPeriods(periods) },
            "BR" => (mod, _, periods) => withSettings(new GimmickBarrelRoll { Periods = new GimmickPeriods(periods) }, mod),
            "NS" => (mod, activeAt, _) => withSettings(new GimmickNoScope { ActiveAt = activeAt }, mod),
            "BM" => (mod, activeAt, _) => withSettings(new GimmickBloom { ActiveAt = activeAt }, mod),
            "MG" => (mod, activeAt, _) => withSettings(new GimmickMagnetised { ActiveAt = activeAt }, mod),
            "RP" => (mod, activeAt, _) => withSettings(new GimmickRepel { ActiveAt = activeAt }, mod),
            "DP" => (mod, activeAt, _) => withSettings(new GimmickDepth { ActiveAt = activeAt }, mod),
            "AD" => (mod, activeAt, _) => withSettings(new GimmickApproachDifferent { ActiveAt = activeAt }, mod),
            "FR" => (mod, activeAt, _) => withSettings(new GimmickFreezeFrame { ActiveAt = activeAt }, mod),
            "SY" => (mod, activeAt, _) => withSettings(new GimmickSynesthesia { ActiveAt = activeAt }, mod),
            "MU" => (mod, _, periods) => withSettings(new GimmickMuted { Periods = new GimmickPeriods(periods) }, mod),
            "BU" => (_, activeAt, _) => new GimmickBubbles { ActiveAt = activeAt },
            "AS" => (mod, activeAt, _) => withSettings(new GimmickAdaptiveSpeed { ActiveAt = activeAt }, mod),

            _ => null,
        };
    }
}
