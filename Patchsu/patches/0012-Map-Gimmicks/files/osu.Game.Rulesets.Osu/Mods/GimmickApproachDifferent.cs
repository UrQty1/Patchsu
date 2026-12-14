// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Graphics;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Osu.Objects.Drawables;

namespace osu.Game.Rulesets.Osu.Mods
{
    /// <summary>
    /// Patchsu (0012): Approach Different on the circles starting in its gimmick sections. The others get lazer's approach circle back after it.
    /// </summary>
    public class GimmickApproachDifferent : OsuModApproachDifferent, IApplicableToDrawableHitObject, IGimmickSectionMod
    {
        public required Func<double, bool> ActiveAt { get; init; }

        void IApplicableToDrawableHitObject.ApplyToDrawableHitObject(DrawableHitObject drawable)
        {
            ApplyToDrawableHitObject(drawable);

            drawable.ApplyCustomUpdateState += (drawableObject, _) =>
            {
                if (drawableObject is not DrawableHitCircle circle || BeatmapGimmicks.IsVisibilityActive(ActiveAt, circle))
                    return;

                // DrawableHitCircle's own.
                var hitCircle = circle.HitObject;
                circle.ApproachCircle.ClearTransforms(targetMember: nameof(Drawable.Scale));
                using (circle.BeginAbsoluteSequence(hitCircle.StartTime - hitCircle.TimePreempt))
                    circle.ApproachCircle.ScaleTo(4).ScaleTo(1f, hitCircle.TimePreempt);
            };
        }
    }
}
