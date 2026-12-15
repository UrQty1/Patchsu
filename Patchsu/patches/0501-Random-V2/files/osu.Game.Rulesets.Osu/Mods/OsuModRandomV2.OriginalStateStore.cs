//Created for Patchsu. Not affiliated with ppy Pty Ltd
// Adapted from Modosu (Azuuryy), GPL-3.0. See LICENCE-Modosu-RandomV2.txt.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Objects;
using osuTK;

namespace osu.Game.Rulesets.Osu.Mods.RandomV2Utils
{
    internal static partial class RandomV2HitObjectGenerationUtils
    {
        /// <summary>
        /// Remembers the original positions (and slider path control points) of a beatmap's hit objects
        /// on first use, and restores them on subsequent uses.
        /// <para>
        /// Position-editing mods run <c>ApplyToBeatmap</c> repeatedly against the same objects (live
        /// re-application in gameplay, or across mod config changes). Without restoring first, each pass
        /// would compound on the previous pass's output instead of re-randomising from the true original.
        /// The store is intentionally per-mod-instance — <c>DeepClone</c>ed mod copies each get fresh tables.
        /// </para>
        /// </summary>
        public class OriginalHitObjectStateStore
        {
            private readonly ConditionalWeakTable<OsuHitObject, BeatmapSnapshot> snapshots = new();

            /// <summary>
            /// Restore every <see cref="OsuHitObject"/> in the beatmap to the position it had the first
            /// time this store saw it, then re-record the current state if this is the first sighting.
            /// </summary>
            public void Restore(OsuBeatmap osuBeatmap)
            {
                var hitObjects = osuBeatmap.HitObjects;
                int count = hitObjects.Count;
                if (count == 0)
                    return;

                var first = hitObjects[0];

                if (snapshots.TryGetValue(first, out var snapshot)
                    && count == snapshot.Positions.Length
                    && ReferenceEquals(hitObjects[count - 1], snapshot.LastObject)
                    && tryRestore(hitObjects, snapshot))
                {
                    return;
                }

                snapshots.AddOrUpdate(first, capture(hitObjects));
            }

            /// <summary>
            /// Snapshots initial object positions and flattened slider control points for a beatmap without boxing or LINQ.
            /// </summary>
            private static BeatmapSnapshot capture(IReadOnlyList<OsuHitObject> hitObjects)
            {
                int count = hitObjects.Count;
                var positions = new Vector2[count];
                int sliderCount = 0;
                int totalControlPoints = 0;

                for (int i = 0; i < count; i++)
                {
                    var obj = hitObjects[i];
                    positions[i] = obj.Position;

                    if (obj is Slider slider)
                    {
                        sliderCount++;
                        totalControlPoints += slider.Path.ControlPoints.Count;
                    }
                }

                Vector2[] sliderPoints = totalControlPoints > 0 ? new Vector2[totalControlPoints] : Array.Empty<Vector2>();
                int[] sliderPointCounts = sliderCount > 0 ? new int[sliderCount] : Array.Empty<int>();
                int sIdx = 0;
                int cpIdx = 0;

                for (int i = 0; i < count; i++)
                {
                    if (hitObjects[i] is not Slider slider)
                        continue;

                    var controlPoints = slider.Path.ControlPoints;
                    int cpCount = controlPoints.Count;
                    sliderPointCounts[sIdx++] = cpCount;

                    for (int j = 0; j < cpCount; j++)
                        sliderPoints[cpIdx++] = controlPoints[j].Position;
                }

                return new BeatmapSnapshot(hitObjects[count - 1], positions, sliderPoints, sliderPointCounts);
            }

            /// <summary>
            /// Restores positions and slider control points from <paramref name="snapshot"/>.
            /// </summary>
            private static bool tryRestore(IReadOnlyList<OsuHitObject> hitObjects, BeatmapSnapshot snapshot)
            {
                int count = hitObjects.Count;
                int sIdx = 0;
                int cpIdx = 0;

                for (int i = 0; i < count; i++)
                {
                    var obj = hitObjects[i];
                    obj.Position = snapshot.Positions[i];

                    if (obj is Slider slider)
                    {
                        if (sIdx >= snapshot.SliderPointCounts.Length)
                            return false;

                        var controlPoints = slider.Path.ControlPoints;
                        int expectedCount = snapshot.SliderPointCounts[sIdx++];
                        int restoreCount = Math.Min(controlPoints.Count, expectedCount);

                        for (int j = 0; j < restoreCount; j++)
                            controlPoints[j].Position = snapshot.SliderPoints[cpIdx + j];

                        cpIdx += expectedCount;
                    }
                }

                return true;
            }

            private sealed class BeatmapSnapshot
            {
                public readonly OsuHitObject LastObject;
                public readonly Vector2[] Positions;
                public readonly Vector2[] SliderPoints;
                public readonly int[] SliderPointCounts;

                public BeatmapSnapshot(OsuHitObject lastObject, Vector2[] positions, Vector2[] sliderPoints, int[] sliderPointCounts)
                {
                    LastObject = lastObject;
                    Positions = positions;
                    SliderPoints = sliderPoints;
                    SliderPointCounts = sliderPointCounts;
                }
            }
        }
    }
}
