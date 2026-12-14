// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Localisation;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Scoring;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.Osu.Mods
{
    /// <summary>
    /// Patchsu (0012): No Fail in its gimmick sections: their judgements can't fail the player, the map's own fail rules included.
    /// Not an <see cref="IApplicableFailOverride"/>, which the player only asks the selected mods and which would hold for the whole map.
    /// </summary>
    public class GimmickNoFail : Mod, IApplicableToHealthProcessor, IGimmickSectionMod
    {
        public override string Name => "No Fail";
        public override string Acronym => "NF";
        public override LocalisableString Description => "You can't fail in this section.";
        public override ModType Type => ModType.System;
        public override bool UserPlayable => false;

        public required Func<double, bool> ActiveAt { get; init; }

        public void ApplyToHealthProcessor(HealthProcessor healthProcessor)
        {
            if (healthProcessor is OsuGimmickHealthProcessor gimmickHealth)
                gimmickHealth.NoFailAt = ActiveAt;
        }
    }
}
