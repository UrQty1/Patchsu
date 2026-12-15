//Created for Patchsu. Not affiliated with ppy Pty Ltd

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
    /// Every section containing an object applies. A forced mod a selected one can't be combined with is skipped in its section,
    /// unless the section removes clashing mods (<see cref="GimmickSection.RemoveClashingMods"/>, see <see cref="resolveClashes"/>).
    /// Selected mods stay what scores are saved with. Gameplay may get a selected mod replaced by one limited to periods (Invert of <see cref="GimmickSection.Mods"/>).
    /// </summary>
    public static partial class OsuGimmickMods
    {
        public static Mod[] Apply(IBeatmap beatmap, Mod[] mods)
        {
            var gimmicks = beatmap.Gimmicks;
            bool hasObjectDifficulty = false;
            bool hasObjectHidden = false;

            for (int i = 0; i < beatmap.HitObjects.Count && !(hasObjectDifficulty && hasObjectHidden); i++)
            {
                if (beatmap.HitObjects[i].Gimmick is not { } g)
                    continue;

                hasObjectDifficulty |= g.ChangesDifficulty;
                hasObjectHidden |= g.ForceHidden;
            }

            bool hasSectionEffects = gimmicks != null && gimmicks.Sections.Any(s => s.ForcesMods || s.ChangesDifficulty);

            if (!hasSectionEffects && !hasObjectDifficulty && !hasObjectHidden)
                return mods;

            gimmicks = gimmicks == null ? new BeatmapGimmicks() : resolveClashes(gimmicks, mods);
            var added = new List<Mod>();
            double mapEnd = beatmap.HitObjects.Count > 0 ? beatmap.HitObjects[^1].StartTime : 0;

            var mafhamConfigAt = createMafhamConfigAt(gimmicks, mods);
            Func<double, bool>? mafhamAt = mafhamConfigAt != null ? t => mafhamConfigAt(t).HasValue : null;

            applyVisibility(gimmicks, mods, added, hasObjectHidden, mafhamAt);
            applyFlashlight(gimmicks, mods, added, mapEnd);
            applyInput(gimmicks, mods, added);
            applyClickControl(gimmicks, mods, added);
            applyMetronome(gimmicks, mods, added);
            applyHitSounder(gimmicks, mods, added);
            applyMafham(gimmicks, mafhamConfigAt, added);
            applySpeed(gimmicks, mods, added, mapEnd);
            var replaced = applyExtraMods(gimmicks, mods, added);
            var kept = replaced == null ? mods : mods.Except(replaced).ToArray();

            bool hardRock = mods.Any(m => m is OsuModHardRock);
            Func<double, bool>? hardRockChangedAt = null;

            if (gimmicks.Sections.Any(s => s.ForceHardRock && (!hardRock || s.RemoveSelectedMods)))
                hardRockChangedAt = t => (levelWith(forcedAt(gimmicks, t, s => s.ForceHardRock ? 1 : 0, hardRock), hardRock ? 1 : 0) > 0) != hardRock;

            bool oneEye = one_eye_type != null && mods.Any(m => one_eye_type.IsInstanceOfType(m));
            Func<double, bool>? oneEyeChangedAt = null;

            if (one_eye_type != null
                && ((oneEye && mafhamAt != null)
                    || gimmicks.Sections.Any(s => s.ForceOneEye && (!oneEye || s.RemoveSelectedMods))))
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
                added.Add(new OsuModSectionDifficulty(gimmicks, hardRockChangedAt, hardRock, kept, mapEnd, oneEyeChangedAt, oneEye, one_eye_type, easyAt));

            if (added.Count == 0)
                return mods;

            return kept.Concat(added).ToArray();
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
