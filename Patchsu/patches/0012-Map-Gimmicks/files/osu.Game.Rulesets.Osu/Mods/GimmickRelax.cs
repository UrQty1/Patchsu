// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.UI;

namespace osu.Game.Rulesets.Osu.Mods
{
    /// <summary>
    /// Patchsu (0012): Relax during its gimmick sections, ending right at their ends. The player clicks everywhere else.
    /// </summary>
    public class GimmickRelax : OsuModRelax, IUpdatableByPlayfield, IGimmickSectionMod
    {
        public required Func<double, bool> ActiveAt { get; init; }

        void IUpdatableByPlayfield.Update(Playfield playfield)
        {
            bool active = ActiveAt(playfield.Clock.CurrentTime);
            SetGimmickActive(active);

            if (active)
                Update(playfield);
        }
    }
}
