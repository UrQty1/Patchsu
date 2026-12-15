//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Patchsu;

namespace osu.Game.Rulesets.Osu.Mods
{
    public sealed class RandomV2OsuModProvider : IPatchsuOsuModProvider
    {
        public int Order => 501;

        public IEnumerable<(Type AfterModType, Mod Mod)> GetModsInsertedAfter(ModType type) => type == ModType.Conversion
            ? new (Type, Mod)[] { (typeof(OsuModRandom), new OsuModRandomV2()) }
            : Array.Empty<(Type, Mod)>();
    }
}
