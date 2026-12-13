// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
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

            if (modIntervals.Count > 1)
            {
                ModChangeTimes = new double[modIntervals.Count - 1];
                for (int i = 0; i < ModChangeTimes.Length; i++)
                    ModChangeTimes[i] = modIntervals[i].End;
            }
            else
            {
                ModChangeTimes = Array.Empty<double>();
            }
        }

        public GimmickDifficultySnapshot GetDifficultyAt(double time) => difficultyAt(time);

        /// <summary>
        /// Index into <see cref="ModIntervals"/> active at <paramref name="time"/>, or -1 if <see cref="ModIntervals"/> is empty.
        /// </summary>
        public int GetModIntervalIndexAt(double time)
        {
            int count = ModIntervals.Count;
            if (count == 0)
                return -1;

            int lo = 0;
            int hi = count - 1;

            while (lo < hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                if (time < ModIntervals[mid].End)
                    hi = mid;
                else
                    lo = mid + 1;
            }

            return lo;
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
