// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using static osu.Game.Input.Handlers.ReplayInputHandler;

namespace osu.Game.Rulesets.Osu.Mods
{
    /// <summary>
    /// Patchsu (0012): Relax presses a note's required key (<see cref="HitObjectGimmick.RequiredKey"/>) instead of alternating.
    /// <see cref="GimmickRelax"/> turns it on and off with its sections.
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

        /// <summary>
        /// Gives the player their clicks back outside a forced Relax section, releasing a held key.
        /// </summary>
        internal void SetGimmickActive(bool active)
        {
            // lazer replays have Relax's presses, osu!stable ones don't (Relax presses for them).
            if (hasReplay && !legacyReplay)
                return;

            if (!hasReplay)
                osuInputManager.AllowGameplayInputs = !active;

            if (active || !isDownState)
                return;

            isDownState = false;
            state = new ReplayState<OsuAction> { PressedActions = new List<OsuAction>() };
            pressHandler.HandleRelease(wasLeft);
        }
    }
}
