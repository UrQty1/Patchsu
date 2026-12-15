//Created for Patchsu. Not affiliated with ppy Pty Ltd
// Adapted from Modosu (Azuuryy), GPL-3.0. See LICENCE-Modosu.txt.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Framework.Utils;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.UserInterface;
using osu.Game.Overlays.Mods;
using osu.Game.Overlays.Settings;
using osu.Game.Rulesets.Modosu.Utils;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Objects;
using osuTK;

namespace osu.Game.Rulesets.Osu.Mods
{
    public class OsuModNoSliding : Mod, IApplicableAfterBeatmapConversion, IModosuMod, IBeatmapVariant, IHasModSettingPreview
    {
        [SettingSource("Transformation version", HideInSettings = true)]
        public BindableInt TransformationVersion { get; } = new BindableInt();

        public override bool ValidForMultiplayer => false;
        public override bool ValidForMultiplayerAsFreeMod => false;

        private const int deathstream_length = 16;

        public override string Name => "No Sliding";
        public override IconUsage? Icon => OsuIcon.ModNoSliding;
        public override string Acronym => "NL";
        public override LocalisableString Description => @"Turn sliders into circles.";
        public override ModType Type => ModType.DifficultyIncrease;

        private static readonly Type[] incompatible_mods = { typeof(OsuModTargetPractice) };
        public override Type[] IncompatibleMods => incompatible_mods;

        public enum SliderTarget
        {
            All,
            Short,
            Long,
            Repeats
        }

        public enum SliderConversion
        {
            Streams,

            [Description("Head only")]
            HeadOnly,

            [Description("Head and tail")]
            HeadAndTail
        }

        [SettingSource("Sliders to convert")]
        public Bindable<SliderTarget> Target { get; } = new Bindable<SliderTarget>(SliderTarget.All);

        [SettingSource("Conversion")]
        public Bindable<SliderConversion> Conversion { get; } = new Bindable<SliderConversion>(SliderConversion.Streams);

        [SettingSource("Short slider threshold (ms)")]
        public BindableDouble ShortSliderThreshold { get; } = new BindableDouble(400)
        {
            MinValue = 50,
            MaxValue = 5000,
            Precision = 10
        };

        /// <summary>
        /// The last tick of <see cref="StopConvertingThreshold"/>, meaning "No threshold".
        /// </summary>
        public const double NO_THRESHOLD = 5010;

        [SettingSource("Stop converting past threshold (ms)", "Sliders longer than this are not converted. The last tick means no threshold.",
            SettingControlType = typeof(NoSlidingStopThresholdSlider))]
        public BindableDouble StopConvertingThreshold { get; } = new BindableDouble(NO_THRESHOLD)
        {
            MinValue = 50,
            MaxValue = NO_THRESHOLD,
            Precision = 10
        };

        public override IEnumerable<(LocalisableString setting, LocalisableString value)> SettingDescription
        {
            get
            {
                foreach (var description in base.SettingDescription)
                {
                    // The stop threshold only applies when converting all sliders.
                    if (Target.Value != SliderTarget.All && description.setting.ToString() == "Stop converting past threshold (ms)")
                        continue;

                    yield return description;
                }
            }
        }

        [SettingSource("Beat divisor")]
        public BindableInt BeatDivisor { get; } = new BindableInt(4)
        {
            MinValue = 1,
            MaxValue = 8
        };

        [SettingSource("Slow down too long streams")]
        public BindableBool DeathstreamsSlowingDown { get; } = new BindableBool(true);

        [SettingSource("Slow down too fast parts")]
        public BindableBool FastPartsSlowingDown { get; } = new BindableBool(true);

