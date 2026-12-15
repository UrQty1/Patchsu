//Created for Patchsu. Not affiliated with ppy Pty Ltd

#nullable disable

using System.Collections.Generic;
using System.Linq;
using System.Threading;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Localisation;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Screens.Play
{
    public partial class BeatmapMetadataDisplay
    {
        private Box blockingLoadBackground;
        private OsuSpriteText blockingLoadText;
        private OsuColour colours;
        private bool blockingLayerShown;
        private bool blockingLayerVisible;
        private bool isLoading;

        [Resolved(CanBeNull = true)]
        private IBindable<RulesetInfo> ruleset { get; set; }

        private BeatmapDifficultyCache difficultyCache;
        private CancellationTokenSource difficultyCancellationSource;
        private bool useExplicitModsDifficulty;

        private LocalisableString? preparationText;

        public LocalisableString? PreparationText
        {
            set
            {
                if (EqualityComparer<LocalisableString?>.Default.Equals(value, preparationText))
                    return;

                preparationText = value;
                updateBlockingLoadLayer();
            }
        }

        private void setLoading(bool value)
        {
            isLoading = value;
            updateLoadingSpinner();
        }

        private void updateLoadingSpinner()
        {
            if (loading == null)
                return;

            if (isLoading && !blockingLayerVisible)
                loading.Show();
            else
                loading.Hide();
        }

        private void updateBlockingLoadLayer()
        {
            if (blockingLoadLayer == null)
                return;

            bool shouldShow = userBlocked || preparationText.HasValue;

            if (userBlocked)
            {
                blockingLoadBackground.Colour = colours.PinkDarker;
                blockingLoadText.Text = PlayerLoaderStrings.LoadingPaused;
            }
            else if (preparationText.HasValue)
            {
                blockingLoadBackground.Colour = colours.YellowDarker;
                blockingLoadText.Text = preparationText.Value;
            }

            if (shouldShow == blockingLayerShown)
                return;

            blockingLayerShown = shouldShow;
            blockingLoadLayer.ClearTransforms();

            if (shouldShow)
            {
                using (BeginDelayedSequence(500))
                {
                    blockingLoadLayer.Delay(0).Schedule(() =>
                    {
                        if (blockingLayerShown)
                        {
                            blockingLayerVisible = true;
                            updateLoadingSpinner();
                        }
                    });

                    blockingLoadLayer
                        // Slight delay to avoid this flashing briefly during multiplayer load and other scenarios where
                        // load may be blocked for a short period.
                        .FadeIn(300, Easing.Out)
                        .Then()
                        .FadeTo(0.6f, 1000, Easing.In)
                        .Loop();
                }
            }
            else
            {
                blockingLayerVisible = false;
                updateLoadingSpinner();
                blockingLoadLayer.FadeOut(500, Easing.OutQuint);
            }
        }

        private void initStarDifficulty(BeatmapDifficultyCache difficultyCache, OsuColour colours)
        {
            this.difficultyCache = difficultyCache;
            this.colours = colours;

            // Patchsu: tracked bindables filter out INoPerformanceMod (e.g. Practice) to avoid invalidating song-select
            // carousel stars; in PlayerLoader compute directly with the active mods so the practice-transformed SR shows.
            useExplicitModsDifficulty = mods.Value != null && mods.Value.Any(static m => m is INoPerformanceMod);

            if (!useExplicitModsDifficulty)
            {
                difficultyCancellationSource = new CancellationTokenSource();
                starDifficulty = difficultyCache.GetBindableDifficulty(beatmap.BeatmapInfo, difficultyCancellationSource.Token);
            }
        }

        private void bindStarDifficulty()
        {
            if (useExplicitModsDifficulty)
                UpdateStarDifficulty(ruleset?.Value ?? beatmap.BeatmapInfo.Ruleset, mods.Value);
            else
                starDifficulty.BindValueChanged(d => applyStarDifficulty(d.NewValue), true);
        }

        internal void UpdateStarDifficulty(IRulesetInfo ruleset, IReadOnlyList<Mod> gameplayMods)
        {
            if (difficultyCache == null)
                return;

            starDifficulty?.UnbindAll();
            starDifficulty = null;

            difficultyCancellationSource?.Cancel();
            difficultyCancellationSource?.Dispose();

            var cts = difficultyCancellationSource = new CancellationTokenSource();

            difficultyCache.GetDifficultyAsync(beatmap.BeatmapInfo, ruleset, gameplayMods, cts.Token)
                           .ContinueWith(task => Schedule(() =>
                           {
                               if (!cts.IsCancellationRequested && task.IsCompletedSuccessfully && task.GetResultSafely() is StarDifficulty difficulty)
                                   applyStarDifficulty(difficulty);
                           }), CancellationToken.None);
        }

        private void applyStarDifficulty(StarDifficulty difficulty)
        {
            starRatingDisplay.Current.Value = difficulty;

            versionFlow.AutoSizeDuration = 300;
            versionFlow.AutoSizeEasing = Easing.OutQuint;

            starRatingDisplay.FadeIn(300, Easing.InQuint);
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            difficultyCancellationSource?.Cancel();
            difficultyCancellationSource?.Dispose();
            difficultyCancellationSource = null;
        }
    }
}
