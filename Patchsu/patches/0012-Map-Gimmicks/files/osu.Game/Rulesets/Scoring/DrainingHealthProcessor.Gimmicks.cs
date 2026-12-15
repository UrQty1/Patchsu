//Created for Patchsu. Not affiliated with ppy Pty Ltd

#nullable disable

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Utils;

namespace osu.Game.Rulesets.Scoring
{
    public partial class DrainingHealthProcessor
    {
        // Patchsu (0012): retained autoplay simulation and lazily populated passive drain lookup for gimmick HP drain sections.
        private const int drain_table_steps_per_unit = 10;
        private static readonly int drain_table_min = (int)Math.Floor(Math.Min(0, GimmickDifficultyLimits.MIN_DRAIN_RATE));
        private static readonly int drain_table_max = (int)Math.Ceiling(Math.Max(11, GimmickDifficultyLimits.MAX_DRAIN_RATE));
        private HealthIncrease[] simulatedHealthIncreases;
        private double[] passiveDrainRateTable;

        private IBeatmap prepareDrainBeatmap(IBeatmap beatmap)
        {
            var filtered = beatmap.WithoutFakeNotes();

            if (filtered.HitObjects.Count == 0)
                gameplayEndTime = DrainStartTime;
            else if (beatmap.HitObjects[0].IsFakeNote)
                DrainStartTime = filtered.HitObjects[0].StartTime;

            return filtered;
        }

        private void storeDrainRates()
        {
            DrainRate = ComputeDrainRate();
            simulatedHealthIncreases = Beatmap?.Gimmicks?.Sections.Any(s => !float.IsNaN(s.DrainRate) || s.ForceHardRock) == true
                ? healthIncreases.ToArray()
                : null;
            passiveDrainRateTable = null;
        }

        /// <summary>
        /// Patchsu (0012): periods without drain on top of breaks.
        /// </summary>
        protected virtual IEnumerable<Period> GetNoDrainPeriods(IBeatmap beatmap) => Enumerable.Empty<Period>();

        // Patchsu (0012): PeriodTracker needs periods that don't overlap.
        private static IEnumerable<Period> mergeOverlapping(IEnumerable<Period> periods)
        {
            Period? last = null;

            foreach (var period in periods.OrderBy(p => p.Start))
            {
                if (last is Period l && period.Start <= l.End)
                {
                    last = new Period(l.Start, Math.Max(l.End, period.End));
                    continue;
                }

                if (last != null)
                    yield return last.Value;

                last = period;
            }

            if (last != null)
                yield return last.Value;
        }

        /// <summary>
        /// Patchsu (0012): the difficulty HP drain rate at <paramref name="time"/>, or null to use the beatmap's.
        /// </summary>
        protected virtual double? GetDifficultyDrainRateAt(double time) => null;

        /// <summary>
        /// Patchsu (0012): the passive health drain rate (per millisecond) at <paramref name="time"/>.
        /// </summary>
        public double GetDrainRateAt(double time)
        {
            if (simulatedHealthIncreases == null || GetDifficultyDrainRateAt(time) is not double difficultyDrainRate)
                return DrainRate;

            return getCachedPassiveDrainRate(difficultyDrainRate);
        }

        private double computeTargetMinimumHealth(double difficultyDrainRate)
        {
            double target = IBeatmapDifficultyInfo.DifficultyRange(difficultyDrainRate, min_health_target, mid_health_target, max_health_target);

            // Add back a portion of the amount of HP to be drained, depending on the lenience requested.
            target += DrainLenience * (1 - target);

            // Ensure the target HP is within an acceptable range.
            return Math.Clamp(target, 0, 1);
        }

        private double getCachedPassiveDrainRate(double difficultyDrainRate)
        {
            if (passiveDrainRateTable == null)
            {
                passiveDrainRateTable = new double[(drain_table_max - drain_table_min) * drain_table_steps_per_unit + 1];
                Array.Fill(passiveDrainRateTable, double.NaN);
            }

            double clamped = Math.Clamp(difficultyDrainRate, drain_table_min, drain_table_max);
            double scaled = (clamped - drain_table_min) * drain_table_steps_per_unit;
            double rounded = Math.Round(scaled);

            if (Math.Abs(scaled - rounded) < 1e-4)
                return getOrCompute((int)rounded);

            int lo = (int)Math.Floor(scaled);
            int hi = Math.Min(lo + 1, passiveDrainRateTable.Length - 1);
            double frac = scaled - lo;

            double rateLo = getOrCompute(lo);
            if (hi == lo)
                return rateLo;

            double rateHi = getOrCompute(hi);
            return rateLo + (rateHi - rateLo) * frac;

            double getOrCompute(int index)
            {
                double cached = passiveDrainRateTable[index];
                if (!double.IsNaN(cached))
                    return cached;

                double computed = computeDrainRateForTarget(simulatedHealthIncreases, computeTargetMinimumHealth(drain_table_min + index / (double)drain_table_steps_per_unit));
                passiveDrainRateTable[index] = computed;
                return computed;
            }
        }

        private double computeDrainRateForTarget(IReadOnlyList<HealthIncrease> increases, double target)
        {
            if (increases.Count <= 1)
                return 0;

            int adjustment = 1;
            double result = 1;

            // Although we expect the following loop to converge within 30 iterations (health within 1/2^31 accuracy of the target),
            // we'll still keep a safety measure to avoid infinite loops by detecting overflows.
            while (adjustment > 0)
            {
                double currentHealth = 1;
                double lowestHealth = 1;
                int currentBreak = 0;

                for (int i = 0; i < increases.Count; i++)
                {
                    double currentTime = increases[i].Time;
                    double lastTime = i > 0 ? increases[i - 1].Time : DrainStartTime;

                    while (currentBreak < Beatmap.Breaks.Count && Beatmap.Breaks[currentBreak].EndTime <= currentTime)
                    {
                        // If two hitobjects are separated by a break period, there is no drain for the full duration between the hitobjects.
                        if (Beatmap.Breaks[currentBreak].StartTime >= lastTime)
                            lastTime = currentTime;

                        currentBreak++;
                    }

                    // Apply health adjustments
                    currentHealth -= (currentTime - lastTime) * result;
                    lowestHealth = Math.Min(lowestHealth, currentHealth);
                    currentHealth = Math.Min(1, currentHealth + increases[i].Amount);

                    // Common scenario for when the drain rate is definitely too harsh
                    if (lowestHealth < 0)
                        break;
                }

                // Stop if the resulting health is within a reasonable offset from the target
                if (Math.Abs(lowestHealth - target) <= minimum_health_error)
                    break;

                // This effectively works like a binary search - each iteration the search space moves closer to the target, but may exceed it.
                adjustment *= 2;
                result += 1.0 / adjustment * Math.Sign(lowestHealth - target);
            }

            return result;
        }
    }
}
