// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.Osu.Judgements
{
    internal class DecoyHitCircleJudgement : OsuJudgement
    {
        public override HitResult MaxResult => HitResult.IgnoreHit;
        public override bool IsValidResult(HitResult result) => result == HitResult.Miss || base.IsValidResult(result);
    }
}
