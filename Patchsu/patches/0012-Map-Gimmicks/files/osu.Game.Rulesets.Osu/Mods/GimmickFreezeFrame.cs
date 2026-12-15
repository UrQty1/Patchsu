// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.
//Patched for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Linq;
using osu.Framework.Graphics;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Objects.Drawables;

namespace osu.Game.Rulesets.Osu.Mods
{
    /// <summary>
    /// Patchsu (0012): Freeze Frame on the objects starting in its gimmick sections: they show up with their combo's first object,
    /// which may be before the section. Freeze Frame's own, limited to those objects.
    /// </summary>
    public class GimmickFreezeFrame : OsuModFreezeFrame, IApplicableToBeatmap, IApplicableToDrawableHitObject, IGimmickSectionMod
    {
        public required Func<double, bool> ActiveAt { get; init; }

        private double originalPreempt;

        void IApplicableToBeatmap.ApplyToBeatmap(IBeatmap beatmap)
        {
            var firstHitObject = beatmap.HitObjects.OfType<OsuHitObject>().FirstOrDefault();
            if (firstHitObject == null)
                return;

            double lastNewComboTime = 0;
            originalPreempt = firstHitObject.TimePreempt;

            foreach (var obj in beatmap.HitObjects.OfType<OsuHitObject>())
            {
                if (obj.NewCombo)
                    lastNewComboTime = obj.StartTime;

                if (ActiveAt(obj.StartTime))
                    applyFadeInAdjustment(obj);
            }

            void applyFadeInAdjustment(OsuHitObject osuObject)
            {
                if (osuObject is not Spinner)
                    osuObject.TimePreempt += osuObject.StartTime - lastNewComboTime;

                int repeatCount = 0;

                foreach (var nested in osuObject.NestedHitObjects.OfType<OsuHitObject>())
                {
                    switch (nested)
                    {
                        case SliderTick:
                            break;

                        case SliderRepeat:
                            if (repeatCount > 2)
                                break;

                            applyFadeInAdjustment(nested);
                            repeatCount++;
                            break;

                        default:
                            applyFadeInAdjustment(nested);
                            break;
                    }
                }
            }
        }

        void IApplicableToDrawableHitObject.ApplyToDrawableHitObject(DrawableHitObject drawableObject)
        {
            drawableObject.ApplyCustomUpdateState += (drawableHitObject, _) =>
            {
                if (drawableHitObject is not DrawableHitCircle drawableHitCircle || !BeatmapGimmicks.IsVisibilityActive(ActiveAt, drawableHitCircle))
                    return;

                var hitCircle = drawableHitCircle.HitObject;
                var approachCircle = drawableHitCircle.ApproachCircle;

                approachCircle.ClearTransforms(targetMember: nameof(approachCircle.Scale));
                approachCircle.ScaleTo(4 * (float)(hitCircle.TimePreempt / originalPreempt));

                using (drawableHitCircle.ApproachCircle.BeginAbsoluteSequence(hitCircle.StartTime - hitCircle.TimePreempt))
                    approachCircle.ScaleTo(1, hitCircle.TimePreempt).Then().Expire();
            };
        }
    }
}
