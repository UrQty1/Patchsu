// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Beatmaps.Gimmicks
{
    /// <summary>
    /// Patchsu (0012): effective section difficulty at a point in gameplay (ignoring per-object overrides).
    /// </summary>
    public readonly struct GimmickDifficultySnapshot
    {
        public float CircleSize { get; init; }
        public float ApproachRate { get; init; }
        public float OverallDifficulty { get; init; }
        public float DrainRate { get; init; }
        public float SliderTickRate { get; init; }

        /// <summary>
        /// True when any active section modifies difficulty or changes Hard Rock / One Eye state.
        /// </summary>
        public bool ModifiesDifficulty { get; init; }

        /// <summary>
        /// True when any active section sets a custom slider tick rate.
        /// </summary>
        public bool ModifiesSliderTickRate { get; init; }

        /// <summary>
        /// True when an active difficulty-modifying section is currently ramping gradually.
        /// </summary>
        public bool IsGradual { get; init; }
    }

    /// <summary>
    /// Patchsu (0012): precomputed gameplay timeline of gimmick section difficulty and effective mods over time.
    /// Built once when loading a beatmap so gameplay HUD updates allocate nothing per frame.
    /// </summary>
    public sealed class GimmickGameplayTimeline
    {
        public BeatmapGimmicks Gimmicks { get; }

        /// <summary>
        /// Last hit object start time, matching <see cref="BeatmapGimmicks.ValueAt"/> gradual ramps.
        /// </summary>
        public double MapEnd { get; }

        /// <summary>
        /// Last hit object end time, used for open-ended sections' remaining time.
        /// </summary>
        public double LastObjectEndTime { get; }

        public IReadOnlyList<Mod> SelectedMods { get; }

        /// <summary>
        /// Merged intervals covering the full timeline where consecutive intervals have different effective mods.
        /// </summary>
        public IReadOnlyList<ModInterval> ModIntervals { get; }

        /// <summary>
        /// Sorted timestamps at which effective mods transition from <c>ModIntervals[i]</c> to <c>ModIntervals[i + 1]</c>.
        /// </summary>
        public double[] ModChangeTimes { get; }

        public bool HasModChanges => ModChangeTimes.Length > 0;

        /// <summary>
        /// Gameplay time (ms) under which mod changes are smoothed for <see cref="DisplayModIntervals"/>.
        /// </summary>
        public const double MIN_DISPLAY_DURATION = 1000;

        /// <summary>
        /// <see cref="ModIntervals"/> smoothed for the HUD's mod display: a mod that turns off for less than <see cref="MIN_DISPLAY_DURATION"/>
        /// stays shown, and a mod that is on for less than that stays shown for <see cref="MIN_DISPLAY_DURATION"/>
        /// (never over another variant of the same mod), so very short sections don't make the icons jitter. Display only.
        /// </summary>
        public IReadOnlyList<ModInterval> DisplayModIntervals { get; }

        /// <summary>
        /// Sorted timestamps at which <c>DisplayModIntervals[i]</c> changes to <c>DisplayModIntervals[i + 1]</c>.
        /// </summary>
        public double[] DisplayModChangeTimes { get; }

        private readonly Func<double, GimmickDifficultySnapshot> difficultyAt;

        public GimmickGameplayTimeline(
            BeatmapGimmicks gimmicks,
            double mapEnd,
            double lastObjectEndTime,
            IReadOnlyList<Mod> selectedMods,
            IReadOnlyList<ModInterval> modIntervals,
            Func<double, GimmickDifficultySnapshot> difficultyAt)
        {
            Gimmicks = gimmicks;
            MapEnd = mapEnd;
            LastObjectEndTime = lastObjectEndTime;
            SelectedMods = selectedMods;
            ModIntervals = modIntervals;
            this.difficultyAt = difficultyAt;

            ModChangeTimes = changeTimesOf(modIntervals);
            DisplayModIntervals = smoothForDisplay(modIntervals, selectedMods);
            DisplayModChangeTimes = ReferenceEquals(DisplayModIntervals, modIntervals) ? ModChangeTimes : changeTimesOf(DisplayModIntervals);
        }

        private static double[] changeTimesOf(IReadOnlyList<ModInterval> intervals)
        {
            if (intervals.Count <= 1)
                return Array.Empty<double>();

            double[] times = new double[intervals.Count - 1];
            for (int i = 0; i < times.Length; i++)
                times[i] = intervals[i].End;
            return times;
        }

        public GimmickDifficultySnapshot GetDifficultyAt(double time) => difficultyAt(time);

        /// <summary>
        /// Index into <see cref="ModIntervals"/> active at <paramref name="time"/>, or -1 if <see cref="ModIntervals"/> is empty.
        /// </summary>
        public int GetModIntervalIndexAt(double time) => indexAt(ModIntervals, time);

        /// <summary>
        /// Index into <see cref="DisplayModIntervals"/> active at <paramref name="time"/>, or -1 if it is empty.
        /// </summary>
        public int GetDisplayModIntervalIndexAt(double time) => indexAt(DisplayModIntervals, time);

        private static int indexAt(IReadOnlyList<ModInterval> intervals, double time)
        {
            int count = intervals.Count;
            if (count == 0)
                return -1;

            int lo = 0;
            int hi = count - 1;

            while (lo < hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                if (time < intervals[mid].End)
                    hi = mid;
                else
                    lo = mid + 1;
            }

            return lo;
        }

        private static IReadOnlyList<ModInterval> smoothForDisplay(IReadOnlyList<ModInterval> intervals, IReadOnlyList<Mod> selectedMods)
        {
            if (intervals.Count <= 2)
                return intervals;

            // Each mod instance (forced instances are reused across intervals) with the times it is on, in order of first appearance.
            var mods = new List<Mod>();
            var periods = new List<List<(double Start, double End)>>();

            foreach (var interval in intervals)
            {
                foreach (var mod in interval.Mods)
                {
                    int index = indexOfInstance(mods, mod);

                    if (index < 0)
                    {
                        index = mods.Count;
                        mods.Add(mod);
                        periods.Add(new List<(double, double)>());
                    }

                    var on = periods[index];

                    if (on.Count > 0 && on[^1].End == interval.Start)
                        on[^1] = (on[^1].Start, interval.End);
                    else
                        on.Add((interval.Start, interval.End));
                }
            }

            double mapEnd = intervals[^1].End;
            var original = periods.Select(p => p.ToArray()).ToArray();
            bool changed = false;

            for (int m = 0; m < mods.Count; m++)
            {
                var on = periods[m];

                // Another variant of the same mod (e.g. HD and approach-only HD) is never shown at the same time.
                double nextBlockedStart(double from, double to)
                {
                    double first = to;

                    for (int o = 0; o < mods.Count; o++)
                    {
                        if (o == m || mods[o].Acronym != mods[m].Acronym)
                            continue;

                        foreach (var (start, end) in original[o])
                        {
                            if (start < to && end > from)
                                first = Math.Min(first, Math.Max(start, from));
                        }
                    }

                    return first;
                }

                for (int i = on.Count - 2; i >= 0; i--)
                {
                    double gapStart = on[i].End, gapEnd = on[i + 1].Start;

                    if (gapEnd - gapStart < MIN_DISPLAY_DURATION && nextBlockedStart(gapStart, gapEnd) >= gapEnd)
                    {
                        on[i] = (on[i].Start, on[i + 1].End);
                        on.RemoveAt(i + 1);
                        changed = true;
                    }
                }

                for (int i = 0; i < on.Count; i++)
                {
                    var (start, end) = on[i];

                    if (end - start >= MIN_DISPLAY_DURATION)
                        continue;

                    double limit = i + 1 < on.Count ? on[i + 1].Start : mapEnd;
                    double newEnd = Math.Min(Math.Min(start + MIN_DISPLAY_DURATION, limit), nextBlockedStart(end, limit));

                    if (newEnd <= end)
                        continue;

                    changed = true;

                    if (i + 1 < on.Count && newEnd >= on[i + 1].Start)
                    {
                        on[i] = (start, on[i + 1].End);
                        on.RemoveAt(i + 1);
                    }
                    else
                        on[i] = (start, newEnd);
                }
            }

            if (!changed)
                return intervals;

            var points = new List<double>();

            foreach (var on in periods)
            {
                foreach (var (start, end) in on)
                {
                    points.Add(start);
                    points.Add(end);
                }
            }

            points.Add(intervals[0].Start);
            points.Add(mapEnd);
            points.Sort();

            var result = new List<ModInterval>();
            List<Mod>? last = null;

            for (int i = 0; i < points.Count - 1; i++)
            {
                double start = points[i], end = points[i + 1];

                if (start == end)
                    continue;

                double probe = BeatmapGimmicks.Probe(start, end);
                var active = new List<Mod>();

                for (int m = 0; m < mods.Count; m++)
                {
                    foreach (var (onStart, onEnd) in periods[m])
                    {
                        if (probe >= onStart && probe < onEnd)
                        {
                            active.Add(mods[m]);
                            break;
                        }
                    }
                }

                if (last != null && sameInstances(last, active))
                {
                    var previous = result[^1];
                    result[^1] = new ModInterval(previous.Start, end, previous.Mods, previous.ForcedMods);
                    continue;
                }

                result.Add(new ModInterval(start, end, active, active.Where(mod => indexOfInstance(selectedMods, mod) < 0).ToArray()));
                last = active;
            }

            // Changes still closer together than MIN_DISPLAY_DURATION (one mod right after another) show as one change:
            // a short interval joins the next one, showing both intervals' mods (the next one's variant of a mod wins).
            for (int i = 1; i < result.Count - 1;)
            {
                var current = result[i];

                if (current.End - current.Start >= MIN_DISPLAY_DURATION)
                {
                    i++;
                    continue;
                }

                var next = result[i + 1];
                var union = new List<Mod>();

                foreach (var mod in mods)
                {
                    bool inNext = indexOfInstance(next.Mods, mod) >= 0;

                    if (inNext || (indexOfInstance(current.Mods, mod) >= 0 && !next.Mods.Any(n => n.Acronym == mod.Acronym)))
                        union.Add(mod);
                }

                result[i] = new ModInterval(current.Start, next.End, union, union.Where(mod => indexOfInstance(selectedMods, mod) < 0).ToArray());
                result.RemoveAt(i + 1);

                if (sameInstances(result[i - 1].Mods, union))
                {
                    var previous = result[i - 1];
                    result[i - 1] = new ModInterval(previous.Start, result[i].End, previous.Mods, previous.ForcedMods);
                    result.RemoveAt(i);
                    i = Math.Max(1, i - 1);
                }
            }

            return result;
        }

        private static int indexOfInstance(IReadOnlyList<Mod> list, Mod mod)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (ReferenceEquals(list[i], mod))
                    return i;
            }

            return -1;
        }

        private static bool sameInstances(IReadOnlyList<Mod> a, IReadOnlyList<Mod> b)
        {
            if (a.Count != b.Count)
                return false;

            for (int i = 0; i < a.Count; i++)
            {
                if (!ReferenceEquals(a[i], b[i]))
                    return false;
            }

            return true;
        }

        public sealed class ModInterval
        {
            public double Start { get; }
            public double End { get; }
            public IReadOnlyList<Mod> Mods { get; }
            public IReadOnlyList<Mod> ForcedMods { get; }

            public ModInterval(double start, double end, IReadOnlyList<Mod> mods, IReadOnlyList<Mod> forcedMods)
            {
                Start = start;
                End = end;
                Mods = mods;
                ForcedMods = forcedMods;
            }
        }
    }
}
