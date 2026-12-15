//Created for Patchsu. Not affiliated with ppy Pty Ltd
// Copyright (c) 2026 Ritsu contributors. Licensed under the MIT Licence.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Bindables;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Legacy;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.UI;
using osu.Game.Rulesets.Osu.Utils;
using osuTK;

namespace osu.Game.Rulesets.Osu.Mods
{
    public abstract class OsuModBeatmapVariant : Mod, IBeatmapVariant, IApplicableAfterBeatmapConversion, IAppliesAfterMods, IRitsuExclusiveMod
    {
        public override ModType Type => ModType.Conversion;
        public override bool ValidForMultiplayer => false;
        public override bool ValidForMultiplayerAsFreeMod => false;

        [SettingSource("Transformation version", HideInSettings = true)]
        public BindableInt TransformationVersion { get; } = new BindableInt();

        private static readonly (Type First, Type Second)[] conflicting_variant_pairs =
        {
            (typeof(OsuModHalfStream), typeof(OsuModEcho)),
            (typeof(OsuModHalfStream), typeof(OsuModSwing)),
            (typeof(OsuModEcho), typeof(OsuModSwing)),
            (typeof(OsuModEcho), typeof(OsuModReversedSliders)),
            (typeof(OsuModPhraseMirror), typeof(OsuModHalfStream)),
            (typeof(OsuModPhraseMirror), typeof(OsuModEcho)),
            (typeof(OsuModPhraseMirror), typeof(OsuModSwing)),
            (typeof(OsuModPhraseMirror), typeof(OsuModReversedSliders)),
        };

        /// <summary>
        /// The list only depends on the mod's type; mod select reads it very often, so it is built once per type.
        /// </summary>
        private static readonly ConcurrentDictionary<Type, Type[]> incompatible_mods_by_type = new ConcurrentDictionary<Type, Type[]>();

        private static readonly float adjacent_radius = OsuHitObject.OBJECT_RADIUS * (float)LegacyRulesetExtensions.CalculateScaleFromCircleSize(0, true);
        private static readonly float adjacent_spacing = adjacent_radius * 2 + 4;
        private static readonly Vector2[] adjacent_offsets = createAdjacentOffsets();

        private static Vector2[] createAdjacentOffsets()
        {
            var offsets = new Vector2[8];
            for (int i = 0; i < 8; i++)
            {
                float angle = i * MathF.PI / 4;
                offsets[i] = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * adjacent_spacing;
            }
            return offsets;
        }

        internal const string RANDOM_V2_TYPE_NAME = "osu.Game.Rulesets.Osu.Mods.OsuModRandomV2, osu.Game.Rulesets.Osu";
        internal const string MAFHAM_TYPE_NAME = "osu.Game.Rulesets.Osu.Mods.OsuModMafham, osu.Game.Rulesets.Osu";

        internal static IEnumerable<Type> OptionalTypes(params string[] typeNames)
        {
            foreach (string name in typeNames)
            {
                if (System.Type.GetType(name) is Type type)
                    yield return type;
            }
        }

        /// <summary>
        /// Circle Generation and Target Practice replace the whole map later on, so a variant would be thrown away.
        /// Position mods (Mirror, Random, Spacing Adjust/Overtime, Random V2) run after the variants and only move what they made.
        /// </summary>
        public override Type[] IncompatibleMods => incompatible_mods_by_type.GetOrAdd(GetType(), _ => base.IncompatibleMods.Concat(new[]
        {
            typeof(OsuModCircleGeneration), typeof(OsuModTargetPractice),
        }).Concat(conflictingVariantTypes()).ToArray());

        /// <summary>
        /// No Sliding runs in the same stage. It goes first, so its streams are treated like the map's own, whatever the selection order.
        /// </summary>
        public virtual bool AppliesAfter(Mod other) => other is OsuModNoSliding;

