//Created for Patchsu. Not affiliated with ppy Pty Ltd
// Copyright (c) 2026 Ritsu contributors. Licensed under the MIT Licence.

using System.Collections.Generic;
using osu.Framework.Localisation;
using osu.Game.Audio;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Objects;
using osuTK;

namespace osu.Game.Rulesets.Osu.Mods
{
    public class OsuModEcho : OsuModBeatmapVariant
    {
        public override string Name => "Echo";
        public override ModType Type => ModType.System;
        public override bool UserPlayable => false;
        public override string Acronym => "ECH";
        public override LocalisableString Description => "Add a quarter-beat echo after isolated circles.";

        protected override void ApplyVariant(OsuBeatmap beatmap)
        {
            PrepareSliderDurations(beatmap);
            var objects = beatmap.HitObjects;
            var echoes = new List<OsuHitObject>();
            for (int i = 0; i < objects.Count; i++)
            {
                if (!IsIsolatedCircle(beatmap, i) || FindAdjacentPosition(beatmap, i) is not Vector2 position)
                    continue;

                var source = objects[i];
                var timing = beatmap.ControlPointInfo.TimingPointAt(source.StartTime);
                double time = source.StartTime + timing.BeatLength / 4;
                if ((i + 1 < objects.Count && objects[i + 1].StartTime <= time) || beatmap.ControlPointInfo.TimingPointAt(time) != timing)
                    continue;

                var srcSamples = source.Samples;
                var samples = new List<HitSampleInfo>(srcSamples.Count);
                for (int j = 0; j < srcSamples.Count; j++)
                    samples.Add(srcSamples[j].With());

                echoes.Add(new HitCircle { StartTime = time, Position = position, Samples = samples });
            }

            if (echoes.Count > 0)
                beatmap.HitObjects = MergeByStartTime(objects, echoes);
        }
    }
}
