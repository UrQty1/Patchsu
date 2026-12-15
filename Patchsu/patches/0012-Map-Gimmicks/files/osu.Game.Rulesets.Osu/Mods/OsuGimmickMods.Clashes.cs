// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Online.API;
using osu.Game.Rulesets.Mods;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.Osu.Mods
{
    // Patchsu (0012): forced mods that selected mods can't be combined with (GimmickSection.RemoveClashingMods).
    public static partial class OsuGimmickMods
    {
        /// <summary>
        /// A section added by <see cref="resolveClashes"/>: removes a selected mod (<see cref="GimmickSection.RemoveSelectedMods"/>) where a forced mod clashes with it.
        /// Removes Easy too, which Invert doesn't.
        /// </summary>
        private sealed class ClashRemoval : GimmickSection
        {
        }

        /// <summary>
        /// The sections as they apply with the selected mods. A forced mod a selected one can't be combined with is dropped from its section,
        /// unless the section removes clashing mods and all of them can be removed: then <see cref="ClashRemoval"/> sections remove them there.
        /// Returns <paramref name="gimmicks"/> itself if nothing clashes.
        /// </summary>
        private static BeatmapGimmicks resolveClashes(BeatmapGimmicks gimmicks, Mod[] mods)
        {
            if (mods.Length == 0 || !gimmicks.Sections.Any(s => s.ForcesMods))
                return gimmicks;

            List<GimmickSection>? sections = null;

            for (int i = 0; i < gimmicks.Sections.Count; i++)
            {
                var section = gimmicks.Sections[i];
                var resolved = section;
                List<GimmickSection>? removals = null;
                List<Mod>? removed = null;

                if (section.ForcesMods)
                {
                    foreach (var (forced, drop) in forcedModsOf(section))
                    {
                        var clashing = mods.Where(m => clashes(forced, m, section)).ToArray();
                        if (clashing.Length == 0)
                            continue;

                        if (section.RemoveClashingMods && clashing.All(m => removedWithForced(forced, m) || removalOf(m, section) != null))
                        {
                            foreach (var selected in clashing.Where(m => !removedWithForced(forced, m) && removed?.Contains(m) != true))
                            {
                                (removed ??= new List<Mod>()).Add(selected);
                                (removals ??= new List<GimmickSection>()).Add(removalOf(selected, section)!);
                            }

                            continue;
                        }

                        if (ReferenceEquals(resolved, section))
                            resolved = section.Clone();

                        drop(resolved);
                    }
                }

                if (sections == null && (!ReferenceEquals(resolved, section) || removals != null))
                    sections = gimmicks.Sections.Take(i).ToList();

                if (sections == null)
                    continue;

                sections.Add(resolved);
                if (removals != null)
                    sections.AddRange(removals);
            }

            if (sections == null)
                return gimmicks;

            var result = new BeatmapGimmicks();
            foreach (var s in sections)
                result.Add(s);

            return result;
        }

        /// <summary>
        /// The mods a section forces, each with how to drop it from a copy of the section.
        /// </summary>
        private static IEnumerable<(Mod Mod, Action<GimmickSection> Drop)> forcedModsOf(GimmickSection section)
        {
            if (section.ForceHidden || section.HideApproachCircles)
                yield return (new OsuModHidden(), s => s.ForceHidden = s.HideApproachCircles = false);
            if (section.ForceTraceable)
                yield return (new OsuModTraceable(), s => s.ForceTraceable = false);
            if (section.ForceHardRock)
                yield return (new OsuModHardRock(), s => s.ForceHardRock = false);
            if (section.ForceFlashlight)
                yield return (new OsuModFlashlight(), s => s.ForceFlashlight = false);
            if (section.ForceSingleTap)
                yield return (new OsuModSingleTap(), s => s.ForceSingleTap = false);
            if (section.ForceAlternate)
                yield return (new OsuModAlternate(), s => s.ForceAlternate = false);
            if (section.ForceOneEye && one_eye_type != null)
                yield return ((Mod)Activator.CreateInstance(one_eye_type)!, s => s.ForceOneEye = false);
            if (section.ForceClickControl && click_control_type != null)
                yield return ((Mod)Activator.CreateInstance(click_control_type)!, s => s.ForceClickControl = false);
            if (section.ForceMetronome && metronome_type != null)
                yield return ((Mod)Activator.CreateInstance(metronome_type)!, s => s.ForceMetronome = false);
            if (section.ForceHitSounder && hit_sounder_type != null)
                yield return ((Mod)Activator.CreateInstance(hit_sounder_type)!, s => s.ForceHitSounder = false);
            if (section.ForceMafham && mafham_type != null)
                yield return ((Mod)Activator.CreateInstance(mafham_type)!, s => s.ForceMafham = false);
            if (section.SpeedMod != GimmickSpeedMod.None)
                yield return (speedModOf(section.SpeedMod), s => s.SpeedMod = GimmickSpeedMod.None);

            foreach (var apiMod in section.ParsedMods.Where(m => canGate(m.Acronym)))
            {
                var mod = apiMod.ToMod(osu_ruleset);
                if (mod is UnknownMod)
                    continue;

                string acronym = apiMod.Acronym;
                yield return (mod, s => s.Mods = withoutMod(s, acronym));
            }
        }

        private static string withoutMod(GimmickSection section, string acronym)
        {
            var rest = section.ParsedMods.Where(m => m.Acronym != acronym).ToArray();
            return rest.Length == 0 ? string.Empty : JsonConvert.SerializeObject(rest);
        }

        private static Mod speedModOf(GimmickSpeedMod kind) => kind switch
        {
            GimmickSpeedMod.DoubleTime => new OsuModDoubleTime(),
            GimmickSpeedMod.Nightcore => new OsuModNightcore(),
            GimmickSpeedMod.HalfTime => new OsuModHalfTime(),
            GimmickSpeedMod.Daycore => new OsuModDaycore(),
            GimmickSpeedMod.WindUp => new ModWindUp(),
            _ => new ModWindDown(),
        };

        /// <summary>
        /// Whether a forced mod can't be combined with a selected one. The same mod doesn't clash (Invert decides, Nightcore counts as Double Time, Daycore as Half Time),
        /// nor do speed mods a section multiplies.
        /// </summary>
        private static bool clashes(Mod forced, Mod selected, GimmickSection section)
        {
            if (forced.GetType() == selected.GetType())
                return false;

            if (isSpeedMod(forced) && isSpeedMod(selected) && (section.MultiplySpeed || speedMatchesForRemoval(section.SpeedMod, classifySpeedMod(selected))))
                return false;

            return forced.IncompatibleMods.Any(t => t.IsInstanceOfType(selected)) || selected.IncompatibleMods.Any(t => t.IsInstanceOfType(forced));
        }

        private static bool isSpeedMod(Mod mod) => mod is ModRateAdjust or ModTimeRamp;

        /// <summary>
        /// Whether the forced mod's own code already turns the selected one off where it's forced (Hidden / Traceable, Mafham, Single tap / Alternate, speed mods).
        /// </summary>
        private static bool removedWithForced(Mod forced, Mod selected)
            => (forced is OsuModHidden or OsuModTraceable && selected is OsuModHidden or OsuModTraceable)
               || (isMafham(forced) && (selected is OsuModHidden or OsuModTraceable || isOneEye(selected)))
               || (forced is InputBlockingMod && selected is InputBlockingMod)
               || (isSpeedMod(forced) && isSpeedMod(selected));

        /// <summary>
        /// A section removing <paramref name="selected"/> over <paramref name="section"/>, or null if it can't be removed for a part of the beatmap.
        /// No Fail never is (the player's No Fail skips the fail rules).
        /// </summary>
        private static GimmickSection? removalOf(Mod selected, GimmickSection section)
        {
            var removal = new ClashRemoval { Id = section.Id, StartTime = section.StartTime, EndTime = section.EndTime, RemoveSelectedMods = true };

            switch (selected)
            {
                case OsuModHidden:
                    removal.ForceHidden = true;
                    break;

                case OsuModTraceable:
                    removal.ForceTraceable = true;
                    break;

                case OsuModHardRock:
                    removal.ForceHardRock = true;
                    break;

                case OsuModFlashlight:
                    removal.ForceFlashlight = true;
                    break;

                case OsuModSingleTap:
                    removal.ForceSingleTap = true;
                    break;

                case OsuModAlternate:
                    removal.ForceAlternate = true;
                    break;

                default:
                    if (isOneEye(selected))
                        removal.ForceOneEye = true;
                    else if (click_control_type?.IsInstanceOfType(selected) == true)
                        removal.ForceClickControl = true;
                    else if (metronome_type?.IsInstanceOfType(selected) == true)
                        removal.ForceMetronome = true;
                    else if (hit_sounder_type?.IsInstanceOfType(selected) == true)
                        removal.ForceHitSounder = true;
                    else if (isSpeedMod(selected))
                        removal.SpeedMod = classifySpeedMod(selected);
                    else if (selected.Acronym != "NF" && canGate(selected.Acronym))
                        removal.Mods = JsonConvert.SerializeObject(new[] { new APIMod(selected) });
                    else
                        return null;

                    break;
            }

            return removal;
        }
    }
}
