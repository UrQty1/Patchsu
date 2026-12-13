// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Audio;
using osu.Framework.Audio.Track;
using osu.Framework.Bindables;
using osu.Framework.Localisation;
using osu.Framework.Testing;
using osu.Framework.Utils;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.UI;
using osu.Game.Skinning;
using osu.Game.Utils;

namespace osu.Game.Rulesets.Osu.Mods
{
    /// <summary>
    /// Patchsu (0012): applies per-section speed mods (DT, NC, HT, DC, WU, WD) and speed removal/multiplication
    /// on top of the player's selected speed mod without mutating selected score mods.
    /// Never selectable, never part of a score: see <see cref="OsuGimmickMods"/>.
    /// </summary>
    public partial class OsuModSectionSpeed : Mod, IUpdatableByPlayfield, IApplicableToBeatmap, IApplicableToRate, IApplicableToDrawableRuleset<OsuHitObject>
    {
        public const double MIN_RATE = 0.25;
        public const double MAX_RATE = 4.0;

        public override string Name => "Section speed";
        public override string Acronym => "GSS";
        public override LocalisableString Description => "Speed changes set by the beatmap's gimmick sections.";
        public override ModType Type => ModType.System;
        public override bool UserPlayable => false;
        public override bool ValidForMultiplayer => false;
        public override bool ValidForMultiplayerAsFreeMod => false;

        private readonly BeatmapGimmicks gimmicks;
        private readonly Mod? selectedSpeedMod;
        private readonly GimmickSpeedMod selectedKind;
        private readonly double mapEnd;

        private readonly BindableDouble freqAdjust = new BindableDouble(1);
        private readonly BindableDouble tempoAdjust = new BindableDouble(1);
        private readonly BindableDouble sampleRateAdjust = new BindableDouble(1);
        private readonly BindableDouble nightcoreBeatVolume = new BindableDouble(1);

        private double selectedRampStart;
        private double selectedRampEnd;
        private bool hasInitializedRamp;

        public OsuModSectionSpeed(BeatmapGimmicks gimmicks, Mod? selectedSpeedMod, double mapEnd)
        {
            this.gimmicks = gimmicks;
            this.selectedSpeedMod = selectedSpeedMod;
            this.mapEnd = mapEnd;
            selectedKind = classifySpeedMod(selectedSpeedMod);
        }

        public void ApplyToBeatmap(IBeatmap beatmap)
        {
            double firstStart = beatmap.HitObjects.Count > 0 ? beatmap.HitObjects[0].StartTime : 0;
            double lastEnd = beatmap.HitObjects.Count > 0 ? beatmap.GetLastObjectTime() : 0;

            selectedRampStart = firstStart;
            selectedRampEnd = firstStart + ModTimeRamp.FINAL_RATE_PROGRESS * (lastEnd - firstStart);
            hasInitializedRamp = true;

            updateAdjustments(double.MinValue);
        }

        public void ApplyToTrack(IAdjustableAudioComponent track)
        {
            track.AddAdjustment(AdjustableProperty.Frequency, freqAdjust);
            track.AddAdjustment(AdjustableProperty.Tempo, tempoAdjust);
        }

        public void ApplyToSample(IAdjustableAudioComponent sample)
        {
            sample.AddAdjustment(AdjustableProperty.Frequency, sampleRateAdjust);
        }

        public void ApplyToDrawableRuleset(DrawableRuleset<OsuHitObject> drawableRuleset)
        {
            if (selectedKind == GimmickSpeedMod.Nightcore)
            {
                var existing = drawableRuleset.Overlays.OfType<ModNightcore<OsuHitObject>.NightcoreBeatContainer>().FirstOrDefault();
                if (existing != null)
                {
                    existing.OnLoadComplete += d =>
                    {
                        foreach (var sound in d.ChildrenOfType<PausableSkinnableSound>())
                            sound.AddAdjustment(AdjustableProperty.Volume, nightcoreBeatVolume);
                    };
                }

                return;
            }

            if (gimmicks.Sections.Any(s => s.SpeedMod == GimmickSpeedMod.Nightcore))
            {
                var ncPeriods = gimmicks.GetPeriods(t => EvaluateAt(t).NightcoreBeatActive);
                if (ncPeriods.Count > 0)
                {
                    bool playHats = Precision.AlmostEquals(drawableRuleset.Beatmap.Difficulty.SliderTickRate % 2, 0);
                    drawableRuleset.Overlays.Add(new GimmickNightcoreBeatContainer(playHats, ncPeriods));
                }
            }
        }

        public void Update(Playfield playfield)
        {
            updateAdjustments(playfield.Clock.CurrentTime);
        }

