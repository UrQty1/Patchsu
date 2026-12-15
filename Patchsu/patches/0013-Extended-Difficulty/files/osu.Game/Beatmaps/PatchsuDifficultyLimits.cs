// Added by Patchsu (patch 13: Extended Difficulty).
// MIT License (same as osu!lazer).

using System;
using System.Runtime.CompilerServices;
using osu.Framework.Localisation;
using osu.Game.Beatmaps.Formats;

namespace osu.Game.Beatmaps
{
    /// <summary>
    /// Patchsu (patch 13): safe linear difficulty limits past osu!'s vanilla 0-10 / 11 bounds,
    /// plus helpers shared by Difficulty Adjust, beatmap encoding/decoding, editor setup and Hard Rock.
    /// Other optional patches (such as 0012 Map Gimmicks) can detect this patch via <c>#if PATCHSU_EXTENDED_DIFFICULTY</c>.
    /// </summary>
    public static class PatchsuDifficultyLimits
    {
        public const float VANILLA_MIN = 0f;
        public const float VANILLA_MAX = 10f;

        /// <summary>
        /// Circle Size limits keeping circle radius strictly positive (linear formula crosses 0 at CS 12.14; -10 is ~198 px diameter).
        /// </summary>
        public const float MIN_CIRCLE_SIZE = -10f;
        public const float MAX_CIRCLE_SIZE = 12.0f;

        /// <summary>
        /// Approach Rate limits keeping preempt time strictly positive (linear formula hits 0 ms at AR 13.0; 12.9 = 15 ms, -20 = 4200 ms).
        /// </summary>
        public const float MIN_APPROACH_RATE = -20f;
        public const float MAX_APPROACH_RATE = 12.9f;

        /// <summary>
        /// HP Drain Rate limits (-1.6 reaches 0 miss drain; passive drain caps at 14.0; single-miss drain reaches 100% HP at 63.3).
        /// </summary>
        public const float MIN_DRAIN_RATE = -1.6f;
        public const float MAX_DRAIN_RATE = 63.3f;

        /// <summary>
        /// Beatmap / editor / mod-clamped Overall Difficulty bounds per ruleset.
        /// Extreme OD outside these limits is allowed only in Difficulty Adjust.
        /// </summary>
        public const float MIN_OSU_OVERALL_DIFFICULTY = -7.4f;
        public const float MIN_TAIKO_OVERALL_DIFFICULTY = -7.4f;
        public const float MIN_CATCH_OVERALL_DIFFICULTY = MIN_APPROACH_RATE;
        public const float MIN_MANIA_OVERALL_DIFFICULTY = -15f;
        public const float MAX_OSU_OVERALL_DIFFICULTY = 13.1f;
        public const float MAX_TAIKO_OVERALL_DIFFICULTY = 16.3f;
        public const float MAX_CATCH_OVERALL_DIFFICULTY = MAX_APPROACH_RATE;
        public const float MAX_MANIA_OVERALL_DIFFICULTY = 21.3f;

        /// <summary>
        /// Difficulty Adjust "Extreme Limits" Overall Difficulty bounds per ruleset (lowest hittable judgement stays &gt; 0 ms).
        /// </summary>
        public const float MIN_DA_OVERALL_DIFFICULTY = -20f;
        public const float MAX_DA_OSU_OVERALL_DIFFICULTY = 19.9f;
        public const float MAX_DA_TAIKO_OVERALL_DIFFICULTY = 18.1f;
        public const float MAX_DA_MANIA_OVERALL_DIFFICULTY = 50.3f;

        public static float MinBeatmapOverallDifficultyForRuleset(int rulesetOnlineId) => rulesetOnlineId switch
        {
            0 => MIN_OSU_OVERALL_DIFFICULTY,
            1 => MIN_TAIKO_OVERALL_DIFFICULTY,
            2 => MIN_CATCH_OVERALL_DIFFICULTY,
            3 => MIN_MANIA_OVERALL_DIFFICULTY,
            _ => MIN_OSU_OVERALL_DIFFICULTY,
        };

        public static float MaxBeatmapOverallDifficultyForRuleset(int rulesetOnlineId) => rulesetOnlineId switch
        {
            0 => MAX_OSU_OVERALL_DIFFICULTY,
            1 => MAX_TAIKO_OVERALL_DIFFICULTY,
            2 => MAX_CATCH_OVERALL_DIFFICULTY,
            3 => MAX_MANIA_OVERALL_DIFFICULTY,
            _ => MAX_OSU_OVERALL_DIFFICULTY,
        };

        public static float MinBeatmapCircleSizeForRuleset(int rulesetOnlineId) => rulesetOnlineId == 3 ? 1f : MIN_CIRCLE_SIZE;

        public static float MaxBeatmapCircleSizeForRuleset(int rulesetOnlineId) => rulesetOnlineId == 3 ? LegacyBeatmapDecoder.MAX_MANIA_KEY_COUNT : MAX_CIRCLE_SIZE;

        public static bool IsDrainRateExtended(float drainRate) => drainRate < VANILLA_MIN || drainRate > VANILLA_MAX;

