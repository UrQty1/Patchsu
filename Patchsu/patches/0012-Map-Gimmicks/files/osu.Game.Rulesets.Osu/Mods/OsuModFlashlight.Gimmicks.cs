// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Graphics;
using osu.Framework.Utils;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Replays;
using osu.Game.Rulesets.Osu.UI;
using osu.Game.Rulesets.UI;
using osu.Game.Utils;
using osuTK;

namespace osu.Game.Rulesets.Osu.Mods
{
    public partial class OsuModFlashlight
    {
        public override void ApplyToDrawableRuleset(DrawableRuleset<OsuHitObject> drawableRuleset)
        {
            base.ApplyToDrawableRuleset(drawableRuleset);
            flashlight.PreviewDrawableRuleset = EditorPreviewMode ? drawableRuleset : null;
        }

        /// <summary>
        /// Patchsu (0012): updates the flashlight's gimmick schedule in place (used by the gimmick editor preview).
        /// </summary>
        public void UpdateGimmickSchedule(IReadOnlyList<(Period Period, double FadeIn)>? activePeriods,
                                          IReadOnlyList<(double Time, float Multiplier, double Duration)>? sizeChanges)
        {
            ActivePeriods = activePeriods;
            SizeChanges = sizeChanges;
            flashlight?.UpdateGimmickSchedule(activePeriods, sizeChanges);
        }

        private partial class OsuFlashlight
        {
            internal DrawableRuleset<OsuHitObject>? PreviewDrawableRuleset;
            private bool hasPreviewPosition;

            protected override void Update()
            {
                base.Update();

                if (!EditorPreviewMode || PreviewDrawableRuleset == null || Alpha <= 0)
                    return;

                if (activeSlider != null && (!activeSlider.IsInUse || Time.Current < activeSlider.HitObject.StartTime || Time.Current > activeSlider.HitObject.EndTime))
                {
                    activeSlider = null;
                    FlashlightDim = 0;
                }

                Vector2 playfieldPosition = sampleAutoplayCursorPosition(Time.Current);
                Vector2 destination = ToLocalSpace(PreviewDrawableRuleset.Playfield.GamefieldToScreenSpace(playfieldPosition));

                double elapsed = Math.Abs(Clock.ElapsedFrameTime);

                if (!hasPreviewPosition || elapsed == 0 || elapsed > followDelay)
                {
                    FlashlightPosition = destination;
                    hasPreviewPosition = true;
                }
                else
                {
                    FlashlightPosition = Interpolation.ValueAt(elapsed, FlashlightPosition, destination, 0, followDelay, Easing.Out);
                }
            }

            private Vector2 sampleAutoplayCursorPosition(double time)
            {
                var frames = PreviewDrawableRuleset?.ReplayScore?.Replay.Frames;
                if (frames == null || frames.Count == 0)
                    return OsuPlayfield.BASE_SIZE / 2;

                if (time <= frames[0].Time)
                    return ((OsuReplayFrame)frames[0]).Position;

                int last = frames.Count - 1;
                if (time >= frames[last].Time)
                    return ((OsuReplayFrame)frames[last]).Position;

                int lo = 0;
                int hi = last;

                while (lo + 1 < hi)
                {
                    int mid = lo + ((hi - lo) >> 1);
                    if (frames[mid].Time <= time)
                        lo = mid;
                    else
                        hi = mid;
                }

                var start = (OsuReplayFrame)frames[lo];
                var end = (OsuReplayFrame)frames[hi];

                if (end.Time <= start.Time)
                    return end.Position;

                return Interpolation.ValueAt(time, start.Position, end.Position, start.Time, end.Time);
            }
        }
    }
}
