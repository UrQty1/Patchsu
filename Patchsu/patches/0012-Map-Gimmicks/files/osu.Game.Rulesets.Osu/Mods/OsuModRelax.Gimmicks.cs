// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Osu.Objects.Drawables;

namespace osu.Game.Rulesets.Osu.Mods
{
    /// <summary>
    /// Patchsu (0012): Relax presses a note's required key (<see cref="HitObjectGimmick.RequiredKey"/>) instead of alternating.
    /// </summary>
    public partial class OsuModRelax
    {
        private OsuAction? requiredHitAction;

        /// <summary>
        /// Remembers the required key of the first hittable circle of this frame.
        /// </summary>
        /// <returns><paramref name="canBeHit"/>.</returns>
        private bool trackRequiredKey(DrawableHitCircle circle, bool canBeHit)
        {
            if (canBeHit && requiredHitAction == null)
            {
                requiredHitAction = circle.GetRequiredKey() switch
                {
                    HitObjectRequiredKey.Left => OsuAction.LeftButton,
                    HitObjectRequiredKey.Right => OsuAction.RightButton,
                    _ => null,
                };
            }

            return canBeHit;
        }

        /// <summary>
        /// The button side for the next press: the tracked required key, if any, otherwise <paramref name="wasLeft"/>.
        /// </summary>
        private bool applyRequiredKey(bool wasLeft)
        {
            if (requiredHitAction is not OsuAction action)
                return wasLeft;

            requiredHitAction = null;
            return action == OsuAction.LeftButton;
        }
    }
}
