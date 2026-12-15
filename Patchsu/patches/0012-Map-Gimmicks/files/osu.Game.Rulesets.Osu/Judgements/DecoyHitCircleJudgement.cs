//Created for Patchsu. Not affiliated with ppy Pty Ltd

using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.Osu.Judgements
{
    internal class DecoyHitCircleJudgement : OsuJudgement
    {
        public override HitResult MaxResult => HitResult.IgnoreHit;
        public override bool IsValidResult(HitResult result) => result == HitResult.Miss || base.IsValidResult(result);
    }
}