        public double ApplyToRate(double time, double rate = 1)
        {
            var (selFreq, selTempo, _) = selectedStateAt(time);
            var (targetFreq, targetTempo, _) = EvaluateAt(time);
            double selRate = selFreq * selTempo;
            double targetRate = targetFreq * targetTempo;

            return selRate > 0 ? rate * (targetRate / selRate) : rate;
        }

        /// <summary>
        /// The total effective playback rate at <paramref name="time"/>, combining the selected speed mod and gimmick sections.
        /// </summary>
        public double EffectiveRateAt(double time)
        {
            var (freq, tempo, _) = EvaluateAt(time);
            return freq * tempo;
        }

        /// <summary>
        /// The target audio frequency multiplier, tempo multiplier, and Nightcore drum state at <paramref name="time"/>.
        /// </summary>
        public (double Frequency, double Tempo, bool NightcoreBeatActive) EvaluateAt(double time)
            => evaluateAt(time, gimmicks.Sections.Count);

        private (double Frequency, double Tempo, bool NightcoreBeatActive) evaluateAt(double time, int below)
        {
            var (selFreq, selTempo, selNcBeat) = selectedStateAt(time);

            for (int i = below - 1; i >= 0; i--)
            {
                var section = gimmicks.Sections[i];
                if (section.SpeedMod == GimmickSpeedMod.None || !section.Contains(time))
                    continue;

                if (selectedSpeedMod != null && section.RemoveSelectedMods && matchesForRemoval(section.SpeedMod, selectedKind))
                    return (1.0, 1.0, false);

                var (secFreq, secTempo, secNcBeat) = evaluateSection(section, time, i);

                if (section.MultiplySpeed && selectedSpeedMod != null)
                {
                    double combinedRate = Math.Clamp((selFreq * selTempo) * (secFreq * secTempo), MIN_RATE, MAX_RATE);
                    double combinedFreq = Math.Clamp(selFreq * secFreq, MIN_RATE, MAX_RATE);
                    double combinedTempo = combinedRate / combinedFreq;
                    return (combinedFreq, combinedTempo, selNcBeat || secNcBeat);
                }

                return (secFreq, secTempo, secNcBeat);
            }

            return (selFreq, selTempo, selNcBeat);
        }

        private (double Frequency, double Tempo, bool NightcoreBeatActive) evaluateSection(GimmickSection section, double time, int index)
        {
            switch (section.SpeedMod)
            {
                case GimmickSpeedMod.DoubleTime:
                case GimmickSpeedMod.HalfTime:
                {
                    double defaultRate = section.SpeedMod == GimmickSpeedMod.DoubleTime ? 1.5 : 0.75;
                    double targetRate = !float.IsNaN(section.SpeedRate) ? Math.Clamp(section.SpeedRate, MIN_RATE, MAX_RATE) : defaultRate;
                    double rate = applyGradualIfEnabled(section, time, index, targetRate);
                    bool adjustPitch = section.SpeedAdjustPitch ?? false;
                    return adjustPitch ? (rate, 1.0, false) : (1.0, rate, false);
                }

                case GimmickSpeedMod.Nightcore:
                case GimmickSpeedMod.Daycore:
                {
                    double pitch = section.SpeedMod == GimmickSpeedMod.Nightcore ? 1.5 : 0.75;
                    double targetRate = !float.IsNaN(section.SpeedRate) ? Math.Clamp(section.SpeedRate, MIN_RATE, MAX_RATE) : pitch;
                    double rate = applyGradualIfEnabled(section, time, index, targetRate);
                    return (pitch, rate / pitch, section.SpeedMod == GimmickSpeedMod.Nightcore);
                }

                case GimmickSpeedMod.WindUp:
                case GimmickSpeedMod.WindDown:
                {
                    double initialRate = !float.IsNaN(section.SpeedInitialRate) ? Math.Clamp(section.SpeedInitialRate, MIN_RATE, MAX_RATE) : 1.0;
                    double defaultFinal = section.SpeedMod == GimmickSpeedMod.WindUp ? 1.5 : 0.75;
                    double finalRate = !float.IsNaN(section.SpeedFinalRate) ? Math.Clamp(section.SpeedFinalRate, MIN_RATE, MAX_RATE) : defaultFinal;

                    double rampEnd = section.SpeedRampEndTime(mapEnd);
                    double progress = rampEnd > section.StartTime
                        ? Math.Clamp((time - section.StartTime) / (rampEnd - section.StartTime), 0, 1)
                        : 1;
                    double rate = Math.Round(initialRate + (finalRate - initialRate) * progress, 3);
                    bool adjustPitch = section.SpeedAdjustPitch ?? true;
                    return adjustPitch ? (rate, 1.0, false) : (1.0, rate, false);
                }

                default:
                    return (1.0, 1.0, false);
            }
        }

