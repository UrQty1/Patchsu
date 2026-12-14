// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using osu.Framework.Audio;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.Osu.Difficulty
{
    /// <summary>
    /// Patchsu (0012): <see cref="OsuPerformanceCalculator"/> that judges plays of gimmick maps with the gimmick sections' mods:
    /// hit windows and approach rate are the objects' average after their section's speed and difficulty
    /// (see <see cref="OsuGimmickDifficultyCalculator.GimmickTiming"/>), and flashlight sections give flashlight PP
    /// from the objects inside them. Plays of maps without gimmicks are calculated as usual.
    /// </summary>
    public class OsuGimmickPerformanceCalculator : OsuPerformanceCalculator
    {
        // Reused while the same play is calculated again (the HUD counter calculates its play after every judgement).
        private ScoreInfo? lastScore;
        private bool lastFlashlight;
        private ScoreInfo? substitute;
        private readonly GimmickClockRate clockRate = new GimmickClockRate();

        protected override PerformanceAttributes CreatePerformanceAttributes(ScoreInfo score, DifficultyAttributes attributes)
        {
            if (!OsuGimmickDifficultyCalculator.TryGetTiming(attributes, out var timing))
                return base.CreatePerformanceAttributes(score, attributes);

            bool flashlight = ((OsuDifficultyAttributes)attributes).FlashlightDifficulty != null;

            if (substitute == null || !ReferenceEquals(score, lastScore) || flashlight != lastFlashlight)
            {
                substitute = createSubstitute(score, flashlight, clockRate);
                lastScore = score;
                lastFlashlight = flashlight;
            }

            substitute.Accuracy = score.Accuracy;
            substitute.MaxCombo = score.MaxCombo;
            substitute.Statistics = score.Statistics;
            substitute.LegacyTotalScore = score.LegacyTotalScore;
            var difficulty = substitute.BeatmapInfo!.Difficulty;
            difficulty.OverallDifficulty = (float)timing.OverallDifficulty;
            difficulty.ApproachRate = (float)timing.ApproachRate;
            clockRate.Rate = timing.ClockRate;

            return base.CreatePerformanceAttributes(substitute, attributes);
        }

        /// <summary>
        /// A copy of <paramref name="score"/> with its speed and difficulty mods replaced by the timing (see <see cref="GimmickClockRate"/>),
        /// with flashlight added when the map forces it.
        /// </summary>
        private static ScoreInfo createSubstitute(ScoreInfo score, bool flashlight, GimmickClockRate clockRate)
        {
            var mods = score.Mods;
            var difficulty = new BeatmapDifficulty(score.BeatmapInfo!.Difficulty);

            foreach (var mod in IApplicableToDifficulty.InApplicationOrder(mods))
                mod.ApplyToDifficulty(difficulty);

            var substituteMods = mods.Where(m => m is not IApplicableToDifficulty && m is not IApplicableToRate).Append(clockRate).ToList();

            if (flashlight && !substituteMods.Any(m => m is OsuModFlashlight))
                substituteMods.Add(new OsuModFlashlight());

            return new ScoreInfo(new BeatmapInfo(score.Ruleset, difficulty), score.Ruleset)
            {
                Mods = substituteMods.ToArray(),
            };
        }

        /// <summary>
        /// The timing's clock rate, in place of the play's own speed mods.
        /// </summary>
        private sealed class GimmickClockRate : Mod, IApplicableToRate
        {
            public double Rate = 1;

            public override string Name => @"Gimmick clock rate";
            public override string Acronym => @"GCR";
            public override LocalisableString Description => @"The average speed of a gimmick map's sections.";
            public override ModType Type => ModType.System;
            public override bool UserPlayable => false;

            public double ApplyToRate(double time, double rate = 1) => rate * Rate;

            public void ApplyToTrack(IAdjustableAudioComponent track)
            {
            }

            public void ApplyToSample(IAdjustableAudioComponent sample)
            {
            }
        }
    }
}
