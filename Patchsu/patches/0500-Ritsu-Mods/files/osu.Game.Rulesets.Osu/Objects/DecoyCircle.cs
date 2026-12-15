//Created for Patchsu. Not affiliated with ppy Pty Ltd
// Copyright (c) 2026 Ritsu contributors. Licensed under the MIT Licence.

using System.ComponentModel;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Osu.Judgements;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.Osu.Objects
{
    public class DecoyCircle : HitCircle
    {
        public DecoyCircleStyle Style { get; init; }

        /// <summary>
        /// The combo number shown on the decoy, or null to mark it with a cross.
        /// When set, <see cref="OsuHitObject.IndexInCurrentCombo"/> is set to match so skins draw it like any other number.
        /// </summary>
        public int? DisplayNumber { get; init; }

        public override bool IsDecoy => true;

        public override Judgement CreateJudgement() => new DecoyJudgement();

        private class DecoyJudgement : OsuJudgement
        {
            public override HitResult MaxResult => HitResult.IgnoreHit;
            public override bool IsValidResult(HitResult result) => result == HitResult.Miss || base.IsValidResult(result);
        }
    }

    public enum DecoyCircleStyle
    {
        [Description("Real Fake")]
        RealFake = 0,

        Grayscale = 1,
    }

    public enum DecoyCircleMarking
    {
        [Description("Cross (X)")]
        Cross = 0,

        [Description("Combo number")]
        ComboNumber = 1,
    }
}