        public ModPreviewContent? CreateSettingPreview(IBindable setting)
        {
            if (ReferenceEquals(setting, Conversion))
                return RitsuModSettingPreviews.CreateNoSlidingConversionPreview(Conversion.Value, BeatDivisor.Value);

            if (ReferenceEquals(setting, Target))
                return RitsuModSettingPreviews.CreateNoSlidingTargetPreview(Target.Value, ShortSliderThreshold.Value, NO_THRESHOLD);

            if (ReferenceEquals(setting, ShortSliderThreshold))
            {
                var mode = Target.Value == SliderTarget.Long ? SliderTarget.Long : SliderTarget.Short;
                return RitsuModSettingPreviews.CreateNoSlidingTargetPreview(mode, ShortSliderThreshold.Value, NO_THRESHOLD, isShortThresholdCard: true);
            }

            if (ReferenceEquals(setting, StopConvertingThreshold))
                return RitsuModSettingPreviews.CreateNoSlidingTargetPreview(SliderTarget.All, ShortSliderThreshold.Value, StopConvertingThreshold.Value, isStopThresholdCard: true);

            if (ReferenceEquals(setting, BeatDivisor))
                return RitsuModSettingPreviews.CreateNoSlidingBeatDivisorPreview(BeatDivisor.Value);

            if (ReferenceEquals(setting, DeathstreamsSlowingDown))
                return RitsuModSettingPreviews.CreateNoSlidingSlowdownPreview(DeathstreamsSlowingDown.Value);

            if (ReferenceEquals(setting, FastPartsSlowingDown))
                return RitsuModSettingPreviews.CreateNoSlidingFastPartsPreview(FastPartsSlowingDown.Value);

            return null;
        }

        public IDisposable? SubscribePreviewDependencies(IBindable setting, Action invalidate)
        {
            if (ReferenceEquals(setting, Conversion))
                return new ModPreviewSubscription().Watch(BeatDivisor, invalidate);

            if (ReferenceEquals(setting, Target))
                return new ModPreviewSubscription().Watch(ShortSliderThreshold, invalidate);

            if (ReferenceEquals(setting, ShortSliderThreshold))
                return new ModPreviewSubscription().Watch(Target, invalidate);

            return null;
        }

        public void ApplyToBeatmap(IBeatmap beatmap)
        {
            var osuBeatmap = (OsuBeatmap)beatmap;
            var hitObjects = osuBeatmap.HitObjects;
            var newObjects = new List<OsuHitObject>(hitObjects.Count);

            var timingPoints = beatmap.ControlPointInfo.TimingPoints;
            double maxBeatLength = TimingControlPoint.DEFAULT.BeatLength;
            if (timingPoints.Count > 0)
            {
                maxBeatLength = timingPoints[0].BeatLength;
                for (int i = 1; i < timingPoints.Count; i++)
                {
                    if (timingPoints[i].BeatLength > maxBeatLength)
                        maxBeatLength = timingPoints[i].BeatLength;
                }
            }

            double minAllowedBeatLength = maxBeatLength / 1.5d;

            var target = Target.Value;
            var conversion = Conversion.Value;
            double shortThreshold = ShortSliderThreshold.Value;
            double stopThreshold = StopConvertingThreshold.Value;
            int beatDivisor = BeatDivisor.Value;
            bool slowDeathstreams = DeathstreamsSlowingDown.Value;
            bool slowFastParts = FastPartsSlowingDown.Value;

            for (int i = 0; i < hitObjects.Count; i++)
            {
                var hitObject = hitObjects[i];
                if (hitObject is not Slider s)
                {
                    newObjects.Add(hitObject);
                    continue;
                }

                var point = beatmap.ControlPointInfo.TimingPointAt(s.StartTime);
                s.ApplyDefaults(beatmap.ControlPointInfo, beatmap.Difficulty);

                bool selected = target switch
                {
                    SliderTarget.Short => s.Duration <= shortThreshold,
                    SliderTarget.Long => s.Duration > shortThreshold,
                    SliderTarget.Repeats => s.RepeatCount > 0,
                    _ => true
                };

                if (target == SliderTarget.All && stopThreshold < NO_THRESHOLD && s.Duration > stopThreshold)
                    selected = false;

                if (!selected)
                {
                    newObjects.Add(s);
                    continue;
                }

                if (conversion != SliderConversion.Streams)
                {
                    newObjects.Add(new HitCircle
                    {
                        StartTime = s.StartTime,
                        Position = s.Position,
                        NewCombo = s.NewCombo,
                        Samples = ModosuHitObjectGenerationUtils.CloneSamples(s.HeadCircle.Samples)
                    });

                    double endTime = s.GetEndTime();
                    if (conversion == SliderConversion.HeadAndTail && endTime > s.StartTime)
                    {
                        newObjects.Add(new HitCircle
                        {
                            StartTime = endTime,
                            Position = s.EndPosition,
                            Samples = ModosuHitObjectGenerationUtils.CloneSamples(s.TailSamples)
                        });
                    }

                    continue;
                }

                double beatLength = point.BeatLength;
                if (slowFastParts && beatLength < minAllowedBeatLength)
                {
                    while (beatLength < minAllowedBeatLength)
                        beatLength *= 2;
                }

                // True if span is going to be converted into 1, 2, or 3 circles.
                bool spanTooShort = s.SpanDuration <= beatLength * 4d / beatDivisor;
                bool spanTooFast = s.SpanDuration <= 250d;

                double divisor = beatDivisor;
                // dur/BL*div is always lower than actual note count by 1, so using >=, not >.
                if (s.Duration / beatLength * divisor >= deathstream_length && slowDeathstreams)
                    divisor /= 2d;

                if ((spanTooShort || spanTooFast) && s.RepeatCount > 0)
                {
                    double streamSpacing = beatLength / divisor;

                    if (s.RepeatCount >= 7)
                        convertSliderToSquare(s, streamSpacing, newObjects);
                    else if (s.RepeatCount % 2 == 1)
                        convertSliderToStack(s, streamSpacing, newObjects);
                    else
                        ModosuHitObjectGenerationUtils.ConvertSliderToStreamIgnoringRepeats(s, streamSpacing, newObjects);
                }
                else
                {
                    ModosuHitObjectGenerationUtils.ConvertSliderToStream(s, beatLength, divisor, newObjects);
                }
            }

            // Guard against overlapping sliders.
            newObjects.Sort((a, b) => a.StartTime.CompareTo(b.StartTime));

            if (target == SliderTarget.All && conversion == SliderConversion.Streams && newObjects.Count > 1)
            {
                int write = 1;
                double prevStartTime = newObjects[0].StartTime;
                for (int i = 1; i < newObjects.Count; i++)
                {
                    var current = newObjects[i];
                    if (!Precision.AlmostEquals(current.StartTime, prevStartTime, 1d))
                        newObjects[write++] = current;
                    prevStartTime = current.StartTime;
                }

                if (write < newObjects.Count)
                    newObjects.RemoveRange(write, newObjects.Count - write);
            }

            osuBeatmap.HitObjects = newObjects;
        }

