// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.UI;
using osuTK;

namespace osu.Game.Screens.Play.HUD
{
    public partial class ModDisplay
    {
        private const double gimmick_slide_duration = 250;
        private const float gimmick_slide_offset = 40;

        private bool suppressDisplayReset;
        private bool gimmickAnimationsEnabled;
        private Container? departingContainer;
        private readonly HashSet<Mod> activeBlinkingMods = new HashSet<Mod>();
        private readonly List<Mod> orderedTargetBuffer = new List<Mod>();
        private readonly List<ModIcon> removedIconsBuffer = new List<ModIcon>();

        internal int DepartingIconCount => departingContainer?.Count ?? 0;

        private void onCurrentChanged(ValueChangedEvent<IReadOnlyList<Mod>> mods)
        {
            if (suppressDisplayReset)
                return;

            departingContainer?.Clear();
            activeBlinkingMods.Clear();
            updateDisplay(mods);
        }

        /// <summary>
        /// Patchsu (0012): enables smooth layout reflow and slide-in/slide-out transitions for gimmick mod changes.
        /// </summary>
        internal void EnableGimmickAnimations()
        {
            if (gimmickAnimationsEnabled)
                return;

            gimmickAnimationsEnabled = true;

            iconsContainer.LayoutDuration = (float)gimmick_slide_duration;
            iconsContainer.LayoutEasing = Easing.OutQuint;
            iconsContainer.AutoSizeDuration = (float)gimmick_slide_duration;
            iconsContainer.AutoSizeEasing = Easing.OutQuint;

            departingContainer = new Container
            {
                RelativeSizeAxes = Axes.Both,
                BypassAutoSizeAxes = Axes.Both,
                Depth = 1,
            };

            AddInternal(departingContainer);
        }

