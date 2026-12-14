// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Graphics;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Screens.Edit;
using osuTK.Graphics;

namespace osu.Game.Rulesets.Osu.Mods
{
    /// <summary>
    /// Patchsu (0012): Synesthesia on the objects starting in its gimmick sections. Synesthesia's own, limited to those objects.
    /// </summary>
    public class GimmickSynesthesia : OsuModSynesthesia, IApplicableToBeatmap, IApplicableToDrawableHitObject, IGimmickSectionMod
    {
        public required Func<double, bool> ActiveAt { get; init; }

        private readonly OsuColour colours = new OsuColour();
        private IBeatmap? beatmap;

        void IApplicableToBeatmap.ApplyToBeatmap(IBeatmap beatmap) => this.beatmap = beatmap;

        void IApplicableToDrawableHitObject.ApplyToDrawableHitObject(DrawableHitObject d)
        {
            if (beatmap == null)
                return;

            Color4? timingBasedColour = null;

            d.HitObjectApplied += _ =>
            {
                double snapTime = d is DrawableSliderTail tail ? tail.Slider.GetEndTime() : d.HitObject.StartTime;
                timingBasedColour = BindableBeatDivisor.GetColourFor(beatmap.ControlPointInfo.GetClosestBeatDivisor(snapTime), colours);
            };

            d.OnUpdate += _ =>
            {
                if (timingBasedColour != null && BeatmapGimmicks.IsVisibilityActive(ActiveAt, d))
                    d.AccentColour.Value = timingBasedColour.Value;
            };
        }
    }
}
