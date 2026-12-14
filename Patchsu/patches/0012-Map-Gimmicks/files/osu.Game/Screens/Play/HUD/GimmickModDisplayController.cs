// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Screens.Play.HUD
{
    /// <summary>
    /// Patchsu (0012): drives <see cref="HUDOverlay.ModDisplay"/> around gimmick mod transitions:
    /// fades in 2.5s before a change, waits 500ms, then slides in incoming mods / blinks changing mods until gameplay activation,
    /// slides out deactivated mods on change, and holds for 2.5s before fading out.
    /// </summary>
    internal partial class GimmickModDisplayController : Drawable
    {
        /// <summary>
        /// Real-time lead-in and linger duration (ms) around a gimmick mod change.
        /// </summary>
        public const double MOD_CHANGE_WINDOW_MS = 2500;

        /// <summary>
        /// Real-time delay (ms) after the mod bar fades in before incoming mods slide in and changing mods begin blinking.
        /// </summary>
        public const double MOD_PREVIEW_DELAY_MS = 500;

        private const double mod_fade_duration = 200;
        private const double initial_mod_display_duration = 2000;

        private readonly GimmickGameplayTimeline timeline;
        private readonly ModDisplay modDisplay;
        private readonly IBindable<bool> replayLoaded = new BindableBool();

        [Resolved(CanBeNull = true)]
        private IGameplayClock? gameplayClock { get; set; }

        private readonly HashSet<Mod> transitioningMods = new HashSet<Mod>();
        private readonly List<Mod> previewBuffer = new List<Mod>();

        private int lastModIntervalIndex = int.MinValue;
        private bool lastModPreview;
        private bool hasInitialModSync;
        private bool modDisplayVisible;
        private IReadOnlyList<Mod> currentDisplayedMods = Array.Empty<Mod>();
        private double initialShowUntilUiTime;

        internal bool IsModDisplayVisible => modDisplayVisible;
        internal bool IsModPreviewActive => lastModPreview;
        internal int TransitioningModCount => transitioningMods.Count;

        public GimmickModDisplayController(GimmickGameplayTimeline timeline, ModDisplay modDisplay, IBindable<bool> replayLoaded)
        {
            this.timeline = timeline;
            this.modDisplay = modDisplay;
            this.replayLoaded.BindTo(replayLoaded);

            AlwaysPresent = true;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            modDisplay.EnableGimmickAnimations();
            initialShowUntilUiTime = Clock.CurrentTime + initial_mod_display_duration;

            replayLoaded.BindValueChanged(_ =>
            {
                hasInitialModSync = false;
                if (IsLoaded)
                    updateModDisplay(immediate: true);
            });

            updateModDisplay(immediate: true);
        }

        protected override void Update()
        {
            base.Update();
            updateModDisplay(immediate: false);
        }

        private void updateModDisplay(bool immediate)
        {
            double time = gameplayClock?.CurrentTime ?? Clock.CurrentTime;
            double rate = gameplayClock != null ? Math.Max(0.1, Math.Abs(gameplayClock.GetTrueGameplayRate())) : 1.0;

            double window = MOD_CHANGE_WINDOW_MS * rate;
            double previewThreshold = (MOD_CHANGE_WINDOW_MS - MOD_PREVIEW_DELAY_MS) * rate;

            int idx = timeline.GetDisplayModIntervalIndexAt(time);
            if (idx < 0)
                return;

            var changeTimes = timeline.DisplayModChangeTimes;
            double timeUntilNext = idx < changeTimes.Length ? changeTimes[idx] - time : double.PositiveInfinity;
            bool upcoming = timeUntilNext > 0 && timeUntilNext <= window;
            bool inPreview = upcoming && timeUntilNext <= previewThreshold;
            bool recent = idx > 0 && time >= changeTimes[idx - 1] && time - changeTimes[idx - 1] <= window;
            bool inChangeWindow = upcoming || recent;

            if (!hasInitialModSync || idx != lastModIntervalIndex || inPreview != lastModPreview)
            {
                lastModIntervalIndex = idx;
                lastModPreview = inPreview;

                var currentMods = timeline.DisplayModIntervals[idx].Mods;
                IReadOnlyList<Mod> targetMods;
                transitioningMods.Clear();

                if (inPreview && idx + 1 < timeline.DisplayModIntervals.Count)
                {
                    var nextMods = timeline.DisplayModIntervals[idx + 1].Mods;
                    previewBuffer.Clear();

                    // Keep currently active mods (blinking those about to deactivate at changeTime).
                    for (int i = 0; i < currentMods.Count; i++)
                    {
                        var mod = currentMods[i];
                        previewBuffer.Add(mod);

                        if (!containsMod(nextMods, mod))
                            transitioningMods.Add(mod);
                    }

                    // Append incoming mods so they slide in and blink before activating at changeTime.
                    for (int i = 0; i < nextMods.Count; i++)
                    {
                        var mod = nextMods[i];
                        if (!containsMod(currentMods, mod))
                        {
                            previewBuffer.Add(mod);
                            transitioningMods.Add(mod);
                        }
                    }

                    targetMods = previewBuffer.Count == currentMods.Count ? currentMods : previewBuffer.ToArray();
                }
                else
                {
                    targetMods = currentMods;
                }

                currentDisplayedMods = targetMods;
                modDisplay.TransitionMods(targetMods, transitioningMods.Count > 0 ? transitioningMods : null, animate: !immediate && hasInitialModSync);
            }

            if (replayLoaded.Value)
            {
                if (!hasInitialModSync || !modDisplayVisible)
                {
                    modDisplayVisible = true;
                    modDisplay.ClearTransforms();
                    modDisplay.FadeIn(immediate ? 0 : mod_fade_duration, HUDOverlay.FADE_EASING);
                }

                // Always visible while watching, so it stays expanded instead of squeezing together after every change.
                modDisplay.ExpansionMode = ExpansionMode.AlwaysExpanded;
                hasInitialModSync = true;
                return;
            }

            bool inInitialShow = Clock.CurrentTime < initialShowUntilUiTime;
            bool shouldShow = (inInitialShow && currentDisplayedMods.Count > 0) || inChangeWindow;

            if (!hasInitialModSync || shouldShow != modDisplayVisible)
            {
                modDisplayVisible = shouldShow;
                modDisplay.ClearTransforms();

                if (shouldShow)
                {
                    modDisplay.ExpansionMode = ExpansionMode.AlwaysExpanded;
                    modDisplay.FadeIn(immediate ? 0 : mod_fade_duration, HUDOverlay.FADE_EASING);
                }
                else
                {
                    // Contract only once it's hidden, so the icons never visibly squeeze together.
                    modDisplay.FadeOut(immediate ? 0 : mod_fade_duration, HUDOverlay.FADE_EASING)
                              .OnComplete(_ => modDisplay.ExpansionMode = ExpansionMode.ExpandOnHover);
                }
            }

            hasInitialModSync = true;
        }

        private static bool containsMod(IReadOnlyList<Mod> list, Mod target)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (ReferenceEquals(list[i], target))
                    return true;
            }

            return false;
        }
    }
}
