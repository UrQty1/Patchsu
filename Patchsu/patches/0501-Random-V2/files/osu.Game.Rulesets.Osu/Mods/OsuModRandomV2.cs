// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.
//Patched for Patchsu. Not affiliated with ppy Pty Ltd
// Adapted from Modosu (Azuuryy), GPL-3.0. See LICENCE-Modosu-RandomV2.txt.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Framework.Utils;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Mods.RandomV2Utils;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.UI;
using osu.Game.Rulesets.Osu.Utils;

namespace osu.Game.Rulesets.Osu.Mods
{
    /// <summary>
    /// Mod that randomises the positions of the <see cref="HitObject"/>s
    /// </summary>
    public partial class OsuModRandomV2 : ModRandom, IApplicableToBeatmap, IBeatmapVariant, IRetrySeededMod, IPreparesForDifficultyPreview
    {
        [SettingSource("Transformation version", HideInSettings = true)]
        public BindableInt TransformationVersion { get; } = new BindableInt();

        public override bool Ranked => false;
        public override bool AlwaysValidForSubmission => false;
        public override bool ValidForMultiplayer => false;
        public override bool ValidForMultiplayerAsFreeMod => false;


        public override string Name => "RandomV2";
        public override string Acronym => "V2";
        public override ModType Type => ModType.Conversion;
        public override IconUsage? Icon => OsuIcon.ModRandomV2;
        public override LocalisableString Description => "It never gets boring but better!!";

        public override Type[] IncompatibleMods => incompatible_mods ??= base.IncompatibleMods
            .Append(typeof(OsuModTargetPractice))
            .Concat(optionalIncompatibleTypes())
            .ToArray();

        private static Type[]? incompatible_mods;

        private static IEnumerable<Type> optionalIncompatibleTypes()
        {
            foreach (string name in new[]
                     {
                         "osu.Game.Rulesets.Osu.Mods.OsuModSpacingAdjust, osu.Game.Rulesets.Osu",
                         "osu.Game.Rulesets.Osu.Mods.OsuModSpacingOvertime, osu.Game.Rulesets.Osu",
                     })
            {
                if (System.Type.GetType(name) is Type type)
                    yield return type;
            }
        }

        public override IEnumerable<(LocalisableString setting, LocalisableString value)> SettingDescription
        {
            get
            {
                bool separate = usesSeparatePatterns;

                foreach (var (attr, property) in this.GetOrderedSettingsSourceProperties())
                {
                    var bindable = (IBindable)property.GetValue(this)!;

                    if (ReferenceEquals(bindable, TransformationVersion)
                        || ReferenceEquals(bindable, CustomAngle)
                        || ReferenceEquals(bindable, AutoRandomizePatterns)
                        || ReferenceEquals(bindable, AutoRandomizePatternsRange)
                        || ReferenceEquals(bindable, AutoRandomizeJumps)
                        || ReferenceEquals(bindable, AutoRandomizeJumpsRange)
                        || ReferenceEquals(bindable, AutoRandomizeStreams)
                        || ReferenceEquals(bindable, AutoRandomizeStreamsRange)
                        || ReferenceEquals(bindable, AutoRandomizeBursts)
                        || ReferenceEquals(bindable, AutoRandomizeBurstsRange))
                        continue;

                    if (ReferenceEquals(bindable, PatternMask))
                    {
                        if (!separate && (AutoRandomizePatterns.Value || !bindable.IsDefault))
                            yield return (attr.Label, formatCategoryDescription(PatternMask.Value, AutoRandomizePatterns.Value, AutoRandomizePatternsRange.Value));
                        continue;
                    }

                    if (ReferenceEquals(bindable, JumpPatterns))
                    {
                        if (separate && (AutoRandomizeJumps.Value || !bindable.IsDefault))
                            yield return (attr.Label, formatCategoryDescription(JumpPatterns.Value, AutoRandomizeJumps.Value, AutoRandomizeJumpsRange.Value));
                        continue;
                    }

                    if (ReferenceEquals(bindable, StreamPatterns))
                    {
                        if (separate && (AutoRandomizeStreams.Value || !bindable.IsDefault))
                            yield return (attr.Label, formatCategoryDescription(StreamPatterns.Value, AutoRandomizeStreams.Value, AutoRandomizeStreamsRange.Value));
                        continue;
                    }

                    if (ReferenceEquals(bindable, BurstPatterns))
                    {
                        if (separate && (AutoRandomizeBursts.Value || !bindable.IsDefault))
                            yield return (attr.Label, formatCategoryDescription(BurstPatterns.Value, AutoRandomizeBursts.Value, AutoRandomizeBurstsRange.Value));
                        continue;
                    }

                    if (bindable.IsDefault)
                        continue;

                    if (ReferenceEquals(bindable, Angle) && Angle.Value == AngleEnum.Custom)
                    {
                        yield return (attr.Label, "Random");
                        continue;
                    }

                    if (ReferenceEquals(bindable, SeparatePatterns))
                    {
                        yield return (attr.Label, separate ? "Per note type" : "Same for all notes");
                        continue;
                    }

                    yield return (attr.Label, GetSettingTooltipText(bindable));
                }
            }
        }



