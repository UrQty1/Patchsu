// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Bindables;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Difficulty.Preprocessing;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Osu.Difficulty.Preprocessing;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Rulesets.Osu.Skinning.Default;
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

        private const string mafham_type_name = "osu.Game.Rulesets.Osu.Mods.OsuModMafham, osu.Game.Rulesets.Osu";
        private static readonly Type? mafham_type = Type.GetType(mafham_type_name);
        private static readonly Action<Mod, IReadOnlyList<Period>, IReadOnlyList<float>, IReadOnlyList<bool>, IReadOnlyList<bool>, IReadOnlyList<bool>>? set_mafham_section_configs = createMafhamConfigsSetter(mafham_type);
        private static readonly Func<Mod, BindableFloat?>? get_mafham_brightness = createPropertyGetter<BindableFloat>(mafham_type, "FarObjectBrightness");
        private static readonly Func<Mod, BindableBool?>? get_mafham_first_approach = createPropertyGetter<BindableBool>(mafham_type, "FirstObjectApproachCircle");
        private static readonly Func<Mod, BindableBool?>? get_mafham_break_approach = createPropertyGetter<BindableBool>(mafham_type, "AfterBreakApproachCircle");
        private static readonly Func<Mod, BindableBool?>? get_mafham_pause_approach = createPropertyGetter<BindableBool>(mafham_type, "AfterPauseApproachCircle");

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

            if (hardRockChangedAt != null || oneEyeChangedAt != null || hasObjectDifficulty || gimmicks.Sections.Any(s => s.ChangesDifficulty))
                added.Add(new OsuModSectionDifficulty(gimmicks, hardRockChangedAt, hardRock, mods, mapEnd, oneEyeChangedAt, oneEye, one_eye_type));

            return added.Count == 0 ? mods : mods.Concat(added).ToArray();
        }

        /// <summary>
        /// Whether each object counts as played with Hidden for the reading difficulty, or null to use the selected mods.
        /// </summary>
        public static Func<double, bool>? HiddenAt(IBeatmap beatmap, Mod[] mods)
        {
            if (beatmap.Gimmicks is not BeatmapGimmicks gimmicks)
                return null;

            var mafhamConfigAt = createMafhamConfigAt(gimmicks, mods);
            Func<double, bool>? mafhamAt = mafhamConfigAt != null ? t => mafhamConfigAt(t).HasValue : null;

            if (mafhamAt == null && !gimmicks.Sections.Any(changesVisibility))
                return null;

            var hiddenAt = visibilityAt(gimmicks, mods, mafhamAt).hidden;
            return t => hiddenAt(t) == hidden_full;
        }

        /// <summary>
        /// Whether each object is inside a forced Mafham gimmick section (reading difficulty is zeroed for those objects), or null if none apply.
        /// </summary>
        public static Func<double, bool>? MafhamAt(IBeatmap beatmap, Mod[] mods)
        {
            if (beatmap.Gimmicks is not BeatmapGimmicks gimmicks)
                return null;

            var configAt = createMafhamConfigAt(gimmicks, mods);
            return configAt != null ? t => configAt(t).HasValue : null;
        }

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

        private static void applyVisibility(BeatmapGimmicks gimmicks, Mod[] mods, List<Mod> added, Func<double, bool>? mafhamAt = null)
        {
            if (mafhamAt == null && !gimmicks.Sections.Any(changesVisibility))
                return;

            var (hiddenAt, traceableAt) = visibilityAt(gimmicks, mods, mafhamAt);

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
        private static (Func<double, int> hidden, Func<double, bool> traceable) visibilityAt(BeatmapGimmicks gimmicks, Mod[] mods, Func<double, bool>? mafhamAt = null)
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
                if (mafhamAt?.Invoke(t) == true)
                    return 0;

                int forced = forcedAt(gimmicks, t, hiddenLevel, selectedHidden != null);
                int level = levelWith(forced, hiddenSelected);

                // forced Traceable over selected Hidden.
                return level > 0 && forced <= 0 && forcedAt(gimmicks, t, traceableLevel, traceableSelected) > 0 ? 0 : level;
            }

            bool traceable(double t)
            {
                if (mafhamAt?.Invoke(t) == true)
                    return false;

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

        private static Action<Mod, IReadOnlyList<Period>, IReadOnlyList<float>, IReadOnlyList<bool>, IReadOnlyList<bool>, IReadOnlyList<bool>>? createMafhamConfigsSetter(Type? modType)
        {
            var method = modType?.GetMethod("SetSectionConfigs", new[]
            {
                typeof(IReadOnlyList<Period>),
                typeof(IReadOnlyList<float>),
                typeof(IReadOnlyList<bool>),
                typeof(IReadOnlyList<bool>),
                typeof(IReadOnlyList<bool>),
            });

            if (method == null)
                return null;

            return (mod, periods, brightness, firstApproach, breakApproach, pauseApproach)
                => method.Invoke(mod, new object[] { periods, brightness, firstApproach, breakApproach, pauseApproach });
        }

        private readonly record struct MafhamConfig(int BrightnessHundredths, bool FirstApproach, bool AfterBreakApproach, bool AfterPauseApproach)
        {
            public float Brightness => BrightnessHundredths / 100f;

            public static MafhamConfig FromSection(GimmickSection s)
            {
                float b = float.IsNaN(s.MafhamFarBrightness) ? 1f : Math.Clamp(s.MafhamFarBrightness, 0.1f, 1f);
                return new MafhamConfig((int)MathF.Round(b * 100f), s.MafhamFirstApproach, s.MafhamAfterBreakApproach, s.MafhamAfterPauseApproach);
            }
        }

        private static Func<double, MafhamConfig?>? createMafhamConfigAt(BeatmapGimmicks gimmicks, Mod[] mods)
        {
            if (mafham_type == null || set_mafham_section_configs == null)
                return null;

            if (!gimmicks.Sections.Any(s => s.ForceMafham))
                return null;

            // Player-selected Mafham already covers the full map (Invert is not supported for Mafham).
            if (mods.Any(m => mafham_type.IsInstanceOfType(m)))
                return null;

            if (!canForce((Mod)Activator.CreateInstance(mafham_type)!, mods))
                return null;

            return time =>
            {
                MafhamConfig? forcedConfig = null;

                foreach (var section in gimmicks.Sections)
                {
                    if (section.StartTime > time)
                        break;

                    if (!section.ForceMafham || !section.Contains(time))
                        continue;

                    forcedConfig = MafhamConfig.FromSection(section);
                }

                return forcedConfig;
            };
        }

        private static void applyMafham(BeatmapGimmicks gimmicks, Func<double, MafhamConfig?>? configAt, List<Mod> added)
        {
            if (configAt == null || mafham_type == null || set_mafham_section_configs == null)
                return;

            var periods = new List<Period>();
            var brightness = new List<float>();
            var firstApproach = new List<bool>();
            var breakApproach = new List<bool>();
            var pauseApproach = new List<bool>();
            MafhamConfig? lastCfg = null;

            foreach (var (start, end) in gimmicks.GetIntervals())
            {
                if (configAt(BeatmapGimmicks.Probe(start, end)) is not MafhamConfig cfg)
                {
                    lastCfg = null;
                    continue;
                }

                if (lastCfg.HasValue && lastCfg.Value == cfg && periods.Count > 0 && periods[^1].End == start)
                {
                    periods[^1] = new Period(periods[^1].Start, end);
                    continue;
                }

                periods.Add(new Period(start, end));
                brightness.Add(cfg.Brightness);
                firstApproach.Add(cfg.FirstApproach);
                breakApproach.Add(cfg.AfterBreakApproach);
                pauseApproach.Add(cfg.AfterPauseApproach);
                lastCfg = cfg;
            }

            if (periods.Count == 0)
                return;

            var forced = (Mod)Activator.CreateInstance(mafham_type)!;
            set_mafham_section_configs(forced, periods, brightness, firstApproach, breakApproach, pauseApproach);
            added.Add(forced);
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
            => !selected.Any(m => (mod.IncompatibleMods.Any(t => t.IsInstanceOfType(m)) || m.IncompatibleMods.Any(t => t.IsInstanceOfType(mod))) && !canOverrideSelected(mod, m));

        private static bool isMafham(Mod mod) => mafham_type != null && mafham_type.IsInstanceOfType(mod);
        private static bool isOneEye(Mod mod) => one_eye_type != null && one_eye_type.IsInstanceOfType(mod);

        private static bool canOverrideSelected(Mod forced, Mod selected)
            => (forced is OsuModHidden or OsuModTraceable && selected is OsuModHidden or OsuModTraceable)
               || (isMafham(forced) && (selected is OsuModHidden or OsuModTraceable || isOneEye(selected)))
               || (forced is InputBlockingMod && selected is InputBlockingMod)
               || ((forced is ModRateAdjust or ModTimeRamp) && (selected is ModRateAdjust or ModTimeRamp));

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

        private static readonly Func<GimmickSection, float> get_cs = s => s.CircleSize;
        private static readonly Func<GimmickSection, float> get_ar = s => s.ApproachRate;
        private static readonly Func<GimmickSection, float> get_od = s => s.OverallDifficulty;
        private static readonly Func<GimmickSection, float> get_dr = s => s.DrainRate;
        private static readonly Func<GimmickSection, float> get_tr = s => s.SliderTickRate;

        /// <summary>
        /// Builds the gameplay HUD timeline (effective section difficulty and active mods over time), or null if the beatmap has no active gimmick sections.
        /// </summary>
        public static GimmickGameplayTimeline? CreateTimeline(IBeatmap beatmap, IBeatmap playableBeatmap, Mod[] selectedMods)
        {
            if (beatmap.Gimmicks is not BeatmapGimmicks gimmicks || gimmicks.Sections.Count == 0)
                return null;

            bool hasAnyEffect = false;
            for (int i = 0; i < gimmicks.Sections.Count; i++)
            {
                var s = gimmicks.Sections[i];
                if (s.ForcesMods || s.ChangesDifficulty || s.HasHealthRules)
                {
                    hasAnyEffect = true;
                    break;
                }
            }

            if (!hasAnyEffect)
                return null;

            double mapEnd = beatmap.HitObjects.Count > 0 ? beatmap.HitObjects[^1].StartTime : 0;
            double lastObjectEndTime = playableBeatmap.HitObjects.Count > 0 ? playableBeatmap.GetLastObjectTime() : mapEnd;

            var mafhamConfigAt = createMafhamConfigAt(gimmicks, selectedMods);
            Func<double, bool>? mafhamAt = mafhamConfigAt != null ? t => mafhamConfigAt(t).HasValue : null;

            var (hiddenAt, traceableAt) = visibilityAt(gimmicks, selectedMods, mafhamAt);

            var selectedHidden = selectedMods.OfType<OsuModHidden>().FirstOrDefault();
            int selectedHiddenLevel = selectedHidden == null ? 0 : selectedHidden.OnlyFadeApproachCircles.Value ? hidden_approach_circles : hidden_full;

            var selectedFlashlight = selectedMods.OfType<OsuModFlashlight>().FirstOrDefault();
            bool canApplyFlashlight = selectedFlashlight != null || canForce(new OsuModFlashlight(), selectedMods);
            Func<double, bool> flashlightAt = canApplyFlashlight
                ? t => levelWith(forcedAt(gimmicks, t, s => s.ForceFlashlight ? 1 : 0, selectedFlashlight != null), selectedFlashlight != null ? 1 : 0) > 0
                : _ => false;

            var selectedInput = selectedMods.OfType<InputBlockingMod>().FirstOrDefault();
            int selectedInputLevel = selectedInput switch
            {
                OsuModAlternate => 2,
                OsuModSingleTap => 1,
                _ => 0,
            };
            bool canApplyInput = selectedInput != null || canForce(new OsuModAlternate(), selectedMods);
            Func<double, int> inputAt = canApplyInput
                ? t =>
                {
                    int forced = forcedAt(gimmicks, t, s => s.ForceAlternate ? 2 : s.ForceSingleTap ? 1 : 0, selectedInput != null, selectedInputLevel);
                    return forced < 0 ? 0 : forced > 0 ? forced : selectedInputLevel;
                }
                : _ => selectedInputLevel;

            bool hardRockSelected = selectedMods.Any(m => m is OsuModHardRock);
            bool canApplyHardRock = hardRockSelected || canForce(new OsuModHardRock(), selectedMods);
            Func<double, bool> hardRockAt = canApplyHardRock
                ? t => levelWith(forcedAt(gimmicks, t, s => s.ForceHardRock ? 1 : 0, hardRockSelected), hardRockSelected ? 1 : 0) > 0
                : _ => hardRockSelected;

            bool oneEyeSelected = one_eye_type != null && selectedMods.Any(m => one_eye_type.IsInstanceOfType(m));
            bool canApplyOneEye = one_eye_type != null && (oneEyeSelected || canForce((Mod)Activator.CreateInstance(one_eye_type)!, selectedMods));
            Func<double, bool> oneEyeAt = canApplyOneEye
                ? t => mafhamAt?.Invoke(t) != true && levelWith(forcedAt(gimmicks, t, s => s.ForceOneEye ? 1 : 0, oneEyeSelected), oneEyeSelected ? 1 : 0) > 0
                : _ => oneEyeSelected;

            var selectedClickControl = click_control_type != null ? selectedMods.FirstOrDefault(m => click_control_type.IsInstanceOfType(m)) : null;
            bool canApplyClickControl = click_control_type != null && set_click_control_periods != null
                                        && (selectedClickControl != null || canForce((Mod)Activator.CreateInstance(click_control_type)!, selectedMods));
            Func<double, bool> clickControlAt = canApplyClickControl
                ? t => levelWith(forcedAt(gimmicks, t, s => s.ForceClickControl ? 1 : 0, selectedClickControl != null), selectedClickControl != null ? 1 : 0) > 0
                : _ => selectedClickControl != null;

            var selectedMetronome = metronome_type != null ? selectedMods.FirstOrDefault(m => metronome_type.IsInstanceOfType(m)) : null;
            int selectedMetronomeScale = selectedMetronome != null ? (get_metronome_tempo?.Invoke(selectedMetronome)?.Value ?? 4) : 0;
            bool canApplyMetronome = metronome_type != null && set_metronome_periods != null && get_metronome_tempo != null
                                     && (selectedMetronome != null || canForce((Mod)Activator.CreateInstance(metronome_type)!, selectedMods));

            int metronomeScaleAt(double time)
            {
                if (!canApplyMetronome)
                    return selectedMetronomeScale;

                int forcedScale = 0;

                foreach (var section in gimmicks.Sections)
                {
                    if (section.StartTime > time)
                        break;

                    if (!section.ForceMetronome || !section.Contains(time))
                        continue;

                    if (selectedMetronome != null && section.RemoveSelectedMods)
                        return 0;

                    forcedScale = section.MetronomeTempoScale > 0 ? section.MetronomeTempoScale : (selectedMetronome != null ? selectedMetronomeScale : 4);
                }

                return forcedScale > 0 ? forcedScale : selectedMetronomeScale;
            }

            var selectedHitSounder = hit_sounder_type != null ? selectedMods.FirstOrDefault(m => hit_sounder_type.IsInstanceOfType(m)) : null;
            HitSounderConfig? selectedHitSounderConfig = selectedHitSounder != null && get_hit_sounder_bank_bindable != null && get_hit_sounder_use_note_samples != null
                ? new HitSounderConfig(getEnumBindableValue(get_hit_sounder_bank_bindable(selectedHitSounder)) ?? "Auto", get_hit_sounder_use_note_samples(selectedHitSounder)?.Value ?? true)
                : null;
            bool canApplyHitSounder = hit_sounder_type != null && set_hit_sounder_periods != null && get_hit_sounder_bank_bindable != null && get_hit_sounder_use_note_samples != null
                                      && (selectedHitSounder != null || canForce((Mod)Activator.CreateInstance(hit_sounder_type)!, selectedMods));

            HitSounderConfig? hitSounderConfigAt(double time)
            {
                if (!canApplyHitSounder)
                    return selectedHitSounderConfig;

                HitSounderConfig? forcedConfig = null;

                foreach (var section in gimmicks.Sections)
                {
                    if (section.StartTime > time)
                        break;

                    if (!section.ForceHitSounder || !section.Contains(time))
                        continue;

                    if (selectedHitSounder != null && section.RemoveSelectedMods)
                        return null;

                    string bank = !string.IsNullOrEmpty(section.HitSounderBank)
                        ? section.HitSounderBank
                        : (selectedHitSounderConfig?.Bank ?? "Auto");
                    bool useNotes = section.HitSounderUseNoteSamples ?? (selectedHitSounderConfig?.UseNoteSamples ?? true);
                    forcedConfig = new HitSounderConfig(bank, useNotes);
                }

                return forcedConfig ?? selectedHitSounderConfig;
            }

            var selectedSpeed = selectedMods.FirstOrDefault(m => m is ModRateAdjust or ModTimeRamp);
            var selectedSpeedKind = classifySpeedMod(selectedSpeed);
            bool canApplySpeed = selectedSpeed != null || canForce(new OsuModDoubleTime(), selectedMods);

            SpeedStateKey speedStateAt(double time)
            {
                if (!canApplySpeed)
                    return new SpeedStateKey(KeepSelected: selectedSpeed != null, ForcedKind: GimmickSpeedMod.None, RateTenths: 0, InitTenths: 0, FinalTenths: 0);

                var sections = gimmicks.Sections;
                for (int i = sections.Count - 1; i >= 0; i--)
                {
                    var s = sections[i];
                    if (s.SpeedMod == GimmickSpeedMod.None || !s.Contains(time))
                        continue;

                    if (selectedSpeed != null && s.RemoveSelectedMods && speedMatchesForRemoval(s.SpeedMod, selectedSpeedKind))
                        return new SpeedStateKey(KeepSelected: false, ForcedKind: GimmickSpeedMod.None, RateTenths: 0, InitTenths: 0, FinalTenths: 0);

                    bool hasCustomRate = !float.IsNaN(s.SpeedRate) || !float.IsNaN(s.SpeedInitialRate) || !float.IsNaN(s.SpeedFinalRate);

                    if (!s.MultiplySpeed && selectedSpeed != null && s.SpeedMod == selectedSpeedKind && !hasCustomRate)
                        return new SpeedStateKey(KeepSelected: true, ForcedKind: GimmickSpeedMod.None, RateTenths: 0, InitTenths: 0, FinalTenths: 0);

                    bool keepSelected = s.MultiplySpeed && selectedSpeed != null && s.SpeedMod != selectedSpeedKind;
                    int rateTenths = float.IsNaN(s.SpeedRate) ? 0 : (int)MathF.Round(Math.Clamp(s.SpeedRate, (float)OsuModSectionSpeed.MIN_RATE, (float)OsuModSectionSpeed.MAX_RATE) * 100f);
                    int initTenths = float.IsNaN(s.SpeedInitialRate) ? 0 : (int)MathF.Round(Math.Clamp(s.SpeedInitialRate, (float)OsuModSectionSpeed.MIN_RATE, (float)OsuModSectionSpeed.MAX_RATE) * 100f);
                    int finalTenths = float.IsNaN(s.SpeedFinalRate) ? 0 : (int)MathF.Round(Math.Clamp(s.SpeedFinalRate, (float)OsuModSectionSpeed.MIN_RATE, (float)OsuModSectionSpeed.MAX_RATE) * 100f);

                    return new SpeedStateKey(keepSelected, s.SpeedMod, rateTenths, initTenths, finalTenths);
                }

                return new SpeedStateKey(KeepSelected: selectedSpeed != null, ForcedKind: GimmickSpeedMod.None, RateTenths: 0, InitTenths: 0, FinalTenths: 0);
            }

            // Reusable forced mod instances so ModDisplay icon identities stay stable across intervals.
            OsuModHidden? forcedHiddenFull = null;
            OsuModHidden? forcedHiddenApproach = null;
            OsuModTraceable? forcedTraceable = null;
            OsuModHardRock? forcedHardRock = null;
            OsuModFlashlight? forcedFlashlight = null;
            OsuModSingleTap? forcedSingleTap = null;
            OsuModAlternate? forcedAlternate = null;
            Mod? forcedOneEye = null;
            Mod? forcedClickControl = null;
            Dictionary<int, Mod>? forcedMetronomes = null;
            Dictionary<HitSounderConfig, Mod>? forcedHitSounders = null;
            Dictionary<MafhamConfig, Mod>? forcedMafhams = null;
            Dictionary<SpeedStateKey, Mod>? forcedSpeedMods = null;

            var intervals = new List<GimmickGameplayTimeline.ModInterval>();
            ModStateKey? lastKey = null;

            foreach (var (start, end) in gimmicks.GetIntervals())
            {
                double probe = BeatmapGimmicks.Probe(start, end);

                var key = new ModStateKey(
                    hiddenAt(probe),
                    traceableAt(probe),
                    hardRockAt(probe),
                    flashlightAt(probe),
                    inputAt(probe),
                    oneEyeAt(probe),
                    clickControlAt(probe),
                    metronomeScaleAt(probe),
                    hitSounderConfigAt(probe),
                    mafhamConfigAt?.Invoke(probe),
                    speedStateAt(probe));

                if (lastKey.HasValue && lastKey.Value.Equals(key))
                {
                    var prev = intervals[^1];
                    intervals[^1] = new GimmickGameplayTimeline.ModInterval(prev.Start, end, prev.Mods, prev.ForcedMods);
                    continue;
                }

                var effective = new List<Mod>(selectedMods.Length + 4);
                var forced = new List<Mod>();

                foreach (var mod in selectedMods)
                {
                    bool keep = mod switch
                    {
                        OsuModHidden => key.HiddenLevel == selectedHiddenLevel,
                        OsuModTraceable => key.Traceable,
                        OsuModHardRock => key.HardRock,
                        OsuModFlashlight => key.Flashlight,
                        OsuModSingleTap => key.InputLevel == 1,
                        OsuModAlternate => key.InputLevel == 2,
                        ModRateAdjust or ModTimeRamp => key.Speed.KeepSelected,
                        _ when one_eye_type != null && one_eye_type.IsInstanceOfType(mod) => key.OneEye,
                        _ when click_control_type != null && click_control_type.IsInstanceOfType(mod) => key.ClickControl,
                        _ when metronome_type != null && metronome_type.IsInstanceOfType(mod) => key.MetronomeScale == selectedMetronomeScale,
                        _ when hit_sounder_type != null && hit_sounder_type.IsInstanceOfType(mod) => key.HitSounder == selectedHitSounderConfig,
                        _ => true,
                    };

                    if (keep)
                        effective.Add(mod);
                }

                if (key.HiddenLevel == hidden_full && selectedHiddenLevel != hidden_full)
                {
                    forcedHiddenFull ??= new OsuModHidden();
                    effective.Add(forcedHiddenFull);
                    forced.Add(forcedHiddenFull);
                }
                else if (key.HiddenLevel == hidden_approach_circles && selectedHiddenLevel != hidden_approach_circles)
                {
                    forcedHiddenApproach ??= new OsuModHidden { OnlyFadeApproachCircles = { Value = true } };
                    effective.Add(forcedHiddenApproach);
                    forced.Add(forcedHiddenApproach);
                }

                if (key.Traceable && !selectedMods.Any(m => m is OsuModTraceable))
                {
                    forcedTraceable ??= new OsuModTraceable();
                    effective.Add(forcedTraceable);
                    forced.Add(forcedTraceable);
                }

                if (key.HardRock && !hardRockSelected)
                {
                    forcedHardRock ??= new OsuModHardRock();
                    effective.Add(forcedHardRock);
                    forced.Add(forcedHardRock);
                }

                if (key.Flashlight && selectedFlashlight == null)
                {
                    forcedFlashlight ??= new OsuModFlashlight();
                    effective.Add(forcedFlashlight);
                    forced.Add(forcedFlashlight);
                }

                if (key.InputLevel == 1 && selectedInputLevel != 1)
                {
                    forcedSingleTap ??= new OsuModSingleTap();
                    effective.Add(forcedSingleTap);
                    forced.Add(forcedSingleTap);
                }
                else if (key.InputLevel == 2 && selectedInputLevel != 2)
                {
                    forcedAlternate ??= new OsuModAlternate();
                    effective.Add(forcedAlternate);
                    forced.Add(forcedAlternate);
                }

                if (key.OneEye && !oneEyeSelected && one_eye_type != null)
                {
                    forcedOneEye ??= (Mod)Activator.CreateInstance(one_eye_type)!;
                    effective.Add(forcedOneEye);
                    forced.Add(forcedOneEye);
                }

                if (key.ClickControl && selectedClickControl == null && click_control_type != null)
                {
                    forcedClickControl ??= (Mod)Activator.CreateInstance(click_control_type)!;
                    effective.Add(forcedClickControl);
                    forced.Add(forcedClickControl);
                }

                if (key.MetronomeScale > 0 && key.MetronomeScale != selectedMetronomeScale && metronome_type != null && get_metronome_tempo != null)
                {
                    forcedMetronomes ??= new Dictionary<int, Mod>();
                    if (!forcedMetronomes.TryGetValue(key.MetronomeScale, out var me))
                    {
                        me = (Mod)Activator.CreateInstance(metronome_type)!;
                        if (get_metronome_tempo(me) is BindableInt tempo)
                            tempo.Value = key.MetronomeScale;
                        forcedMetronomes[key.MetronomeScale] = me;
                    }

                    effective.Add(me);
                    forced.Add(me);
                }

                if (key.HitSounder is HitSounderConfig hsCfg && hsCfg != selectedHitSounderConfig && hit_sounder_type != null && get_hit_sounder_bank_bindable != null && get_hit_sounder_use_note_samples != null)
                {
                    forcedHitSounders ??= new Dictionary<HitSounderConfig, Mod>();
                    if (!forcedHitSounders.TryGetValue(hsCfg, out var hs))
                    {
                        hs = (Mod)Activator.CreateInstance(hit_sounder_type)!;
                        setEnumBindableValue(get_hit_sounder_bank_bindable(hs), hsCfg.Bank);
                        if (get_hit_sounder_use_note_samples(hs) is BindableBool useNotes)
                            useNotes.Value = hsCfg.UseNoteSamples;
                        forcedHitSounders[hsCfg] = hs;
                    }

                    effective.Add(hs);
                    forced.Add(hs);
                }

                if (key.Mafham is MafhamConfig mhCfg && mafham_type != null)
                {
                    forcedMafhams ??= new Dictionary<MafhamConfig, Mod>();
                    if (!forcedMafhams.TryGetValue(mhCfg, out var mh))
                    {
                        mh = (Mod)Activator.CreateInstance(mafham_type)!;
                        if (get_mafham_brightness?.Invoke(mh) is BindableFloat brightness)
                            brightness.Value = mhCfg.Brightness;
                        if (get_mafham_first_approach?.Invoke(mh) is BindableBool firstApproach)
                            firstApproach.Value = mhCfg.FirstApproach;
                        if (get_mafham_break_approach?.Invoke(mh) is BindableBool breakApproach)
                            breakApproach.Value = mhCfg.AfterBreakApproach;
                        if (get_mafham_pause_approach?.Invoke(mh) is BindableBool pauseApproach)
                            pauseApproach.Value = mhCfg.AfterPauseApproach;
                        forcedMafhams[mhCfg] = mh;
                    }

                    effective.Add(mh);
                    forced.Add(mh);
                }

                if (key.Speed.ForcedKind != GimmickSpeedMod.None)
                {
                    forcedSpeedMods ??= new Dictionary<SpeedStateKey, Mod>();
                    if (!forcedSpeedMods.TryGetValue(key.Speed, out var speedMod))
                    {
                        speedMod = createDisplaySpeedMod(key.Speed);
                        forcedSpeedMods[key.Speed] = speedMod;
                    }

                    effective.Add(speedMod);
                    forced.Add(speedMod);
                }

                intervals.Add(new GimmickGameplayTimeline.ModInterval(start, end, effective, forced));
                lastKey = key;
            }

            // Precompute difficulty-mod lists and reuse a scratch BeatmapDifficulty so per-frame evaluation allocates nothing.
            var unmodifiedDifficulty = beatmap.Difficulty.Clone();
            var baseMods = selectedMods.Where(m => m is not OsuModHardRock && (one_eye_type == null || !one_eye_type.IsInstanceOfType(m))).ToArray();
            var hrMod = new OsuModHardRock();
            var oeMod = one_eye_type != null ? (Mod)Activator.CreateInstance(one_eye_type)! : null;

            var modsNoHrNoOe = IApplicableToDifficulty.InApplicationOrder(baseMods).ToArray();
            var modsHrNoOe = IApplicableToDifficulty.InApplicationOrder(baseMods.Append(hrMod)).ToArray();
            var modsNoHrOe = oeMod != null ? IApplicableToDifficulty.InApplicationOrder(baseMods.Append(oeMod)).ToArray() : modsNoHrNoOe;
            var modsHrOe = oeMod != null ? IApplicableToDifficulty.InApplicationOrder(baseMods.Append(hrMod).Append(oeMod)).ToArray() : modsHrNoOe;
            var scratch = new BeatmapDifficulty();

            GimmickDifficultySnapshot difficultyAt(double time)
            {
                bool sectionChangesDiff = false;
                bool sectionChangesTickRate = false;
                bool isGradual = false;

                var sections = gimmicks.Sections;
                for (int i = 0; i < sections.Count && sections[i].StartTime <= time; i++)
                {
                    var s = sections[i];
                    if (!s.Contains(time))
                        continue;

                    if (s.ChangesDifficulty)
                    {
                        sectionChangesDiff = true;
                        if (!float.IsNaN(s.SliderTickRate))
                            sectionChangesTickRate = true;
                        if (s.Gradual && time < s.GradualEndTime(mapEnd))
                            isGradual = true;
                    }
                }

                bool hr = hardRockAt(time);
                bool oe = oneEyeAt(time);
                bool modifiesDiff = sectionChangesDiff || hr != hardRockSelected || oe != oneEyeSelected;

                scratch.CircleSize = Math.Clamp(gimmicks.ValueAt(get_cs, time, unmodifiedDifficulty.CircleSize, mapEnd), GimmickDifficultyLimits.MIN_CIRCLE_SIZE, GimmickDifficultyLimits.MAX_CIRCLE_SIZE);
                scratch.ApproachRate = Math.Clamp(gimmicks.ValueAt(get_ar, time, unmodifiedDifficulty.ApproachRate, mapEnd), GimmickDifficultyLimits.MIN_APPROACH_RATE, GimmickDifficultyLimits.MAX_APPROACH_RATE);
                scratch.OverallDifficulty = Math.Clamp(gimmicks.ValueAt(get_od, time, unmodifiedDifficulty.OverallDifficulty, mapEnd), GimmickDifficultyLimits.MIN_OVERALL_DIFFICULTY, GimmickDifficultyLimits.MAX_OVERALL_DIFFICULTY);
                scratch.DrainRate = Math.Clamp(gimmicks.ValueAt(get_dr, time, unmodifiedDifficulty.DrainRate, mapEnd), GimmickDifficultyLimits.MIN_DRAIN_RATE, GimmickDifficultyLimits.MAX_DRAIN_RATE);
                scratch.SliderTickRate = Math.Clamp(gimmicks.ValueAt(get_tr, time, (float)unmodifiedDifficulty.SliderTickRate, mapEnd), 0.1f, 8);

                var mods = (hr, oe) switch
                {
                    (true, true) => modsHrOe,
                    (true, false) => modsHrNoOe,
                    (false, true) => modsNoHrOe,
                    _ => modsNoHrNoOe,
                };

                for (int i = 0; i < mods.Length; i++)
                    mods[i].ApplyToDifficulty(scratch);

                return new GimmickDifficultySnapshot
                {
                    CircleSize = scratch.CircleSize,
                    ApproachRate = scratch.ApproachRate,
                    OverallDifficulty = scratch.OverallDifficulty,
                    DrainRate = scratch.DrainRate,
                    SliderTickRate = (float)scratch.SliderTickRate,
                    ModifiesDifficulty = modifiesDiff,
                    ModifiesSliderTickRate = sectionChangesTickRate,
                    IsGradual = isGradual,
                };
            }

            return new GimmickGameplayTimeline(gimmicks, mapEnd, lastObjectEndTime, selectedMods, intervals, difficultyAt);
        }

        private static GimmickSpeedMod classifySpeedMod(Mod? mod) => mod switch
        {
            ModNightcore => GimmickSpeedMod.Nightcore,
            ModDoubleTime => GimmickSpeedMod.DoubleTime,
            ModDaycore => GimmickSpeedMod.Daycore,
            ModHalfTime => GimmickSpeedMod.HalfTime,
            ModWindUp => GimmickSpeedMod.WindUp,
            ModWindDown => GimmickSpeedMod.WindDown,
            _ => GimmickSpeedMod.None,
        };

        private static bool speedMatchesForRemoval(GimmickSpeedMod sectionMod, GimmickSpeedMod playerMod)
            => sectionMod == playerMod
               || (sectionMod == GimmickSpeedMod.DoubleTime && playerMod == GimmickSpeedMod.Nightcore)
               || (sectionMod == GimmickSpeedMod.HalfTime && playerMod == GimmickSpeedMod.Daycore);

        private static Mod createDisplaySpeedMod(SpeedStateKey speed)
        {
            switch (speed.ForcedKind)
            {
                case GimmickSpeedMod.DoubleTime:
                {
                    var mod = new OsuModDoubleTime();
                    if (speed.RateTenths > 0)
                        mod.SpeedChange.Value = Math.Clamp(speed.RateTenths / 100.0, mod.SpeedChange.MinValue, mod.SpeedChange.MaxValue);
                    return mod;
                }

                case GimmickSpeedMod.Nightcore:
                {
                    var mod = new OsuModNightcore();
                    if (speed.RateTenths > 0)
                        mod.SpeedChange.Value = Math.Clamp(speed.RateTenths / 100.0, mod.SpeedChange.MinValue, mod.SpeedChange.MaxValue);
                    return mod;
                }

                case GimmickSpeedMod.HalfTime:
                {
                    var mod = new OsuModHalfTime();
                    if (speed.RateTenths > 0)
                        mod.SpeedChange.Value = Math.Clamp(speed.RateTenths / 100.0, mod.SpeedChange.MinValue, mod.SpeedChange.MaxValue);
                    return mod;
                }

                case GimmickSpeedMod.Daycore:
                {
                    var mod = new OsuModDaycore();
                    if (speed.RateTenths > 0)
                        mod.SpeedChange.Value = Math.Clamp(speed.RateTenths / 100.0, mod.SpeedChange.MinValue, mod.SpeedChange.MaxValue);
                    return mod;
                }

                case GimmickSpeedMod.WindUp:
                {
                    var mod = new ModWindUp();
                    if (speed.InitTenths > 0)
                        mod.InitialRate.Value = Math.Clamp(speed.InitTenths / 100.0, mod.InitialRate.MinValue, mod.InitialRate.MaxValue);
                    if (speed.FinalTenths > 0)
                        mod.FinalRate.Value = Math.Clamp(speed.FinalTenths / 100.0, mod.FinalRate.MinValue, mod.FinalRate.MaxValue);
                    return mod;
                }

                default:
                {
                    var mod = new ModWindDown();
                    if (speed.InitTenths > 0)
                        mod.InitialRate.Value = Math.Clamp(speed.InitTenths / 100.0, mod.InitialRate.MinValue, mod.InitialRate.MaxValue);
                    if (speed.FinalTenths > 0)
                        mod.FinalRate.Value = Math.Clamp(speed.FinalTenths / 100.0, mod.FinalRate.MinValue, mod.FinalRate.MaxValue);
                    return mod;
                }
            }
        }

        public static List<DifficultyHitObject> CreateDifficultyHitObjects(IBeatmap beatmap, Func<double, double> rateAt)
        {
            var hitObjects = beatmap.HitObjects;
            var objects = new List<DifficultyHitObject>(hitObjects.Count);
            HitObject? previous = null;
            double? cumulativeStartTime = null;

            for (int i = 0; i < hitObjects.Count; i++)
            {
                var current = hitObjects[i];
                if (current is OsuHitObject { IsDecoy: true })
                    continue;

                if (previous != null)
                {
                    double objRate = rateAt(current.StartTime);
                    cumulativeStartTime = cumulativeStartTime.HasValue
                        ? cumulativeStartTime.Value + (current.StartTime - previous.StartTime) / objRate
                        : previous.StartTime / rateAt(previous.StartTime) + (current.StartTime - previous.StartTime) / objRate;

                    objects.Add(new OsuDifficultyHitObject(current, previous, objRate, objects, objects.Count, cumulativeStartTime));
                }

                previous = current;
            }

            return objects;
        }

        public static void BindTraceableSliderRestore(DrawableHitObject dho, Func<DrawableHitObject, bool> isActive)
        {
            if (dho is not DrawableSlider slider)
                return;

            slider.ApplyCustomUpdateState += (_, _) =>
            {
                if (!isActive(slider))
                    (slider.Body.Drawable as PlaySliderBody)?.RestoreDefaultColours();
            };
        }

        private readonly record struct SpeedStateKey(
            bool KeepSelected,
            GimmickSpeedMod ForcedKind,
            int RateTenths,
            int InitTenths,
            int FinalTenths);

        private readonly record struct ModStateKey(
            int HiddenLevel,
            bool Traceable,
            bool HardRock,
            bool Flashlight,
            int InputLevel,
            bool OneEye,
            bool ClickControl,
            int MetronomeScale,
            HitSounderConfig? HitSounder,
            MafhamConfig? Mafham,
            SpeedStateKey Speed);
    }
}
