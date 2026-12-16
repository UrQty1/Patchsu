//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Logging;
using osu.Framework.Timing;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Drawables;
using osu.Game.Overlays;
using osu.Game.Rulesets;
using osu.Game.Rulesets.UI;
using osu.Game.Scoring;
using osu.Game.Skinning;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Practice
{
    /// <summary>
    /// Autoplay-driven live playfield preview box for <see cref="PracticeSetupOverlay"/>.
    /// Displays the ruleset's native <see cref="PlayfieldAdjustmentContainer"/> inside a 16:9 frame.
    /// </summary>
    internal sealed partial class PracticePreviewPlayfield : CompositeDrawable, ISamplePlaybackDisabler
    {
        private const float background_dim_opacity = 0.80f;
        private const float osu_playfield_zoom = 1.15f;
        private const int max_staging_frames = 12;

        private readonly BindableBool samplePlaybackDisabled = new BindableBool(true);
        public IBindable<bool> SamplePlaybackDisabled => samplePlaybackDisabled;

        public enum PreviewSlot
        {
            Main,
            Original,
        }

        private sealed class LoadedPreviewSlot
        {
            public readonly RulesetSkinProvidingContainer Container;
            public readonly PreviewRulesetHost Host;
            public readonly Vector2 Scale;

            public LoadedPreviewSlot(RulesetSkinProvidingContainer container, PreviewRulesetHost host, Vector2 scale)
            {
                Container = container;
                Host = host;
                Scale = scale;
            }
        }

        private sealed class StagedPreviewSlot
        {
            public readonly PreviewSlot Slot;
            public readonly int Generation;
            public readonly LoadedPreviewSlot Loaded;
            public readonly Func<double> GetTargetTimeMs;
            public readonly Func<bool> GetIsPlaying;
            public readonly Func<bool> GetIsScrubbing;
            public readonly Func<double> GetPlaybackRate;
            public readonly CancellationToken CancellationToken;
            public readonly Action OnLoaded;
            public readonly Action? OnCancelled;
            public int StagingFrames;

            public StagedPreviewSlot(
                PreviewSlot slot,
                int generation,
                LoadedPreviewSlot loaded,
                Func<double> getTargetTimeMs,
                Func<bool> getIsPlaying,
                Func<bool> getIsScrubbing,
                Func<double> getPlaybackRate,
                CancellationToken cancellationToken,
                Action onLoaded,
                Action? onCancelled)
            {
                Slot = slot;
                Generation = generation;
                Loaded = loaded;
                GetTargetTimeMs = getTargetTimeMs;
                GetIsPlaying = getIsPlaying;
                GetIsScrubbing = getIsScrubbing;
                GetPlaybackRate = getPlaybackRate;
                CancellationToken = cancellationToken;
                OnLoaded = onLoaded;
                OnCancelled = onCancelled;
            }
        }

        private Container backgroundContainer = null!;
        private Container rulesetContainer = null!;

        /// <summary>Holds a newly loaded playfield off-screen while its initial preroll catches up so swaps never flash an earlier frame.</summary>
        private Container stagingContainer = null!;

        /// <summary>Old slots pass through here: <c>Clear(disposeChildren: true)</c> queues their disposal off the update thread.</summary>
        private Container disposalContainer = null!;

        private BeatmapBackgroundSprite? pendingBackground;
        private LoadedPreviewSlot? mainSlot;
        private LoadedPreviewSlot? originalSlot;
        private LoadedPreviewSlot? displayedSlot;
        private StagedPreviewSlot? stagedSlot;
        private PreviewSlot activeSlot = PreviewSlot.Main;
        private int mainLoadGeneration;
        private int originalLoadGeneration;
        private readonly Lock pendingLoadsLock = new Lock();
        private readonly List<(Drawable Container, Action Cleanup)> pendingLoads = new List<(Drawable, Action)>();

        private PreviewRulesetHost? activeHost => displayedSlot?.Host;

        public PreviewSlot ActiveSlot => activeSlot;
        public bool HasLoadedSlot(PreviewSlot slot) => getSlot(slot) != null;
        public bool IsDisplayedSlotActive => displayedSlot != null && ReferenceEquals(displayedSlot, getSlot(activeSlot));
        public bool HasActiveRuleset => rulesetContainer.Count > 0;
        public bool IsCaughtUp => stagedSlot == null && (activeHost?.IsCaughtUp ?? true);
        internal double DisplayedTimeMs => activeHost?.DisplayedTimeMs ?? double.NaN;
        public bool IsActiveHostAttached => activeHost?.IsAttached ?? false;
        public bool IsActiveHostStopMuted => activeHost?.IsStopMuted ?? false;

        private LoadedPreviewSlot? getSlot(PreviewSlot slot) => slot == PreviewSlot.Original ? originalSlot : mainSlot;

        private void setSlot(PreviewSlot slot, LoadedPreviewSlot? value)
        {
            if (slot == PreviewSlot.Original)
                originalSlot = value;
            else
                mainSlot = value;
        }

        private int nextSlotGeneration(PreviewSlot slot)
            => slot == PreviewSlot.Original ? ++originalLoadGeneration : ++mainLoadGeneration;

        private int getSlotGeneration(PreviewSlot slot)
            => slot == PreviewSlot.Original ? originalLoadGeneration : mainLoadGeneration;

        [BackgroundDependencyLoader]
        private void load(OverlayColourProvider colourProvider)
        {
            Masking = true;
            CornerRadius = 6;

            float bgBrightness = 1f - background_dim_opacity;

            InternalChildren = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = colourProvider.Background6,
                },
                backgroundContainer = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = new Color4(bgBrightness, bgBrightness, bgBrightness, 1f),
                },
                rulesetContainer = new Container
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    RelativeSizeAxes = Axes.Both,
                },
                stagingContainer = new Container
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    RelativeSizeAxes = Axes.Both,
                    Alpha = 0,
                    AlwaysPresent = true,
                },
                disposalContainer = new Container(),
            };
        }

        public void SetBackground(WorkingBeatmap? workingBeatmap)
        {
            backgroundContainer.Clear(disposeChildren: true);
            pendingBackground = null;

            if (workingBeatmap == null)
                return;

            var sprite = pendingBackground = new BeatmapBackgroundSprite(workingBeatmap)
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                RelativeSizeAxes = Axes.Both,
                FillMode = FillMode.Fill,
            };

            // Load the texture off the update thread, like song select's background.
            LoadComponentAsync(sprite, loaded =>
            {
                if (ReferenceEquals(pendingBackground, loaded))
                    backgroundContainer.Add(loaded);
                else
                    loaded.Dispose();
            });
        }

        public void LoadRulesetAsync(
            DrawableRuleset drawableRuleset,
            Ruleset ruleset,
            IBeatmap previewBeatmap,
            ISkin? beatmapSkin,
            Score? autoplayScore,
            Func<double> getTargetTimeMs,
            Func<bool> getIsPlaying,
            Func<bool> getIsScrubbing,
            Func<double> getPlaybackRate,
            Bindable<bool> beatmapSkinsSetting,
            Bindable<bool> beatmapColoursSetting,
            Bindable<bool> beatmapHitsoundsSetting,
            CancellationToken cancellationToken,
            Action onLoaded,
            Action? onCancelled = null,
            Action? onFailed = null,
            PreviewSlot slot = PreviewSlot.Main)
        {
            int gen = nextSlotGeneration(slot);

            double initialTimeMs = getTargetTimeMs();
            if (!double.IsFinite(initialTimeMs))
                initialTimeMs = 0;

            double initialRate = getPlaybackRate();
            if (!double.IsFinite(initialRate) || initialRate <= 0.05)
                initialRate = 1.0;

            drawableRuleset.FrameStablePlayback = false;
            // Pass a callback instead of the BindableBool itself: storing the parent's BindableBool on
            // PreviewRulesetHost causes osu.Framework's source-generated UnbindAllBindables() to call
            // UnbindAll() on the shared bindable when the old host is disposed, permanently detaching
            // every PausableSkinnableSound in the newly-loaded ruleset.
            var host = new PreviewRulesetHost(drawableRuleset, autoplayScore, initialTimeMs, getIsPlaying(), initialRate, disabled => samplePlaybackDisabled.Value = disabled);

            var skinContainer = new RulesetSkinProvidingContainer(ruleset, previewBeatmap, beatmapSkin)
            {
                RelativeSizeAxes = Axes.Both,
                Child = host,
            };

            skinContainer.BeatmapSkins.BindTo(beatmapSkinsSetting);
            skinContainer.BeatmapColours.BindTo(beatmapColoursSetting);
            skinContainer.BeatmapHitsounds.BindTo(beatmapHitsoundsSetting);

            int settled = 0;

            void finishCancelled()
            {
                if (Interlocked.Exchange(ref settled, 1) != 0)
                    return;

                removePendingLoad(skinContainer);
                skinContainer.Dispose();

                onCancelled?.Invoke();
            }

            void finishFailed(Exception? ex)
            {
                if (Interlocked.Exchange(ref settled, 1) != 0)
                    return;

                removePendingLoad(skinContainer);
                if (ex != null)
                    Logger.Error(ex, @"Failed to load Practice setup preview ruleset.");

                skinContainer.Dispose();

                onFailed?.Invoke();
            }

            if (cancellationToken.IsCancellationRequested || IsDisposed)
            {
                finishCancelled();
                return;
            }

            lock (pendingLoadsLock)
                pendingLoads.Add((skinContainer, finishCancelled));

            // Load asynchronously under this PracticePreviewPlayfield so ISamplePlaybackDisabler resolves here without hitching the update thread.
            Task loadTask = LoadComponentAsync(skinContainer, loaded =>
            {
                if (Interlocked.Exchange(ref settled, 1) != 0)
                {
                    disposeAsync(loaded);
                    return;
                }

                removePendingLoad(skinContainer);

                if (host.LoadException != null)
                {
                    Logger.Error(host.LoadException, @"Failed to load Practice setup preview ruleset.");
                    disposeAsync(loaded);
                    onFailed?.Invoke();
                    return;
                }

                if (cancellationToken.IsCancellationRequested || gen != getSlotGeneration(slot) || IsDisposed)
                {
                    disposeAsync(loaded);
                    onCancelled?.Invoke();
                    return;
                }

                // OsuPlayfieldAdjustmentContainer fits the 512x384 playfield to 0.8 of box height;
                // zoom ~1.15x around the centre so it fills ~92% of the preview box height.
                Vector2 scale = ruleset.RulesetInfo.OnlineID == 0
                    ? new Vector2(osu_playfield_zoom)
                    : Vector2.One;

                var newSlot = new LoadedPreviewSlot(skinContainer, host, scale);

                if (activeSlot == slot && autoplayScore != null && !getIsScrubbing())
                {
                    stageLoadedSlot(slot, gen, newSlot, getTargetTimeMs, getIsPlaying, getIsScrubbing, getPlaybackRate, cancellationToken, onLoaded, onCancelled);
                    return;
                }

                if (stagedSlot != null && stagedSlot.Slot == slot)
                    discardStagedSlot(invokeCancelled: true);

                if (activeSlot == slot)
                {
                    activateLoadedSlot(slot, newSlot);

                    double latestTime = getTargetTimeMs();
                    double latestRate = getPlaybackRate();
                    newSlot.Host.SyncTime(latestTime, getIsPlaying(), getIsScrubbing(), isSeek: true, playbackRate: latestRate);
                }
                else
                {
                    // Another slot became active while this one loaded: keep it cached off-screen and muted until needed.
                    replaceInactiveSlot(slot, newSlot);
                }

                onLoaded();
            }, cancellationToken);

            // LoadComponentAsync skips its callback when cancelled or faulted; dispose skinContainer/drawableRuleset and run cleanup on those paths.
            loadTask.ContinueWith(t =>
            {
                if (!t.IsCanceled && !t.IsFaulted)
                    return;

                void runCleanup()
                {
                    if (t.IsFaulted)
                        finishFailed(t.Exception);
                    else
                        finishCancelled();
                }

                if (IsDisposed)
                    runCleanup();
                else
                    Schedule(runCleanup);
            }, CancellationToken.None);
        }

        protected override void Update()
        {
            base.Update();

            if (stagedSlot == null)
                return;

            if (stagedSlot.CancellationToken.IsCancellationRequested || stagedSlot.Generation != getSlotGeneration(stagedSlot.Slot) || IsDisposed)
            {
                discardStagedSlot(invokeCancelled: true);
                return;
            }

            if (activeSlot != stagedSlot.Slot)
            {
                parkStagedSlotInactive();
                return;
            }

            if (stagedSlot.StagingFrames > 0)
            {
                stagedSlot.Loaded.Host.SyncTime(
                    stagedSlot.GetTargetTimeMs(),
                    stagedSlot.GetIsPlaying(),
                    stagedSlot.GetIsScrubbing(),
                    isSeek: false,
                    playbackRate: stagedSlot.GetPlaybackRate());
            }
        }

        protected override void UpdateAfterChildren()
        {
            base.UpdateAfterChildren();

            if (stagedSlot == null)
                return;

            if (stagedSlot.CancellationToken.IsCancellationRequested || stagedSlot.Generation != getSlotGeneration(stagedSlot.Slot) || IsDisposed)
            {
                discardStagedSlot(invokeCancelled: true);
                return;
            }

            if (activeSlot != stagedSlot.Slot)
            {
                parkStagedSlotInactive();
                return;
            }

            stagedSlot.StagingFrames++;

            if (stagedSlot.Loaded.Host.IsReadyForDisplay || stagedSlot.GetIsScrubbing() || stagedSlot.StagingFrames >= max_staging_frames)
                commitStagedSlot();
        }

        private void stageLoadedSlot(
            PreviewSlot slot,
            int generation,
            LoadedPreviewSlot newSlot,
            Func<double> getTargetTimeMs,
            Func<bool> getIsPlaying,
            Func<bool> getIsScrubbing,
            Func<double> getPlaybackRate,
            CancellationToken cancellationToken,
            Action onLoaded,
            Action? onCancelled)
        {
            discardStagedSlot(invokeCancelled: true);

            newSlot.Host.StopAllSamples();
            stagingContainer.Scale = newSlot.Scale;
            stagingContainer.Add(newSlot.Container);
            newSlot.Host.SyncTime(getTargetTimeMs(), getIsPlaying(), getIsScrubbing(), isSeek: true, playbackRate: getPlaybackRate());

            stagedSlot = new StagedPreviewSlot(slot, generation, newSlot, getTargetTimeMs, getIsPlaying, getIsScrubbing, getPlaybackRate, cancellationToken, onLoaded, onCancelled);
        }

        private void commitStagedSlot()
        {
            var staged = stagedSlot;
            if (staged == null)
                return;

            stagedSlot = null;
            stagingContainer.Remove(staged.Loaded.Container, disposeImmediately: false);
            activateLoadedSlot(staged.Slot, staged.Loaded);
            staged.OnLoaded();
        }

        private void parkStagedSlotInactive()
        {
            var staged = stagedSlot;
            if (staged == null)
                return;

            stagedSlot = null;
            stagingContainer.Remove(staged.Loaded.Container, disposeImmediately: false);
            replaceInactiveSlot(staged.Slot, staged.Loaded);
            staged.OnLoaded();
        }

        private void discardStagedSlot(bool invokeCancelled)
        {
            var staged = stagedSlot;
            if (staged == null)
                return;

            stagedSlot = null;
            staged.Loaded.Host.Detach();
            stagingContainer?.Remove(staged.Loaded.Container, disposeImmediately: false);
            disposeAsync(staged.Loaded.Container);

            if (invokeCancelled)
                staged.OnCancelled?.Invoke();
        }

        private void activateLoadedSlot(PreviewSlot slot, LoadedPreviewSlot newSlot)
        {
            var previousSlot = getSlot(slot);

            if (previousSlot != null)
            {
                if (ReferenceEquals(displayedSlot, previousSlot))
                {
                    previousSlot.Host.Detach();
                    samplePlaybackDisabled.Value = true;
                    rulesetContainer.Remove(previousSlot.Container, disposeImmediately: false);
                    displayedSlot = null;
                }
                else
                    previousSlot.Host.Detach();

                disposeAsync(previousSlot.Container);
            }

            setSlot(slot, newSlot);

            if (displayedSlot != null)
            {
                displayedSlot.Host.Detach();
                samplePlaybackDisabled.Value = true;
                rulesetContainer.Remove(displayedSlot.Container, disposeImmediately: false);
                displayedSlot = null;
            }

            rulesetContainer.Scale = newSlot.Scale;
            displayedSlot = newSlot;
            newSlot.Host.Attach();
            rulesetContainer.Add(newSlot.Container);
            samplePlaybackDisabled.TriggerChange();
        }

        private void replaceInactiveSlot(PreviewSlot slot, LoadedPreviewSlot newSlot)
        {
            var previousSlot = getSlot(slot);

            if (previousSlot != null)
            {
                if (ReferenceEquals(displayedSlot, previousSlot))
                {
                    previousSlot.Host.Detach();
                    samplePlaybackDisabled.Value = true;
                    rulesetContainer.Remove(previousSlot.Container, disposeImmediately: false);
                    displayedSlot = null;
                }
                else
                    previousSlot.Host.Detach();

                disposeAsync(previousSlot.Container);
            }

            setSlot(slot, newSlot);
            newSlot.Host.Detach();
        }

        private void removePendingLoad(Drawable container)
        {
            lock (pendingLoadsLock)
            {
                for (int i = pendingLoads.Count - 1; i >= 0; i--)
                {
                    if (ReferenceEquals(pendingLoads[i].Container, container))
                    {
                        pendingLoads.RemoveAt(i);
                        break;
                    }
                }
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            List<(Drawable Container, Action Cleanup)>? remaining = null;

            lock (pendingLoadsLock)
            {
                if (pendingLoads.Count > 0)
                {
                    remaining = new List<(Drawable, Action)>(pendingLoads);
                    pendingLoads.Clear();
                }
            }

            if (remaining != null)
            {
                for (int i = 0; i < remaining.Count; i++)
                    remaining[i].Cleanup();
            }

            if (stagedSlot != null)
            {
                var staged = stagedSlot.Loaded;
                stagedSlot = null;
                disposeSlotOnShutdown(ref staged);
            }

            disposeSlotOnShutdown(ref mainSlot);
            disposeSlotOnShutdown(ref originalSlot);
            displayedSlot = null;

            base.Dispose(isDisposing);
        }

        private static void disposeSlotOnShutdown(ref LoadedPreviewSlot? slot)
        {
            if (slot == null)
                return;

            slot.Host.Detach();
            if (slot.Container.Parent == null)
                slot.Container.Dispose();
            slot = null;
        }

        public bool TryActivateSlot(PreviewSlot slot, double targetTimeMs, bool isPlaying, bool isScrubbing = false, bool isSeek = false, double playbackRate = 1.0)
        {
            activeSlot = slot;
            var target = getSlot(slot);

            if (target == null)
            {
                if (displayedSlot != null && displayedSlot.Host.IsAttached)
                {
                    displayedSlot.Host.Detach();
                    samplePlaybackDisabled.Value = true;
                }

                return false;
            }

            if (!ReferenceEquals(displayedSlot, target))
            {
                if (displayedSlot != null)
                {
                    displayedSlot.Host.Detach();
                    samplePlaybackDisabled.Value = true;
                    rulesetContainer.Remove(displayedSlot.Container, disposeImmediately: false);
                }

                rulesetContainer.Scale = target.Scale;
                displayedSlot = target;
                target.Host.Attach();
                rulesetContainer.Add(target.Container);
                samplePlaybackDisabled.TriggerChange();
            }
            else if (!target.Host.IsAttached)
            {
                target.Host.Attach();
                samplePlaybackDisabled.TriggerChange();
            }

            if (!isPlaying || isScrubbing)
                samplePlaybackDisabled.Value = true;

            target.Host.SyncTime(targetTimeMs, isPlaying, isScrubbing, isSeek, playbackRate);
            return true;
        }

        public void PrepareSlotForBuild(PreviewSlot slot)
        {
            activeSlot = slot;

            if (displayedSlot != null && !ReferenceEquals(displayedSlot, getSlot(slot)) && displayedSlot.Host.IsAttached)
            {
                displayedSlot.Host.Detach();
                samplePlaybackDisabled.Value = true;
            }
        }

        public void SyncTime(double targetTimeMs, bool isPlaying, bool isScrubbing = false, bool isSeek = false, double playbackRate = 1.0)
        {
            if (!isPlaying || isScrubbing)
                samplePlaybackDisabled.Value = true;

            if (IsDisplayedSlotActive)
                displayedSlot!.Host.SyncTime(targetTimeMs, isPlaying, isScrubbing, isSeek, playbackRate);
        }

        public void ClearSlot(PreviewSlot slot)
        {
            nextSlotGeneration(slot);

            if (stagedSlot != null && stagedSlot.Slot == slot)
                discardStagedSlot(invokeCancelled: true);

            var existing = getSlot(slot);
            if (existing == null)
                return;

            setSlot(slot, null);

            existing.Host.Detach();

            if (ReferenceEquals(displayedSlot, existing))
            {
                samplePlaybackDisabled.Value = true;
                rulesetContainer?.Remove(existing.Container, disposeImmediately: false);
                displayedSlot = null;
            }

            disposeAsync(existing.Container);
        }

        /// <summary>
        /// Tearing down a whole DrawableRuleset tree takes several ms; queue it for async disposal (as removed children are)
        /// instead of disposing on the update thread.
        /// </summary>
        private void disposeAsync(Drawable container)
        {
            if (container.Parent != null)
                return;

            if (IsDisposed)
            {
                container.Dispose();
                return;
            }

            disposalContainer.Add(container);
            disposalContainer.Clear(disposeChildren: true);
        }

        public void ClearRuleset()
        {
            ClearSlot(PreviewSlot.Main);
            ClearSlot(PreviewSlot.Original);
            activeSlot = PreviewSlot.Main;
            samplePlaybackDisabled.Value = true;
            rulesetContainer?.Clear(disposeChildren: true);
            stagingContainer?.Clear(disposeChildren: true);
        }

        private sealed partial class PreviewRulesetHost : CompositeDrawable, ISamplePlaybackDisabler
        {
            private const double seek_preroll_ms = 1200;
            private const double continuous_step_threshold_ms = 400;
            private const double playback_jump_mute_threshold_ms = 120;
            private const int max_catchup_frames_before_snap = 6;
            private const double waiting_frame_caught_up_tolerance_ms = 60;
            private const double playback_lag_snap_threshold_ms = 150;

            private readonly DrawableRuleset drawableRuleset;
            private readonly Score? autoplayScore;
            private readonly Action<bool> setSamplePlaybackDisabled;
            private readonly BindableBool hostSamplePlaybackDisabled = new BindableBool(true);
            private readonly ManualClock hostManualClock = new ManualClock();
            private readonly FramedClock hostFramedClock;
            private readonly BindableDouble stopMuteVolume = new BindableDouble(0);

            public IBindable<bool> SamplePlaybackDisabled => hostSamplePlaybackDisabled;

            private IBindable<bool>? catchingUpBindable;
            private double? pendingPrerollTarget;
            private int prerollDelayFrames;
            private int catchUpFrames;
            private bool snapOnNextFrame;
            private bool targetPlaying;
            private bool isScrubbing;
            private bool isCatchingUpFromSeek;
            private bool stopMuted;
            private bool isAttached;

            public bool IsAttached => isAttached;
            public bool IsStopMuted => stopMuted;
            public double DisplayedTimeMs => drawableRuleset.FrameStableClock?.CurrentTime ?? double.NaN;
            public Exception? LoadException { get; private set; }

            public bool IsCaughtUp
            {
                get
                {
                    if (pendingPrerollTarget.HasValue || isScrubbing || isCatchingUpFromSeek || snapOnNextFrame)
                        return false;

                    if (!drawableRuleset.IsLoaded || drawableRuleset.FrameStableClock == null)
                        return true;

                    double diff = Math.Abs(drawableRuleset.FrameStableClock.CurrentTime - hostManualClock.CurrentTime);
                    return diff < 1.0
                           || (drawableRuleset.FrameStableClock.WaitingOnFrames.Value
                               && !drawableRuleset.FrameStableClock.IsCatchingUp.Value
                               && diff <= waiting_frame_caught_up_tolerance_ms);
                }
            }

            public bool IsReadyForDisplay
            {
                get
                {
                    if (IsCaughtUp)
                        return true;

                    return !pendingPrerollTarget.HasValue
                           && !isScrubbing
                           && !snapOnNextFrame
                           && drawableRuleset.IsLoaded
                           && drawableRuleset.FrameStableClock != null
                           && drawableRuleset.FrameStableClock.WaitingOnFrames.Value
                           && !drawableRuleset.FrameStableClock.IsCatchingUp.Value;
                }
            }

            public override bool PropagatePositionalInputSubTree => false;
            public override bool PropagateNonPositionalInputSubTree => false;

            public PreviewRulesetHost(
                DrawableRuleset drawableRuleset,
                Score? autoplayScore,
                double initialTimeMs,
                bool isPlaying,
                double playbackRate,
                Action<bool> setSamplePlaybackDisabled)
            {
                this.drawableRuleset = drawableRuleset;
                this.autoplayScore = autoplayScore;
                this.setSamplePlaybackDisabled = setSamplePlaybackDisabled;
                targetPlaying = isPlaying;

                hostManualClock.Rate = playbackRate;
                hostFramedClock = new FramedClock(hostManualClock);

                if (autoplayScore != null)
                {
                    hostManualClock.CurrentTime = computePrerollStart(initialTimeMs);
                    pendingPrerollTarget = initialTimeMs;
                    prerollDelayFrames = 1;
                    isCatchingUpFromSeek = true;
                }
                else
                {
                    hostManualClock.CurrentTime = initialTimeMs;
                    isCatchingUpFromSeek = false;
                }

                RelativeSizeAxes = Axes.Both;
                Clock = hostFramedClock;
                ProcessCustomClock = true;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                try
                {
                    LoadComponent(drawableRuleset);
                    InternalChild = drawableRuleset;

                    // Like Player.PrepareReplay(): set the replay during async load, so the replay handler's frame sort stays off the update thread.
                    if (autoplayScore != null)
                        drawableRuleset.SetReplayScore(autoplayScore);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    LoadException = ex;
                }
            }

            public void Attach()
            {
                if (stopMuted)
                {
                    stopMuted = false;
                    drawableRuleset.Audio.RemoveAdjustment(AdjustableProperty.Volume, stopMuteVolume);
                }

                if (catchingUpBindable == null && drawableRuleset.IsLoaded && drawableRuleset.FrameStableClock != null)
                {
                    catchingUpBindable = drawableRuleset.FrameStableClock.IsCatchingUp.GetBoundCopy();
                    catchingUpBindable.BindValueChanged(_ => updateSamplePlaybackDisabled());
                }

                if (autoplayScore != null && drawableRuleset.IsLoaded)
                {
                    var cursor = drawableRuleset.Playfield.Cursor;
                    if (cursor != null)
                    {
                        cursor.Show();
                        if (cursor.IsLoaded)
                            cursor.FinishTransforms(true);
                    }
                }

                isAttached = true;
                updateSamplePlaybackDisabled();
                hostSamplePlaybackDisabled.TriggerChange();
            }

            public void Detach()
            {
                isAttached = false;
                targetPlaying = false;
                hostManualClock.IsRunning = false;
                catchingUpBindable?.UnbindAll();
                catchingUpBindable = null;
                hostSamplePlaybackDisabled.Value = true;
                StopAllSamples();
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                if (LoadException != null)
                    return;

                drawableRuleset.FrameStablePlayback = false;
                drawableRuleset.Playfield.DisplayJudgements.Value = false;

                if (autoplayScore != null)
                {
                    var cursor = drawableRuleset.Playfield.Cursor;
                    if (cursor != null)
                    {
                        cursor.Show();

                        if (cursor.IsLoaded)
                            cursor.FinishTransforms(true);
                        else
                            cursor.OnLoadComplete += static c => c.FinishTransforms(true);
                    }
                }
                else if (drawableRuleset.Playfield.Cursor != null)
                    drawableRuleset.Playfield.Cursor.Alpha = 0;

                if (drawableRuleset.FrameStableClock != null)
                {
                    catchingUpBindable = drawableRuleset.FrameStableClock.IsCatchingUp.GetBoundCopy();
                    catchingUpBindable.BindValueChanged(_ => updateSamplePlaybackDisabled());
                }

                updateSamplePlaybackDisabled();
            }

            public void SyncTime(double targetTimeMs, bool isPlaying, bool scrubbing, bool isSeek, double playbackRate)
            {
                if (!double.IsFinite(targetTimeMs))
                    return;

                bool wasScrubbing = isScrubbing;
                targetPlaying = isPlaying;
                isScrubbing = scrubbing;

                if (double.IsFinite(playbackRate) && playbackRate > 0.05)
                    hostManualClock.Rate = playbackRate;

                if (autoplayScore == null)
                {
                    hostManualClock.CurrentTime = targetTimeMs;
                    hostManualClock.IsRunning = isPlaying && !scrubbing;
                    isCatchingUpFromSeek = false;
                    updateSamplePlaybackDisabled();
                    return;
                }

                // While actively scrubbing, jump directly without frame-stable catch-up so dragging stays instant.
                if (scrubbing)
                {
                    pendingPrerollTarget = null;
                    isCatchingUpFromSeek = true;
                    drawableRuleset.FrameStablePlayback = false;
                    hostManualClock.CurrentTime = targetTimeMs;
                    hostManualClock.IsRunning = false;
                    updateSamplePlaybackDisabled();
                    return;
                }

                // On scrub release, run a single capped preroll so the settled frame/resumed playback has valid autoplay state.
                if (wasScrubbing)
                {
                    beginPrerollSeek(targetTimeMs);
                    return;
                }

                if (pendingPrerollTarget.HasValue)
                {
                    pendingPrerollTarget = targetTimeMs;
                    hostManualClock.CurrentTime = computePrerollStart(targetTimeMs);
                    isCatchingUpFromSeek = true;
                    updateSamplePlaybackDisabled();
                    return;
                }

                double delta = targetTimeMs - hostManualClock.CurrentTime;

                if (delta >= 0 && delta <= continuous_step_threshold_ms)
                {
                    if (isSeek || delta > playback_jump_mute_threshold_ms)
                        isCatchingUpFromSeek = true;

                    drawableRuleset.FrameStablePlayback = true;
                    hostManualClock.CurrentTime = targetTimeMs;

                    bool behind = !drawableRuleset.IsLoaded
                                  || drawableRuleset.FrameStableClock == null
                                  || Math.Abs(drawableRuleset.FrameStableClock.CurrentTime - targetTimeMs) > 0.5;
                    hostManualClock.IsRunning = isPlaying || behind;
                    updateSamplePlaybackDisabled();
                }
                else
                {
                    beginPrerollSeek(targetTimeMs);
                }
            }

            public void StopAllSamples()
            {
                hostSamplePlaybackDisabled.Value = true;

                if (isAttached)
                    setSamplePlaybackDisabled(true);

                if (drawableRuleset.IsLoaded && drawableRuleset.Playfield?.HitObjectContainer != null)
                {
                    foreach (var hitObject in drawableRuleset.Playfield.HitObjectContainer.AliveObjects)
                        hitObject.StopAllSamples();
                }

                // Silence the mixer immediately so already-started non-looping hitsounds cut off cleanly on hide/clear.
                if (!stopMuted)
                {
                    stopMuted = true;
                    drawableRuleset.Audio.AddAdjustment(AdjustableProperty.Volume, stopMuteVolume);
                }
            }

            protected override void Update()
            {
                base.Update();

                if (autoplayScore == null || isScrubbing)
                    return;

                if (pendingPrerollTarget.HasValue)
                {
                    if (prerollDelayFrames > 0)
                    {
                        prerollDelayFrames--;
                        updateSamplePlaybackDisabled();
                        return;
                    }

                    double target = pendingPrerollTarget.Value;
                    pendingPrerollTarget = null;
                    isCatchingUpFromSeek = true;
                    catchUpFrames = 0;
                    snapOnNextFrame = false;
                    drawableRuleset.FrameStablePlayback = true;
                    hostManualClock.CurrentTime = target;
                    hostManualClock.IsRunning = true;
                    // Process framed clock immediately so FrameStabilityContainer starts catching up on this frame.
                    hostFramedClock.ProcessFrame();
                    updateSamplePlaybackDisabled();
                    return;
                }

                if (snapOnNextFrame)
                {
                    snapOnNextFrame = false;
                    drawableRuleset.FrameStablePlayback = false;
                    hostFramedClock.ProcessFrame();
                    updateSamplePlaybackDisabled();
                }
            }

            protected override void UpdateAfterChildren()
            {
                base.UpdateAfterChildren();

                if (autoplayScore == null || isScrubbing || pendingPrerollTarget.HasValue)
                {
                    updateSamplePlaybackDisabled();
                    return;
                }

                if (!drawableRuleset.IsLoaded || drawableRuleset.FrameStableClock == null)
                    return;

                // Restore frame-stable playback immediately after a single-frame catch-up snap.
                if (!drawableRuleset.FrameStablePlayback)
                    drawableRuleset.FrameStablePlayback = true;

                double diff = Math.Abs(drawableRuleset.FrameStableClock.CurrentTime - hostManualClock.CurrentTime);
                bool waitingOnReplayFrame = drawableRuleset.FrameStableClock.WaitingOnFrames.Value;
                bool clockCatchingUp = drawableRuleset.FrameStableClock.IsCatchingUp.Value;

                bool caughtUp = diff < 1.0
                                || (waitingOnReplayFrame && !clockCatchingUp && diff <= waiting_frame_caught_up_tolerance_ms);

                if (caughtUp)
                {
                    isCatchingUpFromSeek = false;
                    catchUpFrames = 0;

                    if (!targetPlaying)
                        hostManualClock.IsRunning = false;
                }
                else if (isCatchingUpFromSeek || (targetPlaying && (clockCatchingUp || diff > playback_lag_snap_threshold_ms)))
                {
                    // FrameStabilityContainer aborts its catch-up loop on mid-frame autoplay key holds (inImportantSection),
                    // which can prevent catch-up from ever completing while the clock keeps advancing (especially with DT).
                    // Snap via one muted non-frame-stable frame so hitsounds never stay permanently stuck off.
                    if (++catchUpFrames >= max_catchup_frames_before_snap)
                    {
                        isCatchingUpFromSeek = true;
                        catchUpFrames = 0;
                        snapOnNextFrame = true;
                    }
                }
                else
                {
                    catchUpFrames = 0;
                }

                updateSamplePlaybackDisabled();
            }

            private void beginPrerollSeek(double targetTimeMs)
            {
                drawableRuleset.FrameStablePlayback = false;
                hostManualClock.CurrentTime = computePrerollStart(targetTimeMs);
                hostManualClock.IsRunning = false;
                pendingPrerollTarget = targetTimeMs;
                prerollDelayFrames = 1;
                catchUpFrames = 0;
                snapOnNextFrame = false;
                isCatchingUpFromSeek = true;
                updateSamplePlaybackDisabled();
            }

            private double computePrerollStart(double targetTimeMs)
            {
                if (!double.IsFinite(targetTimeMs))
                    return 0;

                double gameplayStart = drawableRuleset.GameplayStartTime;
                double rawPreroll = targetTimeMs - seek_preroll_ms;

                if (!double.IsFinite(gameplayStart))
                    return rawPreroll;

                return Math.Min(targetTimeMs, Math.Max(gameplayStart, rawPreroll));
            }

            private void updateSamplePlaybackDisabled()
            {
                if (!isAttached)
                {
                    hostSamplePlaybackDisabled.Value = true;
                    return;
                }

                bool isClockCatchingUp = !drawableRuleset.IsLoaded
                                         || drawableRuleset.FrameStableClock == null
                                         || drawableRuleset.FrameStableClock.IsCatchingUp.Value;

                bool disabled = stopMuted
                                || !targetPlaying
                                || isScrubbing
                                || pendingPrerollTarget.HasValue
                                || isCatchingUpFromSeek
                                || snapOnNextFrame
                                || isClockCatchingUp;

                hostSamplePlaybackDisabled.Value = disabled;
                setSamplePlaybackDisabled(disabled);
            }

            protected override void Dispose(bool isDisposing)
            {
                isAttached = false;
                catchingUpBindable?.UnbindAll();
                catchingUpBindable = null;

                if (stopMuted)
                    drawableRuleset.Audio.RemoveAdjustment(AdjustableProperty.Volume, stopMuteVolume);

                if (drawableRuleset.Parent == null)
                    drawableRuleset.Dispose();

                base.Dispose(isDisposing);
            }
        }
    }
}