        public OsuModRandomV2()
        {
            ExpoJumps.BindValueChanged(e =>
            {
                if (!e.NewValue && AimDistanceMultiplier.Value > 2f)
                    AimDistanceMultiplier.Value = 2f;
            });

            ExpoStreams.BindValueChanged(e =>
            {
                if (!e.NewValue && StreamDistanceMultiplier.Value > 2f)
                    StreamDistanceMultiplier.Value = 2f;
            });
        }

        [SettingSource("Jump spacing", "How much further apart jumps get. Long jumps grow less, so they stay on screen.", 0, SettingControlType = typeof(JumpSpacingSetting))]
        public BindableFloat AimDistanceMultiplier { get; } = new BindableFloat(1)
        {
            MinValue = 0.1f,
            MaxValue = 5,
            Precision = 0.1f
        };

        [SettingSource("Equalize jumps", "Equal out the general spacing preserving original map distance.", 1, SettingControlType = typeof(ExpoJumpsSetting))]
        public BindableBool ExpoJumps { get; } = new BindableBool(false);

        [SettingSource("Stream spacing", "How much further apart stream notes get.", 2, SettingControlType = typeof(StreamSpacingSetting))]
        public BindableFloat StreamDistanceMultiplier { get; } = new BindableFloat(1)
        {
            MinValue = 0.1f,
            MaxValue = 5,
            Precision = 0.1f
        };

        [SettingSource("Equalize streams", "Equal out the general spacing preserving original map distance.", 3, SettingControlType = typeof(ExpoStreamsSetting))]
        public BindableBool ExpoStreams { get; } = new BindableBool(false);

        [SettingSource("Stream threshold", "Notes closer than 1/N of a beat count as streams. Higher = more notes count as jumps.", 7, SettingControlType = typeof(StreamThresholdSetting))]
        public BindableInt Divisor { get; } = new BindableInt(2)
        {
            MinValue = 1,
            MaxValue = 16,
            Default = 2,
        };

        [SettingSource("Apply to patterns", "Use the stream threshold above to separate streams from jumps when shaping patterns too.", 8)]
        public BindableBool ApplyThresholdToPatterns { get; } = new BindableBool(false);

        [SettingSource("Remove stacks", "Push stacked notes apart before spacing is applied.", 9, SettingControlType = typeof(RemoveStacksSetting))]
        public Bindable<bool> RemoveStacks { get; } = new BindableBool(false);

        /// <summary>
        /// Saved with scores, but set by <see cref="AngleStyleSetting"/> and the pattern lists instead of its own control.
        /// </summary>
        [SettingSource("Custom angle", "Use fixed angles or pattern shapes instead of random flow.", HideInSettings = true)]
        public Bindable<bool> CustomAngle { get; } = new BindableBool(false);

        public enum AngleEnum
        {
            [Description("Star")]
            Star,

            [Description("45°")]
            FourtyFive,

            [Description("90°")]
            Ninety,

            /// <summary>
            /// Random angles that follow the sharpness sliders. Without patterns the angle style "Random" turns <see cref="CustomAngle"/> off instead.
            /// </summary>
            [Description("Random")]
            Custom
        }

        public float GetAngleValue() => getAngleValue(Angle.Value);

        private static float getAngleValue(AngleEnum angle) => angle switch
        {
            AngleEnum.Star => 2.51327f,        // ~36 degrees in radians
            AngleEnum.FourtyFive => 0.785398f, // 45 degrees in radians
            AngleEnum.Ninety => 1.57079f,      // 90 degrees in radians
            _ => throw new KeyNotFoundException($"Angle value not defined for {angle}."),
        };

