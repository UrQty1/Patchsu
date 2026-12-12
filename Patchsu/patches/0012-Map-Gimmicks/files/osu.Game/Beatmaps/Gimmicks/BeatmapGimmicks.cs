// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Game.Utils;

namespace osu.Game.Beatmaps.Gimmicks
{
    /// <summary>
    /// Patchsu (0012): a beatmap's gimmick sections (<c>[Gimmicks]</c>).
    /// </summary>
    public class BeatmapGimmicks
    {
        /// <summary>
        /// The sections, ordered by start time. Use <see cref="Add"/> to keep the order.
        /// </summary>
        public List<GimmickSection> Sections { get; } = new List<GimmickSection>();

        public void Add(GimmickSection section)
        {
            int index = Sections.FindLastIndex(s => s.StartTime <= section.StartTime);
            Sections.Insert(index + 1, section);
        }

        /// <summary>
        /// The time ranges <paramref name="activeAt"/> holds in, merged. It may only change at section starts and ends.
        /// </summary>
        public List<Period> GetPeriods(Func<double, bool> activeAt)
        {
            var periods = new List<Period>();

            foreach (var (start, end) in GetIntervals())
            {
                if (!activeAt(Probe(start, end)))
                    continue;

                if (periods.Count > 0 && periods[^1].End == start)
                    periods[^1] = new Period(periods[^1].Start, end);
                else
                    periods.Add(new Period(start, end));
            }

            return periods;
        }

        /// <summary>
        /// The time ranges between section starts and ends (from <see cref="double.MinValue"/> to <see cref="double.MaxValue"/>):
        /// the sections containing a time only change from one to the next.
        /// When <paramref name="mapEnd"/> is provided, also splits at <see cref="GimmickSection.GradualEndTime"/> points so gradual ramps can end mid-section.
        /// </summary>
        public IEnumerable<(double Start, double End)> GetIntervals(double? mapEnd = null)
        {
            var points = new List<double>(Sections.Count * 3 + 2) { double.MinValue, double.MaxValue };

            foreach (var s in Sections)
            {
                points.Add(s.StartTime);
                if (s.EndTime >= 0)
                    points.Add(s.EndTime);

                if (mapEnd is double me && s.Gradual)
                {
                    double rampEnd = s.GradualEndTime(me);
                    if (rampEnd > s.StartTime && (s.EndTime < 0 || rampEnd < s.EndTime))
                        points.Add(rampEnd);
                }
            }

            points.Sort();

            for (int i = 0; i < points.Count - 1; i++)
            {
                if (points[i] != points[i + 1])
                    yield return (points[i], points[i + 1]);
            }
        }

        /// <summary>
        /// A value at a time: the one of the latest started section containing <paramref name="probe"/> (default: the time) that sets it (isn't NaN),
        /// or <paramref name="baseValue"/>. <see cref="GimmickSection.Gradual"/> sections go from the value before them to theirs, reached at
        /// <see cref="GimmickSection.GradualEndTime"/> (<paramref name="mapEnd"/> for sections without an end), then hold.
        /// </summary>
        public float ValueAt(Func<GimmickSection, float> value, double time, float baseValue, double mapEnd, double? probe = null)
            => valueAt(value, time, probe ?? time, Sections.Count, baseValue, mapEnd);

        private float valueAt(Func<GimmickSection, float> value, double time, double probe, int below, float baseValue, double mapEnd)
        {
            for (int i = below - 1; i >= 0; i--)
            {
                var section = Sections[i];
                float target = value(section);

                if (float.IsNaN(target) || !section.Contains(probe))
                    continue;

                if (!section.Gradual)
                    return target;

                double rampEnd = section.GradualEndTime(mapEnd);
                float from = valueAt(value, section.StartTime, section.StartTime, i, baseValue, mapEnd);
                double progress = rampEnd > section.StartTime ? Math.Clamp((time - section.StartTime) / (rampEnd - section.StartTime), 0, 1) : 1;

                return from + (target - from) * (float)progress;
            }

            return baseValue;
        }

        /// <summary>
        /// A time inside an interval of <see cref="GetIntervals"/> (section ends are inclusive, but the interval's inside decides).
        /// </summary>
        public static double Probe(double start, double end)
            => start == double.MinValue ? end - 1 : end == double.MaxValue ? start + 1 : (start + end) / 2;
    }
}
