//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System.Collections.Generic;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Screens;
using osu.Game.Graphics.Containers;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Screens.Play
{
    public partial class PlayerLoader
    {
        /// <summary>
        /// The mods whose rolled state the last player asked to keep for its retry (<see cref="Player.KeptRetryMods"/>).
        /// </summary>
        private Mod[]? keptRetryMods;

        private Container preparationContainer = null!;
        private int preparationsPending;
        private int preparationGeneration;

        private Drawable createPreparationContainer() => preparationContainer = new Container
        {
            RelativeSizeAxes = Axes.Both,
            Alpha = 0,
            AlwaysPresent = true,
        };

        private void updatePreparations()
        {
            if (preparationsPending > 0)
                syncPreparationContainerSize();
        }

        private void configurePlayerBeforeLoad(Player player)
        {
            player.Configuration.PreparedByLoader = true;
            player.RetrySeedSource = keptRetryMods;
        }

        private void onPlayerComponentLoaded(Player loadedPlayer)
        {
            if (!this.IsCurrentScreen() || loadedPlayer != CurrentPlayer)
                return;

            if (CurrentPlayer.LoadedBeatmapSuccessfully && CurrentPlayer.GameplayState != null && !modsEqual(Mods.Value, CurrentPlayer.GameplayState.Mods))
                MetadataInfo.UpdateStarDifficulty(CurrentPlayer.GameplayState.Ruleset.RulesetInfo, CurrentPlayer.GameplayState.Mods);

            startPreparations(CurrentPlayer);
        }

        private void startPreparations(Player player)
        {
            clearPreparations();

            int generation = preparationGeneration;
            var mods = player.LoadedBeatmapSuccessfully ? player.GameplayState?.Mods : null;

            if (mods != null)
            {
                for (int i = 0; i < mods.Count; i++)
                {
                    if (mods[i] is not IPreparesInPlayerLoader prep)
                        continue;

                    bool completed = false;
                    Drawable? drawable = prep.CreateLoaderPreparation(player, () => Schedule(() =>
                    {
                        if (completed || generation != preparationGeneration)
                            return;

                        completed = true;
                        preparationsPending--;

                        if (preparationsPending <= 0)
                        {
                            preparationsPending = 0;
                            finishPreparations();
                        }
                    }));

                    if (drawable == null)
                        continue;

                    if (preparationsPending == 0)
                    {
                        syncPreparationContainerSize();
                        MetadataInfo.PreparationText = prep.PreparationText;
                    }

                    preparationsPending++;
                    preparationContainer.Add(drawable);
                }
            }

            if (preparationsPending == 0)
                finishPreparations();
        }

        private void syncPreparationContainerSize()
        {
            float heightScale = 1f;

            // PlayerLoader can be shrunk vertically by toolbar/footer padding on its parent ScreenStack
            // (e.g. ScreenTestScene) or on OsuGame's ScreenOffsetContainer above ScalingContainer.
            // Player enters with toolbar and footer hidden, so compensate both to match gameplay dimensions.
            if (Parent is CompositeDrawable stackContainer
                && stackContainer.Padding.TotalVertical > 0
                && stackContainer.ChildSize.Y > 0)
            {
                heightScale *= stackContainer.DrawHeight / stackContainer.ChildSize.Y;
            }

            if (this.FindClosestParent<ScalingContainer>()?.Parent is Container offsetContainer
                && offsetContainer.Padding.TotalVertical > 0
                && offsetContainer.ChildSize.Y > 0)
            {
                heightScale *= offsetContainer.DrawHeight / offsetContainer.ChildSize.Y;
            }

            preparationContainer.Height = heightScale;
        }

        private void finishPreparations()
        {
            MetadataInfo.PreparationText = null;
            MetadataInfo.Loading = false;
            preparationContainer.Clear();
            OnPlayerLoaded();
        }

        private void clearPreparations()
        {
            preparationGeneration++;
            preparationsPending = 0;

            if (MetadataInfo != null)
                MetadataInfo.PreparationText = null;

            preparationContainer?.Clear();
        }

        private void disposePreparations()
        {
            preparationGeneration++;
            preparationsPending = 0;
        }

        private static bool modsEqual(IReadOnlyList<Mod> a, IReadOnlyList<Mod> b)
        {
            if (a.Count != b.Count)
                return false;

            for (int i = 0; i < a.Count; i++)
            {
                if (!a[i].Equals(b[i]))
                    return false;
            }

            return true;
        }
    }
}
