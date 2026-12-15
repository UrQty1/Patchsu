//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Patchsu;

namespace osu.Game.Rulesets.Osu.Mods
{
    public sealed class PracticeOsuModProvider : IPatchsuOsuModProvider
    {
        public int Order => 11;

        public IEnumerable<Mod> GetModsFor(ModType type) => type == ModType.System
            ? new Mod[] { new OsuModPractice() }
            : Array.Empty<Mod>();
    }
}
