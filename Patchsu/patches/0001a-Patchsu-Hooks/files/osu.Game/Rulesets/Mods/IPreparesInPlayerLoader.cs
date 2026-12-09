//Patched for Patchsu
// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Graphics;
using osu.Framework.Localisation;
using osu.Game.Screens.Play;

namespace osu.Game.Rulesets.Mods
{
    /// <summary>
    /// Interface for a <see cref="Mod"/> that can run heavy visual or GPU preparation on
    /// <see cref="PlayerLoader"/> before <see cref="Player"/> is pushed.
    /// </summary>
    public interface IPreparesInPlayerLoader : IApplicableMod
    {
        /// <summary>
        /// Set by <see cref="Player"/> when it is loaded through a <see cref="PlayerLoader"/> that
        /// will invoke <see cref="CreateLoaderPreparation"/> before pushing the player.
        /// </summary>
        bool PreparedByLoader { get; set; }

        /// <summary>
        /// Status text shown on <see cref="BeatmapMetadataDisplay"/> while preparation is running.
        /// </summary>
        LocalisableString PreparationText { get; }

        /// <summary>
        /// Creates a hidden drawable mounted inside <see cref="PlayerLoader"/> to perform preparation.
        /// Return <see langword="null"/> if no preparation is needed (for example on a cache hit).
        /// Invoke <paramref name="onComplete"/> once preparation finishes.
        /// </summary>
        Drawable? CreateLoaderPreparation(Player player, Action onComplete);
    }
}