        [SettingSource("Angle style", "How notes turn from one to the next. Notes inside patterns follow the pattern instead.", 10, SettingControlType = typeof(AngleStyleSetting))]
        public Bindable<AngleEnum> Angle { get; } = new Bindable<AngleEnum>
        {
            Default = AngleEnum.Star,
        };

        [SettingSource("Jump sharpness", "Higher = sharper angles (back and forth). Lower = wider angles.", 11, SettingControlType = typeof(AngleSharpnessSetting))]
        public BindableFloat AngleSharpness { get; } = new BindableFloat(7)
        {
            MinValue = 1,
            MaxValue = 10,
            Precision = 0.1f
        };

        [SettingSource("Stream sharpness", "Higher = sharper angles. Lower = more flowy streams.", 12, SettingControlType = typeof(StreamSharpnessSetting))]
        public BindableFloat StreamAngleSharpness { get; } = new BindableFloat(7)
        {
            MinValue = 1,
            MaxValue = 10,
            Precision = 0.1f
        };

        [SettingSource("Patterns", "Runs of 4 or more circles are reshaped into the selected patterns, in shuffled order. Hover a pattern to see its shape.", 14, SettingControlType = typeof(PatternSetting))]
        public Bindable<int> PatternMask { get; } = new BindableInt();

        public Bindable<bool> ExtendPlayArea { get; } = new BindableBool(false);

        public Bindable<bool> InfinitePlayArea { get; } = new BindableBool(false);

        private static readonly float playfield_diagonal = OsuPlayfield.BASE_SIZE.LengthFast;

        private Random random = null!;

        // The map's distance to each object (after removing stacks), kept for bursts while burst spacing is above 1x.
        private float[]? burstMapDistances;

        [ThreadStatic]
        private static float[]? burstMapDistancesBuffer;
        private readonly RandomV2HitObjectGenerationUtils.OriginalHitObjectStateStore originalState = new();

