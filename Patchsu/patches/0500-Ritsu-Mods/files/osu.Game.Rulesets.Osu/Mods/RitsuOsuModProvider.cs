//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Patchsu;

namespace osu.Game.Rulesets.Osu.Mods
{
    public sealed class RitsuOsuModProvider : IPatchsuOsuModProvider
    {
        public int Order => 500;

        public IEnumerable<Mod> GetModsFor(ModType type)
        {
            switch (type)
            {
                case ModType.DifficultyReduction:
                    return new Mod[]
                    {
                        new OsuModHalfStream(),
                    };

                case ModType.DifficultyIncrease:
                    return new Mod[]
                    {
                        new OsuModMissChallenge(),
                        new OsuModNoSliding(),
                        new OsuModOneEye(),
                        new OsuModDecoyCircles(),
                        new OsuModReversedSliders(),
                    };

                case ModType.Conversion:
                    return new Mod[]
                    {
                        new OsuModCircleGeneration(),
                        new MultiMod(new OsuModSpacingAdjust(), new OsuModSpacingOvertime()),
                    };

                case ModType.Fun:
                    return new Mod[]
                    {
                        new OsuModMetronome(),
                        new OsuModHitSounder(),
                        new ModPitchAdjust(),
                    };

                case ModType.System:
                    return new Mod[]
                    {
                        new OsuModPhraseMirror(),
                        new OsuModEcho(),
                        new OsuModSwing(),
                    };

                default:
                    return Array.Empty<Mod>();
            }
        }
    }
}
