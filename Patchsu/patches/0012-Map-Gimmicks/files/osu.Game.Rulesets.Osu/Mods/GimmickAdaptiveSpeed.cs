// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Utils;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.UI;

namespace osu.Game.Rulesets.Osu.Mods
{
    /// <summary>
    /// Patchsu (0012): Adaptive Speed while the clock is in its gimmick sections. Outside them the track goes back to its own speed,
    /// and Adaptive Speed keeps following the player for the next section. Like Muted, it doesn't change the difficulty.
    /// </summary>
    public class GimmickAdaptiveSpeed : ModAdaptiveSpeed, IApplicableToRate, IUpdatableByPlayfield, IGimmickSectionMod
    {
        public required Func<double, bool> ActiveAt { get; init; }

        void IUpdatableByPlayfield.Update(Playfield playfield)
        {
            if (ActiveAt(playfield.Clock.CurrentTime))
                Update(playfield);
            else
                SpeedChange.Value = Interpolation.DampContinuously(SpeedChange.Value, 1, 50, playfield.Clock.ElapsedFrameTime);
        }

        double IApplicableToRate.ApplyToRate(double time, double rate) => rate;
    }
}