        public void ApplyToBeatmap(IBeatmap beatmap)
        {
            if (beatmap is not OsuBeatmap osuBeatmap)
                return;

            commitAutoRandomizedPatterns();

            originalState.Restore(osuBeatmap);

            Seed.Value ??= RNG.Next();

            random = new Random((int)Seed.Value);

            var positionInfos = OsuHitObjectGenerationUtils.GeneratePositionInfos(osuBeatmap.HitObjects);
            var timingCursor = new TimingPointCursor(osuBeatmap.ControlPointInfo);

            // Offsets the angles of all hit objects in a "section" by the same amount.
            float sectionOffset = 0;

            // Whether the angles are positive or negative (clockwise or counter-clockwise flow).
            bool flowDirection = false;
            var originalDistance = 0f;

            // Burst spacing above 1x (or equalized bursts) spaces every burst from the map's spacing, instead of stream spacing.
            float circleRadius = getCircleRadius(osuBeatmap);
            bool[]? burstSteps = spacesBurstsSeparately ? markBurstSteps(osuBeatmap) : null;
            burstMapDistances = burstSteps != null ? ensureArray(ref burstMapDistancesBuffer, positionInfos.Count) : null;

            bool expoJumps = ExpoJumps.Value;
            bool expoStreams = ExpoStreams.Value;
            bool expoBursts = burstSteps != null && ExpoBursts.Value;
            if (expoJumps || expoStreams || expoBursts)
                measureAverageDistances(osuBeatmap, positionInfos, burstSteps);

            float jumpTarget = expoJumps && jumpAverage > 10 ? getExpoJumpsDistance(jumpAverage, AimDistanceMultiplier.Value) : 0f;
            float jumpPull = expoJumps ? getEqualizedPull(AimDistanceMultiplier.Value) : 0f;
            float streamTarget = expoStreams && streamAverage > 10 ? getExpoJumpsDistance(streamAverage, StreamDistanceMultiplier.Value) : 0f;
            float streamPull = expoStreams ? getEqualizedPull(StreamDistanceMultiplier.Value) : 0f;
            burstEqualizeTarget = expoBursts && burstAverage > 10 ? getExpoJumpsDistance(burstAverage, BurstDistanceMultiplier.Value) : 0f;
            burstEqualizePull = expoBursts ? getEqualizedPull(BurstDistanceMultiplier.Value) : 0f;

            for (int i = 0; i < positionInfos.Count; i++)
            {
                originalDistance = positionInfos[i].DistanceFromPrevious;
                bool stream = isStream(positionInfos, i, ref timingCursor);
                if(originalDistance <= 10 && RemoveStacks.Value){
                    positionInfos[i].DistanceFromPrevious += 50;
                };
                if (burstMapDistances != null)
                    burstMapDistances[i] = positionInfos[i].DistanceFromPrevious;

                if (burstSteps?[i] == true)
                    positionInfos[i].DistanceFromPrevious = burstSpacingDistance(MathF.Max(positionInfos[i].DistanceFromPrevious, 0.5f * circleRadius), burstAverage, burstEqualizeTarget, burstEqualizePull);
                else if (stream)
                    positionInfos[i].DistanceFromPrevious = streamSpacingDistance(positionInfos[i].DistanceFromPrevious, streamAverage, streamTarget, streamPull);
                else
                    positionInfos[i].DistanceFromPrevious = jumpSpacingDistance(positionInfos[i].DistanceFromPrevious, jumpAverage, jumpTarget, jumpPull);
                if (shouldStartNewSection(positionInfos, i, ref timingCursor))
                {
                    sectionOffset = getRandomOffset(0.002f, stream ? StreamAngleSharpness : AngleSharpness);
                    flowDirection = !flowDirection;
                }

                if (positionInfos[i].HitObject is Slider slider && random.NextDouble() < 0.5)
                {
                    OsuHitObjectGenerationUtils.FlipSliderInPlaceHorizontally(slider);
                }

                if (i == 0)
                {
                    positionInfos[i].DistanceFromPrevious = (float)(random.NextDouble() * OsuPlayfield.BASE_SIZE.Y / 2);
                    positionInfos[i].RelativeAngle = (float)(random.NextDouble() * 2 * Math.PI - Math.PI);
                }
                else
                {
                    // Offsets only the angle of the current hit object if a flow change occurs.
                    float flowChangeOffset = 0;

                    // Offsets only the angle of the current hit object.
                    float oneTimeOffset = getRandomOffset(0.002f, stream ? StreamAngleSharpness : AngleSharpness);

                    if (shouldApplyFlowChange(positionInfos, i))
                    {
                        flowChangeOffset = getRandomOffset(0.002f, stream ? StreamAngleSharpness : AngleSharpness);
                        flowDirection = !flowDirection;
                    }

                    float totalOffset =
                        // sectionOffset and oneTimeOffset should mainly affect patterns with large spacing.
                        (sectionOffset + oneTimeOffset) * positionInfos[i].DistanceFromPrevious +
                        // flowChangeOffset should mainly affect streams.
                        flowChangeOffset * (playfield_diagonal - positionInfos[i].DistanceFromPrevious);

                    positionInfos[i].RelativeAngle = getRelativeTargetAngle(positionInfos[i].DistanceFromPrevious, totalOffset, flowDirection,
                        stream ? StreamAngleSharpness : AngleSharpness);
                }
            }

            osuBeatmap.HitObjects = RandomV2HitObjectGenerationUtils.RepositionHitObjects(positionInfos,ExtendPlayArea.Value,InfinitePlayArea.Value);

            if (CustomAngle.Value)
            {
                int version = TransformationVersion.Value == 0 ? DefaultTransformationVersion : TransformationVersion.Value;
                if (version == 2)
                {
                    bool separate = usesSeparatePatterns;
                    applyAdvancedPatterns(osuBeatmap, positionInfos, separate ? JumpPatterns.Value : PatternMask.Value, separate ? StreamPatterns.Value : PatternMask.Value, separate ? BurstPatterns.Value : PatternMask.Value);
                }
                else if (PatternMask.Value != 0)
                {
                    applyPatterns(osuBeatmap, positionInfos, PatternMask.Value);
                }
            }
        }

        private static float getCircleRadius(OsuBeatmap beatmap) => Math.Clamp(54.4f - 4.48f * beatmap.Difficulty.CircleSize, 18f, 55f);

        private float jumpSpacingDistance(float distance, float average, float? target = null, float? pull = null) => ExpoJumps.Value
            ? getEqualizedDistance(distance, AimDistanceMultiplier.Value, average, target, pull)
            : distance * MathF.Pow(AimDistanceMultiplier.Value, 1f - distance / 640f);

