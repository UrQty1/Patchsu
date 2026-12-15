//Created for Patchsu. Not affiliated with ppy Pty Ltd
// Adapted from Modosu (Azuuryy), GPL-3.0. See LICENCE-Modosu-RandomV2.txt.

using System;
using System.Collections.Generic;
using System.Globalization;
using osu.Framework.Bindables;
using osu.Framework.Utils;
using osu.Game.Configuration;
using osu.Game.Overlays.Settings;
using osu.Game.Patchsu;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Utils;

namespace osu.Game.Rulesets.Osu.Mods
{
    public partial class OsuModRandomV2
    {
        public const string DEFAULT_PATTERN_COUNT_RANGE = "0-16";

        public int LatestTransformationVersion => 2;

        public int DefaultTransformationVersion => (CustomAngle.Value || hasActiveAutoRandomize) && (usesSeparatePatterns || MirrorResponses.Value || ProgressiveSpacing.Value || LiteralStreamPatterns.Value || spacesBurstsSeparately) ? 2 : 1;

        private bool hasAnySeparatePatterns => (JumpPatterns.Value | StreamPatterns.Value | BurstPatterns.Value) != 0
                                               || AutoRandomizeJumps.Value || AutoRandomizeStreams.Value || AutoRandomizeBursts.Value;

        /// <summary>
        /// Whether the per note type lists are used. "Per note type" is the default, but scores only save settings that differ from
        /// their default, so a score made with "Same for all notes" (the old default) has its shared list and no per note type lists.
        /// Those keep using the shared list, so they replay the same.
        /// </summary>
        private bool usesSeparatePatterns => SeparatePatterns.Value && hasAnySeparatePatterns;

        private bool hasActiveAutoRandomize => usesSeparatePatterns
            ? AutoRandomizeJumps.Value || AutoRandomizeStreams.Value || AutoRandomizeBursts.Value
            : AutoRandomizePatterns.Value;

        [SettingSource("Pattern mode", "Use one pattern list for every note, or separate lists for jumps, streams (6+ fast notes) and bursts (3-5 fast notes).", 13, SettingControlType = typeof(PatternModeSetting))]
        public BindableBool SeparatePatterns { get; } = new BindableBool(true);

        [SettingSource("Auto-randomize", "Pick a random set of patterns from all 16 on each play or retry, independent of Seed.", 15, SettingControlType = typeof(SharedAutoRandomizeToggle))]
        public BindableBool AutoRandomizePatterns { get; } = new BindableBool();

        [SettingSource("Pattern count", "Minimum and maximum number of patterns to pick (0 = true random, can roll 0 patterns).", 16, SettingControlType = typeof(SharedPatternCountRangeSetting))]
        public Bindable<string> AutoRandomizePatternsRange { get; } = new Bindable<string>(DEFAULT_PATTERN_COUNT_RANGE);

        [SettingSource("Jump patterns", "Shapes for runs of 4 or more jump circles.", 17, SettingControlType = typeof(JumpPatternSetting))]
        public BindableInt JumpPatterns { get; } = new BindableInt();

        [SettingSource("Auto-randomize", "Pick a random set of jump patterns from all 16 on each play or retry, independent of Seed.", 18, SettingControlType = typeof(CategoryAutoRandomizeToggle))]
        public BindableBool AutoRandomizeJumps { get; } = new BindableBool();

        [SettingSource("Pattern count", "Minimum and maximum number of jump patterns to pick (0 = true random, can roll 0 patterns).", 19, SettingControlType = typeof(JumpPatternCountRangeSetting))]
        public Bindable<string> AutoRandomizeJumpsRange { get; } = new Bindable<string>(DEFAULT_PATTERN_COUNT_RANGE);

        [SettingSource("Stream patterns", "Shapes for runs of 6 or more fast notes.", 20, SettingControlType = typeof(StreamPatternSetting))]
        public BindableInt StreamPatterns { get; } = new BindableInt();

        [SettingSource("Auto-randomize", "Pick a random set of stream patterns from all 16 on each play or retry, independent of Seed.", 21, SettingControlType = typeof(CategoryAutoRandomizeToggle))]
        public BindableBool AutoRandomizeStreams { get; } = new BindableBool();

