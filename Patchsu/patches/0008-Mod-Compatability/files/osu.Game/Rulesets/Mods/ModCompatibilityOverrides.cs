//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using osu.Framework.Bindables;
using osu.Game.Patchsu;

namespace osu.Game.Rulesets.Mods
{
    /// <summary>
    /// Patchsu: mod pairs that are normally incompatible, which the user can allow together
    /// (Settings → Patchsu → Patch 8).
    /// </summary>
    public static class ModCompatibilityOverrides
    {
        /// <summary>
        /// This patch's section of PatchsuSettings.json: one value per combination, named like its old game.ini setting.
        /// </summary>
        public const string SETTINGS_SECTION = @"ModCompatibility";

        public static readonly ModCompatibilityOverride HardRockMirror = new ModCompatibilityOverride(
            "Hard Rock + Mirror",
            "Hard Rock's vertical flip stacks with Mirror's. Mirror on \"Vertical\" cancels it out.",
            @"ModCompatibilityHardRockMirror",
            typeof(ModHardRock), typeof(ModMirror),
            new[] { "hr", "mr", "flip" });

        public static IReadOnlyList<ModCompatibilityOverride> All { get; } = new[]
        {
            HardRockMirror,
        };

        [ThreadStatic]
        private static int allowAllDepth;

        internal static bool AllowingAll => allowAllDepth > 0;

        /// <summary>
        /// Treats every combination listed here as allowed on the current thread until disposed,
        /// whatever the settings say (e.g. so saved scores using them can still be imported).
        /// </summary>
        public static IDisposable AllowAll()
        {
            allowAllDepth++;
            return new AllowAllScope();
        }

        private sealed class AllowAllScope : IDisposable
        {
            private bool disposed;

            public void Dispose()
            {
                if (disposed)
                    return;

                disposed = true;
                allowAllDepth--;
            }
        }
    }

    public sealed class ModCompatibilityOverride
    {
        public readonly string Name;
        public readonly string Description;
        /// <summary>
        /// The combination's name in <see cref="ModCompatibilityOverrides.SETTINGS_SECTION"/> (and in game.ini, where it used to be kept).
        /// </summary>
        public readonly string Setting;

        /// <summary>
        /// The two mod types this combination is about. When it gets turned off, a selected <see cref="Second"/> is deselected.
        /// </summary>
        public readonly Type First, Second;

        public readonly string[] Keywords;

        /// <summary>
        /// Set from <see cref="GetSetting"/> by the game.
        /// </summary>
        public bool Enabled { get; set; }

        /// <summary>
        /// Whether the two mods may currently be used together.
        /// </summary>
        public bool Allowed => Enabled || ModCompatibilityOverrides.AllowingAll;

        public ModCompatibilityOverride(string name, string description, string setting, Type first, Type second, string[] keywords)
        {
            Name = name;
            Description = description;
            Setting = setting;
            First = first;
            Second = second;
            Keywords = keywords;
        }

        /// <summary>
        /// Whether the user allowed this combination (Settings → Patchsu → Patch 8).
        /// </summary>
        public Bindable<bool> GetSetting() => PatchsuSettings.Current.GetBindable(ModCompatibilityOverrides.SETTINGS_SECTION, Setting, false, Setting);
    }
}
