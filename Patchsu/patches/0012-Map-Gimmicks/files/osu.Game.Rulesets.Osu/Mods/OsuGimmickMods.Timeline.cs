// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Bindables;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Rulesets.Osu.Mods
{
    // Patchsu (0012): The gameplay HUD timeline.
    public static partial class OsuGimmickMods
    {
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

            // the timeline shows the first 64.
            var extras = extraMods(gimmicks, selectedMods);
            if (extras.Count > 64)
                extras.RemoveRange(64, extras.Count - 64);

            ulong extrasAt(double time)
            {
                ulong active = 0;

                for (int i = 0; i < extras.Count; i++)
                {
                    if (extras[i].Periods.Any(p => time >= p.Start && time <= p.End))
                        active |= 1UL << i;
                }

                return active;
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
                    speedStateAt(probe),
                    extrasAt(probe));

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
                    int replacedBy = extras.FindIndex(e => e.Selected == mod);
                    bool keep = replacedBy >= 0 ? (key.Extras & (1UL << replacedBy)) != 0 : mod switch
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

                for (int i = 0; i < extras.Count; i++)
                {
                    if (extras[i].Selected == null && (key.Extras & (1UL << i)) != 0)
                    {
                        effective.Add(extras[i].Mod);
                        forced.Add(extras[i].Mod);
                    }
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
            SpeedStateKey Speed,
            ulong Extras);
    }
}
