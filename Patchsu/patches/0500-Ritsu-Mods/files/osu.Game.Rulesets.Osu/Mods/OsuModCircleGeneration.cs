//Created for Patchsu. Not affiliated with ppy Pty Ltd
// Adapted from Modosu (Azuuryy), GPL-3.0. See LICENCE-Modosu.txt.

using System;
using System.Collections.Generic;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.UserInterface;
using osu.Game.Overlays.Mods;
using osu.Game.Overlays.Settings;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Objects;
using osuTK;

namespace osu.Game.Rulesets.Osu.Mods
{
    /// <summary>
    /// Generates hit circles in a square spiral pattern.
    /// </summary>
    public partial class OsuModCircleGeneration : Mod, IApplicableToBeatmap, IModosuMod, IHasModSettingPreview
    {
        public override bool ValidForMultiplayer => false;
        public override bool ValidForMultiplayerAsFreeMod => false;

        public override string Name => "Circle Generation";
        public override IconUsage? Icon => OsuIcon.ModCircleGeneration;
        public override string Acronym => "CG";
        public override ModType Type => ModType.Conversion;
        public override LocalisableString Description => "Generate hit circles in a square pattern.";

        // Strict Tracking expects its own sliders, and kicksliders are plain ones.
        private static readonly Type[] incompatible_mods = { typeof(OsuModBeatmapVariant), typeof(OsuModStrictTracking) };
        public override Type[] IncompatibleMods => incompatible_mods;

        private static readonly HitSampleInfo hit_normal = new HitSampleInfo(HitSampleInfo.HIT_NORMAL);

        [SettingSource("Divisor", "Divisor selector")]
        public BindableInt Divisor { get; } = new BindableInt(2)
        {
            MinValue = 1,
            MaxValue = 16,
        };

        [SettingSource("Distance", "Distance")]
        public BindableInt Distance { get; } = new BindableInt(50)
        {
            MinValue = 1,
            MaxValue = 200,
        };

        [SettingSource("BreakDistance", "Break Distance")]
        public BindableInt BreakDistance { get; } = new BindableInt(50)
        {
            MinValue = 1,
            MaxValue = 200,
        };

        [SettingSource("Include breaks?", "Add breaks")]
        public Bindable<bool> Break { get; } = new BindableBool(false);

        // Visible when Break is true
        [SettingSource("Break interval", "Break every x objects", SettingControlType = typeof(CGBreakIntervalSetting))]
        public BindableInt BreakInterval { get; } = new BindableInt(100)
        {
            MinValue = 1,
            MaxValue = 500,
        };

        [SettingSource("Break duration (in hitobjects)", "Break for x circles")]
        public BindableInt BreakObjects { get; } = new BindableInt(25)
        {
            MinValue = 1,
            MaxValue = 100,
        };

        [SettingSource("Full map?", "Full map or just a part")]
        public Bindable<bool> FullMap { get; } = new BindableBool(true);

        // Visible when FullMap is false
        [SettingSource("Offset (in circles)", "Offset in circles", SettingControlType = typeof(CGOffsetSetting))]
        public BindableInt Offset { get; } = new BindableInt(0)
        {
            MinValue = 0,
            MaxValue = 5000,
            Precision = 1,
        };

        // Visible when FullMap is false
        [SettingSource("Hitobjects count", "How many circles", SettingControlType = typeof(CGCountSetting))]
        public BindableInt Count { get; } = new BindableInt(0)
        {
            MinValue = 0,
            MaxValue = 5000,
            Precision = 100,
        };

        [SettingSource("Increasing?", "3 then 6 then 9 circles etc")]
        public Bindable<bool> Increasing { get; } = new BindableBool(false);

        [SettingSource("Kickslider", "Replace break gap with a repeating slider")]
        public Bindable<bool> Kickslider { get; } = new BindableBool(false);

        public ModPreviewContent? CreateSettingPreview(IBindable setting)
            => ReferenceEquals(setting, Kickslider)
                ? RitsuModSettingPreviews.CreateCircleGenKicksliderPreview(Kickslider.Value)
                : null;

        private Slider createKickslider(double startTime, double duration, Vector2 position, OsuBeatmap osuBeatmap, double beatLength, int breakObjects)
        {
            int repeatCount = breakObjects - 1;
            double velocity = 100 * osuBeatmap.Difficulty.SliderMultiplier / beatLength;
            double targetDistance = (duration * velocity) / (repeatCount + 1);

            var slider = new Slider
            {
                Position = position,
                RepeatCount = repeatCount,
                StartTime = startTime,
                Path = new SliderPath(new[]
                {
                    new PathControlPoint(new Vector2(0, 0)),
                    new PathControlPoint(new Vector2((float)targetDistance, 0))
                }),
                Samples = new List<HitSampleInfo>(1) { hit_normal }
            };
            slider.ApplyDefaults(osuBeatmap.ControlPointInfo, osuBeatmap.Difficulty);
            return slider;
        }

