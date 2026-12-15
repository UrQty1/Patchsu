//Created for Patchsu. Not affiliated with ppy Pty Ltd
// Copyright (c) 2026 Ritsu contributors. Licensed under the MIT Licence.

using System.Collections.Generic;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.Audio;
using osu.Game.Graphics;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Objects;
using osuTK;

namespace osu.Game.Rulesets.Osu.Mods
{
    public class OsuModReversedSliders : OsuModBeatmapVariant
    {
        public override string Name => "Reversed Sliders";
        public override ModType Type => ModType.DifficultyIncrease;
        public override IconUsage? Icon => OsuIcon.ModReversedSliders;
        public override string Acronym => "RS";
        public override LocalisableString Description => "Reverse non-repeating sliders.";

        protected override void ApplyVariant(OsuBeatmap beatmap)
        {
            var vertices = new List<Vector2>();
            var reversed = new List<Vector2>();
            var hitObjects = beatmap.HitObjects;

            for (int i = 0; i < hitObjects.Count; i++)
            {
                if (hitObjects[i] is not Slider slider)
                    continue;

                if (slider.RepeatCount != 0 || !slider.Path.HasValidLengthForPlacement)
                    continue;

                double length = slider.Path.Distance;
                slider.Path.GetPathToProgress(vertices, 0, 1);

                reversed.Clear();
                int lastIndex = vertices.Count - 1;
                Vector2 tail = vertices[lastIndex];
                reversed.Add(vertices[lastIndex] - tail);
                for (int j = lastIndex - 1; j >= 0; j--)
                {
                    if (vertices[j] != vertices[j + 1])
                        reversed.Add(vertices[j] - tail);
                }

                if (reversed.Count < 2)
                    continue;

                slider.Position += tail;
                slider.Path = new SliderPath(PathType.LINEAR, reversed.ToArray(), length);

                var nodeSamples = slider.NodeSamples;
                var reversedSamples = new List<IList<HitSampleInfo>>(nodeSamples.Count);
                for (int j = nodeSamples.Count - 1; j >= 0; j--)
                    reversedSamples.Add(nodeSamples[j]);
                slider.NodeSamples = reversedSamples;
            }
        }
    }
}