        public static bool IsCircleSizeExtended(float circleSize, int rulesetOnlineId) => rulesetOnlineId != 3 && (circleSize < VANILLA_MIN || circleSize > VANILLA_MAX);

        public static bool IsOverallDifficultyExtended(float overallDifficulty) => overallDifficulty < VANILLA_MIN || overallDifficulty > VANILLA_MAX;

        public static bool IsApproachRateExtended(float approachRate) => approachRate < VANILLA_MIN || approachRate > VANILLA_MAX;

        public static bool HasExtendedDifficulty(IBeatmapDifficultyInfo difficulty, int rulesetOnlineId) =>
            IsDrainRateExtended(difficulty.DrainRate)
            || IsCircleSizeExtended(difficulty.CircleSize, rulesetOnlineId)
            || IsOverallDifficultyExtended(difficulty.OverallDifficulty)
            || IsApproachRateExtended(difficulty.ApproachRate);

        /// <summary>
        /// Scales a difficulty value for Hard Rock: normal values (&lt;= 10) stay identical to vanilla osu! (capped at 10),
        /// negative values are left unchanged rather than made easier, and already-extended values (&gt; 10) are preserved
        /// and clamped to <paramref name="maxExtended"/> instead of being lowered to 10 or multiplied past engine limits.
        /// </summary>
        public static float ApplyHardRock(float current, float ratio, float maxExtended)
        {
            if (current > VANILLA_MAX)
                return Math.Clamp(current, VANILLA_MAX, maxExtended);

            if (current < VANILLA_MIN)
                return current;

            return Math.Min(current * ratio, VANILLA_MAX);
        }

        /// <summary>
        /// The furthest vanilla osu!lazer goes (Difficulty Adjust's "Extended Limits"): CS / OD / HP 0-11, AR -10-11 (osu!) or 0-11 (catch), mania OD -15-15.
        /// </summary>
        public const float LAZER_EXTENDED_MAX = 11f;

        public const float LAZER_EXTENDED_MIN_OSU_APPROACH_RATE = -10f;
        public const float LAZER_EXTENDED_MANIA_OVERALL_DIFFICULTY = 15f;

        private const float lazer_limit_tolerance = 0.001f;

        private static readonly ConditionalWeakTable<IBeatmap, StrongBox<bool>> objects_past_lazer_limits = new ConditionalWeakTable<IBeatmap, StrongBox<bool>>();

        /// <summary>
        /// Whether difficulty values go past anything vanilla osu!lazer can play (<see cref="LAZER_EXTENDED_MAX"/>).
        /// </summary>
        public static bool IsPastLazerLimits(IBeatmapDifficultyInfo difficulty, int rulesetOnlineId)
        {
            if (IsDrainRatePastLazerLimits(difficulty.DrainRate))
                return true;

            switch (rulesetOnlineId)
            {
                case 1:
                    return outside(difficulty.OverallDifficulty, 0, LAZER_EXTENDED_MAX);

                // mania's circle size is the key count.
                case 3:
                    return outside(difficulty.OverallDifficulty, -LAZER_EXTENDED_MANIA_OVERALL_DIFFICULTY, LAZER_EXTENDED_MANIA_OVERALL_DIFFICULTY);

                default:
                    return outside(difficulty.OverallDifficulty, 0, LAZER_EXTENDED_MAX)
                           || outside(difficulty.CircleSize, 0, LAZER_EXTENDED_MAX)
                           || outside(difficulty.ApproachRate, rulesetOnlineId == 0 ? LAZER_EXTENDED_MIN_OSU_APPROACH_RATE : 0, LAZER_EXTENDED_MAX);
            }

        }

        public static bool IsDrainRatePastLazerLimits(float drainRate) => outside(drainRate, 0, LAZER_EXTENDED_MAX);

        private static bool outside(float value, float min, float max) => value < min - lazer_limit_tolerance || value > max + lazer_limit_tolerance;

        /// <summary>
        /// Whether a playable beatmap (mods applied) plays past vanilla osu!lazer's limits: its difficulty,
        /// or what a mod giving objects their own difficulty reported through <see cref="SetObjectsPastLazerLimits"/>.
        /// </summary>
        public static bool IsPastLazerLimits(IBeatmap playableBeatmap, int rulesetOnlineId) =>
            objects_past_lazer_limits.TryGetValue(playableBeatmap, out var reported)
                ? reported.Value
                : IsPastLazerLimits(playableBeatmap.Difficulty, rulesetOnlineId);

        /// <summary>
        /// For mods giving objects their own difficulty (such as 0012's gimmick sections): whether a real object of the playable beatmap
        /// plays past vanilla osu!lazer's limits, replacing the beatmap-wide check.
        /// </summary>
        public static void SetObjectsPastLazerLimits(IBeatmap playableBeatmap, bool pastLimits) =>
            objects_past_lazer_limits.AddOrUpdate(playableBeatmap, new StrongBox<bool>(pastLimits));

        public static LocalisableString FormatHitWindow(double windowMs) =>
            windowMs <= 0
                ? (LocalisableString)"Impossible"
                : LocalisableString.Interpolate($@"±{windowMs:0.##} ms");
    }
}
