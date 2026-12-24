//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.Logging;
using osu.Framework.Testing;
using osu.Framework.Threading;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Graphics.UserInterface;
using osu.Game.Input.Bindings;
using osu.Game.Online.API;
using osu.Game.Overlays;
using osu.Game.Overlays.Mods;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Mods;
using osu.Game.Scoring;
using osu.Game.Screens.Footer;
using osu.Game.Screens.Ranking.Simulation;
using osu.Game.Screens.RankingV2.Argon;
using osu.Game.Screens.Select;
using osuTK.Input;

namespace osu.Game.Screens.RankingV2
{
    /// <summary>
    /// Patchsu: in-place PP simulation mode on <see cref="SoloResultsScreenV2"/> so Argon/Triangles/custom V2 skins
    /// edit the existing panels in place without rebuilding the screen, reloading the player avatar, or flickering.
    /// </summary>
    public partial class SoloResultsScreenV2 : IKeyBindingHandler<GlobalAction>
    {
        [Cached(typeof(IPerformanceSimulationContext))]
        private readonly PerformanceSimulationContext simulationContext = new PerformanceSimulationContext();

        [Resolved]
        private BeatmapManager simBeatmaps { get; set; } = null!;

        [Resolved]
        private ScoreManager simScoreManager { get; set; } = null!;

        [Resolved]
        private IAPIProvider simApi { get; set; } = null!;

        [Resolved]
        private IOverlayManager? simOverlayManager { get; set; }

        internal event Action? FooterContentInvalidated;

        public bool IsSimulationActive => simulationContext.IsSimulationActive;

        internal bool IsScrolledDown => activeExtendedView.Value != null || scroll.Current > 1;

        internal void SlideOutForSimulation(double duration)
        {
            this.ClearTransforms(false, nameof(Y));
            this.ClearTransforms(false, nameof(Alpha));
            this.MoveToY(DrawHeight, duration, Easing.OutQuint).Then().FadeOut(1);
        }

        internal void RestoreFromSimulation(double duration)
        {
            this.ClearTransforms(false, nameof(Y));
            this.ClearTransforms(false, nameof(Alpha));
            this.Show();

            if (Y > 0)
                this.MoveToY(0, duration, Easing.OutQuint);
        }

        private readonly Bindable<IReadOnlyList<Mod>> simMods = new Bindable<IReadOnlyList<Mod>>(Array.Empty<Mod>());

        private BeatmapInfo? simBeatmapInfo;
        private RulesetInfo? simRulesetInfo;
        private ScoreInfo? simSourceScore;
        private Mod[] simSourceMods = Array.Empty<Mod>();
        private Mod[] simActiveMods = Array.Empty<Mod>();
        private bool simActiveModsMatchScore;

        private PerformanceSimulation? inPlaceSimulation;
        private StarDifficulty? simCurrentDifficulty;

        private StarDifficulty savedOriginalStars;
        private PerformanceBreakdown? savedOriginalBreakdown;
        private IReadOnlyList<Mod> savedOriginalMods = Array.Empty<Mod>();

        private UserModSelectOverlay? simModSelectOverlay;
        private IDisposable? simModSelectRegistration;
        private ModSettingChangeTracker? simModSettingChangeTracker;
        private ScheduledDelegate? simModSettingRebuild;
        private CancellationTokenSource? simRebuildCancellation;
        private bool simSuppressModRebuild;

        private bool simPendingHideExtendedView;

        private ShearedButton? simResetToScoreButton;
        private ShearedButton? simFixChokeButton;
        private ShearedButton? simResetToPerfectButton;

        private bool canRunInPlaceSimulation() => mainScreen.ChildrenOfType<ArgonScoreStatisticsGrid>().Any();

