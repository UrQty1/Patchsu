//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using osu.Framework.Allocation;

namespace osu.Game.Patchsu
{
    /// <summary>
    /// Patchsu: lightweight startup hook discovered once from the <c>osu.Game</c> assembly so patches can run
    /// initialisation at the end of <see cref="OsuGameBase"/> load without editing <c>OsuGameBase.cs</c>.
    /// Implementations must be <c>public</c> and have a public parameterless constructor.
    /// </summary>
    public interface IPatchsuGameModule : IDisposable
    {
        /// <summary>
        /// Ordering key (typically the patch number). Lower values run first.
        /// </summary>
        int Order => 0;

        /// <summary>
        /// Called at the end of <see cref="OsuGameBase"/>'s background dependency loader.
        /// </summary>
        void OnGameLoaded(OsuGameBase game, DependencyContainer dependencies);

        void IDisposable.Dispose() { }
    }

    /// <summary>
    /// Patchsu: single cached exported-type scan of <c>osu.Game</c>, shared by startup modules and Settings → Patchsu subsections.
    /// </summary>
    internal static class PatchsuAssemblyDiscovery
    {
        public static readonly Type[] GameModuleTypes;
        public static readonly Type[] SettingsSubsectionTypes;

        static PatchsuAssemblyDiscovery()
        {
            var modules = new List<Type>();
            var subsections = new List<Type>();

            foreach (var type in typeof(PatchsuAssemblyDiscovery).Assembly.GetExportedTypes())
            {
                if (type.IsAbstract || type.IsInterface || type.GetConstructor(Type.EmptyTypes) == null)
                    continue;

                if (typeof(IPatchsuGameModule).IsAssignableFrom(type))
                    modules.Add(type);

                if (type.IsSubclassOf(typeof(PatchSettingsSubsection)))
                    subsections.Add(type);
            }

            GameModuleTypes = modules.ToArray();
            SettingsSubsectionTypes = subsections.ToArray();
        }
    }

    internal static class PatchsuGameModules
    {
        public static List<IPatchsuGameModule>? CreateAndLoadAll(OsuGameBase game, DependencyContainer dependencies)
        {
            var moduleTypes = PatchsuAssemblyDiscovery.GameModuleTypes;
            if (moduleTypes.Length == 0)
                return null;

            var modules = new List<IPatchsuGameModule>(moduleTypes.Length);

            for (int i = 0; i < moduleTypes.Length; i++)
                modules.Add((IPatchsuGameModule)Activator.CreateInstance(moduleTypes[i])!);

            if (modules.Count > 1)
                modules.Sort((a, b) => a.Order.CompareTo(b.Order));

            for (int i = 0; i < modules.Count; i++)
                modules[i].OnGameLoaded(game, dependencies);

            return modules;
        }
    }
}
