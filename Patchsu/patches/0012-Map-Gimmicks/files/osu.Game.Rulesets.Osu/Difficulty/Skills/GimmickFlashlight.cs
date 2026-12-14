// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Game.Rulesets.Difficulty.Preprocessing;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Rulesets.Osu.Difficulty.Skills
{
    /// <summary>
    /// Patchsu (0012): <see cref="Flashlight"/> that only counts objects inside the map's flashlight gimmick sections.
    /// </summary>
    public class GimmickFlashlight : Flashlight
    {
        private readonly Func<double, bool> activeAt;

        /// <param name="mods">Mods including a flashlight mod.</param>
        /// <param name="activeObjects">How many objects are inside flashlight sections.</param>
        /// <param name="activeAt">Whether flashlight is active at an object's start time.</param>
        public GimmickFlashlight(Mod[] mods, int activeObjects, Func<double, bool> activeAt)
            : base(mods, activeObjects)
        {
            this.activeAt = activeAt;
        }

        protected override double CalculateInitialStrain(double time, DifficultyHitObject current)
            => activeAt(current.BaseObject.StartTime) ? base.CalculateInitialStrain(time, current) : 0;

        protected override double StrainValueAt(DifficultyHitObject current)
        {
            double strain = base.StrainValueAt(current);
            return activeAt(current.BaseObject.StartTime) ? strain : 0;
        }
    }
}
