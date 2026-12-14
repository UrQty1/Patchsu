// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Mods;
using osu.Game.Utils;

namespace osu.Game.Rulesets.Osu.Mods
{
    /// <summary>
    /// Patchsu (0012): turns a beatmap's gimmick sections into the mods gameplay and the star rating build the beatmap with.
    /// A section forces mods on players who didn't select them, or removes them from players who did (<see cref="GimmickSection.RemoveSelectedMods"/>).
    /// Every section containing an object applies. A forced mod wins over a selected one it can't be combined with (Hidden / Traceable, Single tap / Alternate),
    /// but isn't forced at all when another selected mod can't be combined with it (Hard Rock with Easy, input mods with Autoplay...).
    /// Selected mods stay what scores are saved with. Gameplay may get a selected mod replaced by one limited to periods (Invert of <see cref="GimmickSection.Mods"/>).
    /// </summary>
    public static partial class OsuGimmickMods
    {
        public static Mod[] Apply(IBeatmap beatmap, Mod[] mods)
        {
            var gimmicks = beatmap.Gimmicks;
            bool hasObjectDifficulty = beatmap.HitObjects.Any(h => h.Gimmick is { ChangesDifficulty: true });
            bool hasSectionEffects = gimmicks != null && gimmicks.Sections.Any(s => s.ForcesMods || s.ChangesDifficulty);

            if (!hasSectionEffects && !hasObjectDifficulty)
                return mods;

            gimmicks ??= new BeatmapGimmicks();
            var added = new List<Mod>();
            double mapEnd = beatmap.HitObjects.Count > 0 ? beatmap.HitObjects[^1].StartTime : 0;

            var mafhamConfigAt = createMafhamConfigAt(gimmicks, mods);
            Func<double, bool>? mafhamAt = mafhamConfigAt != null ? t => mafhamConfigAt(t).HasValue : null;

            applyVisibility(gimmicks, mods, added, mafhamAt);
            applyFlashlight(gimmicks, mods, added, mapEnd);
            applyInput(gimmicks, mods, added);
            applyClickControl(gimmicks, mods, added);
            applyMetronome(gimmicks, mods, added);
            applyHitSounder(gimmicks, mods, added);
            applyMafham(gimmicks, mafhamConfigAt, added);
            applySpeed(gimmicks, mods, added, mapEnd);
            var replaced = applyExtraMods(gimmicks, mods, added);

            bool hardRock = mods.Any(m => m is OsuModHardRock);
            Func<double, bool>? hardRockChangedAt = null;

            if (gimmicks.Sections.Any(s => s.ForceHardRock && (!hardRock || s.RemoveSelectedMods)) && (hardRock || canForce(new OsuModHardRock(), mods)))
                hardRockChangedAt = t => (levelWith(forcedAt(gimmicks, t, s => s.ForceHardRock ? 1 : 0, hardRock), hardRock ? 1 : 0) > 0) != hardRock;

            bool oneEye = one_eye_type != null && mods.Any(m => one_eye_type.IsInstanceOfType(m));
            Func<double, bool>? oneEyeChangedAt = null;

            if (one_eye_type != null
                && ((oneEye && mafhamAt != null)
                    || (gimmicks.Sections.Any(s => s.ForceOneEye && (!oneEye || s.RemoveSelectedMods))
                        && (oneEye || canForce((Mod)Activator.CreateInstance(one_eye_type)!, mods)))))
            {
                oneEyeChangedAt = t =>
                {
                    bool active = mafhamAt?.Invoke(t) != true
                                  && levelWith(forcedAt(gimmicks, t, s => s.ForceOneEye ? 1 : 0, oneEye), oneEye ? 1 : 0) > 0;
                    return active != oneEye;
                };
            }

            var easyAt = easyAtOf(added.OfType<GimmickEasy>().ToArray());

            if (hardRockChangedAt != null || oneEyeChangedAt != null || easyAt != null || hasObjectDifficulty || gimmicks.Sections.Any(s => s.ChangesDifficulty))
                added.Add(new OsuModSectionDifficulty(gimmicks, hardRockChangedAt, hardRock, mods, mapEnd, oneEyeChangedAt, oneEye, one_eye_type, easyAt));

            if (added.Count == 0)
                return mods;

            return (replaced == null ? mods : mods.Except(replaced)).Concat(added).ToArray();
        }

