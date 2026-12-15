//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Rulesets.Osu.Patchsu
{
    /// <summary>
    /// Patchsu: reflection-discovered provider that registers extra osu! ruleset mods without editing <see cref="OsuRuleset.GetModsFor"/>.
    /// Implementations must be <c>public</c>, live in <c>osu.Game.Rulesets.Osu</c>, and have a public parameterless constructor.
    /// </summary>
    public interface IPatchsuOsuModProvider
    {
        /// <summary>
        /// Ordering key (typically the patch number). Lower values are appended earlier.
        /// </summary>
        int Order => 0;

        /// <summary>
        /// Fresh mod instances to append to <see cref="OsuRuleset.GetModsFor"/> for <paramref name="type"/>.
        /// </summary>
        IEnumerable<Mod> GetModsFor(ModType type) => Array.Empty<Mod>();

        /// <summary>
        /// Optional fresh mod instances inserted directly after a specific existing mod type in <see cref="OsuRuleset.GetModsFor"/>.
        /// </summary>
        IEnumerable<(Type AfterModType, Mod Mod)> GetModsInsertedAfter(ModType type) => Array.Empty<(Type, Mod)>();
    }

    internal static class PatchsuOsuModProviders
    {
        private static readonly IPatchsuOsuModProvider[] providers = discoverProviders();

        private static IPatchsuOsuModProvider[] discoverProviders()
        {
            return typeof(PatchsuOsuModProviders).Assembly
                                                 .GetExportedTypes()
                                                 .Where(t => !t.IsAbstract
                                                             && !t.IsInterface
                                                             && typeof(IPatchsuOsuModProvider).IsAssignableFrom(t)
                                                             && t.GetConstructor(Type.EmptyTypes) != null)
                                                 .Select(t => (IPatchsuOsuModProvider)Activator.CreateInstance(t)!)
                                                 .OrderBy(p => p.Order)
                                                 .ToArray();
        }

        public static IEnumerable<Mod> Combine(ModType type, IEnumerable<Mod> baseMods)
        {
            if (providers.Length == 0)
                return baseMods;

            return Combine(type, baseMods, providers);
        }

        internal static IEnumerable<Mod> Combine(ModType type, IEnumerable<Mod> baseMods, IReadOnlyList<IPatchsuOsuModProvider> activeProviders)
        {
            if (activeProviders.Count == 0)
                return baseMods;

            List<(Type AfterModType, Mod Mod)>? insertions = null;
            List<Mod>? appended = null;

            for (int i = 0; i < activeProviders.Count; i++)
            {
                var provider = activeProviders[i];

                foreach (var entry in provider.GetModsInsertedAfter(type))
                {
                    insertions ??= new List<(Type, Mod)>();
                    insertions.Add(entry);
                }

                foreach (var mod in provider.GetModsFor(type))
                {
                    appended ??= new List<Mod>();
                    appended.Add(mod);
                }
            }

            if (insertions == null && appended == null)
                return baseMods;

            var result = new List<Mod>();

            if (insertions == null)
            {
                result.AddRange(baseMods);
            }
            else
            {
                bool[] placed = new bool[insertions.Count];

                foreach (var mod in baseMods)
                {
                    result.Add(mod);

                    for (int i = 0; i < insertions.Count; i++)
                    {
                        if (!placed[i] && matchesAnchor(mod, insertions[i].AfterModType))
                        {
                            placed[i] = true;
                            result.Add(insertions[i].Mod);
                        }
                    }
                }

                // Append any insertions whose anchor mod was not present so mods are never silently dropped.
                for (int i = 0; i < insertions.Count; i++)
                {
                    if (!placed[i])
                        result.Add(insertions[i].Mod);
                }
            }

            if (appended != null)
                result.AddRange(appended);

            return result;
        }

        private static bool matchesAnchor(Mod mod, Type afterModType)
        {
            if (mod.GetType() == afterModType)
                return true;

            if (mod is MultiMod multi)
            {
                var inner = multi.Mods;
                for (int i = 0; i < inner.Length; i++)
                {
                    if (inner[i].GetType() == afterModType)
                        return true;
                }
            }

            return false;
        }
    }
}
