// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Objects;

namespace osu.Game.Rulesets.Osu.Mods
{
    public class OsuModPractice : ModPractice
    {
        private static readonly Type[] incompatible_mods = buildIncompatibleMods();

        private static Type[] buildIncompatibleMods()
        {
            var list = new List<Type> { typeof(OsuModTargetPractice) };

            if (System.Type.GetType(@"osu.Game.Rulesets.Osu.Mods.OsuModMafham, osu.Game.Rulesets.Osu") is Type mafham)
                list.Add(mafham);

            return list.ToArray();
        }

        public override Type[] IncompatibleMods => incompatible_mods;

        protected override HitObject? CloneForOffset(HitObject source, double timeOffset, bool forceNewCombo)
        {
            switch (source)
            {
                case HitCircle circle:
                    return new HitCircle
                    {
                        StartTime = circle.StartTime + timeOffset,
                        Position = circle.Position,
                        NewCombo = forceNewCombo || circle.NewCombo,
                        ComboOffset = forceNewCombo ? 0 : circle.ComboOffset,
                        Samples = circle.Samples, // The Samples setter copies the items into the clone's own bindable list.
                    };

                case Slider slider:
                    return new Slider
                    {
                        StartTime = slider.StartTime + timeOffset,
                        Position = slider.Position,
                        NewCombo = forceNewCombo || slider.NewCombo,
                        ComboOffset = forceNewCombo ? 0 : slider.ComboOffset,
                        Path = slider.Path, // Slider.Path setter deep-copies ControlPoints and ExpectedDistance.
                        RepeatCount = slider.RepeatCount,
                        SliderVelocityMultiplier = slider.SliderVelocityMultiplier,
                        TickDistanceMultiplier = slider.TickDistanceMultiplier,
                        GenerateTicks = slider.GenerateTicks,
                        ClassicSliderBehaviour = slider.ClassicSliderBehaviour,
                        Samples = slider.Samples, // The Samples setter copies the items into the clone's own bindable list.
                        NodeSamples = copyNodeSamples(slider.NodeSamples),
                    };

                case Spinner spinner:
                    return new Spinner
                    {
                        StartTime = spinner.StartTime + timeOffset,
                        Duration = spinner.Duration,
                        Position = spinner.Position,
                        NewCombo = forceNewCombo || spinner.NewCombo,
                        ComboOffset = forceNewCombo ? 0 : spinner.ComboOffset,
                        Samples = spinner.Samples, // The Samples setter copies the items into the clone's own bindable list.
                    };

                default:
                    return null;
            }
        }

        protected override void ReplaceHitObjects(IBeatmap beatmap, List<HitObject> unrolled)
        {
            if (beatmap is Beatmap<OsuHitObject> osuBeatmap)
                osuBeatmap.HitObjects = unrolled.Cast<OsuHitObject>().ToList();
        }

        private static IList<HitSampleInfo> copySamples(IList<HitSampleInfo> samples)
        {
            var copy = new List<HitSampleInfo>(samples.Count);

            for (int i = 0; i < samples.Count; i++)
                copy.Add(samples[i]);

            return copy;
        }

        private static IList<IList<HitSampleInfo>> copyNodeSamples(IList<IList<HitSampleInfo>> nodeSamples)
        {
            var copy = new List<IList<HitSampleInfo>>(nodeSamples.Count);

            for (int i = 0; i < nodeSamples.Count; i++)
                copy.Add(copySamples(nodeSamples[i]));

            return copy;
        }
    }
}
