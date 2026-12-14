// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Utils;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.UI.Cursor;
using osu.Game.Rulesets.UI;

namespace osu.Game.Rulesets.Osu.Mods
{
    /// <summary>
    /// Patchsu (0012): Bloom while the clock is in its gimmick sections. Outside them the cursor shrinks back as it does in breaks.
    /// </summary>
    public class GimmickBloom : OsuModBloom, IUpdatableByPlayfield, IGimmickSectionMod
    {
        public required Func<double, bool> ActiveAt { get; init; }

        void IUpdatableByPlayfield.Update(Playfield playfield)
        {
            if (ActiveAt(playfield.Clock.CurrentTime))
            {
                Update(playfield);
                return;
            }

            var cursor = (OsuCursor)playfield.Cursor!.ActiveCursor;
            if (cursor.ModScaleAdjust.Value == 1)
                return;

            float scale = (float)Interpolation.Lerp(cursor.ModScaleAdjust.Value, 1, Math.Clamp(cursor.Time.Elapsed / TRANSITION_DURATION, 0, 1));
            cursor.ModScaleAdjust.Value = Math.Abs(scale - 1) < 0.001f ? 1 : scale;
        }
    }
}
