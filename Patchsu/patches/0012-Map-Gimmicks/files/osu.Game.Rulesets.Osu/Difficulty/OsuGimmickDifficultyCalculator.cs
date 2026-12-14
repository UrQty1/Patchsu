// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Difficulty.Preprocessing;
using osu.Game.Rulesets.Difficulty.Skills;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Difficulty.Skills;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Scoring;
using osu.Game.Rulesets.Scoring;
using osu.Game.Utils;

namespace osu.Game.Rulesets.Osu.Difficulty
{
    /// <summary>
    /// Patchsu (0012): <see cref="OsuDifficultyCalculator"/> subclass that applies map gimmick mods,
    /// per-section speed rates, and per-object Hidden reading adjustments.
    /// </summary>
    public class OsuGimmickDifficultyCalculator : OsuDifficultyCalculator
    {
        /// <summary>
        /// The overall difficulty, approach rate and clock rate a play of a gimmick map is judged with (see <see cref="OsuGimmickPerformanceCalculator"/>):
        /// together they give its objects' average real-time great hit window and approach time, after each object's section speed and difficulty.
        /// </summary>
        public sealed record GimmickTiming(double OverallDifficulty, double ApproachRate, double ClockRate);

        private static readonly ConditionalWeakTable<DifficultyAttributes, GimmickTiming> timings = new ConditionalWeakTable<DifficultyAttributes, GimmickTiming>();

        public static bool TryGetTiming(DifficultyAttributes attributes, out GimmickTiming timing)
            => timings.TryGetValue(attributes, out timing!);

        // Running sums over the playable beatmap's objects, so timed (progressive) attributes look their timing up without re-walking the map.
        private IBeatmap? timingBeatmap;
        private Dictionary<HitObject, int>? timingIndex;
        private double[]? greatSums;
        private double[]? realGreatSums;
        private double[]? realPreemptSums;
        private int[]? windowCounts;

        public OsuGimmickDifficultyCalculator(IRulesetInfo ruleset, IWorkingBeatmap beatmap)
            : base(ruleset, beatmap)
        {
        }

        protected override Mod[] ApplyGimmickMods(IBeatmap beatmap, Mod[] mods)
            => OsuGimmickMods.Apply(beatmap, mods);

        protected override IEnumerable<DifficultyHitObject> CreateDifficultyHitObjects(IBeatmap beatmap, Mod[] mods)
        {
            var rateAt = OsuGimmickMods.RateAt(beatmap, mods);
            var noDifficultyAt = OsuGimmickMods.NoDifficultyAt(beatmap, mods);

            if (rateAt != null || noDifficultyAt != null)
            {
                double clockRate = ModUtils.CalculateRateWithMods(mods);
                return OsuGimmickMods.CreateDifficultyHitObjects(beatmap, rateAt ?? (_ => clockRate), noDifficultyAt);
            }

            return base.CreateDifficultyHitObjects(beatmap, mods);
        }

        protected override Skill[] CreateSkills(IBeatmap beatmap, Mod[] mods)
        {
            var skills = base.CreateSkills(beatmap, mods);

            var hiddenAt = OsuGimmickMods.HiddenAt(beatmap, mods);
            var mafhamAt = OsuGimmickMods.MafhamAt(beatmap, mods);

            if (hiddenAt != null || mafhamAt != null)
            {
                for (int i = 0; i < skills.Length; i++)
                {
                    if (skills[i] is Reading)
                    {
                        skills[i] = new Reading(mods, hiddenAt, mafhamAt);
                        break;
                    }
                }
            }

            if (OsuGimmickMods.FlashlightAt(beatmap, mods) is { } flashlightAt)
            {
                var flashlightMods = mods.Any(m => m is OsuModFlashlight) ? mods : mods.Append(new OsuModFlashlight()).ToArray();
                var flashlight = new GimmickFlashlight(flashlightMods, beatmap.HitObjects.Count(h => flashlightAt(h.StartTime)), flashlightAt);

                skills = skills.Where(s => s is not Flashlight).Append(flashlight).ToArray();
            }

            return skills;
        }

        protected override DifficultyAttributes CreateDifficultyAttributes(IBeatmap beatmap, Mod[] mods, Skill[] skills)
        {
            var attributes = base.CreateDifficultyAttributes(beatmap, mods, skills);

            if (beatmap.HitObjects.Count > 0 && hasGimmicks(beatmap) && timingAt(beatmap.HitObjects[^1], mods) is GimmickTiming timing)
                timings.AddOrUpdate(attributes, timing);

            return attributes;
        }

        private static bool hasGimmicks(IBeatmap beatmap)
            => beatmap.Gimmicks?.Sections.Count > 0 || beatmap.HitObjects.Any(h => h.Gimmick != null);

        /// <summary>
        /// The timing of every object up to and including <paramref name="last"/>.
        /// </summary>
        private GimmickTiming? timingAt(HitObject last, Mod[] mods)
        {
            if (!ReferenceEquals(timingBeatmap, Beatmap))
                buildTimingSums(mods);

            if (!timingIndex!.TryGetValue(last, out int index) || windowCounts![index] == 0)
                return null;

            int count = windowCounts[index];

            // OsuHitWindows: great = floor(80 - 6 * OD) - 0.5, so the objects' average OD comes from their average (not rate-adjusted) window,
            // and the clock rate turns its window into their average real-time window.
            double overallDifficulty = (80 - (greatSums![index] / count + 0.5)) / 6;

            var hitWindows = new OsuHitWindows();
            hitWindows.SetDifficulty(overallDifficulty);

            double clockRate = hitWindows.WindowFor(HitResult.Great) / (realGreatSums![index] / count);

            // OsuHitObject: preempt = 1800 - 120 * AR below AR 5, 1200 - 150 * (AR - 5) above (before the clock rate).
            double preempt = realPreemptSums![index] / count * clockRate;
            double approachRate = preempt > 1200 ? (1800 - preempt) / 120 : 5 + (1200 - preempt) / 150;

            return new GimmickTiming(overallDifficulty, approachRate, clockRate);
        }

        private void buildTimingSums(Mod[] mods)
        {
            var objects = Beatmap.HitObjects;
            double constantRate = ModUtils.CalculateRateWithMods(mods);
            var rateAt = OsuGimmickMods.RateAt(Beatmap, mods);

            timingBeatmap = Beatmap;
            timingIndex = new Dictionary<HitObject, int>(objects.Count);
            greatSums = new double[objects.Count];
            realGreatSums = new double[objects.Count];
            realPreemptSums = new double[objects.Count];
            windowCounts = new int[objects.Count];

            double greatSum = 0;
            double realGreatSum = 0;
            double realPreemptSum = 0;
            int count = 0;

            for (int i = 0; i < objects.Count; i++)
            {
                var hitObject = objects[i];
                var judged = hitObject is Slider slider ? slider.HeadCircle : hitObject as OsuHitObject;

                if (judged != null && hitObject is not Spinner)
                {
                    double rate = rateAt?.Invoke(hitObject.StartTime) ?? constantRate;
                    double great = judged.HitWindows.WindowFor(HitResult.Great);
                    greatSum += great;
                    realGreatSum += great / rate;
                    realPreemptSum += judged.TimePreempt / rate;
                    count++;
                }

                timingIndex[hitObject] = i;
                greatSums[i] = greatSum;
                realGreatSums[i] = realGreatSum;
                realPreemptSums[i] = realPreemptSum;
                windowCounts[i] = count;
            }
        }
    }
}