        private float streamSpacingDistance(float distance, float average, float? target = null, float? pull = null) => ExpoStreams.Value
            ? getEqualizedDistance(distance, StreamDistanceMultiplier.Value, average, target, pull)
            : distance * StreamDistanceMultiplier.Value;

        /// <summary>
        /// Bursts follow stream spacing until burst spacing goes above 1x or they are equalized.
        /// </summary>
        private bool spacesBurstsSeparately => BurstDistanceMultiplier.Value > 1 || ExpoBursts.Value;

        /// <summary>
        /// Burst spacing applied to the map's spacing. Only used when <see cref="spacesBurstsSeparately"/>.
        /// </summary>
        private float burstSpacingDistance(float distance, float average, float? target = null, float? pull = null) => ExpoBursts.Value
            ? getEqualizedDistance(distance, BurstDistanceMultiplier.Value, average, target, pull)
            : distance * BurstDistanceMultiplier.Value;

        // The map's average distance per note type, for the equalize settings. Stacks (10px or less) don't count.
        private float jumpAverage, streamAverage, burstAverage;
        private float burstEqualizeTarget, burstEqualizePull;

        private void measureAverageDistances(OsuBeatmap beatmap, List<OsuHitObjectGenerationUtils.ObjectPositionInfo> positionInfos, bool[]? burstSteps)
        {
            var cursor = new TimingPointCursor(beatmap.ControlPointInfo);
            Span<float> sums = stackalloc float[3];
            Span<int> counts = stackalloc int[3];

            for (int i = 1; i < positionInfos.Count; i++)
            {
                float distance = positionInfos[i].DistanceFromPrevious;
                if (distance <= 10 && RemoveStacks.Value)
                    distance += 50;
                if (distance <= 10)
                    continue;

                int type = burstSteps?[i] == true ? 2 : isStream(positionInfos, i, ref cursor) ? 1 : 0;
                sums[type] += distance;
                counts[type]++;
            }

            jumpAverage = counts[0] > 0 ? sums[0] / counts[0] : 0;
            streamAverage = counts[1] > 0 ? sums[1] / counts[1] : 0;
            burstAverage = counts[2] > 0 ? sums[2] / counts[2] : 0;
        }

        /// <summary>
        /// Every step of a run of 3 to 5 fast circles (the same runs that get burst patterns).
        /// </summary>
        private bool[] markBurstSteps(OsuBeatmap beatmap)
        {
            var objects = beatmap.HitObjects;
            var marks = ensureArray(ref burstStepsBuffer, objects.Count);
            Array.Clear(marks, 0, objects.Count);
            var cursor = new TimingPointCursor(beatmap.ControlPointInfo);

            for (int start = 0; start < objects.Count;)
            {
                if (!startsRapidRun(beatmap, start, ref cursor))
                {
                    start++;
                    continue;
                }

                int end = start + 1;
                while (end < objects.Count && isPatternRapidPair(beatmap, end - 1, end, ref cursor))
                    end++;

                if (end - start <= 5)
                {
                    for (int i = start + 1; i < end; i++)
                        marks[i] = true;
                }

                start = end;
            }

            return marks;
        }

        [ThreadStatic]
        private static bool[]? burstStepsBuffer;

        /// <summary>
        /// Equalize: pulls each distance halfway towards the map's average for its note type, so the average stays the map's.
        /// The spacing multiplier then works as before; at high multipliers the curve below already evens spacing out, so the pull fades.
        /// </summary>
        private static float getEqualizedPull(float multiplier)
        {
            float t = Math.Clamp((multiplier - 1f) / 9f, 0f, 1f);
            return 0.5f * (1f - t * t * (3f - 2f * t));
        }

        private static float getEqualizedDistance(float distance, float multiplier, float average, float? target = null, float? pull = null)
        {
            float curve = getExpoJumpsDistance(distance, multiplier);
            if (distance <= 10 || average <= 10)
                return curve;

            float resolvedTarget = target ?? getExpoJumpsDistance(average, multiplier);
            float resolvedPull = pull ?? getEqualizedPull(multiplier);
            return curve + (resolvedTarget - curve) * resolvedPull;
        }

