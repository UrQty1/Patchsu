//Created for Patchsu. Not affiliated with ppy Pty Ltd
// Copyright (c) 2026 Ritsu contributors. Licensed under the MIT Licence.

using System;
using System.Collections.Generic;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.UserInterface;
using osu.Game.Overlays.Mods;
using osu.Game.Overlays.Settings;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Objects;

namespace osu.Game.Rulesets.Osu.Mods
{
    public class OsuModHalfStream : OsuModBeatmapVariant, IHasModSettingPreview
    {
        public override string Name => "Streamline";
        public override ModType Type => ModType.DifficultyReduction;
        public override IconUsage? Icon => OsuIcon.ModStreamline;
        public override string Acronym => "SL";
        public override LocalisableString Description => "Streams are... No more?";

        /// <summary>
        /// Runs of 1/4, 1/6, or 1/8 circles shorter than this are bursts and are left alone.
        /// </summary>
        private const int min_stream_length = 7;

        private const int fallback_group_size = 3;

        private static readonly int[] stream_divisors = { 4, 6, 8 };

        private WeakReference<IBeatmap>? cachedAutoBeatmap;
        private int cachedAutoGroupSize;

        [SettingSource("Burst size", "Auto uses the map's most common burst length.", SettingControlType = typeof(SettingsSlider<int, StreamBurstSizeSlider>))]
        public BindableInt BurstSize { get; } = new BindableInt
        {
            MinValue = 0,
            MaxValue = 16,
        };

        [SettingSource("Beat skips", "How many beats should notes skip between each other.")]
        public BindableInt BeatSkips { get; } = new BindableInt(1)
        {
            MinValue = 1,
            MaxValue = 8,
        };

        protected override LocalisableString GetSettingTooltipText(IBindable bindable)
        {
            if (ReferenceEquals(bindable, BurstSize))
                return StreamBurstSizeSlider.FormatBurstSize(BurstSize.Value);

            return base.GetSettingTooltipText(bindable);
        }

        public ModPreviewContent? CreateSettingPreview(IBindable setting) => CreateSettingPreview(setting, null);

        public ModPreviewContent? CreateSettingPreview(IBindable setting, WorkingBeatmap? beatmap)
        {
            if (ReferenceEquals(setting, BurstSize))
                return RitsuModSettingPreviews.CreateStreamlinePreview(BurstSize.Value, BeatSkips.Value, isBurstSetting: true, BurstSize.Value > 0 ? BurstSize.Value : resolveAutoGroupSize(beatmap));

            if (ReferenceEquals(setting, BeatSkips))
                return RitsuModSettingPreviews.CreateStreamlinePreview(BurstSize.Value, BeatSkips.Value, isBurstSetting: false, BurstSize.Value > 0 ? BurstSize.Value : resolveAutoGroupSize(beatmap));

            return null;
        }

        private int resolveAutoGroupSize(WorkingBeatmap? working)
        {
            if (working == null || working is DummyWorkingBeatmap)
                return fallback_group_size;

            var map = working.Beatmap;
            if (map == null || map.HitObjects.Count == 0)
                return fallback_group_size;

            if (cachedAutoBeatmap != null && cachedAutoBeatmap.TryGetTarget(out var cached) && ReferenceEquals(cached, map))
                return cachedAutoGroupSize;

            int size = findBurstLength(map);
            cachedAutoBeatmap = new WeakReference<IBeatmap>(map);
            cachedAutoGroupSize = size;
            return size;
        }

        public IDisposable? SubscribePreviewDependencies(IBindable setting, Action invalidate)
        {
            if (ReferenceEquals(setting, BurstSize))
                return new ModPreviewSubscription().Watch(BeatSkips, invalidate);

            if (ReferenceEquals(setting, BeatSkips))
                return new ModPreviewSubscription().Watch(BurstSize, invalidate);

            return null;
        }

        protected override void ApplyVariant(OsuBeatmap beatmap)
        {
            var objects = beatmap.HitObjects;
            int groupSize = BurstSize.Value > 0 ? BurstSize.Value : findBurstLength(beatmap);
            int rest = BeatSkips.Value;
            int period = groupSize + rest;
            int minRun = Math.Max(min_stream_length, period + 1);
            var kept = new List<OsuHitObject>(objects.Count);

            for (int start = 0; start < objects.Count;)
            {
                int end = findRunEnd(beatmap, start);

                if (end - start < minRun)
                {
                    for (int i = start; i < end; i++)
                        kept.Add(objects[i]);

                    start = end;
                    continue;
                }

                // A removed note's new combo moves to the next kept note, so combo colours stay where the map has them.
                bool pendingNewCombo = false;
                int pendingComboOffset = 0;

                for (int i = start; i < end; i++)
                {
                    var hitObject = objects[i];

                    if ((i - start) % period < groupSize)
                    {
                        if (pendingNewCombo && !hitObject.NewCombo)
                        {
                            hitObject.NewCombo = true;
                            hitObject.ComboOffset = pendingComboOffset;
                        }

                        pendingNewCombo = false;
                        kept.Add(hitObject);
                    }
                    else if (hitObject.NewCombo && !pendingNewCombo)
                    {
                        pendingNewCombo = true;
                        pendingComboOffset = hitObject.ComboOffset;
                    }
                }

                // Spinners ignore new combos, and the object after one already starts a combo.
                if (pendingNewCombo && end < objects.Count && objects[end] is not Spinner && !objects[end].NewCombo)
                {
                    objects[end].NewCombo = true;
                    objects[end].ComboOffset = pendingComboOffset;
                }

                start = end;
            }

            beatmap.HitObjects = kept;
        }

