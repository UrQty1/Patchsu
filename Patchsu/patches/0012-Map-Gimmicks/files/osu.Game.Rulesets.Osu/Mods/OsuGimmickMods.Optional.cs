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
    // Patchsu (0012): Optional Patchsu mods (0500 / 0502), found by type name: One Eye, Click Control, Metronome, Hit Sounder, Mafham.
    public static partial class OsuGimmickMods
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

        private static bool isMafham(Mod mod) => mafham_type != null && mafham_type.IsInstanceOfType(mod);

        private static bool isOneEye(Mod mod) => one_eye_type != null && one_eye_type.IsInstanceOfType(mod);
    }
}