        private static float getExpoJumpsDistance(float distance, float multiplier) {
            float M = multiplier;

            if (distance <= 0f) return 0f;
            if (M <= 1.0f) return distance;

            float baseRapidGrowthCap = 800f;
            float baseSlowHeadroomCap = 100f;
            float slowDecayRate = 0.0005f;
            float tuningFactor = 5.3f;
            float bonusAmplifier = 4f;
            float transitionThresholdM = 10f;

            // Calculate the cap scaling factor so that at M = 10, the total cap scales by 1.2x (yielding 600).
            // baseline M = 4 has scale 1.0.
            float capScale = 1f + (M - 4f) * 0.03333f;

            // Apply the dynamic scale to both plateau caps
            float rapidGrowthCap = baseRapidGrowthCap * capScale;
            float slowHeadroomCap = baseSlowHeadroomCap * capScale;

            // Calculate what the Expo Jumps initial slope would be at M = 10.
            float expoSlopeAtTen = 1f + 9f * bonusAmplifier;

            // Scale target steepness proportionally based on current multiplier M.
            float targetInitialSlope = tuningFactor * M * (expoSlopeAtTen / 10f);

            // Solve for the rapid decay rate (k1) to guarantee the takeoff steepness matches:
            // Slope = (H1 * k1) + (H2 * k2)  =>  k1 = (targetInitialSlope - (H2 * k2)) / H1
            float targetRapidSlope = targetInitialSlope - (slowHeadroomCap * slowDecayRate);

            // Ensure k1 stays positive and stable
            float k1 = MathF.Max(0.0001f, targetRapidSlope / rapidGrowthCap);
            float k2 = slowDecayRate;

            // Phase 1: Rapidly climb towards the first plateau (H1).
            // Highly active at d = 50, but completely saturated/dead at d = 450.
            float rapidPart = rapidGrowthCap * (1f - MathF.Exp(-k1 * distance));

            // Phase 2: Slowly crawl up the rest of the way towards the second plateau (H2).
            // Operates as a super tiny, steady drift at d = 450.
            float slowPart = slowHeadroomCap * (1f - MathF.Exp(-k2 * distance));

            float rawSaturatedDistance = rapidPart + slowPart;

            // Smoothly blend from the raw linear distance (y = d) to the saturated distance (y = rawSaturatedDistance)
            // as M goes from 1.0 to the transitionThresholdM (2.0) to avoid sharp steps in sensitivity.
            if (M < transitionThresholdM) {
                float t = (M - 1.0f) / (transitionThresholdM - 1.0f);
                float blendFactor = t * t * (3.0f - 2.0f * t); // Smoothstep interpolation
                return (1.0f - blendFactor) * distance + blendFactor * rawSaturatedDistance;
            }

            // Return the fully saturated curve value for multipliers >= transitionThresholdM (2.0)
            return rawSaturatedDistance;
        }

        private bool isStream(List<OsuHitObjectGenerationUtils.ObjectPositionInfo> positionInfos, int i, ref TimingPointCursor timingCursor)
        {
            var beatLength = timingCursor.At(positionInfos[i].HitObject.StartTime).BeatLength;
            if(i+1 < positionInfos.Count && positionInfos[i].HitObject is HitObject circle && positionInfos[i+1].HitObject is HitObject nextCircle){
                var isStream = nextCircle.StartTime - circle.StartTime + 1 < beatLength / Divisor.Value;
                if(!isStream && i > 0 && positionInfos[i-1] != null && positionInfos[i-1].HitObject is HitObject previousCircle)
                    return circle.StartTime - previousCircle.StartTime + 1 < beatLength / Divisor.Value;
            }

            return true;
        }

        private float getRandomOffset(float stdDev, BindableFloat sharpness)
        {
            // Range: [0.5, 2]
            // Higher angle sharpness -> lower multiplier
            float customMultiplier = (1.5f * sharpness.MaxValue - sharpness.Value) / (1.5f * sharpness.MaxValue - sharpness.Default);

            return OsuHitObjectGenerationUtils.RandomGaussian(random, 0, stdDev * customMultiplier);
        }

        /// <param name="targetDistance">The target distance between the previous and the current <see cref="OsuHitObject"/>.</param>
        /// <param name="offset">The angle (in rad) by which the target angle should be offset.</param>
        /// <param name="flowDirection">Whether the relative angle should be positive or negative.</param>
        /// <param name="sharpness"><see cref="AngleSharpness"/> for jumps, <see cref="StreamAngleSharpness"/> for streams.</param>
        private float getRelativeTargetAngle(float targetDistance, float offset, bool flowDirection, BindableFloat sharpness)
        {
            float relativeAngle = CustomAngle.Value && Angle.Value != AngleEnum.Custom
                ? getAngleValue(Angle.Value)
                : getBaseRelativeAngle(targetDistance, offset, sharpness.Value / sharpness.MaxValue);

            return flowDirection ? -relativeAngle : relativeAngle;
        }

