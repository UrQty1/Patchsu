// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Game.Utils;

namespace osu.Game.Rulesets.Osu.Mods
{
    public abstract partial class InputBlockingMod
    {
        /// <summary>
        /// Patchsu (0012): the gameplay time ranges the mod applies in (gimmick sections), or null for the whole beatmap.
        /// </summary>
        public IReadOnlyList<Period>? ActivePeriods { get; set; }

        private PeriodTracker? activePeriods;

        private void initGimmickPeriods() => activePeriods = ActivePeriods == null ? null : new PeriodTracker(ActivePeriods);

        private bool isBlocking(double time) => !nonGameplayPeriods.IsInAny(time) && activePeriods?.IsInAny(time) != false;
    }
}
