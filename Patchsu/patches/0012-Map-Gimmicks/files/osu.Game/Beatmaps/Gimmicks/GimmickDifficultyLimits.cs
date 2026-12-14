// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Beatmaps.Gimmicks
{
    /// <summary>
    /// Patchsu (0012): the difficulty ranges gimmick sections and per-object gimmicks may use.
    /// Lazer's ranges (Difficulty Adjust's extended ones included), or patch 13's extended limits when it is built in.
    /// </summary>
    public static class GimmickDifficultyLimits
    {
#if PATCHSU_EXTENDED_DIFFICULTY
        public const float MIN_CIRCLE_SIZE = PatchsuDifficultyLimits.MIN_CIRCLE_SIZE;
        public const float MAX_CIRCLE_SIZE = PatchsuDifficultyLimits.MAX_CIRCLE_SIZE;
        public const float MIN_APPROACH_RATE = PatchsuDifficultyLimits.MIN_APPROACH_RATE;
        public const float MAX_APPROACH_RATE = PatchsuDifficultyLimits.MAX_APPROACH_RATE;
        public const float MIN_OVERALL_DIFFICULTY = PatchsuDifficultyLimits.MIN_OSU_OVERALL_DIFFICULTY;
        public const float MAX_OVERALL_DIFFICULTY = PatchsuDifficultyLimits.MAX_OSU_OVERALL_DIFFICULTY;
        public const float MIN_DRAIN_RATE = PatchsuDifficultyLimits.MIN_DRAIN_RATE;
        public const float MAX_DRAIN_RATE = PatchsuDifficultyLimits.MAX_DRAIN_RATE;
#else
        public const float MIN_CIRCLE_SIZE = 0;
        public const float MAX_CIRCLE_SIZE = 11;
        public const float MIN_APPROACH_RATE = -10;
        public const float MAX_APPROACH_RATE = 11;
        public const float MIN_OVERALL_DIFFICULTY = 0;
        public const float MAX_OVERALL_DIFFICULTY = 11;
        public const float MIN_DRAIN_RATE = 0;
        public const float MAX_DRAIN_RATE = 10;
#endif
    }
}
