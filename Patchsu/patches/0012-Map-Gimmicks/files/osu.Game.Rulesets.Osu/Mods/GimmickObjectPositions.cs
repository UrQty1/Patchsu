// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Rulesets.Osu.UI;
using osu.Game.Rulesets.UI;
using osuTK;

namespace osu.Game.Rulesets.Osu.Mods
{
    /// <summary>
    /// Patchsu (0012): for forced mods moving every object each frame (Magnetised, Repel, Depth): the objects starting outside their sections
    /// get their place back after the mod moved them, and follow points (which those mods hide) show while the clock is outside them.
    /// </summary>
    internal static class GimmickObjectPositions
    {
        public static void Restore(Playfield playfield, Func<double, bool> activeAt, bool resetScale = false)
        {
            foreach (var entry in playfield.HitObjectContainer.AliveEntries)
            {
                if (entry.Value is not (DrawableHitCircle or DrawableSlider) || activeAt(entry.Value.HitObject.StartTime))
                    continue;

                var drawable = (DrawableOsuHitObject)entry.Value;
                drawable.Position = drawable.HitObject.StackedPosition;

                if (resetScale)
                    drawable.Scale = Vector2.One;
            }

            ((OsuPlayfield)playfield).FollowPoints.Alpha = activeAt(playfield.Clock.CurrentTime) ? 0 : 1;
        }
    }
}
