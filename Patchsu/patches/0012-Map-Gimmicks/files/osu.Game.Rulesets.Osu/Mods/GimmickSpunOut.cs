// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.
//Patched for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using osu.Framework.Graphics;
using osu.Framework.Utils;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Osu.Objects.Drawables;

namespace osu.Game.Rulesets.Osu.Mods
{
    /// <summary>
    /// Patchsu (0012): Spun Out on the spinners of its gimmick sections. Spinners are pooled, so each decides when it gets its spinner.
    /// </summary>
    public class GimmickSpunOut : OsuModSpunOut, IApplicableToDrawableHitObject, IGimmickSectionMod
    {
        public required Func<double, bool> ActiveAt { get; init; }

        void IApplicableToDrawableHitObject.ApplyToDrawableHitObject(DrawableHitObject hitObject)
        {
            if (hitObject is not DrawableSpinner spinner)
                return;

            spinner.HitObjectApplied += _ => spinner.HandleUserInput = !ActiveAt(spinner.HitObject.StartTime);
            spinner.OnUpdate += onSpinnerUpdate;
        }

        // OsuModSpunOut's, for spinners in the sections.
        private void onSpinnerUpdate(Drawable drawable)
        {
            var spinner = (DrawableSpinner)drawable;

            if (spinner.HandleUserInput)
                return;

            spinner.RotationTracker.Tracking = spinner.RotationTracker.IsSpinnableTime;

            if (Precision.AlmostEquals(spinner.Clock.Rate, 0))
                return;

            double rateIndependentElapsedTime = spinner.Clock.ElapsedFrameTime / spinner.Clock.Rate;
            float rotationSpeed = (float)(1.01 * spinner.HitObject.SpinsRequired / spinner.HitObject.Duration);
            spinner.RotationTracker.AddRotation(float.RadiansToDegrees((float)rateIndependentElapsedTime * rotationSpeed * MathF.PI * 2.0f));
        }
    }
}
