// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Graphics;
using osu.Framework.Layout;
using osu.Game.Utils;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Rulesets.Mods
{
    public abstract partial class ModFlashlight
    {
        /// <summary>
        /// Patchsu (0012): the gameplay time ranges the flashlight is shown in (gimmick sections), or null to always show it.
        /// Each fades in over <c>FadeIn</c> milliseconds from its start, or shortly before its start for 0.
        /// </summary>
        public IReadOnlyList<(Period Period, double FadeIn)>? ActivePeriods { get; set; }

        /// <summary>
        /// Patchsu (0012): changes of a multiplier on top of <see cref="SizeMultiplier"/> (gimmick sections), in time order:
        /// from <c>Time</c> on, it goes to <c>Multiplier</c> over <c>Duration</c> milliseconds.
        /// </summary>
        public IReadOnlyList<(double Time, float Multiplier, double Duration)>? SizeChanges { get; set; }

        /// <summary>
        /// Patchsu (0012): opacity multiplier for the flashlight overlay (used by the gimmick editor preview).
        /// </summary>
        public float OverlayAlpha { get; set; } = 1;

        /// <summary>
        /// Patchsu (0012): whether the flashlight is running inside the gimmick editor preview, allowing dynamic schedule updates.
        /// </summary>
        public bool EditorPreviewMode { get; set; }
    }

    public abstract partial class ModFlashlight<T>
    {
        public abstract partial class Flashlight
        {
            protected bool EditorPreviewMode { get; private set; }
            private float overlayAlpha = 1;

            private IReadOnlyList<(Period Period, double FadeIn)>? activePeriods;
            private IReadOnlyList<(double Time, float Multiplier, double Duration)>? sizeChanges;

            private const double active_period_fade_duration = 200;

            private float sizeScale
            {
                get => sizeScaleValue;
                set
                {
                    if (sizeScaleValue == value) return;

                    sizeScaleValue = value;
                    Invalidate(Invalidation.DrawNode);
                }
            }

            private float sizeScaleValue = 1;

            private void initGimmick(ModFlashlight modFlashlight)
            {
                EditorPreviewMode = modFlashlight.EditorPreviewMode;
                overlayAlpha = modFlashlight.OverlayAlpha;
                activePeriods = modFlashlight.ActivePeriods;
                sizeChanges = modFlashlight.SizeChanges;
            }

            private void onGimmickLoadComplete()
            {
                if (overlayAlpha != 1)
                    Colour = new Color4(0, 0, 0, overlayAlpha);

                if (EditorPreviewMode)
                    FlashlightSize = new Vector2(0, GetSize());
                else
                    UpdateFlashlightSize(GetSize());

                applyGimmickSchedule();
            }

            public void UpdateGimmickSchedule(IReadOnlyList<(Period Period, double FadeIn)>? newActivePeriods,
                                              IReadOnlyList<(double Time, float Multiplier, double Duration)>? newSizeChanges)
            {
                activePeriods = newActivePeriods;
                sizeChanges = newSizeChanges;

                if (IsLoaded)
                    applyGimmickSchedule();
            }

            private void applyGimmickSchedule()
            {
                if (EditorPreviewMode)
                {
                    ClearTransforms(false, nameof(Alpha));
                    ClearTransforms(false, nameof(sizeScale));
                    sizeScale = 1;

                    if (activePeriods == null || activePeriods.Count == 0)
                    {
                        Alpha = 0;
                        return;
                    }
                }

                if (activePeriods != null)
                {
                    // fully shown when the period starts, faded out right after it ends. Fades are shortened to half the gap between periods, so they never overlap.
                    Alpha = 0;

                    for (int i = 0; i < activePeriods.Count; i++)
                    {
                        var (period, fadeIn) = activePeriods[i];

                        if (period.Start == double.MinValue)
                            Alpha = 1;
                        else
                        {
                            double fade = fadeIn > 0 ? fadeIn : Math.Min(active_period_fade_duration, i > 0 ? (period.Start - activePeriods[i - 1].Period.End) / 2 : active_period_fade_duration);

                            using (BeginAbsoluteSequence(fadeIn > 0 ? period.Start : period.Start - fade))
                                this.FadeIn(fade);
                        }

                        if (period.End != double.MaxValue)
                        {
                            using (BeginAbsoluteSequence(period.End))
                                this.FadeOut(Math.Min(active_period_fade_duration, i < activePeriods.Count - 1 ? (activePeriods[i + 1].Period.Start - period.End) / 2 : active_period_fade_duration));
                        }
                    }
                }

                if (sizeChanges != null)
                {
                    foreach (var (time, multiplier, duration) in sizeChanges)
                    {
                        using (BeginAbsoluteSequence(time))
                            this.TransformTo(nameof(sizeScale), multiplier, duration);
                    }
                }
            }
        }
    }
}