        private static Action<Mod, IReadOnlyList<Period>?>? createActivePeriodsSetter(Type? modType)
        {
            var setter = modType?.GetProperty("ActivePeriods", typeof(IReadOnlyList<Period>))?.GetSetMethod();
            if (setter == null)
                return null;

            return (mod, periods) => setter.Invoke(mod, new object?[] { periods });
        }

        private static Func<Mod, T?>? createPropertyGetter<T>(Type? modType, string propertyName) where T : class
        {
            var getter = modType?.GetProperty(propertyName)?.GetGetMethod();
            if (getter == null)
                return null;

            return mod => getter.Invoke(mod, null) as T;
        }

        private static bool isFullMap(List<Period> periods)
            => periods.Count == 1 && periods[0].Start == double.MinValue && periods[0].End == double.MaxValue;

        private static string? getEnumBindableValue(object? bindable)
            => bindable?.GetType().GetProperty("Value")?.GetValue(bindable)?.ToString();

        private static void setEnumBindableValue(object? bindable, string name)
        {
            var valueProp = bindable?.GetType().GetProperty("Value");
            if (valueProp == null || !valueProp.PropertyType.IsEnum)
                return;

            if (Enum.TryParse(valueProp.PropertyType, name, out object? parsed))
                valueProp.SetValue(bindable, parsed);
        }

        /// <summary>
        /// Whether a mod (a family of mods) can be forced next to the selected mods.
        /// </summary>
        private static bool canForce(Mod mod, Mod[] selected)
            => !selected.Any(m => (mod.IncompatibleMods.Any(t => t.IsInstanceOfType(m)) || m.IncompatibleMods.Any(t => t.IsInstanceOfType(mod))) && !canOverrideSelected(mod, m));

        private static bool canOverrideSelected(Mod forced, Mod selected)
            => (forced is OsuModHidden or OsuModTraceable && selected is OsuModHidden or OsuModTraceable)
               || (isMafham(forced) && (selected is OsuModHidden or OsuModTraceable || isOneEye(selected)))
               || (forced is InputBlockingMod && selected is InputBlockingMod)
               || ((forced is ModRateAdjust or ModTimeRamp) && (selected is ModRateAdjust or ModTimeRamp));

        /// <summary>
        /// What the sections containing a time force of a mod: the highest level forced, 0 for nothing, or -1 if they remove the selected mod.
        /// With <paramref name="selectedLevel"/>, only sections forcing the selected level remove it (Single tap and Alternate are separate mods).
        /// </summary>
        private static int forcedAt(BeatmapGimmicks gimmicks, double time, Func<GimmickSection, int> level, bool selected, int selectedLevel = 0)
        {
            int forced = 0;

            foreach (var section in gimmicks.Sections)
            {
                if (section.StartTime > time)
                    break;

                int sectionLevel = level(section);

                if (sectionLevel == 0 || !section.Contains(time))
                    continue;

                if (selected && section.RemoveSelectedMods && (selectedLevel == 0 || sectionLevel == selectedLevel))
                    return -1;

                forced = Math.Max(forced, sectionLevel);
            }

            return forced;
        }

        // the level a mod applies with: the forced and selected one's highest, unless removed.
        private static int levelWith(int forced, int selectedLevel) => forced < 0 ? 0 : Math.Max(forced, selectedLevel);

        private static bool occurs(BeatmapGimmicks gimmicks, Func<double, bool> activeAt)
            => gimmicks.GetIntervals().Any(i => activeAt(BeatmapGimmicks.Probe(i.Start, i.End)));
    }
}