        /// <summary>
        /// The relative angle before fixed angles and flow direction. <paramref name="angleSharpness"/> is sharpness divided by its maximum, range [0.1, 1].
        /// </summary>
        private static float getBaseRelativeAngle(float targetDistance, float offset, float angleSharpness)
        {
            // Range: [0, 0.9]
            float angleWideness = 1 - angleSharpness;

            // Range: [-60, 30]
            float customOffsetX = angleSharpness * 100 - 70;
            // Range: [-0.075, 0.15]
            float customOffsetY = angleWideness * 0.25f - 0.075f;

            targetDistance += customOffsetX;
            float angle = (float)(2.16 / (1+ 200 * Math.Exp(0.036 * (targetDistance - 310 + customOffsetX))) + 0.5);
            angle += offset + customOffsetY;

            return (float)Math.PI - angle;
        }

        /// <returns>Whether a new section should be started at the current <see cref="OsuHitObject"/>.</returns>
        private bool shouldStartNewSection(IReadOnlyList<OsuHitObjectGenerationUtils.ObjectPositionInfo> positionInfos, int i, ref TimingPointCursor timingCursor)
        {
            if (Angle.Value == AngleEnum.Custom)
                return false;
            if (i == 0)
                return true;

            var previousHitObject = positionInfos[i - 1].HitObject;
            // Exclude new-combo-spam and 1-2-combos.
            bool previousObjectStartedCombo = positionInfos[Math.Max(0, i - 2)].HitObject.IndexInCurrentCombo > 1 &&
                                              previousHitObject.NewCombo;
            if (previousObjectStartedCombo && random.NextDouble() < 0.6f)
                return true;

            var timingPoint = timingCursor.At(previousHitObject.StartTime);
            return isHitObjectOnBeat(timingPoint, previousHitObject, true) ||
                   (isHitObjectOnBeat(timingPoint, previousHitObject) && random.NextDouble() < 0.4f);
        }

        /// <returns>Whether <paramref name="hitObject"/> falls on a beat (or downbeat) of <paramref name="timingPoint"/>.</returns>
        private static bool isHitObjectOnBeat(TimingControlPoint timingPoint, OsuHitObject hitObject, bool downbeatsOnly = false)
        {
            double timeSinceTimingPoint = hitObject.StartTime - timingPoint.Time;
            double beatLength = timingPoint.BeatLength;

            if (downbeatsOnly)
                beatLength *= timingPoint.TimeSignature.Numerator;

            // Ensure within 1ms of expected location.
            return Math.Abs(timeSinceTimingPoint + 1) % beatLength < 2;
        }

        /// <summary>
        /// Amortized O(1) cursor over sorted timing control points, reproducing <see cref="ControlPointInfo.TimingPointAt"/>.
        /// </summary>
        private struct TimingPointCursor
        {
            private readonly IReadOnlyList<TimingControlPoint> points;
            private readonly TimingControlPoint fallback;
            private int index;

            public TimingPointCursor(ControlPointInfo controlPointInfo)
            {
                points = controlPointInfo.TimingPoints;
                fallback = points.Count > 0 ? points[0] : TimingControlPoint.DEFAULT;
                index = 0;
            }

            public TimingControlPoint At(double time)
            {
                int count = points.Count;
                if (count <= 1)
                    return fallback;

                while (index + 1 < count && points[index + 1].Time <= time)
                    index++;

                while (index > 0 && points[index].Time > time)
                    index--;

                return points[index];
            }
        }

        /// <returns>Whether a flow change should be applied at the current <see cref="OsuHitObject"/>.</returns>
        private bool shouldApplyFlowChange(IReadOnlyList<OsuHitObjectGenerationUtils.ObjectPositionInfo> positionInfos, int i)
        {
            // Exclude new-combo-spam and 1-2-combos.
            bool previousObjectStartedCombo = positionInfos[Math.Max(0, i - 2)].HitObject.IndexInCurrentCombo > 1 &&
                                              positionInfos[i - 1].HitObject.NewCombo;

            return previousObjectStartedCombo && random.NextDouble() < 0.6f;
        }
    }
}