        /// <summary>
        /// The most common length of the map's bursts (3 to <see cref="min_stream_length"/> - 1 circles), or <see cref="fallback_group_size"/> if it has none.
        /// </summary>
        private static int findBurstLength(IBeatmap beatmap)
        {
            Span<int> counts = stackalloc int[min_stream_length];
            var objects = beatmap.HitObjects;

            for (int start = 0; start < objects.Count;)
            {
                int end = findRunEnd(beatmap, start);
                if (end - start >= 3 && end - start < min_stream_length)
                    counts[end - start]++;

                start = end;
            }

            int best = fallback_group_size;
            for (int length = 3; length < min_stream_length; length++)
            {
                if (counts[length] > counts[best])
                    best = length;
            }

            return best;
        }

        /// <summary>
        /// The end (exclusive) of the run of circles 1/4, 1/6, or 1/8 beat apart starting at <paramref name="start"/>.
        /// </summary>
        private static int findRunEnd(IBeatmap beatmap, int start)
        {
            var objects = beatmap.HitObjects;
            int end = start + 1;
            if (end >= objects.Count || !isCircle(objects[start]) || !isCircle(objects[end]))
                return end;

            var controlPoints = beatmap.ControlPointInfo;
            var prevTiming = controlPoints.TimingPointAt((objects[start].StartTime + objects[end].StartTime) * 0.5);
            int divisor = findStreamDivisor(objects[end].StartTime - objects[start].StartTime, prevTiming.BeatLength);
            if (divisor == 0)
                return end;

            double prevStep = prevTiming.BeatLength / divisor;
            end++;

            while (end < objects.Count && isCircle(objects[end]))
            {
                double gap = objects[end].StartTime - objects[end - 1].StartTime;
                var timing = controlPoints.TimingPointAt((objects[end - 1].StartTime + objects[end].StartTime) * 0.5);

                if (matchesDivisor(gap, timing.BeatLength, divisor))
                {
                    prevTiming = timing;
                    prevStep = timing.BeatLength / divisor;
                    end++;
                    continue;
                }

                // Keep a continuous stream together across a redline that rescales BPM (e.g. 180 BPM 1/4 -> 90 BPM 1/8).
                if (!ReferenceEquals(timing, prevTiming) && Math.Abs(gap - prevStep) <= stepTolerance(prevStep))
                {
                    int newDivisor = findStreamDivisor(gap, timing.BeatLength);
                    if (newDivisor != 0)
                    {
                        divisor = newDivisor;
                        prevTiming = timing;
                        prevStep = timing.BeatLength / divisor;
                        end++;
                        continue;
                    }
                }

                break;
            }

            return end;
        }

        private static bool isCircle(HitObject hitObject) =>
            hitObject is OsuHitObject ? hitObject is HitCircle : hitObject is not IHasPathWithRepeats and not IHasDuration;

        private static int findStreamDivisor(double gap, double beatLength)
        {
            for (int i = 0; i < stream_divisors.Length; i++)
            {
                int divisor = stream_divisors[i];
                if (matchesDivisor(gap, beatLength, divisor))
                    return divisor;
            }

            return 0;
        }

        private static bool matchesDivisor(double gap, double beatLength, int divisor)
        {
            if (beatLength <= 0)
                return false;

            double step = beatLength / divisor;
            return Math.Abs(gap - step) <= stepTolerance(step);
        }

        private static double stepTolerance(double step) => Math.Min(step * 0.12, Math.Clamp(step * 0.1, 3, 10));
    }

    public partial class StreamBurstSizeSlider : RoundedSliderBar<int>
    {
        public StreamBurstSizeSlider()
        {
            KeyboardStep = 1;
        }

        public override LocalisableString TooltipText => FormatBurstSize(Current.Value);

        public static LocalisableString FormatBurstSize(int value) => value == 0 ? "Auto" : value.ToString();
    }
}
