//Patched for Patchsu
// Adapted from Modosu (Azuuryy), GPL-3.0. See LICENCE-Modosu-RandomV2.txt.

using System;
using System.Collections.Generic;
using osu.Framework.Bindables;
using osu.Game.Configuration;
using osu.Game.Overlays.Settings;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Utils;

namespace osu.Game.Rulesets.Osu.Mods
{
    public partial class OsuModRandomV2
    {
        public int LatestTransformationVersion => 2;

        public int DefaultTransformationVersion => CustomAngle.Value && (usesSeparatePatterns || MirrorResponses.Value || ProgressiveSpacing.Value || LiteralStreamPatterns.Value || spacesBurstsSeparately) ? 2 : 1;

        /// <summary>
        /// Whether the per note type lists are used. "Per note type" is the default, but scores only save settings that differ from
        /// their default, so a score made with "Same for all notes" (the old default) has its shared list and no per note type lists.
        /// Those keep using the shared list, so they replay the same.
        /// </summary>
        private bool usesSeparatePatterns => SeparatePatterns.Value && (JumpPatterns.Value | StreamPatterns.Value | BurstPatterns.Value) != 0;

        [SettingSource("Pattern mode", "Use one pattern list for every note, or separate lists for jumps, streams (6+ fast notes) and bursts (3-5 fast notes).", 13, SettingControlType = typeof(PatternModeSetting))]
        public BindableBool SeparatePatterns { get; } = new BindableBool(true);

        [SettingSource("Jump patterns", "Shapes for runs of 4 or more jump circles.", 15, SettingControlType = typeof(CategoryPatternSetting))]
        public BindableInt JumpPatterns { get; } = new BindableInt();

        [SettingSource("Stream patterns", "Shapes for runs of 6 or more fast notes.", 16, SettingControlType = typeof(CategoryPatternSetting))]
        public BindableInt StreamPatterns { get; } = new BindableInt();

        [SettingSource("Literal shaped streams", "Instead of resembling patterns while trying to keep the original map flow, streams convert into the LITERAL shapes you've selected with increased spacing so they don't overlap.", 17, SettingControlType = typeof(LiteralStreamsToggle))]
        public BindableBool LiteralStreamPatterns { get; } = new BindableBool();

        [SettingSource("Burst patterns", "Shapes for runs of 3 to 5 fast notes.", 18, SettingControlType = typeof(CategoryPatternSetting))]
        public BindableInt BurstPatterns { get; } = new BindableInt();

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

        [SettingSource("Mirrored responses", "Every pattern is followed by a mirrored copy of itself before the next pattern starts.", 19, SettingControlType = typeof(MirroredResponsesSetting))]
        public BindableBool MirrorResponses { get; } = new BindableBool();

        [SettingSource("Progressive spacing", "A pattern gets 4% wider every time it repeats, up to 12%. Resets after breaks.", 20, SettingControlType = typeof(AdvancedPatternToggle))]
        public BindableBool ProgressiveSpacing { get; } = new BindableBool();

        private void applyAdvancedPatterns(OsuBeatmap beatmap, IReadOnlyList<OsuHitObjectGenerationUtils.ObjectPositionInfo> positionInfos)
        {
            bool separate = usesSeparatePatterns;
            bool mirror = MirrorResponses.Value;
            bool progressive = ProgressiveSpacing.Value;
            var jumps = new PatternCycle(separate ? JumpPatterns.Value : PatternMask.Value, mirror, progressive);
            var streams = new PatternCycle(separate ? StreamPatterns.Value : PatternMask.Value, mirror, progressive);
            var bursts = new PatternCycle(separate ? BurstPatterns.Value : PatternMask.Value, mirror, progressive);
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

            protected override void LoadComplete()
            {
                base.LoadComplete();

                if (SettingSourceObject is not OsuModRandomV2 mod)
                    return;

                separate = mod.SeparatePatterns.GetBoundCopy();
                sharedMask = mod.PatternMask.GetBoundCopy();
                streamMask = mod.StreamPatterns.GetBoundCopy();

                sharedMask.BindValueChanged(_ => updateVisibility());
                streamMask.BindValueChanged(_ => updateVisibility());
                separate.BindValueChanged(_ => updateVisibility(), true);
            }

            private void updateVisibility()
            {
                int mask = separate!.Value ? streamMask!.Value : sharedMask!.Value;
                if ((mask & known_pattern_mask) != 0)
                    Show();
                else
                    Hide();
            }

            protected override void Dispose(bool isDisposing)
            {
                separate?.UnbindAll();
                sharedMask?.UnbindAll();
                streamMask?.UnbindAll();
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
