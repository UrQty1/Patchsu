// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.
//Patched for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Input.StateChanges;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Replays;
using osu.Game.Rulesets.Osu.UI;
using osu.Game.Rulesets.UI;

namespace osu.Game.Rulesets.Osu.Mods
{
    /// <summary>
    /// Patchsu (0012): Autopilot during its gimmick sections, ending right at their ends. The player moves the cursor everywhere else.
    /// Autopilot's own, but catching up to the clock: its cursor may not have moved for a long time.
    /// </summary>
    public class GimmickAutopilot : OsuModAutopilot, IUpdatableByPlayfield, IApplicableToDrawableRuleset<OsuHitObject>, IGimmickSectionMod
    {
        public required Func<double, bool> ActiveAt { get; init; }

        private OsuInputManager inputManager = null!;
        private List<OsuReplayFrame> replayFrames = null!;
        private int currentFrame = -1;
        private bool active;

        void IApplicableToDrawableRuleset<OsuHitObject>.ApplyToDrawableRuleset(DrawableRuleset<OsuHitObject> drawableRuleset)
        {
            inputManager = ((DrawableOsuRuleset)drawableRuleset).KeyBindingInputManager;
            replayFrames = new OsuAutoGenerator(drawableRuleset.Beatmap, drawableRuleset.Mods).Generate().Frames.Cast<OsuReplayFrame>().ToList();
        }

        void IUpdatableByPlayfield.Update(Playfield playfield)
        {
            double time = playfield.Clock.CurrentTime;
            bool wasActive = active;
            active = ActiveAt(time);

            if (active != wasActive)
                inputManager.AllowUserCursorMovement = !active;

            if (!active || replayFrames.Count == 0)
                return;

            int frame = currentFrame;
            while (frame < replayFrames.Count - 1 && (frame < 0 || Math.Abs(replayFrames[frame + 1].Time - time) <= Math.Abs(replayFrames[frame].Time - time)))
                frame++;

            if (frame == currentFrame && wasActive)
                return;

            currentFrame = frame;
            new MousePositionAbsoluteInput { Position = playfield.ToScreenSpace(replayFrames[currentFrame].Position) }.Apply(inputManager.CurrentState, inputManager);
        }
    }
}
