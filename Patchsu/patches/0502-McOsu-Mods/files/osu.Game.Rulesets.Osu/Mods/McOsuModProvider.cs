//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Patchsu;

namespace osu.Game.Rulesets.Osu.Mods
{
    public sealed class McOsuModProvider : IPatchsuOsuModProvider
    {
        public int Order => 502;

        public IEnumerable<Mod> GetModsFor(ModType type)
        {
            switch (type)
            {
                case ModType.DifficultyIncrease:
                    return new Mod[]
                    {
                        new OsuModClickControl(),
                    };

                case ModType.Fun:
                    return new Mod[]
                    {
                        new OsuModMafham(),
                    };

                default:
                    return Array.Empty<Mod>();
            }
        }
    }
}