        [SettingSource("Pattern count", "Minimum and maximum number of stream patterns to pick (0 = true random, can roll 0 patterns).", 22, SettingControlType = typeof(StreamPatternCountRangeSetting))]
        public Bindable<string> AutoRandomizeStreamsRange { get; } = new Bindable<string>(DEFAULT_PATTERN_COUNT_RANGE);

        [SettingSource("Literal shaped streams", "Instead of resembling patterns while trying to keep the original map flow, streams convert into the LITERAL shapes you've selected with increased spacing so they don't overlap.", 23, SettingControlType = typeof(LiteralStreamsToggle))]
        public BindableBool LiteralStreamPatterns { get; } = new BindableBool();

        [SettingSource("Burst patterns", "Shapes for runs of 3 to 5 fast notes.", 24, SettingControlType = typeof(BurstPatternSetting))]
        public BindableInt BurstPatterns { get; } = new BindableInt();

        [SettingSource("Auto-randomize", "Pick a random set of burst patterns from all 16 on each play or retry, independent of Seed.", 25, SettingControlType = typeof(CategoryAutoRandomizeToggle))]
        public BindableBool AutoRandomizeBursts { get; } = new BindableBool();

        [SettingSource("Pattern count", "Minimum and maximum number of burst patterns to pick (0 = true random, can roll 0 patterns).", 26, SettingControlType = typeof(BurstPatternCountRangeSetting))]
        public Bindable<string> AutoRandomizeBurstsRange { get; } = new Bindable<string>(DEFAULT_PATTERN_COUNT_RANGE);

        [SettingSource("Burst spacing", "How much further apart burst notes get. At 1x bursts are spaced like streams.", 4,
            SettingControlType = typeof(BurstSpacingSetting))]
        public BindableFloat BurstDistanceMultiplier { get; } = new BindableFloat(1)
        {
            MinValue = 1,
            MaxValue = 4,
            Precision = 0.1f,
        };

        [SettingSource("Equalize bursts", "Equal out the general spacing preserving original map distance.", 5,
            SettingControlType = typeof(ExpoBurstsSetting))]
        public BindableBool ExpoBursts { get; } = new BindableBool();

        [SettingSource("Mirrored responses", "Every pattern is followed by a mirrored copy of itself before the next pattern starts.", 27, SettingControlType = typeof(MirroredResponsesSetting))]
        public BindableBool MirrorResponses { get; } = new BindableBool();

        [SettingSource("Progressive spacing", "A pattern gets 4% wider every time it repeats, up to 12%. Resets after breaks.", 28, SettingControlType = typeof(AdvancedPatternToggle))]
        public BindableBool ProgressiveSpacing { get; } = new BindableBool();

