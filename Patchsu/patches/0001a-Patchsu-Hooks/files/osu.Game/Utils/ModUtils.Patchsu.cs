//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System.Collections.Generic;
using System.Linq;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Utils
{
    public static partial class ModUtils
    {
        /// <summary>
        /// Checks whether two <see cref="Mod"/>s conflict in either direction (supports one-way <see cref="Mod.IncompatibleMods"/>).
        /// </summary>
        public static bool AreIncompatible(Mod first, Mod second)
        {
            if (ReferenceEquals(first, second))
                return false;

            return first.IncompatibleMods.Any(t => t.IsInstanceOfType(second))
                   || second.IncompatibleMods.Any(t => t.IsInstanceOfType(first));
        }

        /// <summary>
        /// Patchsu: returns user-facing incompatible mods for <paramref name="mod"/> (checking both directions
        /// and filtering out unplayable system placeholders such as ScoreV2 or PMR/ECH/SWG).
        /// </summary>
        internal static List<Mod> GetDisplayIncompatibleMods(Mod mod, IEnumerable<IMod> allMods) =>
            allMods.Where(m => m is Mod candidate
                               && candidate.GetType() != mod.GetType()
                               && candidate.HasImplementation
                               && (candidate.Type != ModType.System || (candidate.UserPlayable && candidate is not INoPerformanceMod))
                               && AreIncompatible(mod, candidate))
                   .Select(m => m.CreateInstance())
                   .ToList();
    }
}