        private void enterInPlaceSimulation(BeatmapInfo beatmapInfo, ScoreInfo? scoreInfo)
        {
            if (IsSimulationActive)
                return;

            // Cancel any pending background difficulty fetch from the results screen and snapshot original values.
            difficultyCancellation?.Cancel();
            savedOriginalStars = starDifficulty.Value;
            savedOriginalBreakdown = performanceBreakdown.Value;
            savedOriginalMods = localMods.Value;

            simBeatmapInfo = beatmapInfo.Detach();
            simSourceScore = scoreInfo?.Detach();
            simRulesetInfo = simSourceScore?.Ruleset ?? Ruleset.Value;
            simSourceMods = simSourceScore?.Mods ?? Array.Empty<Mod>();
            simActiveMods = simSourceMods.Where(static m => m is not INoPerformanceMod).Select(m => m.DeepClone()).ToArray();
            simActiveModsMatchScore = simSourceScore != null && PerformanceSimulationScreen.SameModsAndSettings(simActiveMods, simSourceMods);

            StarDifficulty? initialDifficulty = savedOriginalStars.DifficultyAttributes != null
                ? savedOriginalStars
                : difficultyCache.GetDifficultyAsync(simBeatmapInfo, simRulesetInfo, simActiveMods).GetResultSafely();
            simCurrentDifficulty = initialDifficulty;

            var sim = PerformanceSimulationScreen.CreateSimulation(
                simBeatmaps, simScoreManager, simApi,
                simBeatmapInfo, simRulesetInfo, simSourceScore, simSourceMods,
                simActiveMods, initialDifficulty);
            setInPlaceSimulation(sim);

            ensureSimModOverlay();

            simSuppressModRebuild = true;
            try
            {
                simMods.Value = simActiveMods;
                // required due to https://github.com/ppy/osu-framework/issues/3218 (Beatmap/Ruleset are leased/disabled on results screens).
                simModSelectOverlay!.Beatmap.Disabled = false;
                simModSelectOverlay.Beatmap.BindTo(Beatmap);
                simModSelectOverlay.Ruleset.Disabled = false;
                simModSelectOverlay.Ruleset.BindTo(Ruleset);
                simModSelectOverlay.SelectedMods.Disabled = false;
                simModSelectOverlay.SelectedMods.BindTo(simMods);
            }
            finally
            {
                simSuppressModRebuild = false;
            }

            postUserScrollCheck?.Cancel();
            postUserScrollCheck = null;
            scrolledSinceLastCheck = 0;

            if (activeExtendedView.Value != null)
                activeExtendedView.Value = null;

            // Keep extendedView visible while smoothly scrolling back to mainScreen; hiding it immediately would collapse scrollable height and snap.
            if (scroll.Current > 1)
            {
                simPendingHideExtendedView = true;
                scroll.ScrollTo(0);
            }
            else
            {
                simPendingHideExtendedView = false;
                if (scroll.Current > 0)
                    scroll.ScrollToStart(false);

                extendedView.Hide();
            }

            var breakdown = PerformanceSimulationScreen.CreatePerformanceBreakdown(sim, initialDifficulty);
            performanceBreakdown.Value = breakdown;
            simulationContext.SetActive(true, sim, breakdown);

            invalidateResultsFooter();
        }

        private void exitInPlaceSimulation()
        {
            if (!IsSimulationActive)
                return;

            simPendingHideExtendedView = false;

            simRebuildCancellation?.Cancel();
            simRebuildCancellation?.Dispose();
            simRebuildCancellation = null;
            simModSettingRebuild?.Cancel();
            simModSettingChangeTracker?.Dispose();
            simModSettingChangeTracker = null;

            if (simModSelectOverlay != null)
            {
                simModSelectOverlay.SelectedMods.UnbindFrom(simMods);
                simModSelectOverlay.Ruleset.UnbindFrom(Ruleset);
                simModSelectOverlay.Beatmap.UnbindFrom(Beatmap);
                simModSelectOverlay.Beatmap.Disabled = false;
                simModSelectOverlay.Ruleset.Disabled = false;
                simModSelectOverlay.SelectedMods.Disabled = false;
                simModSelectOverlay.Hide();
            }

            if (inPlaceSimulation != null)
            {
                inPlaceSimulation.Changed -= onInPlaceSimulationChanged;
                inPlaceSimulation = null;
            }

            starDifficulty.Value = savedOriginalStars;
            performanceBreakdown.Value = savedOriginalBreakdown;
            Mods.Value = localMods.Value = savedOriginalMods;

            simulationContext.SetActive(false, null, null);
            extendedView.Show();

            invalidateResultsFooter();
        }

        private void ensureSimModOverlay()
        {
            if (simModSelectOverlay != null)
                return;

            LoadComponent(simModSelectOverlay = new UserModSelectOverlay { ShowPresets = true });
            simModSelectRegistration = simOverlayManager?.RegisterBlockingOverlay(simModSelectOverlay);

            simMods.BindValueChanged(mods =>
            {
                if (!IsSimulationActive)
                    return;

                simModSettingChangeTracker?.Dispose();
                simModSettingChangeTracker = new ModSettingChangeTracker(mods.NewValue)
                {
                    SettingChanged = _ =>
                    {
                        simModSettingRebuild?.Cancel();
                        simModSettingRebuild = Scheduler.AddDelayed(() => rebuildInPlaceSimulation(simMods.Value, false), 300);
                    }
                };

                if (!simSuppressModRebuild)
                    rebuildInPlaceSimulation(mods.NewValue, false);
            });
        }