        /// <summary>
        /// Patchsu (0012): updates displayed mods incrementally, sliding added icons in and removed icons out,
        /// and pulsing icons in <paramref name="transitioningMods"/>.
        /// </summary>
        internal void TransitionMods(IReadOnlyList<Mod> targetMods, IReadOnlySet<Mod>? transitioningMods, bool animate)
        {
            if (!IsLoaded)
            {
                if (!ReferenceEquals(Current.Value, targetMods))
                    Current.Value = targetMods;
                return;
            }

            if (!gimmickAnimationsEnabled)
                EnableGimmickAnimations();

            if (!ReferenceEquals(Current.Value, targetMods))
            {
                suppressDisplayReset = true;
                Current.Value = targetMods;
                suppressDisplayReset = false;
            }

            orderedTargetBuffer.Clear();
            foreach (Mod mod in targetMods.AsOrdered())
                orderedTargetBuffer.Add(mod);

            if (!animate)
            {
                departingContainer?.Clear();
                activeBlinkingMods.Clear();

                removedIconsBuffer.Clear();
                foreach (var icon in iconsContainer)
                {
                    if (icon.Mod is not Mod mod || !containsRef(orderedTargetBuffer, mod))
                        removedIconsBuffer.Add(icon);
                }

                for (int i = 0; i < removedIconsBuffer.Count; i++)
                    iconsContainer.Remove(removedIconsBuffer[i], true);

                for (int i = 0; i < orderedTargetBuffer.Count; i++)
                {
                    var mod = orderedTargetBuffer[i];
                    var icon = findIcon(mod);

                    if (icon == null)
                    {
                        icon = new ModIcon(mod, showExtendedInformation: showExtendedInformation) { Scale = new Vector2(MOD_ICON_SCALE) };
                        iconsContainer.Add(icon);
                    }

                    iconsContainer.SetLayoutPosition(icon, i);
                    icon.ClearTransforms(targetMember: nameof(Alpha));

                    if (transitioningMods != null && transitioningMods.Contains(mod))
                    {
                        activeBlinkingMods.Add(mod);
                        startBlink(icon);
                    }
                    else
                        icon.Alpha = 1;
                }

                iconsContainer.FinishTransforms(false);
                return;
            }

            // 1. Slide out icons whose mods are no longer present.
            removedIconsBuffer.Clear();
            foreach (var icon in iconsContainer)
            {
                if (icon.Mod is not Mod mod || !containsRef(orderedTargetBuffer, mod))
                    removedIconsBuffer.Add(icon);
            }

            if (removedIconsBuffer.Count > 0)
            {
                float oldContainerWidth = iconsContainer.DrawWidth;

                for (int i = 0; i < removedIconsBuffer.Count; i++)
                {
                    var icon = removedIconsBuffer[i];
                    Vector2 oldPos = icon.Position;

                    if (icon.Mod is Mod removedMod)
                        activeBlinkingMods.Remove(removedMod);

                    iconsContainer.Remove(icon, false);
                    icon.ClearTransforms();

                    // Anchor to TopRight so the departing icon keeps its exact screen position while iconsContainer shrinks.
                    icon.Anchor = Anchor.TopRight;
                    icon.Origin = Anchor.TopLeft;
                    icon.Position = new Vector2(oldPos.X - oldContainerWidth, oldPos.Y);

                    departingContainer!.Add(icon);
                    icon.MoveToX(icon.X + gimmick_slide_offset, gimmick_slide_duration, Easing.OutQuint)
                        .FadeOut(gimmick_slide_duration, Easing.OutQuint)
                        .Expire();
                }
            }

            // 2. Sync layout order, slide in newly added icons, and update blinking state.
            float slideInStartX = iconsContainer.DrawWidth + gimmick_slide_offset;

            for (int i = 0; i < orderedTargetBuffer.Count; i++)
            {
                var mod = orderedTargetBuffer[i];
                bool shouldBlink = transitioningMods != null && transitioningMods.Contains(mod);
                var existing = findIcon(mod);

                if (existing != null)
                {
                    iconsContainer.SetLayoutPosition(existing, i);

                    bool wasBlinking = activeBlinkingMods.Contains(mod);
                    if (shouldBlink && !wasBlinking)
                    {
                        activeBlinkingMods.Add(mod);
                        startBlink(existing);
                    }
                    else if (!shouldBlink && wasBlinking)
                    {
                        activeBlinkingMods.Remove(mod);
                        existing.ClearTransforms(targetMember: nameof(Alpha));
                        existing.FadeTo(1, 150, Easing.OutQuint);
                    }
                }
                else
                {
                    if (shouldBlink)
                        activeBlinkingMods.Add(mod);

                    var addedIcon = new ModIcon(mod, showExtendedInformation: showExtendedInformation)
                    {
                        Scale = new Vector2(MOD_ICON_SCALE),
                        Alpha = 0,
                        Position = new Vector2(slideInStartX, 0),
                    };

                    iconsContainer.Add(addedIcon);
                    iconsContainer.SetLayoutPosition(addedIcon, i);

                    var capturedMod = mod;
                    addedIcon.OnLoadComplete += loaded =>
                    {
                        if (loaded is not ModIcon modIcon)
                            return;

                        var fade = modIcon.FadeIn(gimmick_slide_duration, Easing.OutQuint);
                        if (activeBlinkingMods.Contains(capturedMod))
                            fade.Then().FadeTo(0.45f, 350, Easing.InOutSine).Then().FadeTo(0.95f, 350, Easing.InOutSine).Loop();
                    };
                }
            }
        }

        /// <summary>
        /// Patchsu (0012): pulses icons for mods that are about to activate or deactivate in an upcoming gimmick section.
        /// Pass null to restore all icons to full opacity.
        /// </summary>
        internal void SetTransitioningMods(IReadOnlySet<Mod>? transitioningMods)
        {
            activeBlinkingMods.Clear();

            foreach (var icon in iconsContainer)
            {
                icon.ClearTransforms(targetMember: nameof(Alpha));

                if (transitioningMods != null && icon.Mod is Mod mod && transitioningMods.Contains(mod))
                {
                    activeBlinkingMods.Add(mod);
                    startBlink(icon);
                }
                else
                    icon.FadeTo(1, 150, Easing.OutQuint);
            }
        }

        private static void startBlink(ModIcon icon)
        {
            icon.ClearTransforms(targetMember: nameof(Alpha));
            icon.FadeTo(0.45f, 350, Easing.InOutSine).Then().FadeTo(0.95f, 350, Easing.InOutSine).Loop();
        }

        private ModIcon? findIcon(Mod target)
        {
            foreach (var icon in iconsContainer)
            {
                if (ReferenceEquals(icon.Mod, target))
                    return icon;
            }

            return null;
        }

        private static bool containsRef(List<Mod> list, Mod target)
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
