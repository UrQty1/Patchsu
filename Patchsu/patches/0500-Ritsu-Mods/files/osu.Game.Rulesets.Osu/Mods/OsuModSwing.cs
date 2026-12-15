//Created for Patchsu. Not affiliated with ppy Pty Ltd
// Copyright (c) 2026 Ritsu contributors. Licensed under the MIT Licence.

using System;
using osu.Framework.Localisation;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Objects;

namespace osu.Game.Rulesets.Osu.Mods
{
    public class OsuModSwing : OsuModBeatmapVariant
    {
        public override string Name => "Swing";
        public override ModType Type => ModType.System;
        public override bool UserPlayable => false;
        public override string Acronym => "SWG";
        public override LocalisableString Description => "Shift straight eighth-note pairs to a swing rhythm.";

        protected override void ApplyVariant(OsuBeatmap beatmap)
        {
            PrepareSliderDurations(beatmap);
            var objects = beatmap.HitObjects;
            for (int i = 0; i + 1 < objects.Count; i++)
            {
                if (objects[i] is not HitCircle first || objects[i + 1] is not HitCircle second)
                    continue;

                if (i > 0 && objects[i - 1].GetEndTime() > first.StartTime)
                    continue;

                var timing = beatmap.ControlPointInfo.TimingPointAt(first.StartTime);
                double beatLength = timing.BeatLength;
                double offset = first.StartTime - timing.Time;
                if (Math.Abs(offset - Math.Round(offset / beatLength) * beatLength) > 1 || Math.Abs(second.StartTime - first.StartTime - beatLength / 2) > 1)
                    continue;

                double target = first.StartTime + beatLength * 2 / 3;
                if ((i + 2 < objects.Count && objects[i + 2].StartTime <= target)
                    || beatmap.ControlPointInfo.TimingPointAt(second.StartTime) != timing
                    || beatmap.ControlPointInfo.TimingPointAt(target) != timing)
                    continue;

                second.StartTime = target;
                i++;
            }
        }
    }
}
