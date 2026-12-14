// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Utils;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.UI;
using osu.Game.Rulesets.UI;

namespace osu.Game.Rulesets.Osu.Mods
{
    /// <summary>
    /// Patchsu (0012): No Scope while the clock is in its gimmick sections. Outside them the cursor comes back as it does in breaks.
    /// </summary>
    public class GimmickNoScope : OsuModNoScope, IUpdatableByPlayfield, IGimmickSectionMod
    {
        public required Func<double, bool> ActiveAt { get; init; }

        void IUpdatableByPlayfield.Update(Playfield playfield)
        {
            if (ActiveAt(playfield.Clock.CurrentTime))
            {
                Update(playfield);
                return;
            }

            var osuPlayfield = (OsuPlayfield)playfield;
            if (osuPlayfield.Cursor!.Alpha == 1)
                return;

            float alpha = (float)Interpolation.Lerp(osuPlayfield.Cursor.Alpha, 1, Math.Clamp(osuPlayfield.Time.Elapsed / TRANSITION_DURATION, 0, 1));
            if (alpha > 0.999f)
                alpha = 1;

            osuPlayfield.Cursor.Alpha = alpha;
            osuPlayfield.Smoke.Alpha = alpha;
        }
    }
}
