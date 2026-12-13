// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Game.Rulesets.Judgements;

namespace osu.Game.Rulesets.Osu.Scoring
{
    public partial class OsuHealthProcessor
    {
        /// <summary>
        /// Patchsu (0012): the HP drain rate at a time used instead of the beatmap's, or null for the beatmap's
        /// (gimmick sections that set HP drain or force/remove Hard Rock).
        /// </summary>
        public Func<double, double?>? DrainRateAt { get; set; }

        protected override double? GetDifficultyDrainRateAt(double time) => DrainRateAt?.Invoke(time);

        private double drainRateFor(JudgementResult result) => DrainRateAt?.Invoke(result.HitObject.StartTime) ?? Beatmap.Difficulty.DrainRate;
    }
}
