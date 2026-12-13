// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Rulesets.Osu.UI;
using osu.Game.Rulesets.Scoring;
using osu.Game.Utils;

namespace osu.Game.Rulesets.Osu.Mods
{
    public abstract partial class InputBlockingMod
    {
        /// <summary>
        /// Patchsu (0012): the gameplay time ranges the mod applies in (gimmick sections), or null for the whole beatmap.
        /// </summary>
        public IReadOnlyList<Period>? ActivePeriods { get; set; }

        private PeriodTracker? activePeriods;
        private bool hasRequiredKeyObjects;

        private void initGimmickPeriods()
        {
            activePeriods = ActivePeriods == null ? null : new PeriodTracker(ActivePeriods);
            hasRequiredKeyObjects = false;

            foreach (var obj in ruleset.Objects)
            {
                if (obj.Gimmick is { IsDecoy: false, RequiredKey: not HitObjectRequiredKey.None })
                {
                    hasRequiredKeyObjects = true;
                    break;
                }
            }
        }

        private bool isBlocking(double time) => !nonGameplayPeriods.IsInAny(time) && activePeriods?.IsInAny(time) != false;

        /// <summary>
        /// Lets a note's mapped <see cref="HitObjectGimmick.RequiredKey"/> pass through Alternate/SingleTap so the note stays hittable.
        /// </summary>
        private bool isAllowedByRequiredKey(OsuAction action)
        {
            if (!hasRequiredKeyObjects)
                return false;

            HitObjectRequiredKey pressedKey = action == OsuAction.LeftButton ? HitObjectRequiredKey.Left : HitObjectRequiredKey.Right;
            double currentTime = gameplayClock.CurrentTime;

            foreach (var dho in ruleset.Playfield.HitObjectContainer.AliveObjects)
            {
                DrawableHitCircle? circle = dho as DrawableHitCircle ?? (dho as DrawableSlider)?.HeadCircle;
                if (circle == null || circle.AllJudged || !circle.HitArea.IsHovered)
                    continue;

                if (circle.GetRequiredKey() != pressedKey)
                    continue;

                if (circle.HitObject.HitWindows == null)
                    continue;

                var result = circle.HitObject.HitWindows.ResultFor(currentTime - circle.HitObject.StartTime);
                if (result == HitResult.None)
                    continue;

                if (circle.CheckHittable != null && circle.CheckHittable.Invoke(circle, currentTime, result) != ClickAction.Hit)
                    continue;

                return true;
            }

            return false;
        }
    }
}