        private double applyGradualIfEnabled(GimmickSection section, double time, int index, double targetRate)
        {
            if (!section.Gradual)
                return targetRate;

            var (fromFreq, fromTempo, _) = evaluateAt(section.StartTime, index);
            double fromRate = fromFreq * fromTempo;

            if (section.MultiplySpeed && selectedSpeedMod != null)
            {
                var (selFreq, selTempo, _) = selectedStateAt(section.StartTime);
                double selRate = selFreq * selTempo;
                fromRate = selRate > 0 ? fromRate / selRate : 1.0;
            }

            double rampEnd = section.SpeedRampEndTime(mapEnd);
            double progress = rampEnd > section.StartTime
                ? Math.Clamp((time - section.StartTime) / (rampEnd - section.StartTime), 0, 1)
                : 1;

            return fromRate + (targetRate - fromRate) * progress;
        }

        private (double Frequency, double Tempo, bool NightcoreBeatActive) selectedStateAt(double time)
        {
            switch (selectedSpeedMod)
            {
                case ModNightcore nc:
                {
                    double pitch = nc.SpeedChange.Default;
                    return (pitch, nc.SpeedChange.Value / pitch, true);
                }

                case ModDaycore dc:
                {
                    double pitch = dc.SpeedChange.Default;
                    return (pitch, dc.SpeedChange.Value / pitch, false);
                }

                case ModDoubleTime dt:
                    return dt.AdjustPitch.Value ? (dt.SpeedChange.Value, 1.0, false) : (1.0, dt.SpeedChange.Value, false);

                case ModHalfTime ht:
                    return ht.AdjustPitch.Value ? (ht.SpeedChange.Value, 1.0, false) : (1.0, ht.SpeedChange.Value, false);

                case ModTimeRamp ramp:
                {
                    double rate;
                    if (hasInitializedRamp)
                    {
                        double amount = (time - selectedRampStart) / Math.Max(1, selectedRampEnd - selectedRampStart);
                        rate = Math.Round(ramp.InitialRate.Value + (ramp.FinalRate.Value - ramp.InitialRate.Value) * Math.Clamp(amount, 0, 1), 2);
                    }
                    else
                    {
                        rate = ramp.ApplyToRate(time);
                    }

                    return ramp.AdjustPitch.Value ? (rate, 1.0, false) : (1.0, rate, false);
                }

                default:
                    return (1.0, 1.0, false);
            }
        }

        private void updateAdjustments(double time)
        {
            var (selFreq, selTempo, _) = selectedStateAt(time);
            var (targetFreq, targetTempo, ncBeatActive) = EvaluateAt(time);

            double newFreq = selFreq > 0 ? targetFreq / selFreq : 1.0;
            double newTempo = selTempo > 0 ? targetTempo / selTempo : 1.0;
            double newSampleRate = newFreq * newTempo;
            double newNcVol = ncBeatActive ? 1.0 : 0.0;

            if (Math.Abs(freqAdjust.Value - newFreq) > 1e-6)
                freqAdjust.Value = newFreq;

            if (Math.Abs(tempoAdjust.Value - newTempo) > 1e-6)
                tempoAdjust.Value = newTempo;

            if (Math.Abs(sampleRateAdjust.Value - newSampleRate) > 1e-6)
                sampleRateAdjust.Value = newSampleRate;

            if (nightcoreBeatVolume.Value != newNcVol)
                nightcoreBeatVolume.Value = newNcVol;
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

        private static bool matchesForRemoval(GimmickSpeedMod sectionMod, GimmickSpeedMod playerMod)
        {
            if (sectionMod == playerMod)
                return true;

            // DT+Invert also removes NC; HT+Invert also removes DC.
            return (sectionMod == GimmickSpeedMod.DoubleTime && playerMod == GimmickSpeedMod.Nightcore)
                   || (sectionMod == GimmickSpeedMod.HalfTime && playerMod == GimmickSpeedMod.Daycore);
        }

        private sealed partial class GimmickNightcoreBeatContainer : ModNightcore<OsuHitObject>.NightcoreBeatContainer
        {
            private readonly PeriodTracker activePeriods;

            public GimmickNightcoreBeatContainer(bool playHats, IReadOnlyList<Period> activePeriods)
                : base(playHats)
            {
                this.activePeriods = new PeriodTracker(activePeriods);
            }

            protected override void OnNewBeat(int beatIndex, TimingControlPoint timingPoint, EffectControlPoint effectPoint, ChannelAmplitudes amplitudes)
            {
                if (!activePeriods.IsInAny(BeatSyncSource.Clock.CurrentTime))
                    return;

                base.OnNewBeat(beatIndex, timingPoint, effectPoint, amplitudes);
            }
        }
    }
}