        private static void convertSliderToStack(Slider slider, double streamSpacing, List<OsuHitObject> list)
        {
            double endTime = slider.GetEndTime();
            var headSamples = slider.HeadCircle.Samples;
            int i = 0;
            double time = slider.StartTime;

            while (!Precision.DefinitelyBigger(time, endTime, 1))
            {
                list.Add(new HitCircle
                {
                    StartTime = time,
                    Position = slider.Position,
                    NewCombo = i == 0 && slider.NewCombo,
                    Samples = ModosuHitObjectGenerationUtils.CloneSamples(headSamples)
                });

                i += 1;
                time = slider.StartTime + i * streamSpacing;
            }
        }

        private static void convertSliderToSquare(Slider slider, double streamSpacing, List<OsuHitObject> list)
        {
            double endTime = slider.GetEndTime();
            float radius = (float)slider.Radius;
            var headSamples = slider.HeadCircle.Samples;
            int i = 0;
            double time = slider.StartTime;
            Vector2 len = slider.Path.PositionAt(1);
            Vector2 lenHalf = len / 2;
            Vector2 start = slider.Position;
            Span<Vector2> points = stackalloc Vector2[4];
            points[0] = start;
            points[1] = start + lenHalf + lenHalf.PerpendicularLeft;
            points[2] = start + len;
            points[3] = start + lenHalf + lenHalf.PerpendicularRight;

            while (!Precision.DefinitelyBigger(time, endTime, 1))
            {
                list.Add(new HitCircle
                {
                    StartTime = time,
                    Position = ModosuHitObjectGenerationUtils.ClampToPlayfieldWithPadding(points[i % 4], radius),
                    NewCombo = i == 0 && slider.NewCombo,
                    Samples = ModosuHitObjectGenerationUtils.CloneSamples(headSamples)
                });

                i += 1;
                time = slider.StartTime + i * streamSpacing;
            }
        }
    }

    /// <summary>Only shown while all sliders are converted; the last tick reads "No threshold".</summary>
    public partial class NoSlidingStopThresholdSlider : SettingsSlider<double, NoSlidingStopThresholdSlider.ThresholdSliderBar>
    {
        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (SettingSourceObject is OsuModNoSliding mod)
                mod.Target.BindValueChanged(t => Alpha = t.NewValue == OsuModNoSliding.SliderTarget.All ? 1 : 0, true);
        }

        public partial class ThresholdSliderBar : RoundedSliderBar<double>
        {
            public override LocalisableString TooltipText => Current.Value >= OsuModNoSliding.NO_THRESHOLD ? "No threshold" : base.TooltipText;
        }
    }
}