        internal static (int Min, int Max) ParsePatternCountRange(string? raw)
        {
            if (!string.IsNullOrEmpty(raw))
            {
                int sep = raw.IndexOf('-');
                if (sep > 0 && sep + 1 < raw.Length
                    && int.TryParse(raw.AsSpan(0, sep), NumberStyles.Integer, CultureInfo.InvariantCulture, out int min)
                    && int.TryParse(raw.AsSpan(sep + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int max))
                {
                    min = Math.Clamp(min, 0, patterns.Length);
                    max = Math.Clamp(max, 0, patterns.Length);
                    if (min > max)
                        (min, max) = (max, min);
                    return (min, max);
                }
            }

            return (0, patterns.Length);
        }

        internal static string FormatPatternCountRange(int min, int max)
        {
            min = Math.Clamp(min, 0, patterns.Length);
            max = Math.Clamp(max, 0, patterns.Length);
            if (min > max)
                (min, max) = (max, min);

            return FormattableString.Invariant($"{min}-{max}");
        }

        internal static int RollPatternMask(Random rng, string? rawRange, bool allowZero = true) => rollPatternMask(rng, rawRange, allowZero);

        private static int rollPatternMask(Random rng, string? rawRange, bool allowZero = true)
        {
            var (min, max) = ParsePatternCountRange(rawRange);
            if (min == 0 && max == 0)
                max = patterns.Length;
            if (!allowZero && min == 0)
                min = 1;

            int count = rng.Next(min, max + 1);
            if (count <= 0)
                return 0;
            if (count >= patterns.Length)
                return known_pattern_mask;

            Span<int> indices = stackalloc int[patterns.Length];
            for (int i = 0; i < indices.Length; i++)
                indices[i] = i;

            int mask = 0;
            for (int i = 0; i < count; i++)
            {
                int pick = rng.Next(i, indices.Length);
                (indices[i], indices[pick]) = (indices[pick], indices[i]);
                mask |= patterns[indices[i]].Mask;
            }

            return mask;
        }

        bool IRetrySeededMod.KeepSeedOnEarlyRetry
        {
            get
            {
                var setting = RandomV2Settings.GetKeepSeedOnEarlyRetry();
                bool keep = setting.Value;
                setting.UnbindAll();
                return keep;
            }
        }

        public void PrepareForDifficultyPreview() =>commitAutoRandomizedPatterns(explicitPatternSeed: 0, allowZero: false);

        /// <summary>
        /// Resolves any enabled Auto-randomize categories into concrete pattern bitmasks on this mod instance
        /// using an independent random trigger (separate from Seed), and turns Auto-randomize
        /// off on this gameplay clone so saved scores, replays, results tooltips and "Use these mods" all carry the exact rolled patterns.
        /// </summary>
        internal void CommitAutoRandomizedPatterns(int? explicitPatternSeed = null, bool allowZero = true) => commitAutoRandomizedPatterns(explicitPatternSeed, allowZero);

        private void commitAutoRandomizedPatterns(int? explicitPatternSeed = null, bool allowZero = true)
        {
            if (!hasActiveAutoRandomize)
                return;

            bool separate = usesSeparatePatterns;
            var patternRng = new Random(explicitPatternSeed ?? RNG.Next());

            if (separate)
            {
                if (AutoRandomizeJumps.Value)
                {
                    JumpPatterns.Value = rollPatternMask(patternRng, AutoRandomizeJumpsRange.Value, allowZero);
                    AutoRandomizeJumps.Value = false;
                    AutoRandomizeJumpsRange.SetDefault();
                }

                if (AutoRandomizeStreams.Value)
                {
                    StreamPatterns.Value = rollPatternMask(patternRng, AutoRandomizeStreamsRange.Value, allowZero);
                    AutoRandomizeStreams.Value = false;
                    AutoRandomizeStreamsRange.SetDefault();
                }

                if (AutoRandomizeBursts.Value)
                {
                    BurstPatterns.Value = rollPatternMask(patternRng, AutoRandomizeBurstsRange.Value, allowZero);
                    AutoRandomizeBursts.Value = false;
                    AutoRandomizeBurstsRange.SetDefault();
                }

                // If every per-type list ended up empty (e.g. all rolled 0), clear any leftover shared PatternMask
                // so usesSeparatePatterns becoming false cannot fall back to patterns that were never rolled.
                if ((JumpPatterns.Value | StreamPatterns.Value | BurstPatterns.Value) == 0)
                    PatternMask.SetDefault();
            }
            else if (AutoRandomizePatterns.Value)
            {
                PatternMask.Value = rollPatternMask(patternRng, AutoRandomizePatternsRange.Value, allowZero);
                AutoRandomizePatterns.Value = false;
                AutoRandomizePatternsRange.SetDefault();
            }

            bool anyPatterns = separate
                ? (JumpPatterns.Value | StreamPatterns.Value | BurstPatterns.Value) != 0
                : PatternMask.Value != 0;

            if (anyPatterns && !CustomAngle.Value)
            {
                CustomAngle.Value = true;
                Angle.Value = AngleEnum.Custom;
            }
        }

        private static string formatCategoryDescription(int manualMask, bool autoRandomize, string? rawRange)
        {
            if (!autoRandomize)
                return formatPatternMask(manualMask);

            var (min, max) = ParsePatternCountRange(rawRange);
            if (min == 0 && max == 0)
                max = patterns.Length;

            if (min == max)
                return FormattableString.Invariant($"Auto ({min})");

            return FormattableString.Invariant($"Auto ({min}–{max})");
        }

        private void applyAdvancedPatterns(OsuBeatmap beatmap, IReadOnlyList<OsuHitObjectGenerationUtils.ObjectPositionInfo> positionInfos,
                                           int jumpMask, int streamMask, int burstMask)
        {
            bool mirror = MirrorResponses.Value;
            bool progressive = ProgressiveSpacing.Value;
            var jumps = new PatternCycle(jumpMask, mirror, progressive);
            var streams = new PatternCycle(streamMask, mirror, progressive);
            var bursts = new PatternCycle(burstMask, mirror, progressive);
            bool separateBursts = spacesBurstsSeparately;
            var objects = beatmap.HitObjects;
            var timingCursor = new TimingPointCursor(beatmap.ControlPointInfo);
            int breakIndex = 0;

            for (int start = 0; start < objects.Count;)
            {
                double time = objects[start].StartTime;
                bool afterBreak = breakIndex < beatmap.Breaks.Count && beatmap.Breaks[breakIndex].EndTime <= time;
                while (breakIndex < beatmap.Breaks.Count && beatmap.Breaks[breakIndex].EndTime <= time)
                    breakIndex++;

                if (start > 0 && (afterBreak || time - objects[start - 1].GetEndTime() >= timingCursor.At(time).BeatLength * 4))
                {
                    jumps.ResetProgression();
                    streams.ResetProgression();
                    bursts.ResetProgression();
                }

                if (objects[start] is HitCircle && startsRapidRun(beatmap, start, ref timingCursor))
                {
                    int end = start + 1;
                    while (end < objects.Count && isPatternRapidPair(beatmap, end - 1, end, ref timingCursor))
                        end++;

                    var cycle = end - start >= 6 ? streams : bursts;
                    if (cycle.Patterns.Length > 0 && end - start >= 3)
                        fitPattern(beatmap, positionInfos, start, end - 1, cycle, ref timingCursor, cycle == bursts && separateBursts);

                    start = end;
                    continue;
                }

                if (jumps.Patterns.Length == 0 || !isJumpObject(beatmap, start, ref timingCursor))
                {
                    start++;
                    continue;
                }

                int jumpEnd = scanJumpRun(beatmap, start, ref timingCursor);
                if (jumpEnd - start >= 4)
                    fitPattern(beatmap, positionInfos, start, jumpEnd - 1, jumps, ref timingCursor);

                start = jumpEnd;
            }
        }

        private bool startsRapidRun(OsuBeatmap beatmap, int start, ref TimingPointCursor timingCursor) => start + 2 < beatmap.HitObjects.Count
                                                                                                         && isPatternRapidPair(beatmap, start, start + 1, ref timingCursor)
                                                                                                         && isPatternRapidPair(beatmap, start + 1, start + 2, ref timingCursor);

        private bool isPatternRapidPair(OsuBeatmap beatmap, int left, int right, ref TimingPointCursor timingCursor)
        {
            if (beatmap.HitObjects[left] is not HitCircle previous || beatmap.HitObjects[right] is not (HitCircle or Slider))
                return false;

            OsuHitObject current = beatmap.HitObjects[right];
            double gap = current.StartTime - previous.StartTime;
            double beatLength = timingCursor.At(current.StartTime).BeatLength;
            if (ApplyThresholdToPatterns.Value)
                return gap > 0 && gap + 1 < beatLength / Divisor.Value;

            return gap > 0 && gap <= beatLength / 3 + 1;
        }

        private sealed class PatternCycle
        {
            public readonly Pattern[] Patterns;
            public readonly bool CanCycleChunks;
            private readonly bool mirrorResponses;
            private readonly bool progressiveSpacing;
            private readonly int[]? repetitions;
            private (Pattern Pattern, int Side)? response;
            private int next;
            private Pattern? last;

            public PatternCycle(int mask, bool mirrorResponses = false, bool progressiveSpacing = false)
            {
                int count = 0;
                for (int i = 0; i < patterns.Length; i++)
                {
                    if ((patterns[i].Mask & mask) != 0)
                        count++;
                }

                if (count == 0)
                {
                    Patterns = Array.Empty<Pattern>();
                }
                else
                {
                    Patterns = new Pattern[count];
                    int idx = 0;
                    for (int i = 0; i < patterns.Length; i++)
                    {
                        if ((patterns[i].Mask & mask) != 0)
                            Patterns[idx++] = patterns[i];
                    }
                }

                this.mirrorResponses = mirrorResponses;
                this.progressiveSpacing = progressiveSpacing;
                CanCycleChunks = Patterns.Length > 1 || mirrorResponses || progressiveSpacing;
                if (progressiveSpacing && count > 0)
                    repetitions = new int[patterns.Length];
                next = Patterns.Length;
            }

            public Pattern Take(Random rng)
            {
                if (next == Patterns.Length)
                {
                    rng.Shuffle(Patterns.AsSpan());
                    if (Patterns.Length > 1 && Patterns[0] == last)
                        (Patterns[0], Patterns[1]) = (Patterns[1], Patterns[0]);
                    next = 0;
                }

                return last = Patterns[next++];
            }

            public (Pattern Pattern, int? Side, float Spacing) TakeChunk(Random rng)
            {
                var pending = response;
                response = null;
                var pat = pending?.Pattern ?? Take(rng);
                float sp = progressiveSpacing ? 1 + 0.04f * Math.Min(3, repetitions![pat.Index]) : 1f;
                return (pat, pending?.Side, sp);
            }

            public void RecordChunk(Pattern pat, int side, bool wasResponse)
            {
                if (repetitions != null)
                {
                    ref int reps = ref repetitions[pat.Index];
                    if (reps < 3)
                        reps++;
                }

                if (mirrorResponses && !wasResponse)
                    response = (pat, -side);
            }

            public void ResetProgression()
            {
                response = null;
                if (repetitions != null)
                    Array.Clear(repetitions);
            }
        }

        /// <summary>
        /// Literal shapes only change streams, so the toggle only shows while streams have patterns
        /// (the stream list with per note type lists, the shared list otherwise).
        /// </summary>
        public partial class LiteralStreamsToggle : SettingsCheckbox
        {
            private IBindable<bool>? separate;
            private IBindable<int>? sharedMask;
            private IBindable<int>? streamMask;
            private IBindable<bool>? autoShared;
            private IBindable<bool>? autoStreams;

            protected override void LoadComplete()
            {
                base.LoadComplete();

                if (SettingSourceObject is not OsuModRandomV2 mod)
                    return;

                separate = mod.SeparatePatterns.GetBoundCopy();
                sharedMask = mod.PatternMask.GetBoundCopy();
                streamMask = mod.StreamPatterns.GetBoundCopy();
                autoShared = mod.AutoRandomizePatterns.GetBoundCopy();
                autoStreams = mod.AutoRandomizeStreams.GetBoundCopy();

                sharedMask.BindValueChanged(_ => updateVisibility());
                streamMask.BindValueChanged(_ => updateVisibility());
                autoShared.BindValueChanged(_ => updateVisibility());
                autoStreams.BindValueChanged(_ => updateVisibility());
                separate.BindValueChanged(_ => updateVisibility(), true);
            }

            private void updateVisibility()
            {
                bool active = separate!.Value
                    ? (streamMask!.Value & known_pattern_mask) != 0 || autoStreams!.Value
                    : (sharedMask!.Value & known_pattern_mask) != 0 || autoShared!.Value;

                if (active)
                    Show();
                else
                    Hide();
            }

            protected override void Dispose(bool isDisposing)
            {
                separate?.UnbindAll();
                sharedMask?.UnbindAll();
                streamMask?.UnbindAll();
                autoShared?.UnbindAll();
                autoStreams?.UnbindAll();
                base.Dispose(isDisposing);
            }
        }

        /// <summary>
        /// Pattern options that only do something once a pattern is selected.
        /// </summary>
        public partial class AdvancedPatternToggle : SettingsCheckbox
        {
            private ActivePatternsWatcher? watcher;

            protected override void LoadComplete()
            {
                base.LoadComplete();

                if (SettingSourceObject is OsuModRandomV2 mod)
                    watcher = new ActivePatternsWatcher(mod, active =>
                    {
                        if (active)
                            Show();
                        else
                            Hide();
                    });
            }

            protected override void Dispose(bool isDisposing)
            {
                watcher?.Dispose();
                base.Dispose(isDisposing);
            }
        }
    }
}
