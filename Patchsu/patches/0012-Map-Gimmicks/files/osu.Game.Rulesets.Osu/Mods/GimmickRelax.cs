//Created for Patchsu. Not affiliated with ppy Pty Ltd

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
            double time = playfield.Clock.CurrentTime;
            bool active = ActiveAt(time);
            SetGimmickActive(active, time);

            if (active)
                Update(playfield);
        }
    }
}