        public void ApplyToBeatmap(IBeatmap beatmap)
        {
            if (beatmap is not OsuBeatmap osuBeatmap || osuBeatmap.HitObjects.Count == 0)
                return;

            var sourceObjects = osuBeatmap.HitObjects;
            var firstHitObject = sourceObjects[0];
            double lastTime = sourceObjects[^1].StartTime;
            double firstTime = firstHitObject.StartTime;

            int divisor = Divisor.Value;
            float spacing = Distance.Value;
            float breakDistance = BreakDistance.Value;
            bool hasBreak = Break.Value;
            int configuredBreakInterval = BreakInterval.Value;
            int breakObjects = BreakObjects.Value;
            bool fullMap = FullMap.Value;
            int offset = Offset.Value;
            int count = Count.Value;
            bool increasing = Increasing.Value;
            bool kicksliderEnabled = Kickslider.Value;

            if (!fullMap)
                firstTime += offset * (osuBeatmap.ControlPointInfo.TimingPointAt(firstTime).BeatLength / divisor);

            var hitObjects = new List<OsuHitObject>();
            int circlesSinceLastBreak = 0;
            int breakInterval = 3;

            HitCircle? firstCircle = null;
            for (int i = 0; i < sourceObjects.Count; i++)
            {
                if (sourceObjects[i] is HitCircle hc)
                {
                    firstCircle = hc;
                    break;
                }
            }

            HitCircle circle;
            do
            {
                int cornerIndex = hitObjects.Count % 4;
                Vector2 position;

                if (hitObjects.Count == 0)
                {
                    position = Vector2.Zero;
                }
                else
                {
                    Vector2 prevPosition = hitObjects[^1].Position;
                    position = cornerIndex switch
                    {
                        1 => prevPosition + new Vector2(spacing, 0),
                        2 => prevPosition + new Vector2(0, spacing),
                        3 => prevPosition + new Vector2(-spacing, 0),
                        0 => prevPosition + new Vector2(0, -spacing),
                        _ => Vector2.Zero,
                    };
                }

                circle = new HitCircle
                {
                    Position = position,
                    NewCombo = cornerIndex == 0,
                    Samples = new List<HitSampleInfo>(1) { hit_normal }
                };

                circle.ApplyDefaults(osuBeatmap.ControlPointInfo, osuBeatmap.Difficulty);
                var previousCircle = hitObjects.Count > 0 ? hitObjects[^1] : null;
                circle.UpdateComboInformation(previousCircle);

                double nextStartTime;

                if (previousCircle == null)
                {
                    nextStartTime = osuBeatmap.ControlPointInfo.GetClosestSnappedTime(firstTime);
                }
                else
                {
                    double fullBeatLength = osuBeatmap.ControlPointInfo.TimingPointAt(previousCircle.StartTime).BeatLength;
                    double beatLength = fullBeatLength / divisor;
                    nextStartTime = previousCircle.StartTime + beatLength;

                    bool isIncreasingBreak = increasing && circlesSinceLastBreak >= breakInterval;
                    bool isRegularBreak = !increasing && hasBreak && hitObjects.Count % configuredBreakInterval == 0;

                    if (isIncreasingBreak || isRegularBreak)
                    {
                        double breakDuration = beatLength * breakObjects;
                        if (kicksliderEnabled)
                        {
                            var kickslider = createKickslider(previousCircle.StartTime + beatLength, breakDuration, previousCircle.Position + new Vector2(spacing, 0), osuBeatmap, fullBeatLength, breakObjects);
                            hitObjects.Add(kickslider);
                            nextStartTime = kickslider.EndTime + beatLength;
                        }
                        else
                        {
                            nextStartTime += breakDuration;
                            if (isRegularBreak)
                                circle.Position += new Vector2(breakDistance, breakDistance);
                        }

                        if (isIncreasingBreak)
                        {
                            breakInterval++;
                            circlesSinceLastBreak = 0;
                        }
                    }
                }

                circle.StartTime = osuBeatmap.ControlPointInfo.GetClosestSnappedTime(nextStartTime);
                circle.TimePreempt = firstHitObject.TimePreempt;
                if (firstCircle != null)
                    circle.TimeFadeIn = firstCircle.TimeFadeIn;

                hitObjects.Add(circle);

                if (increasing)
                    circlesSinceLastBreak++;

                if (!fullMap && count > 0 && hitObjects.Count > count)
                    break;
            } while (circle.StartTime < lastTime);

            osuBeatmap.HitObjects = hitObjects;
            beatmap.Breaks.Clear();
        }

        // --- Visibility settings ---

        // Visible when Break is true
        public partial class CGBreakIntervalSetting : SettingsSlider<int>
        {
            protected override void LoadComplete()
            {
                base.LoadComplete();
                if (SettingSourceObject is OsuModCircleGeneration mod)
                {
                    mod.Break.BindValueChanged(val =>
                    {
                        if (val.NewValue) Show(); else Hide();
                    }, true);
                }
            }
        }

        // Visible when FullMap is false
        public partial class CGOffsetSetting : SettingsSlider<int>
        {
            protected override void LoadComplete()
            {
                base.LoadComplete();
                if (SettingSourceObject is OsuModCircleGeneration mod)
                {
                    mod.FullMap.BindValueChanged(val =>
                    {
                        if (!val.NewValue) Show(); else Hide();
                    }, true);
                }
            }
        }

        // Visible when FullMap is false
        public partial class CGCountSetting : SettingsSlider<int, CGObjectCountSliderBar>
        {
            protected override void LoadComplete()
            {
                base.LoadComplete();
                if (SettingSourceObject is OsuModCircleGeneration mod)
                {
                    mod.FullMap.BindValueChanged(val =>
                    {
                        if (!val.NewValue) Show(); else Hide();
                    }, true);
                }
            }
        }

        public partial class CGObjectCountSliderBar : RoundedSliderBar<int>
        {
            public override LocalisableString TooltipText => Current.Value == 0 ? "No limit" : base.TooltipText;
        }
    }
}
