//Created for Patchsu. Not affiliated with ppy Pty Ltd
// Copyright (c) 2026 Ritsu contributors. Licensed under the MIT Licence.

using System;
using System.Linq;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Overlays.Mods;
using osu.Game.Rulesets.Modosu.Utils;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Utils;

namespace osu.Game.Rulesets.Osu.Mods
{
    public class OsuModSpacingOvertime : Mod, IApplicableToBeatmap, IRitsuExclusiveMod, IHasModSettingPreview
    {
        public override bool ValidForMultiplayer => false;
        public override bool ValidForMultiplayerAsFreeMod => false;

        public override string Name => "Spacing Overtime";
        public override LocalisableString Description => "Spacing grows/shrinks over time.";
        public override IconUsage? Icon => OsuIcon.ModSpacingOvertime;
        public override string Acronym => "SP";
        public override ModType Type => ModType.Conversion;
        public override bool RequiresConfiguration => true;

        private static Type[]? incompatible_mods;

        public override Type[] IncompatibleMods => incompatible_mods ??= base.IncompatibleMods
            .Concat(new[] { typeof(OsuModSpacingAdjust) })
            .Concat(OsuModBeatmapVariant.OptionalTypes(OsuModBeatmapVariant.RANDOM_V2_TYPE_NAME))
            .ToArray();

        private readonly ModosuHitObjectGenerationUtils.OriginalHitObjectStateStore originalState = new();

        [SettingSource("Starting spacing", "Spacing multiplier at the start of the beatmap.")]
        public BindableNumber<float> StartSpacing { get; } = new BindableFloat
        {
            MinValue = 0.1f,
            MaxValue = 3f,
            Default = 1f,
            Value = 1f,
            Precision = 0.01f,
        };

        [SettingSource("Ending spacing", "Spacing multiplier at the end of the beatmap.")]
        public BindableNumber<float> EndSpacing { get; } = new BindableFloat
        {
            MinValue = 0.1f,
            MaxValue = 3f,
            Default = 2f,
            Value = 2f,
            Precision = 0.01f,
        };

        public ModPreviewContent? CreateSettingPreview(IBindable setting)
        {
            if (ReferenceEquals(setting, StartSpacing))
                return RitsuModSettingPreviews.CreateSpacingOvertimePreview(StartSpacing.Value, EndSpacing.Value, isStartSetting: true);

            if (ReferenceEquals(setting, EndSpacing))
                return RitsuModSettingPreviews.CreateSpacingOvertimePreview(StartSpacing.Value, EndSpacing.Value, isStartSetting: false);

            return null;
        }

        public IDisposable? SubscribePreviewDependencies(IBindable setting, Action invalidate)
        {
            if (ReferenceEquals(setting, StartSpacing))
                return new ModPreviewSubscription().Watch(EndSpacing, invalidate);

            if (ReferenceEquals(setting, EndSpacing))
                return new ModPreviewSubscription().Watch(StartSpacing, invalidate);

            return null;
        }

        public void ApplyToBeatmap(IBeatmap beatmap)
        {
            if (beatmap is not OsuBeatmap osuBeatmap || osuBeatmap.HitObjects.Count == 0)
                return;

            originalState.Restore(osuBeatmap);

            var positionInfos = OsuHitObjectGenerationUtils.GeneratePositionInfos(osuBeatmap.HitObjects);

            double startTime = osuBeatmap.HitObjects[0].StartTime;
            double endTime = osuBeatmap.HitObjects[^1].GetEndTime();
            double duration = endTime - startTime;
            float startSpacing = StartSpacing.Value;
            float spacingDelta = EndSpacing.Value - startSpacing;

            for (int i = 0; i < positionInfos.Count; i++)
            {
                var positionInfo = positionInfos[i];
                double progress = duration > 0 ? (positionInfo.HitObject.StartTime - startTime) / duration : 0;

                float spacingMultiplier = startSpacing + spacingDelta * (float)progress;
                positionInfo.DistanceFromPrevious = ModosuHitObjectGenerationUtils.ScaleSpacing(positionInfo.DistanceFromPrevious, spacingMultiplier);
            }

            osuBeatmap.HitObjects = ModosuHitObjectGenerationUtils.RepositionHitObjectsClampOnly(positionInfos);
        }
    }
}
