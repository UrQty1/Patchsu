// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Bindables;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Objects;

namespace osu.Game.Rulesets.Osu.Mods
{
    /// <summary>
    /// Patchsu (0012): applies a beatmap changing mod of <see cref="GimmickSection.Mods"/> only to the objects starting where it's active.
    /// Each run of those objects is handed to the mod as its own beatmap, so mods looking at the next objects (spacing, streams) only see the section's.
    /// </summary>
    public class GimmickSectionMod : Mod, IApplicableAfterBeatmapConversion, IApplicableToHitObject, IApplicableToBeatmap, IAppliesAfterMods, IBeatmapVariant, IGimmickSectionMod
    {
        public readonly Mod Inner;

        private readonly Func<double, bool> activeAt;

        public GimmickSectionMod(Mod inner, Func<double, bool> activeAt)
        {
            Inner = inner;
            this.activeAt = activeAt;
        }

        public override string Name => Inner.Name;
        public override string Acronym => Inner.Acronym;
        public override LocalisableString Description => Inner.Description;
        public override ModType Type => ModType.System;
        public override bool UserPlayable => false;

        public override Mod DeepClone() => new GimmickSectionMod(Inner.DeepClone(), activeAt);

        // variants (0500's) need the converter to copy the objects they change.
        public BindableInt TransformationVersion => (Inner as IBeatmapVariant)?.TransformationVersion ?? new BindableInt(1);

        int IBeatmapVariant.LatestTransformationVersion => (Inner as IBeatmapVariant)?.LatestTransformationVersion ?? 1;

        public bool AppliesAfter(Mod other) => Inner is IAppliesAfterMods after && after.AppliesAfter(other is GimmickSectionMod g ? g.Inner : other);

        void IApplicableAfterBeatmapConversion.ApplyToBeatmap(IBeatmap beatmap)
        {
            if (Inner is IApplicableAfterBeatmapConversion mod)
                applyPerSection(beatmap, mod.ApplyToBeatmap);
        }

        void IApplicableToBeatmap.ApplyToBeatmap(IBeatmap beatmap)
        {
            if (Inner is IApplicableToBeatmap mod)
                applyPerSection(beatmap, mod.ApplyToBeatmap);
        }

        public void ApplyToHitObject(HitObject hitObject)
        {
            if (Inner is IApplicableToHitObject mod && activeAt(hitObject.StartTime))
                mod.ApplyToHitObject(hitObject);
        }

        private void applyPerSection(IBeatmap beatmap, Action<IBeatmap> apply)
        {
            if (beatmap is not OsuBeatmap osuBeatmap)
                return;

            var objects = osuBeatmap.HitObjects;
            var result = new List<OsuHitObject>(objects.Count);

            for (int i = 0; i < objects.Count;)
            {
                if (!activeAt(objects[i].StartTime))
                {
                    result.Add(objects[i++]);
                    continue;
                }

                var inside = new List<OsuHitObject>();
                while (i < objects.Count && activeAt(objects[i].StartTime))
                    inside.Add(objects[i++]);

                // no BeatmapInfo: the Difficulty setter would write into it, and it's the working beatmap's.
                var section = new OsuBeatmap
                {
                    ControlPointInfo = osuBeatmap.ControlPointInfo,
                    Difficulty = osuBeatmap.Difficulty,
                    HitObjects = inside,
                };

                apply(section);
                result.AddRange(section.HitObjects);
            }

            osuBeatmap.HitObjects = result;
        }
    }
}
