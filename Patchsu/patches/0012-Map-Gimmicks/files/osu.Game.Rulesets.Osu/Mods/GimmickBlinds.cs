// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.UI;

namespace osu.Game.Rulesets.Osu.Mods
{
    /// <summary>
    /// Patchsu (0012): Blinds during its gimmick sections, fading in and out with them.
    /// </summary>
    public class GimmickBlinds : OsuModBlinds, IApplicableToDrawableRuleset<OsuHitObject>, IUpdatableByPlayfield, IGimmickSectionMod
    {
        public required GimmickPeriods Periods { get; init; }

        private DrawableOsuBlinds blinds = null!;

        void IApplicableToDrawableRuleset<OsuHitObject>.ApplyToDrawableRuleset(DrawableRuleset<OsuHitObject> drawableRuleset)
        {
            ApplyToDrawableRuleset(drawableRuleset);
            blinds = drawableRuleset.Overlays.OfType<DrawableOsuBlinds>().Last();
            blinds.Alpha = 0;
        }

        public void Update(Playfield playfield) => blinds.Alpha = Periods.WeightAt(playfield.Clock.CurrentTime);
    }
}
