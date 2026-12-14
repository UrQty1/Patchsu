// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Game.Utils;

namespace osu.Game.Rulesets.Osu.Mods
{
    /// <summary>
    /// Patchsu (0012): the periods a forced mod with a screen-wide effect (Blinds, Barrel Roll, Muted) is on, faded so it ends with its sections.
    /// </summary>
    public class GimmickPeriods
    {
        public const double FADE_DURATION = 200;

        private readonly PeriodTracker tracker;

        public GimmickPeriods(IEnumerable<Period> periods)
        {
            tracker = new PeriodTracker(periods);
        }

        /// <summary>
        /// How much the effect shows at a time: 0 outside the periods, going to 1 over their first <see cref="FADE_DURATION"/> and back over their last.
        /// </summary>
        public float WeightAt(double time)
        {
            if (!tracker.IsInAny(time, out var period))
                return 0;

            return (float)Math.Clamp(Math.Min(time - period.Value.Start, period.Value.End - time) / FADE_DURATION, 0, 1);
        }

        /// <summary>
        /// The time from the start of the period containing <paramref name="time"/> (from 0 for one starting with the map).
        /// </summary>
        public double TimeIntoPeriod(double time)
        {
            if (!tracker.IsInAny(time, out var period))
                return 0;

            return period.Value.Start == double.MinValue ? time : time - period.Value.Start;
        }
    }
}
