// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Bindables;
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
    /// Selected mods stay what scores are saved with.
    /// </summary>
    public static class OsuGimmickMods
    {
        private const string one_eye_type_name = "osu.Game.Rulesets.Osu.Mods.OsuModOneEye, osu.Game.Rulesets.Osu";
        private static readonly Type? one_eye_type = Type.GetType(one_eye_type_name);

        private const string click_control_type_name = "osu.Game.Rulesets.Osu.Mods.OsuModClickControl, osu.Game.Rulesets.Osu";
        private static readonly Type? click_control_type = Type.GetType(click_control_type_name);
        private static readonly Action<Mod, IReadOnlyList<Period>?>? set_click_control_periods = createActivePeriodsSetter(click_control_type);

        private const string metronome_type_name = "osu.Game.Rulesets.Osu.Mods.OsuModMetronome, osu.Game.Rulesets.Osu";
        private static readonly Type? metronome_type = Type.GetType(metronome_type_name);
        private static readonly Action<Mod, IReadOnlyList<Period>?>? set_metronome_periods = createActivePeriodsSetter(metronome_type);
        private static readonly Func<Mod, BindableInt?>? get_metronome_tempo = createPropertyGetter<BindableInt>(metronome_type, "TempoScale");

        private const string hit_sounder_type_name = "osu.Game.Rulesets.Osu.Mods.OsuModHitSounder, osu.Game.Rulesets.Osu";
        private static readonly Type? hit_sounder_type = Type.GetType(hit_sounder_type_name);
        private static readonly Action<Mod, IReadOnlyList<Period>?>? set_hit_sounder_periods = createActivePeriodsSetter(hit_sounder_type);
        private static readonly Func<Mod, object?>? get_hit_sounder_bank_bindable = createPropertyGetter<object>(hit_sounder_type, "Bank");
        private static readonly Func<Mod, BindableBool?>? get_hit_sounder_use_note_samples = createPropertyGetter<BindableBool>(hit_sounder_type, "UseNoteSamples");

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

            applyVisibility(gimmicks, mods, added);
            applyFlashlight(gimmicks, mods, added, mapEnd);
            applyInput(gimmicks, mods, added);
            applyClickControl(gimmicks, mods, added);
            applyMetronome(gimmicks, mods, added);
            applyHitSounder(gimmicks, mods, added);
            applySpeed(gimmicks, mods, added, mapEnd);

            bool hardRock = mods.Any(m => m is OsuModHardRock);
            Func<double, bool>? hardRockChangedAt = null;

            if (gimmicks.Sections.Any(s => s.ForceHardRock && (!hardRock || s.RemoveSelectedMods)) && (hardRock || canForce(new OsuModHardRock(), mods)))
                hardRockChangedAt = t => (levelWith(forcedAt(gimmicks, t, s => s.ForceHardRock ? 1 : 0, hardRock), hardRock ? 1 : 0) > 0) != hardRock;

            bool oneEye = one_eye_type != null && mods.Any(m => one_eye_type.IsInstanceOfType(m));
            Func<double, bool>? oneEyeChangedAt = null;

            if (one_eye_type != null
                && gimmicks.Sections.Any(s => s.ForceOneEye && (!oneEye || s.RemoveSelectedMods))
                && (oneEye || canForce((Mod)Activator.CreateInstance(one_eye_type)!, mods)))
                oneEyeChangedAt = t => (levelWith(forcedAt(gimmicks, t, s => s.ForceOneEye ? 1 : 0, oneEye), oneEye ? 1 : 0) > 0) != oneEye;

            if (hardRockChangedAt != null || oneEyeChangedAt != null || hasObjectDifficulty || gimmicks.Sections.Any(s => s.ChangesDifficulty))
                added.Add(new OsuModSectionDifficulty(gimmicks, hardRockChangedAt, hardRock, mods, mapEnd, oneEyeChangedAt, oneEye, one_eye_type));

            return added.Count == 0 ? mods : mods.Concat(added).ToArray();
        }

        /// <summary>
        /// Whether each object counts as played with Hidden for the reading difficulty, or null to use the selected mods.
        /// </summary>
        public static Func<double, bool>? HiddenAt(IBeatmap beatmap, Mod[] mods)
        {
            if (beatmap.Gimmicks is not BeatmapGimmicks gimmicks || !gimmicks.Sections.Any(changesVisibility))
                return null;

            var hiddenAt = visibilityAt(gimmicks, mods).hidden;
            return t => hiddenAt(t) == hidden_full;
        }

        /// <summary>
        /// The effective playback rate at each time when gimmick sections modify speed, or null to use the selected mods.
        /// </summary>
        public static Func<double, double>? RateAt(IBeatmap beatmap, Mod[] mods)
        {
            if (beatmap.Gimmicks is not BeatmapGimmicks gimmicks || !gimmicks.Sections.Any(s => s.SpeedMod != GimmickSpeedMod.None))
                return null;

            var speedMod = createSectionSpeed(gimmicks, mods, beatmap.HitObjects.Count > 0 ? beatmap.HitObjects[^1].StartTime : 0);
            if (speedMod == null)
                return null;

            speedMod.ApplyToBeatmap(beatmap);
            return speedMod.EffectiveRateAt;
        }

        private const int hidden_approach_circles = 1;
        private const int hidden_full = 2;

        private static bool changesVisibility(GimmickSection s) => s.ForceHidden || s.HideApproachCircles || s.ForceTraceable;

        private static void applyVisibility(BeatmapGimmicks gimmicks, Mod[] mods, List<Mod> added)
        {
            if (!gimmicks.Sections.Any(changesVisibility))
                return;

            var (hiddenAt, traceableAt) = visibilityAt(gimmicks, mods);

            // one Hidden per level, the selected one keeps its own.
            var selectedHidden = mods.OfType<OsuModHidden>().FirstOrDefault();

            foreach (int level in new[] { hidden_approach_circles, hidden_full })
            {
                var hidden = selectedHidden?.OnlyFadeApproachCircles.Value == (level == hidden_approach_circles) ? selectedHidden : null;
                Func<double, bool> activeAt = t => hiddenAt(t) == level;

                if (hidden != null)
                    hidden.ActiveAt = activeAt;
                else if (occurs(gimmicks, activeAt))
                {
                    hidden = new OsuModHidden { ActiveAt = activeAt };
                    hidden.OnlyFadeApproachCircles.Value = level == hidden_approach_circles;
                    added.Add(hidden);
                }
            }

            var traceable = mods.OfType<OsuModTraceable>().FirstOrDefault();

            if (traceable != null)
                traceable.ActiveAt = traceableAt;
            else if (occurs(gimmicks, traceableAt))
                added.Add(new OsuModTraceable { ActiveAt = traceableAt });
        }

        /// <summary>
        /// The Hidden level (0, <see cref="hidden_approach_circles"/>, <see cref="hidden_full"/>) and whether Traceable applies at each time.
        /// The two can't both apply: a forced one wins over a selected one, forced Hidden over forced Traceable.
        /// </summary>
        private static (Func<double, int> hidden, Func<double, bool> traceable) visibilityAt(BeatmapGimmicks gimmicks, Mod[] mods)
        {
            var selectedHidden = mods.OfType<OsuModHidden>().FirstOrDefault();
            int hiddenSelected = selectedHidden == null ? 0 : selectedHidden.OnlyFadeApproachCircles.Value ? hidden_approach_circles : hidden_full;
            bool traceableSelected = mods.Any(m => m is OsuModTraceable);

            bool forcesHidden = selectedHidden != null || canForce(new OsuModHidden(), mods);
            bool forcesTraceable = traceableSelected || canForce(new OsuModTraceable(), mods);

            Func<GimmickSection, int> hiddenLevel = s => !forcesHidden ? 0 : s.ForceHidden ? hidden_full : s.HideApproachCircles ? hidden_approach_circles : 0;
            Func<GimmickSection, int> traceableLevel = s => forcesTraceable && s.ForceTraceable ? 1 : 0;

            return (hidden, traceable);

            int hidden(double t)
            {
                int forced = forcedAt(gimmicks, t, hiddenLevel, selectedHidden != null);
                int level = levelWith(forced, hiddenSelected);

                // forced Traceable over selected Hidden.
                return level > 0 && forced <= 0 && forcedAt(gimmicks, t, traceableLevel, traceableSelected) > 0 ? 0 : level;
            }

            bool traceable(double t)
            {
                if (levelWith(forcedAt(gimmicks, t, traceableLevel, traceableSelected), traceableSelected ? 1 : 0) == 0)
                    return false;

                // forced Hidden over Traceable.
                return forcedAt(gimmicks, t, hiddenLevel, selectedHidden != null) <= 0;
            }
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

        private static void applyClickControl(BeatmapGimmicks gimmicks, Mod[] mods, List<Mod> added)
        {
            if (click_control_type == null || set_click_control_periods == null)
                return;

            var selected = mods.FirstOrDefault(m => click_control_type.IsInstanceOfType(m));

            if (!gimmicks.Sections.Any(s => s.ForceClickControl && (selected == null ? canForce((Mod)Activator.CreateInstance(click_control_type)!, mods) : s.RemoveSelectedMods)))
                return;

            var periods = gimmicks.GetPeriods(t => levelWith(forcedAt(gimmicks, t, s => s.ForceClickControl ? 1 : 0, selected != null), selected != null ? 1 : 0) > 0);

            if (selected != null)
            {
                set_click_control_periods(selected, periods);
                return;
            }

            if (periods.Count > 0)
            {
                var forced = (Mod)Activator.CreateInstance(click_control_type)!;
                set_click_control_periods(forced, periods);
                added.Add(forced);
            }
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

        private static void applyMetronome(BeatmapGimmicks gimmicks, Mod[] mods, List<Mod> added)
        {
            if (metronome_type == null || set_metronome_periods == null || get_metronome_tempo == null)
                return;

            var selected = mods.FirstOrDefault(m => metronome_type.IsInstanceOfType(m));
            int selectedScale = selected != null ? (get_metronome_tempo(selected)?.Value ?? 4) : 0;

            if (selected == null && !canForce((Mod)Activator.CreateInstance(metronome_type)!, mods))
                return;

            if (!gimmicks.Sections.Any(s => s.ForceMetronome && (selected == null || s.RemoveSelectedMods || (s.MetronomeTempoScale > 0 && s.MetronomeTempoScale != selectedScale))))
                return;

            int scaleAt(double time)
            {
                int forcedScale = 0;

                foreach (var section in gimmicks.Sections)
                {
                    if (section.StartTime > time)
                        break;

                    if (!section.ForceMetronome || !section.Contains(time))
                        continue;

                    if (selected != null && section.RemoveSelectedMods)
                        return 0;

                    forcedScale = section.MetronomeTempoScale > 0 ? section.MetronomeTempoScale : (selected != null ? selectedScale : 4);
                }

                return forcedScale > 0 ? forcedScale : selectedScale;
            }

            if (selected != null)
            {
                var selectedPeriods = gimmicks.GetPeriods(t => scaleAt(t) == selectedScale);
                if (!isFullMap(selectedPeriods))
                    set_metronome_periods(selected, selectedPeriods);
            }

            var extraScales = new HashSet<int>();

            foreach (var (start, end) in gimmicks.GetIntervals())
            {
                int sc = scaleAt(BeatmapGimmicks.Probe(start, end));
                if (sc > 0 && sc != selectedScale)
                    extraScales.Add(sc);
            }

            foreach (int sc in extraScales)
            {
                var periods = gimmicks.GetPeriods(t => scaleAt(t) == sc);
                if (periods.Count == 0)
                    continue;

                var forced = (Mod)Activator.CreateInstance(metronome_type)!;
                if (get_metronome_tempo(forced) is BindableInt tempo)
                    tempo.Value = sc;
                set_metronome_periods(forced, periods);
                added.Add(forced);
            }
        }

        private static bool isFullMap(List<Period> periods)
            => periods.Count == 1 && periods[0].Start == double.MinValue && periods[0].End == double.MaxValue;

        private readonly record struct HitSounderConfig(string Bank, bool UseNoteSamples);

        private static void applyHitSounder(BeatmapGimmicks gimmicks, Mod[] mods, List<Mod> added)
        {
            if (hit_sounder_type == null || set_hit_sounder_periods == null || get_hit_sounder_bank_bindable == null || get_hit_sounder_use_note_samples == null)
                return;

            var selected = mods.FirstOrDefault(m => hit_sounder_type.IsInstanceOfType(m));
            HitSounderConfig? selectedConfig = selected != null
                ? new HitSounderConfig(getEnumBindableValue(get_hit_sounder_bank_bindable(selected)) ?? "Auto", get_hit_sounder_use_note_samples(selected)?.Value ?? true)
                : null;

            if (selected == null && !canForce((Mod)Activator.CreateInstance(hit_sounder_type)!, mods))
                return;

            if (!gimmicks.Sections.Any(s => s.ForceHitSounder && (selected == null || s.RemoveSelectedMods || overridesSelected(s, selectedConfig!.Value))))
                return;

            HitSounderConfig? configAt(double time)
            {
                HitSounderConfig? forcedConfig = null;

                foreach (var section in gimmicks.Sections)
                {
                    if (section.StartTime > time)
                        break;

                    if (!section.ForceHitSounder || !section.Contains(time))
                        continue;

                    if (selected != null && section.RemoveSelectedMods)
                        return null;

                    string bank = !string.IsNullOrEmpty(section.HitSounderBank)
                        ? section.HitSounderBank
                        : (selectedConfig?.Bank ?? "Auto");
                    bool useNotes = section.HitSounderUseNoteSamples ?? (selectedConfig?.UseNoteSamples ?? true);
                    forcedConfig = new HitSounderConfig(bank, useNotes);
                }

                return forcedConfig ?? selectedConfig;
            }

            if (selected != null)
            {
                var selectedPeriods = gimmicks.GetPeriods(t => configAt(t) == selectedConfig);
                if (!isFullMap(selectedPeriods))
                    set_hit_sounder_periods(selected, selectedPeriods);
            }

            var extraConfigs = new HashSet<HitSounderConfig>();

            foreach (var (start, end) in gimmicks.GetIntervals())
            {
                if (configAt(BeatmapGimmicks.Probe(start, end)) is HitSounderConfig cfg && cfg != selectedConfig)
                    extraConfigs.Add(cfg);
            }

            foreach (var cfg in extraConfigs)
            {
                var periods = gimmicks.GetPeriods(t => configAt(t) == cfg);
                if (periods.Count == 0)
                    continue;

                var forced = (Mod)Activator.CreateInstance(hit_sounder_type)!;
                setEnumBindableValue(get_hit_sounder_bank_bindable(forced), cfg.Bank);
                if (get_hit_sounder_use_note_samples(forced) is BindableBool useNotes)
                    useNotes.Value = cfg.UseNoteSamples;
                set_hit_sounder_periods(forced, periods);
                added.Add(forced);
            }

            static bool overridesSelected(GimmickSection s, HitSounderConfig sel)
                => (!string.IsNullOrEmpty(s.HitSounderBank) && s.HitSounderBank != sel.Bank)
                   || (s.HitSounderUseNoteSamples is bool u && u != sel.UseNoteSamples);
        }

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
            => !selected.Any(m => (mod.IncompatibleMods.Any(t => t.IsInstanceOfType(m)) || m.IncompatibleMods.Any(t => t.IsInstanceOfType(mod))) && !isSameFamily(mod, m));

        private static bool isSameFamily(Mod a, Mod b)
            => (a is OsuModHidden or OsuModTraceable && b is OsuModHidden or OsuModTraceable)
               || (a is InputBlockingMod && b is InputBlockingMod)
               || ((a is ModRateAdjust or ModTimeRamp) && (b is ModRateAdjust or ModTimeRamp));

        private static void applySpeed(BeatmapGimmicks gimmicks, Mod[] mods, List<Mod> added, double mapEnd)
        {
            if (createSectionSpeed(gimmicks, mods, mapEnd) is OsuModSectionSpeed sectionSpeed)
                added.Add(sectionSpeed);
        }

        private static OsuModSectionSpeed? createSectionSpeed(BeatmapGimmicks gimmicks, Mod[] mods, double mapEnd)
        {
            if (!gimmicks.Sections.Any(s => s.SpeedMod != GimmickSpeedMod.None))
                return null;

            var selectedSpeed = mods.FirstOrDefault(m => m is ModRateAdjust or ModTimeRamp);

            // Incompatible non-speed mods (e.g. Adaptive Speed) block forcing speed sections.
            if (selectedSpeed == null && !canForce(new OsuModDoubleTime(), mods))
                return null;

            return new OsuModSectionSpeed(gimmicks, selectedSpeed, mapEnd);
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
