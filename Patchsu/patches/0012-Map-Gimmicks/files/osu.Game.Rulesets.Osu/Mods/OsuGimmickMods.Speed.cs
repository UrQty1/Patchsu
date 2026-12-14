// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Difficulty.Preprocessing;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Difficulty.Preprocessing;
using osu.Game.Rulesets.Osu.Objects;

namespace osu.Game.Rulesets.Osu.Mods
{
    // Patchsu (0012): Speed mods (DT/NC/HT/DC/WU/WD) and rate-aware difficulty objects.
    public static partial class OsuGimmickMods
    {
        /// <summary>
        /// The effective playback rate at each time when gimmick sections modify speed, or null to use the selected mods.
        /// </summary>
        public static Func<double, double>? RateAt(IBeatmap beatmap, Mod[] mods)
        {
            if (beatmap.Gimmicks is not BeatmapGimmicks gimmicks || !gimmicks.Sections.Any(s => s.SpeedMod != GimmickSpeedMod.None))
                return null;

            var speedMod = createSectionSpeed(gimmicks, mods, beatmap.HitObjects.Count > 0 ? beatmap.HitObjects[^1].StartTime : 0);
            if (speedMod == null)
                return null;

            speedMod.ApplyToBeatmap(beatmap);
            return speedMod.EffectiveRateAt;
        }

        private static void applySpeed(BeatmapGimmicks gimmicks, Mod[] mods, List<Mod> added, double mapEnd)
        {
            if (createSectionSpeed(gimmicks, mods, mapEnd) is OsuModSectionSpeed sectionSpeed)
                added.Add(sectionSpeed);
        }

        private static OsuModSectionSpeed? createSectionSpeed(BeatmapGimmicks gimmicks, Mod[] mods, double mapEnd)
        {
            if (!gimmicks.Sections.Any(s => s.SpeedMod != GimmickSpeedMod.None))
                return null;

            var selectedSpeed = mods.FirstOrDefault(m => m is ModRateAdjust or ModTimeRamp);

            // Incompatible non-speed mods (e.g. Adaptive Speed) block forcing speed sections.
            if (selectedSpeed == null && !canForce(new OsuModDoubleTime(), mods))
                return null;

            return new OsuModSectionSpeed(gimmicks, selectedSpeed, mapEnd);
        }

        private static GimmickSpeedMod classifySpeedMod(Mod? mod) => mod switch
        {
            ModNightcore => GimmickSpeedMod.Nightcore,
            ModDoubleTime => GimmickSpeedMod.DoubleTime,
            ModDaycore => GimmickSpeedMod.Daycore,
            ModHalfTime => GimmickSpeedMod.HalfTime,
            ModWindUp => GimmickSpeedMod.WindUp,
            ModWindDown => GimmickSpeedMod.WindDown,
            _ => GimmickSpeedMod.None,
        };

        private static bool speedMatchesForRemoval(GimmickSpeedMod sectionMod, GimmickSpeedMod playerMod)
            => sectionMod == playerMod
               || (sectionMod == GimmickSpeedMod.DoubleTime && playerMod == GimmickSpeedMod.Nightcore)
               || (sectionMod == GimmickSpeedMod.HalfTime && playerMod == GimmickSpeedMod.Daycore);

        private static Mod createDisplaySpeedMod(SpeedStateKey speed)
        {
            switch (speed.ForcedKind)
            {
                case GimmickSpeedMod.DoubleTime:
                {
                    var mod = new OsuModDoubleTime();
                    if (speed.RateTenths > 0)
                        mod.SpeedChange.Value = Math.Clamp(speed.RateTenths / 100.0, mod.SpeedChange.MinValue, mod.SpeedChange.MaxValue);
                    return mod;
                }

                case GimmickSpeedMod.Nightcore:
                {
                    var mod = new OsuModNightcore();
                    if (speed.RateTenths > 0)
                        mod.SpeedChange.Value = Math.Clamp(speed.RateTenths / 100.0, mod.SpeedChange.MinValue, mod.SpeedChange.MaxValue);
                    return mod;
                }

                case GimmickSpeedMod.HalfTime:
                {
                    var mod = new OsuModHalfTime();
                    if (speed.RateTenths > 0)
                        mod.SpeedChange.Value = Math.Clamp(speed.RateTenths / 100.0, mod.SpeedChange.MinValue, mod.SpeedChange.MaxValue);
                    return mod;
                }

                case GimmickSpeedMod.Daycore:
                {
                    var mod = new OsuModDaycore();
                    if (speed.RateTenths > 0)
                        mod.SpeedChange.Value = Math.Clamp(speed.RateTenths / 100.0, mod.SpeedChange.MinValue, mod.SpeedChange.MaxValue);
                    return mod;
                }

                case GimmickSpeedMod.WindUp:
                {
                    var mod = new ModWindUp();
                    if (speed.InitTenths > 0)
                        mod.InitialRate.Value = Math.Clamp(speed.InitTenths / 100.0, mod.InitialRate.MinValue, mod.InitialRate.MaxValue);
                    if (speed.FinalTenths > 0)
                        mod.FinalRate.Value = Math.Clamp(speed.FinalTenths / 100.0, mod.FinalRate.MinValue, mod.FinalRate.MaxValue);
                    return mod;
                }

                default:
                {
                    var mod = new ModWindDown();
                    if (speed.InitTenths > 0)
                        mod.InitialRate.Value = Math.Clamp(speed.InitTenths / 100.0, mod.InitialRate.MinValue, mod.InitialRate.MaxValue);
                    if (speed.FinalTenths > 0)
                        mod.FinalRate.Value = Math.Clamp(speed.FinalTenths / 100.0, mod.FinalRate.MinValue, mod.FinalRate.MaxValue);
                    return mod;
                }
            }
        }

        /// <summary>
        /// The difficulty objects with each object's section speed. Objects <paramref name="skipAt"/> holds for (forced Relax / Autopilot) are left out, like decoys.
        /// </summary>
        public static List<DifficultyHitObject> CreateDifficultyHitObjects(IBeatmap beatmap, Func<double, double> rateAt, Func<double, bool>? skipAt = null)
        {
            var hitObjects = beatmap.HitObjects;
            var objects = new List<DifficultyHitObject>(hitObjects.Count);
            HitObject? previous = null;
            double? cumulativeStartTime = null;

            for (int i = 0; i < hitObjects.Count; i++)
            {
                var current = hitObjects[i];
                if (current is OsuHitObject { IsDecoy: true } || skipAt?.Invoke(current.StartTime) == true)
                    continue;

                if (previous != null)
                {
                    double objRate = rateAt(current.StartTime);
                    cumulativeStartTime = cumulativeStartTime.HasValue
                        ? cumulativeStartTime.Value + (current.StartTime - previous.StartTime) / objRate
                        : previous.StartTime / rateAt(previous.StartTime) + (current.StartTime - previous.StartTime) / objRate;

                    objects.Add(new OsuDifficultyHitObject(current, previous, objRate, objects, objects.Count, cumulativeStartTime));
                }

                previous = current;
            }

            return objects;
        }

        private readonly record struct SpeedStateKey(
            bool KeepSelected,
            GimmickSpeedMod ForcedKind,
            int RateTenths,
            int InitTenths,
            int FinalTenths);
    }
}
