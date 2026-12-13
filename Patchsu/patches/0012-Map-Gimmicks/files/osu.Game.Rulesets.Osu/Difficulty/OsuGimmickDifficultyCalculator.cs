// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.Difficulty.Preprocessing;
using osu.Game.Rulesets.Difficulty.Skills;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Difficulty.Skills;
using osu.Game.Rulesets.Osu.Mods;

namespace osu.Game.Rulesets.Osu.Difficulty
{
    /// <summary>
    /// Patchsu (0012): <see cref="OsuDifficultyCalculator"/> subclass that applies map gimmick mods,
    /// per-section speed rates, and per-object Hidden reading adjustments.
    /// </summary>
    public class OsuGimmickDifficultyCalculator : OsuDifficultyCalculator
    {
        public OsuGimmickDifficultyCalculator(IRulesetInfo ruleset, IWorkingBeatmap beatmap)
            : base(ruleset, beatmap)
        {
        }

        protected override Mod[] ApplyGimmickMods(IBeatmap beatmap, Mod[] mods)
            => OsuGimmickMods.Apply(beatmap, mods);

        protected override IEnumerable<DifficultyHitObject> CreateDifficultyHitObjects(IBeatmap beatmap, Mod[] mods)
        {
            if (OsuGimmickMods.RateAt(beatmap, mods) is { } rateAt)
                return OsuGimmickMods.CreateDifficultyHitObjects(beatmap, rateAt);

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

            return skills;
        }
    }
}
