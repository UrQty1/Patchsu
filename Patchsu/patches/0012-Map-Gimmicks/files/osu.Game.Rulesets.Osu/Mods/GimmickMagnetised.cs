// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.UI;

namespace osu.Game.Rulesets.Osu.Mods
{
    /// <summary>
    /// Patchsu (0012): Magnetised on the objects starting in its gimmick sections.
    /// </summary>
    public class GimmickMagnetised : OsuModMagnetised, IUpdatableByPlayfield, IApplicableToDrawableRuleset<OsuHitObject>, IGimmickSectionMod
    {
        public required Func<double, bool> ActiveAt { get; init; }

        // follow points are shown and hidden by Update.
        void IApplicableToDrawableRuleset<OsuHitObject>.ApplyToDrawableRuleset(DrawableRuleset<OsuHitObject> drawableRuleset)
        {
        }

        void IUpdatableByPlayfield.Update(Playfield playfield)
        {
            Update(playfield);
            GimmickObjectPositions.Restore(playfield, ActiveAt);
        }
    }
}
