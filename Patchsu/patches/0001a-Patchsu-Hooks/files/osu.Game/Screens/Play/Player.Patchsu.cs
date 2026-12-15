//Created for Patchsu. Not affiliated with ppy Pty Ltd

#nullable disable

using System.Linq;
using JetBrains.Annotations;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Screens.Play
{
    public abstract partial class Player
    {
        /// <summary>
        /// The previous play's copies of the <see cref="IRetrySeededMod"/>s that keep their rolled state on this retry (set by <see cref="PlayerLoader"/>).
        /// </summary>
        [CanBeNull]
        public Mod[] RetrySeedSource;

        /// <summary>
        /// This play's copies of the <see cref="IRetrySeededMod"/>s that keep their rolled state on the retry it requested, if any.
        /// </summary>
        [CanBeNull]
        public Mod[] KeptRetryMods { get; private set; }

        private bool retryKeepSeed;

        private void applyRetrySeedAndLoaderState(Mod[] gameplayMods)
        {
            if (RetrySeedSource != null)
            {
                foreach (var mod in gameplayMods)
                {
                    if (mod is IRetrySeededMod seeded && RetrySeedSource.FirstOrDefault(m => m.GetType() == mod.GetType()) is Mod previous)
                        seeded.KeepRetryStateFrom(previous);
                }
            }

            if (Configuration.PreparedByLoader)
            {
                for (int i = 0; i < gameplayMods.Length; i++)
                {
                    if (gameplayMods[i] is IPreparesInPlayerLoader prep)
                        prep.PreparedByLoader = true;
                }
            }
        }

        /// <inheritdoc cref="Restart(bool)"/>
        /// <param name="quickRestart">Whether a quick restart was requested (skipping intro etc.).</param>
        /// <param name="keepSeed">Whether every <see cref="IRetrySeededMod"/> keeps its rolled state ("Retry same seed").</param>
        public bool Restart(bool quickRestart, bool keepSeed)
        {
            retryKeepSeed = keepSeed;

            try
            {
                return Restart(quickRestart);
            }
            finally
            {
                retryKeepSeed = false;
            }
        }

        /// <summary>
        /// Whether the pause and fail menus offer "Retry same seed" (solo play with an <see cref="IRetrySeededMod"/>).
        /// </summary>
        private bool canRetryKeepingSeed => this is SoloPlayer && Configuration.AllowRestart && GameplayState.Mods.Any(m => m is IRetrySeededMod);

        [CanBeNull]
        private Mod[] getKeptRetryMods(bool keepSeed)
        {
            if (!keepSeed || GameplayState == null || !canRetryKeepingSeed)
                return null;

            return GameplayState.Mods.Where(m => m is IRetrySeededMod).ToArray();
        }
    }
}