        private void setInPlaceSimulation(PerformanceSimulation next)
        {
            if (inPlaceSimulation != null)
                inPlaceSimulation.Changed -= onInPlaceSimulationChanged;

            inPlaceSimulation = next;
            inPlaceSimulation.Changed += onInPlaceSimulationChanged;
        }

        private void onInPlaceSimulationChanged()
        {
            if (!IsSimulationActive || inPlaceSimulation == null)
                return;

            var breakdown = PerformanceSimulationScreen.CreatePerformanceBreakdown(inPlaceSimulation, simCurrentDifficulty);
            performanceBreakdown.Value = breakdown;
            simulationContext.Update(inPlaceSimulation, breakdown);
            simulationContext.NotifyChanged();
        }

        private void rebuildInPlaceSimulation(IReadOnlyList<Mod> mods, bool fromScore)
        {
            simModSettingRebuild?.Cancel();

            if (!IsSimulationActive || simBeatmapInfo == null || simRulesetInfo == null)
                return;

            if (!fromScore && inPlaceSimulation != null && PerformanceSimulationScreen.SameModsAndSettings(mods, simActiveMods))
                return;

            Mod[] newMods = mods.Select(m => m.DeepClone()).ToArray();

            simRebuildCancellation?.Cancel();
            simRebuildCancellation?.Dispose();
            var cancellation = simRebuildCancellation = new CancellationTokenSource();
            var token = cancellation.Token;
            var previous = inPlaceSimulation;
            var beatmapInfo = simBeatmapInfo;
            var rulesetInfo = simRulesetInfo;
            var sourceScore = simSourceScore;
            var sourceMods = simSourceMods;

            Task.Run(async () =>
            {
                StarDifficulty? difficulty = await difficultyCache.GetDifficultyAsync(beatmapInfo, rulesetInfo, newMods, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();

                var newSimulation = PerformanceSimulationScreen.CreateSimulation(
                    simBeatmaps, simScoreManager, simApi,
                    beatmapInfo, rulesetInfo, sourceScore, sourceMods,
                    newMods, difficulty);

                if (!fromScore && previous != null)
                    newSimulation.CopyFrom(previous);

                Schedule(() =>
                {
                    if (token.IsCancellationRequested || !IsSimulationActive)
                        return;

                    simCurrentDifficulty = difficulty;
                    setInPlaceSimulation(newSimulation);
                    simActiveMods = newMods;
                    simActiveModsMatchScore = sourceScore != null && PerformanceSimulationScreen.SameModsAndSettings(newMods, sourceMods);
                    localMods.Value = newMods;
                    starDifficulty.Value = difficulty ?? new StarDifficulty(beatmapInfo.StarRating, 0);
                    var breakdown = PerformanceSimulationScreen.CreatePerformanceBreakdown(newSimulation, difficulty);
                    performanceBreakdown.Value = breakdown;
                    simulationContext.Update(newSimulation, breakdown);
                    simulationContext.NotifyChanged();
                });
            }, token).ContinueWith(t =>
            {
                if (t.Exception != null)
                    Logger.Error(t.Exception, "PP simulation could not be updated for these mods.");
            }, TaskContinuationOptions.OnlyOnFaulted);
        }

        private bool canResetInPlaceToScore => simSourceScore != null && inPlaceSimulation != null && (inPlaceSimulation.IsModified || !simActiveModsMatchScore);

        private void resetInPlaceToScore()
        {
            if (simSourceScore == null || inPlaceSimulation == null)
                return;

            if (PerformanceSimulationScreen.SameModsAndSettings(simMods.Value, simSourceMods))
            {
                if (simActiveModsMatchScore)
                    inPlaceSimulation.Reset();
                else
                    rebuildInPlaceSimulation(simMods.Value, true);

                return;
            }

            simSuppressModRebuild = true;
            try
            {
                simMods.Value = simSourceMods.Select(m => m.DeepClone()).ToArray();
            }
            finally
            {
                simSuppressModRebuild = false;
            }

            rebuildInPlaceSimulation(simMods.Value, true);
        }

        private ScreenFooterContent createSimulationFooterContent()
            => ScreenFooterContent.Argon(leftButtons: createSimulationLeftButtons, rightButtons: createSimulationRightButtons);

        private IEnumerable<ScreenFooterButton> createSimulationLeftButtons() =>
        [
            new FooterButtonMods(simModSelectOverlay!)
            {
                Hotkey = GlobalAction.ToggleModSelection,
                Mods = simMods,
                Ruleset = Ruleset,
                RequestDeselectAllMods = () =>
                {
                    if (simModSelectOverlay!.State.Value == Visibility.Visible)
                        simModSelectOverlay.DeselectAll();
                    else
                        simMods.Value = Array.Empty<Mod>();
                }
            },
            new PerformanceSimulationScreen.FooterHintButton("Tab moves to the next one"),
        ];

        private IEnumerable<ShearedButton> createSimulationRightButtons()
        {
            if (simSourceScore != null)
            {
                yield return simResetToScoreButton = new ShearedButtonWithIcon
                {
                    Width = 180,
                    Text = "Reset to score",
                    Icon = FontAwesome.Solid.Undo,
                    Action = resetInPlaceToScore,
                };
            }

            yield return simFixChokeButton = new PerformanceSimulationScreen.FixChokeButton
            {
                Width = 150,
                Text = "Fix choke",
                Icon = FontAwesome.Solid.Wrench,
                FixChoke = missesBecomeGreat => inPlaceSimulation?.FixChoke(missesBecomeGreat),
            };

            yield return simResetToPerfectButton = new PerformanceSimulationScreen.ResetToPerfectButton
            {
                Width = 160,
                Text = "Reset to SS",
                Icon = FontAwesome.Solid.Star,
                Action = () => inPlaceSimulation?.SetPerfect(),
            };
        }

        private void updateInPlaceSimulation()
        {
            if (!IsSimulationActive)
                return;

            if (simPendingHideExtendedView)
            {
                if (scroll.Current <= 1)
                {
                    simPendingHideExtendedView = false;
                    scroll.ScrollToStart(false);
                    extendedView.Hide();
                }
                else if (scroll.Target > 0.5)
                {
                    scroll.ScrollTo(0);
                }
            }

            if (simResetToScoreButton != null && simResetToScoreButton.Enabled.Value != canResetInPlaceToScore)
                simResetToScoreButton.Enabled.Value = canResetInPlaceToScore;

            bool canFixChoke = inPlaceSimulation?.IsChokeFixed == false;
            if (simFixChokeButton != null && simFixChokeButton.Enabled.Value != canFixChoke)
                simFixChokeButton.Enabled.Value = canFixChoke;

            bool canResetToPerfect = inPlaceSimulation?.IsPerfect == false;
            if (simResetToPerfectButton != null && simResetToPerfectButton.Enabled.Value != canResetToPerfect)
                simResetToPerfectButton.Enabled.Value = canResetToPerfect;
        }

        private void invalidateResultsFooter()
        {
            if (FooterContent.Disabled)
                FooterContentInvalidated?.Invoke();
            else
                updateFooterContent();
        }

        private void onMainScreenComponentsLoaded(Drawable? _)
        {
            if (IsSimulationActive)
            {
                if (!canRunInPlaceSimulation())
                {
                    exitInPlaceSimulation();
                    return;
                }

                simulationContext.SetActive(true, inPlaceSimulation, performanceBreakdown.Value);
            }

            updateFooterContent();
        }

        public bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
            => IsSimulationActive && !e.Repeat && e.Action == GlobalAction.Select;

        public void OnReleased(KeyBindingReleaseEvent<GlobalAction> e)
        {
        }

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            if (IsSimulationActive && e.Key == Key.Tab && !e.Repeat && GetContainingInputManager()?.FocusedDrawable is not TextBox)
            {
                simulationContext.TabNavigator.FocusInitial(e.ShiftPressed, GetContainingFocusManager());
                return true;
            }

            return base.OnKeyDown(e);
        }

        private void disposeInPlaceSimulation()
        {
            if (inPlaceSimulation != null)
            {
                inPlaceSimulation.Changed -= onInPlaceSimulationChanged;
                inPlaceSimulation = null;
            }

            simRebuildCancellation?.Cancel();
            simRebuildCancellation?.Dispose();
            simRebuildCancellation = null;
            simModSettingRebuild?.Cancel();
            simModSettingChangeTracker?.Dispose();
            simModSelectRegistration?.Dispose();
            simulationContext.TabNavigator.Clear();
        }
    }
}