        private IEnumerable<Type> conflictingVariantTypes()
        {
            foreach (var (first, second) in conflicting_variant_pairs)
            {
                if (first.IsInstanceOfType(this))
                    yield return second;
                else if (second.IsInstanceOfType(this))
                    yield return first;
            }
        }

        public void ApplyToBeatmap(IBeatmap beatmap)
        {
            if (beatmap is OsuBeatmap osuBeatmap)
                ApplyVariant(osuBeatmap);
        }

        protected abstract void ApplyVariant(OsuBeatmap beatmap);

        internal static void PrepareSliderDurations(OsuBeatmap beatmap)
        {
            var objects = beatmap.HitObjects;
            for (int i = 0; i < objects.Count; i++)
            {
                if (objects[i] is Slider slider)
                    slider.ApplyDefaults(beatmap.ControlPointInfo, beatmap.Difficulty);
            }
        }

        internal static bool IsIsolatedCircle(OsuBeatmap beatmap, int index)
        {
            var objects = beatmap.HitObjects;
            if (objects[index] is not HitCircle circle)
                return false;

            double halfBeat = beatmap.ControlPointInfo.TimingPointAt(circle.StartTime).BeatLength / 2;
            return (index == 0 || circle.StartTime - objects[index - 1].GetEndTime() + 1 >= halfBeat)
                   && (index == objects.Count - 1 || objects[index + 1].StartTime - circle.StartTime + 1 >= halfBeat);
        }

        internal static Vector2? FindAdjacentPosition(OsuBeatmap beatmap, int index)
        {
            var objects = beatmap.HitObjects;
            Vector2 anchor = objects[index].StackedPosition;

            for (int i = 0; i < adjacent_offsets.Length; i++)
            {
                Vector2 position = anchor + adjacent_offsets[i];
                if (position.X < adjacent_radius || position.Y < adjacent_radius || position.X > OsuPlayfield.BASE_SIZE.X - adjacent_radius || position.Y > OsuPlayfield.BASE_SIZE.Y - adjacent_radius)
                    continue;
                if (index > 0 && Vector2.Distance(position, objects[index - 1].StackedEndPosition) < adjacent_spacing)
                    continue;
                if (index + 1 < objects.Count && Vector2.Distance(position, objects[index + 1].StackedPosition) < adjacent_spacing)
                    continue;

                return position;
            }

            return null;
        }

        internal static List<OsuHitObject> MergeByStartTime(List<OsuHitObject> existing, List<OsuHitObject> inserted)
        {
            if (inserted.Count == 0)
                return existing;

            var merged = new List<OsuHitObject>(existing.Count + inserted.Count);
            int a = 0;
            int b = 0;

            while (a < existing.Count && b < inserted.Count)
            {
                if (existing[a].StartTime <= inserted[b].StartTime)
                    merged.Add(existing[a++]);
                else
                    merged.Add(inserted[b++]);
            }

            while (a < existing.Count)
                merged.Add(existing[a++]);

            while (b < inserted.Count)
                merged.Add(inserted[b++]);

            return merged;
        }

        internal static IEnumerable<(int Start, int End)> GetPhrases(OsuBeatmap beatmap)
        {
            var objects = beatmap.HitObjects;
            for (int start = 0; start < objects.Count;)
            {
                int end = start + 1;
                if (objects[start] is not Spinner)
                {
                    for (; end < objects.Count && objects[end] is not Spinner; end++)
                    {
                        var current = objects[end];
                        double beatLength = beatmap.ControlPointInfo.TimingPointAt(current.StartTime).BeatLength;
                        double gap = current.StartTime - objects[end - 1].GetEndTime();
                        if (gap >= beatLength * 1.25 || (end - start >= 4 && gap + 1 >= beatLength / 2 &&
                            (current.NewCombo || OsuHitObjectGenerationUtils.IsHitObjectOnBeat(beatmap, current, true))))
                            break;
                    }

                    yield return (start, end);
                }

                start = end;
            }
        }
    }
}
