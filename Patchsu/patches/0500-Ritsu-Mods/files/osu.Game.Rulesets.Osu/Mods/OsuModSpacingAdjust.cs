//Created for Patchsu. Not affiliated with ppy Pty Ltd
// Adapted from Modosu (Azuuryy), GPL-3.0. See LICENCE-Modosu.txt.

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
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Utils;

namespace osu.Game.Rulesets.Osu.Mods
{
    public class OsuModSpacingAdjust : Mod, IApplicableToBeatmap, IModosuMod, IBeatmapVariant, IHasModSettingPreview
    {
        [SettingSource("Transformation version", HideInSettings = true)]
        public BindableInt TransformationVersion { get; } = new BindableInt();

        public override bool ValidForMultiplayer => false;
        public override bool ValidForMultiplayerAsFreeMod => false;

        public override string Name => "Spacing Adjust";
        public override LocalisableString Description => "Adjust object spacing to your liking.";
        public override IconUsage? Icon => OsuIcon.ModSpacingAdjust;
        public override string Acronym => "SA";
        public override ModType Type => ModType.Conversion;
        public override bool RequiresConfiguration => true;

        private static Type[]? incompatible_mods;

        public override Type[] IncompatibleMods => incompatible_mods ??= base.IncompatibleMods
            .Concat(new[] { typeof(OsuModSpacingOvertime) })
            .Concat(OsuModBeatmapVariant.OptionalTypes(OsuModBeatmapVariant.RANDOM_V2_TYPE_NAME))
            .ToArray();

        private readonly ModosuHitObjectGenerationUtils.OriginalHitObjectStateStore originalState = new();

        [SettingSource("Object spacing", "Modifies the spacing between objects.")]
        public BindableNumber<float> ObjectSpacing { get; } = new BindableFloat
        {
            MinValue = 0.01f,
            MaxValue = 3,
            Default = 1,
            Value = 1,
            Precision = 0.01f,
        };

        [SettingSource("Maximum jump distance", "Maximum distance between jumps; zero disables the limit.")]
        public BindableNumber<float> MaximumJumpDistance { get; } = new BindableFloat
        {
            MinValue = 0,
            MaxValue = 640,
            Default = 0,
            Value = 0,
            Precision = 1,
        };

        public override string ExtendedIconInformation =>
            ObjectSpacing.IsDefault ? string.Empty : FormattableString.Invariant($"{ObjectSpacing.Value:N2}x");

        public ModPreviewContent? CreateSettingPreview(IBindable setting)
        {
            if (ReferenceEquals(setting, ObjectSpacing))
                return RitsuModSettingPreviews.CreateSpacingAdjustPreview(ObjectSpacing.Value, MaximumJumpDistance.Value, isObjectSpacingSetting: true);

            if (ReferenceEquals(setting, MaximumJumpDistance))
                return RitsuModSettingPreviews.CreateSpacingAdjustPreview(ObjectSpacing.Value, MaximumJumpDistance.Value, isObjectSpacingSetting: false);

            return null;
        }

        public IDisposable? SubscribePreviewDependencies(IBindable setting, Action invalidate)
        {
            if (ReferenceEquals(setting, ObjectSpacing))
                return new ModPreviewSubscription().Watch(MaximumJumpDistance, invalidate);

            if (ReferenceEquals(setting, MaximumJumpDistance))
                return new ModPreviewSubscription().Watch(ObjectSpacing, invalidate);

            return null;
        }

        public void ApplyToBeatmap(IBeatmap beatmap)
        {
            if (beatmap is not OsuBeatmap osuBeatmap)
                return;

            originalState.Restore(osuBeatmap);

            var positionInfos = OsuHitObjectGenerationUtils.GeneratePositionInfos(osuBeatmap.HitObjects);
            float objectSpacing = ObjectSpacing.Value;
            float maxJumpDistance = MaximumJumpDistance.Value;

            int fastIndex = -2;
            bool fastValue = false;
            int prevFastIndex = -2;
            bool prevFastValue = false;

            for (int i = 0; i < positionInfos.Count; i++)
            {
                var positionInfo = positionInfos[i];

                if (objectSpacing != 1f)
                    positionInfo.DistanceFromPrevious = ModosuHitObjectGenerationUtils.ScaleSpacing(positionInfo.DistanceFromPrevious, objectSpacing);

                if (maxJumpDistance > 0 && i > 0 && positionInfo.HitObject is not Spinner && positionInfos[i - 1].HitObject is not Spinner
                    && !isStreamStep(i))
                    positionInfo.DistanceFromPrevious = Math.Min(positionInfo.DistanceFromPrevious, maxJumpDistance);
            }

            bool isStreamStep(int index)
                => fastPair(index - 1) && (fastPair(index - 2) || fastPair(index));

            bool fastPair(int left)
            {
                if (left == fastIndex)
                    return fastValue;
                if (left == prevFastIndex)
                    return prevFastValue;

                bool result = false;
                int right = left + 1;
                if (left >= 0 && right < positionInfos.Count
                    && positionInfos[left].HitObject is HitCircle leftCircle
                    && positionInfos[right].HitObject is HitCircle rightCircle)
                {
                    double interval = rightCircle.StartTime - leftCircle.StartTime;
                    result = interval > 0 && interval <= beatmap.ControlPointInfo.TimingPointAt(leftCircle.StartTime).BeatLength / 2;
                }

                if (left > fastIndex)
                {
                    prevFastIndex = fastIndex;
                    prevFastValue = fastValue;
                    fastIndex = left;
                    fastValue = result;
                }

                return result;
            }

            osuBeatmap.HitObjects = ModosuHitObjectGenerationUtils.RepositionHitObjectsClampOnly(positionInfos);
        }
    }
}
