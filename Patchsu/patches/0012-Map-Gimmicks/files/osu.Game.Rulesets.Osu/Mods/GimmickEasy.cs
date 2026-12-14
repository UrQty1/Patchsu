// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Localisation;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Rulesets.Osu.Mods
{
    /// <summary>
    /// Patchsu (0012): Easy in its gimmick sections. <see cref="OsuModSectionDifficulty"/> gives their objects Easy's difficulty; no extra lives.
    /// </summary>
    public class GimmickEasy : Mod, IGimmickSectionMod
    {
        public override string Name => "Easy";
        public override string Acronym => "EZ";
        public override LocalisableString Description => "Larger circles, more forgiving HP drain, less accuracy required in this section.";
        public override ModType Type => ModType.System;
        public override bool UserPlayable => false;

        public required Func<double, bool> ActiveAt { get; init; }
    }
}
