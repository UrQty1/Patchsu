//Created for Patchsu. Not affiliated with ppy Pty Ltd
// Adapted from Modosu (Azuuryy), GPL-3.0. See LICENCE-Modosu-RandomV2.txt.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Overlays;
using osu.Game.Overlays.Mods;
using osu.Game.Overlays.Settings;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Mods.RandomV2Utils;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.UI;
using osu.Game.Rulesets.Osu.Utils;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;

namespace osu.Game.Rulesets.Osu.Mods
{
    public partial class OsuModRandomV2
    {
        private const float octagon_diagonal = 0.70710678f;

        private static readonly Pattern[] patterns =
        {
            new Pattern(0, "Ladder", new(0, 0), new(3, 0), new(3, 1), new(0, 1), new(0, 2), new(3, 2)),
            new Pattern(1, "Cross", new(0, 0), new(3, 2), new(3, 0), new(0, 2)),
            new Pattern(2, "Offset 1–2s", new(0, 0), new(3, 1), new(3.5f, 2), new(0, 2), new(0.5f, 1), new(3, 0)),
            new Pattern(3, "Double Arc", new(0, 0), new(1, -1), new(2, -1), new(3, 0), new(4, 1), new(5, 1), new(6, 0)),
            new Pattern(4, "Boomerang", new(0, 0), new(1, -1), new(2, -1.5f), new(3, -0.5f), new(2, 0.5f), new(1, 0.4f)),
            new Pattern(5, "Funnel", new(-2, 0), new(2, 0.5f), new(-1.3f, 1), new(1.3f, 1.5f), new(-0.6f, 2), new(0.6f, 2.5f)),
            new Pattern(6, "Clusters", new(0, 0), new(0.5f, 0.3f), new(1, 0), new(3, 1.5f), new(3.5f, 1.2f), new(4, 1.5f)),
            new Pattern(7, "Zigzag", new(0, 0), new(1, 1), new(2, 0), new(3, 1), new(4, 0), new(5, 1)),
            new Pattern(8, "Arc", new(-2, 0), new(-1.7f, -1), new(-1, -1.7f), new(0, -2), new(1, -1.7f), new(1.7f, -1), new(2, 0)),
            new Pattern(9, "Back and Forth", new(0, 0), new(2, 0.25f), new(0.5f, 0.5f), new(2.5f, 0.75f)),
            new Pattern(10, "Triangle", new(0, 0), new(1, -1.73f), new(2, 0)),
            new Pattern(11, "Square (90°)", new(0, 0), new(1, 0), new(1, 1), new(0, 1)),
            new Pattern(12, "Star", new(0, -2), new(1.18f, 1.62f), new(-1.9f, -0.62f), new(1.9f, -0.62f), new(-1.18f, 1.62f)),
            new Pattern(13, "Hub and Spoke", new(0, 0), new(1, 0), new(0, 0), new(0, 1), new(0, 0), new(-1, 0), new(0, 0), new(0, -1)),
            new Pattern(14, "Octagon (45°)", new(1, 0), new(octagon_diagonal, octagon_diagonal), new(0, 1), new(-octagon_diagonal, octagon_diagonal),
                new(-1, 0), new(-octagon_diagonal, -octagon_diagonal), new(0, -1), new(octagon_diagonal, -octagon_diagonal)),
            new Pattern(15, "Spiral", new(-0.42f, -1.02f), new(0.63f, -1.17f), new(1.43f, -0.5f), new(1.6f, 0.52f), new(1.13f, 1.44f),
                new(0.25f, 1.95f), new(-0.77f, 1.95f), new(-1.67f, 1.46f), new(-2.25f, 0.63f), new(-2.41f, -0.38f)),
        };

        private static readonly Pattern[] patterns_by_name = patterns.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToArray();

        private static readonly int known_pattern_mask = patterns.Aggregate(0, (mask, pattern) => mask | pattern.Mask);

        private bool isPlayAreaBounded => !InfinitePlayArea.Value || ExtendPlayArea.Value;

        private Vector2 getPlayAreaBounds() => ExtendPlayArea.Value
            ? OsuPlayfield.BASE_SIZE + new Vector2(40, 30)
            : OsuPlayfield.BASE_SIZE;

        private void applyPatterns(OsuBeatmap beatmap, IReadOnlyList<OsuHitObjectGenerationUtils.ObjectPositionInfo> positionInfos, int mask)
        {
            var cycle = new PatternCycle(mask);
            if (cycle.Patterns.Length == 0)
                return;

            var objects = beatmap.HitObjects;
            var timingCursor = new TimingPointCursor(beatmap.ControlPointInfo);

            for (int start = 0; start < objects.Count;)
            {
                if (objects[start] is HitCircle && startsRapidRun(beatmap, start, ref timingCursor))
                {
                    int end = start + 1;
                    while (end < objects.Count && isPatternRapidPair(beatmap, end - 1, end, ref timingCursor))
                        end++;

                    if (end - start >= 3)
                        fitPattern(beatmap, positionInfos, start, end - 1, cycle, ref timingCursor);

                    start = end;
                    continue;
                }

                if (!isJumpObject(beatmap, start, ref timingCursor))
                {
                    start++;
                    continue;
                }

                int jumpEnd = scanJumpRun(beatmap, start, ref timingCursor);
                if (jumpEnd - start >= 4)
                    fitPattern(beatmap, positionInfos, start, jumpEnd - 1, cycle, ref timingCursor);

                start = jumpEnd;
            }
        }

        private static bool isJumpObject(OsuBeatmap beatmap, int index, ref TimingPointCursor timingCursor)
        {
            var obj = beatmap.HitObjects[index];
            if (obj is HitCircle)
                return true;

            if (obj is Slider slider)
            {
                double beatLength = timingCursor.At(slider.StartTime).BeatLength;
                return slider.Duration <= beatLength + 1;
            }

            return false;
        }

        private int scanJumpRun(OsuBeatmap beatmap, int start, ref TimingPointCursor timingCursor)
        {
            var objects = beatmap.HitObjects;
            int end = start + 1;

            while (end < objects.Count
                   && isJumpObject(beatmap, end, ref timingCursor)
                   && !isJumpPatternBoundary(beatmap, start, end, ref timingCursor)
                   && !startsRapidRun(beatmap, end, ref timingCursor)
                   && !isRapidStep(beatmap, end, ref timingCursor))
            {
                end++;
            }

            return end;
        }

        private static bool isJumpPatternBoundary(OsuBeatmap beatmap, int start, int next, ref TimingPointCursor timingCursor)
        {
            var previous = beatmap.HitObjects[next - 1];
            var current = beatmap.HitObjects[next];
            var timingPoint = timingCursor.At(current.StartTime);
            double beatLength = timingPoint.BeatLength;
            double tailGap = current.StartTime - previous.GetEndTime();
            double headGap = current.StartTime - previous.StartTime;

            return tailGap >= beatLength * 1.25 || (next - start >= 8 && headGap + 1 >= beatLength / 2 &&
                (current.NewCombo || isHitObjectOnBeat(timingPoint, current, true)));
        }

        [ThreadStatic]
        private static float[]? patternBaseDistancesBuffer;

        [ThreadStatic]
        private static float[]? patternMaxRapidDistancesBuffer;

        [ThreadStatic]
        private static Vector2[]? patternStepsBuffer;

        [ThreadStatic]
        private static Vector2[]? streamOrigPositionsBuffer;

        [ThreadStatic]
        private static Vector2[]? streamChunkStepsBuffer;

        [ThreadStatic]
        private static float[]? literalSortedDistancesBuffer;

        [ThreadStatic]
        private static Vector2[]? stepRelativeBuffer;

        [ThreadStatic]
        private static Vector2[]? stepCandidateBuffer;

        [ThreadStatic]
        private static Vector2[]? stepBestBuffer;

        /// <summary>
        /// Ensures a reusable grow-only scratch array has at least <paramref name="length"/> elements.
        /// </summary>
        private static T[] ensureArray<T>(ref T[]? buffer, int length)
        {
            if (buffer == null || buffer.Length < length)
                buffer = new T[buffer == null ? Math.Max(length, 64) : Math.Max(length, buffer.Length * 2)];

            return buffer;
        }

        /// <summary>
        /// Returns an exact-length slice of a reusable scratch array.
        /// </summary>
        private static Span<T> rentSpan<T>(ref T[]? buffer, int length) => ensureArray(ref buffer, length).AsSpan(0, length);

        private void fitPattern(OsuBeatmap beatmap, IReadOnlyList<OsuHitObjectGenerationUtils.ObjectPositionInfo> positionInfos, int start, int end,
                                PatternCycle cycle, ref TimingPointCursor timingCursor, bool spaceAsBurst = false)
        {
            var objects = beatmap.HitObjects;
            int count = end - start;
            var (firstPattern, requiredSide, initialSpacing) = cycle.TakeChunk(random);

            // Only bursts get a burst spacing, and only above 1x (the default keeps old replays as they were).
            if (spaceAsBurst && burstMapDistances != null)
            {
                fitBurstPattern(beatmap, objects, start, end, firstPattern, requiredSide, initialSpacing, burstMapDistances.AsSpan(start + 1, count), cycle);
                if (objects[end] is Slider burstEndingSlider)
                    orientTrailingSlider(objects, end, burstEndingSlider);
                return;
            }

            int rapidCount = 0;
            bool computeMaxRapid = !(LiteralStreamPatterns.Value && count >= 5);
            var baseDistances = ensureArray(ref patternBaseDistancesBuffer, count);
            var maxRapidDistances = computeMaxRapid ? ensureArray(ref patternMaxRapidDistancesBuffer, count) : null;

            for (int i = 0; i < count; i++)
            {
                int index = start + i + 1;
                bool rapid = isRapidStep(beatmap, index, ref timingCursor);
                baseDistances[i] = positionInfos[index].DistanceFromPrevious;

                if (rapid)
                    rapidCount++;

                if (maxRapidDistances != null)
                    maxRapidDistances[i] = rapid ? Vector2.Distance(objects[index - 1].Position, objects[index].Position) * 1.08f + 1 : float.PositiveInfinity;
            }

            ReadOnlySpan<float> baseSpan = baseDistances.AsSpan(0, count);
            if (rapidCount >= 2 && rapidCount * 2 >= count)
            {
                if (!computeMaxRapid)
                    fitLiteralStreamPattern(beatmap, objects, start, end, firstPattern, requiredSide, initialSpacing, baseSpan, cycle);
                else
                    fitStreamPattern(objects, start, end, firstPattern, requiredSide, initialSpacing, baseSpan, maxRapidDistances!.AsSpan(0, count), cycle);
            }
            else
            {
                fitJumpPattern(beatmap, objects, start, end, firstPattern, ref timingCursor, requiredSide, initialSpacing, baseSpan, cycle);
                return;
            }

            if (objects[end] is Slider endingSlider)
                orientTrailingSlider(objects, end, endingSlider);
        }

        /// <summary>
        /// Places a jump run (circles and short sliders) onto the selected pattern's true edge proportions.
        /// Long runs are split into whole-shape chunks so open shapes never distort or crush against playfield edges,
        /// and any slider in the run keeps its head on the shape vertex while rotating cleanly inside playfield bounds.
        /// </summary>
        private void fitJumpPattern(OsuBeatmap beatmap, IList<OsuHitObject> objects, int start, int end,
                                    Pattern firstPattern, ref TimingPointCursor timingCursor, int? requiredSide, float initialSpacing,
                                    ReadOnlySpan<float> baseDistances, PatternCycle cycle)
        {
            int count = end - start;
            bool bounded = isPlayAreaBounded;
            Vector2 bounds = getPlayAreaBounds();
            float circleRadius = getCircleRadius(beatmap);

            // Average spacing across non-stacked steps; sliders only raise the floor so they don't collide with the next note.
            float nonStackedSum = 0f;
            int nonStackedCount = 0;
            float totalSum = 0f;
            for (int i = 0; i < count; i++)
            {
                float d = baseDistances[i];
                if (objects[start + i] is Slider prevSlider)
                {
                    float sliderSpan = Vector2.Distance(prevSlider.Position, prevSlider.EndPosition);
                    d = MathF.Max(d, MathF.Min(d + sliderSpan, sliderSpan + circleRadius));
                }

                totalSum += d;
                if (d > 10f)
                {
                    nonStackedSum += d;
                    nonStackedCount++;
                }
            }

            float jumpDistance = nonStackedCount > 0 ? nonStackedSum / nonStackedCount : totalSum / Math.Max(1, count);

            // Remember the original exit position so any trailing 1/4 double right after this run can be carried with it.
            Vector2 oldExitEndPos = objects[end].EndPosition;
            bool followsRapid = start > 0 && isRapidStep(beatmap, start, ref timingCursor);

            Vector2? prevCenter = null;
            int offset = 0;
            int chunkIndex = 0;

            while (offset < count)
            {
                var (chunkPattern, chunkRequiredSide, chunkSpacing) = chunkIndex == 0 || !cycle.CanCycleChunks
                    ? (firstPattern, chunkIndex == 0 ? requiredSide : (int?)null, initialSpacing)
                    : cycle.TakeChunk(random);

                var edges = chunkPattern.IsOpen ? chunkPattern.EdgeVectors : chunkPattern.Steps;
                float averageEdge = MathF.Max(1e-4f, chunkPattern.IsOpen ? chunkPattern.AverageEdgeLength : chunkPattern.AverageStep);
                int cycleLength = chunkPattern.IsOpen && edges.Length > 2 && Vector2.DistanceSquared(edges[0], edges[^1]) < 1e-4f
                    ? edges.Length - 1
                    : edges.Length;
                int remaining = count - offset;

                int chunkLen;
                if (chunkPattern.IsOpen)
                {
                    // Non-periodic open shapes (funnel, arc, spiral) and very wide ones (clusters, double arc) chunk at one full
                    // shape so they don't break or crush against playfield edges. Compact periodic open shapes (zigzag, ladder,
                    // back and forth) stay contiguous for a single pattern and only chunk when cycling/mirroring or very long.
                    bool wideOrNonPeriodic = cycleLength == edges.Length || chunkPattern.MaxSpan / averageEdge > 4f;
                    if (wideOrNonPeriodic)
                        chunkLen = remaining >= edges.Length + 2 ? edges.Length : remaining;
                    else if (cycle.CanCycleChunks)
                        chunkLen = remaining >= edges.Length + 3 ? edges.Length : remaining;
                    else
                        chunkLen = remaining > 12 ? 8 : remaining;
                }
                else if (cycle.CanCycleChunks)
                {
                    // Multiple patterns / mirrored responses / progressive spacing: split long runs into distinct full shapes.
                    int distinctSteps = Math.Max(3, edges.Length - 1);
                    chunkLen = remaining >= distinctSteps + 3 ? distinctSteps : remaining;
                }
                else
                {
                    // Single closed shape: looping stays inside the same bounding box and keeps every consecutive window exact.
                    chunkLen = remaining;
                }

                Span<Vector2> steps = rentSpan(ref patternStepsBuffer, chunkLen);
                float scaleToJump = jumpDistance * chunkSpacing / averageEdge;
                for (int i = 0; i < chunkLen; i++)
                    steps[i] = edges[i % cycleLength] * scaleToJump;

                int chunkObjStart = start + offset;
                int chunkObjEnd = chunkObjStart + chunkLen;
                bool isLastChunk = offset + chunkLen >= count;

                int? side = fitStepSequence(objects, chunkObjStart, chunkObjEnd, steps, chunkRequiredSide,
                    allowShift: chunkIndex == 0 && !followsRapid,
                    applyOutgoing: isLastChunk,
                    alignIncoming: false,
                    avoidCenter: prevCenter,
                    out Vector2 center,
                    shiftThreshold: 0.99f,
                    playfieldMargin: 24f);

                if (side == null)
                    return;

                cycle.RecordChunk(chunkPattern, side.Value, chunkRequiredSide.HasValue);

                prevCenter = center;
                offset += chunkLen;
                chunkIndex++;
            }

            // Orient any sliders inside the run so their heads stay on the shape vertices and their bodies fit in bounds,
            // flowing toward the next object.
            Vector2 halfBounds = bounds * 0.5f;
            for (int k = start; k <= end; k++)
            {
                if (objects[k] is not Slider slider)
                    continue;

                Vector2 desiredDir;
                if (k < end)
                    desiredDir = objects[k + 1].Position - slider.Position;
                else if (k + 1 < objects.Count && objects[k + 1] is not Spinner)
                    desiredDir = objects[k + 1].Position - slider.Position;
                else
                    desiredDir = halfBounds - slider.Position;

                orientSliderInBounds(slider, desiredDir, bounded, bounds);
            }

            // If the run stopped right before a 1/4 double (circle or slider), carry those trailing rapid notes with the exit object so they aren't stretched.
            Vector2 oldPrevEndPos = oldExitEndPos;
            int trailingIndex = end + 1;
            while (trailingIndex < objects.Count
                   && objects[trailingIndex] is HitCircle or Slider
                   && isRapidStep(beatmap, trailingIndex, ref timingCursor)
                   && !startsRapidRun(beatmap, trailingIndex, ref timingCursor))
            {
                OsuHitObject trailing = objects[trailingIndex];
                Vector2 nextOldEndPos = trailing.EndPosition;
                Vector2 carried = objects[trailingIndex - 1].EndPosition + (trailing.Position - oldPrevEndPos);
                trailing.Position = bounded
                    ? new Vector2(Math.Clamp(carried.X, 0f, bounds.X), Math.Clamp(carried.Y, 0f, bounds.Y))
                    : carried;

                if (trailing is Slider trailingSlider)
                    orientTrailingSlider(objects, trailingIndex, trailingSlider);

                oldPrevEndPos = nextOldEndPos;
                trailingIndex++;
            }
        }

        private void orientTrailingSlider(IList<OsuHitObject> objects, int sliderIndex, Slider slider)
        {
            bool bounded = isPlayAreaBounded;
            Vector2 bounds = getPlayAreaBounds();
            Vector2 lastStep = sliderIndex > 0 ? slider.Position - objects[sliderIndex - 1].Position : Vector2.Zero;
            Vector2 desiredDir;

            if (sliderIndex + 1 < objects.Count && objects[sliderIndex + 1] is not Spinner)
                desiredDir = objects[sliderIndex + 1].Position - slider.Position;
            else
                desiredDir = bounds * 0.5f - slider.Position;

            // If pointing toward the next object folds the slider body back over the preceding rapid notes, continue along the last step instead.
            if (lastStep.LengthSquared > 1e-4f && desiredDir.LengthSquared > 1e-4f && Vector2.Dot(lastStep, desiredDir) < 0f)
                desiredDir = lastStep;

            orientSliderInBounds(slider, desiredDir, bounded, bounds);
        }

        /// <summary>
        /// Rotates <paramref name="slider"/> around its head so its body fits inside <paramref name="bounds"/> while pointing as close
        /// as possible to <paramref name="desiredDir"/>, falling back to clamping the head only if no rotation fits.
        /// </summary>
        private static void orientSliderInBounds(Slider slider, Vector2 desiredDir, bool bounded, Vector2 bounds)
        {
            var path = RandomV2HitObjectGenerationUtils.GetPathPositionsBuffer();
            slider.Path.GetPathToProgress(path, 0, 1);
            if (path.Count == 0)
                return;

            Vector2 tailRel = slider.EndPosition - slider.Position;
            if (tailRel.LengthSquared < 1f)
            {
                float maxLenSq = 0f;
                for (int i = 0; i < path.Count; i++)
                {
                    if (path[i].LengthSquared > maxLenSq)
                    {
                        maxLenSq = path[i].LengthSquared;
                        tailRel = path[i];
                    }
                }
            }

            if (tailRel.LengthSquared < 1e-4f)
                return;

            float baseRot = desiredDir.LengthSquared > 1e-4f
                ? MathF.Atan2(desiredDir.Y, desiredDir.X) - MathF.Atan2(tailRel.Y, tailRel.X)
                : 0f;

            Vector2 head = slider.Position;
            float bestRot = baseRot;
            float bestOverflow = float.PositiveInfinity;

            for (int step = 0; step < 24; step++)
            {
                int mag = (step + 1) / 2;
                int sign = step % 2 == 0 ? 1 : -1;
                float rot = baseRot + mag * sign * (MathF.Tau / 24f);
                float cos = MathF.Cos(rot);
                float sin = MathF.Sin(rot);

                float overflow = 0f;
                if (bounded)
                {
                    for (int i = 0; i < path.Count; i++)
                    {
                        float rx = head.X + path[i].X * cos - path[i].Y * sin;
                        float ry = head.Y + path[i].X * sin + path[i].Y * cos;
                        if (rx < 0f) overflow += -rx;
                        else if (rx > bounds.X) overflow += rx - bounds.X;
                        if (ry < 0f) overflow += -ry;
                        else if (ry > bounds.Y) overflow += ry - bounds.Y;
                        if (overflow >= bestOverflow)
                            break;
                    }
                }

                if (overflow <= 1e-3f)
                {
                    bestRot = rot;
                    bestOverflow = 0f;
                    break;
                }

                if (overflow < bestOverflow)
                {
                    bestOverflow = overflow;
                    bestRot = rot;
                }
            }

            // Normalise to [-pi, pi] and skip tiny no-op rotations.
            bestRot = MathF.Atan2(MathF.Sin(bestRot), MathF.Cos(bestRot));
            if (MathF.Abs(bestRot) > 1e-3f)
                OsuHitObjectGenerationUtils.RotateSlider(slider, bestRot);

            if (bounded && bestOverflow > 1e-3f)
            {
                var moveBounds = RandomV2HitObjectGenerationUtils.CalculatePossibleMovementBounds(slider);
                float newX = moveBounds.Width < 0
                    ? Math.Clamp(moveBounds.Left, 0f, bounds.X)
                    : Math.Clamp(slider.Position.X, moveBounds.Left, moveBounds.Right);
                float newY = moveBounds.Height < 0
                    ? Math.Clamp(moveBounds.Top, 0f, bounds.Y)
                    : Math.Clamp(slider.Position.Y, moveBounds.Top, moveBounds.Bottom);
                slider.Position = new Vector2(newX, newY);
            }
        }

        /// <summary>
        /// A burst with <see cref="BurstDistanceMultiplier"/> above 1x: its notes go on the shape's corners at the map's spacing (not the stream spacing) times
        /// the burst spacing (equalized with <see cref="ExpoBursts"/>). Closed shapes spread the notes around the outline and stop one short of the start (a 5 note
        /// burst on a square is not a loop back onto its first note); hub returns and notes that fold back are moved apart.
        /// Stacked bursts count as half a circle radius apart, so they get a shape too.
        /// </summary>
        private void fitBurstPattern(OsuBeatmap beatmap, IList<OsuHitObject> objects, int start, int end, Pattern pattern, int? requiredSide,
                                     float spacingMultiplier, ReadOnlySpan<float> baseDistances, PatternCycle cycle)
        {
            int count = end - start;
            float circleRadius = getCircleRadius(beatmap);
            float minDistance = 0.5f * circleRadius;
            var edges = pattern.IsOpen ? pattern.EdgeVectors : pattern.Steps;

            float burstDistance(float distance)
            {
                distance = MathF.Max(distance, minDistance);
                return burstSpacingDistance(distance, burstAverage, burstEqualizeTarget, burstEqualizePull) * spacingMultiplier;
            }
            Span<Vector2> steps = rentSpan(ref streamChunkStepsBuffer, count);
            float averageStep = 0;
            float longestStep = 0;

            if (pattern.IsOpen)
            {
                for (int i = 0; i < count; i++)
                {
                    Vector2 edge = edges[i % edges.Length];
                    float scale = Math.Clamp(edge.Length / MathF.Max(1e-4f, pattern.AverageEdgeLength), 0.6f, 1.55f);
                    steps[i] = edge.Normalized() * (burstDistance(baseDistances[i]) * scale);
                }
            }
            else
            {
                Span<int> edgeNotes = stackalloc int[edges.Length];
                pattern.AllocateEdgeSteps(count + 1, edgeNotes);

                // Edges that get no notes (a short burst on an octagon) don't count towards the length of one step.
                float tracedLength = 0;
                for (int e = 0; e < edges.Length; e++)
                    tracedLength += edgeNotes[e] > 0 ? edges[e].Length : 0;
                float unit = MathF.Max(1e-4f, tracedLength / (count + 1));

                for (int i = 0, e = 0, onEdge = 0; i < count; i++, onEdge++)
                {
                    while (onEdge >= edgeNotes[e])
                    {
                        e++;
                        onEdge = 0;
                    }

                    Vector2 edge = edges[e];
                    steps[i] = edge.Normalized() * (burstDistance(baseDistances[i]) * edge.Length / edgeNotes[e] / unit);
                }
            }

            for (int i = 0; i < count; i++)
            {
                averageStep += steps[i].Length / count;
                longestStep = MathF.Max(longestStep, steps[i].Length);
            }

            spreadLiteralStacks(steps, averageStep, circleRadius);

            // Shapes whose every other corner is close (star) grow up to 1.5x instead of overlapping.
            float grow = literalClearanceScale(steps, averageStep, circleRadius, 1.5f * averageStep);
            for (int i = 0; i < count; i++)
                steps[i] *= grow;

            stretchLiteralClearance(steps, averageStep * grow, circleRadius, 1.5f * longestStep * grow, foldBacksOnly: false);

            int? side = fitStepSequence(objects, start, end, steps, requiredSide, allowShift: true, applyOutgoing: true, alignIncoming: false, avoidCenter: null, out _);
            if (side.HasValue)
                cycle.RecordChunk(pattern, side.Value, requiredSide.HasValue);
        }

        private void fitStreamPattern(IList<OsuHitObject> objects, int start, int end, Pattern firstPattern, int? requiredSide, float initialSpacing,
                                      ReadOnlySpan<float> baseDistances, ReadOnlySpan<float> maxRapidDistances, PatternCycle cycle)
        {
            int count = end - start;
            ReadOnlySpan<Vector2> origPositions = copyPositions(objects, start, count);

            bool bounded = isPlayAreaBounded;
            Vector2 bounds = getPlayAreaBounds();
            Vector2? prevCenter = null;

            int offset = 0;
            int chunkIndex = 0;
            Span<int> edgeCountsBuffer = stackalloc int[64];

            while (offset < count)
            {
                var (chunkPattern, chunkRequiredSide, chunkSpacing) = chunkIndex == 0 || !cycle.CanCycleChunks
                    ? (firstPattern, chunkIndex == 0 ? requiredSide : (int?)null, initialSpacing)
                    : cycle.TakeChunk(random);

                float baseTargetArc = Math.Clamp(200f * (chunkPattern.TotalPathLength / MathF.Max(0.5f, chunkPattern.MaxSpan)), 450f, 1050f);
                int edges = chunkPattern.EdgeVectors.Length;
                int minShapeSteps = Math.Max(6, edges * 2);
                int minChunkSteps = minShapeSteps + 2;
                int sampleLen = Math.Min(minChunkSteps, count - offset);
                float sampleSum = 0f;
                for (int i = 0; i < sampleLen; i++)
                    sampleSum += Math.Min(baseDistances[offset + i] * chunkSpacing, maxRapidDistances[offset + i]);
                float avgLocalStep = sampleSum / Math.Max(1, sampleLen);
                float targetArc = Math.Max(baseTargetArc, avgLocalStep * (minShapeSteps + 3));

                float acc = 0f;
                int len = 0;
                for (int i = offset; i < count; i++)
                {
                    float d = Math.Min(baseDistances[i] * chunkSpacing, maxRapidDistances[i]);
                    acc += d;
                    len = i - offset + 1;
                    int remaining = count - (i + 1);
                    if (acc >= targetArc && len >= minChunkSteps && remaining >= minChunkSteps)
                        break;
                }

                bool isLastChunk = offset + len >= count;
                int bridgeSteps = !isLastChunk && len >= minShapeSteps + 2
                    ? Math.Clamp(len / 4, 2, 4)
                    : 0;
                int shapeLen = len - bridgeSteps;
                if (!isLastChunk && !chunkPattern.IsOpen && shapeLen <= edges * 3)
                {
                    int rounded = (shapeLen / edges) * edges;
                    if (rounded >= edges * 2)
                    {
                        bridgeSteps += shapeLen - rounded;
                        shapeLen = rounded;
                    }
                }

                Span<Vector2> chunkSteps = rentSpan(ref streamChunkStepsBuffer, shapeLen);
                Span<int> edgeCounts = edges <= 64 ? edgeCountsBuffer.Slice(0, edges) : new int[edges];
                chunkPattern.AllocateEdgeSteps(shapeLen, edgeCounts);
                int stepIdx = 0;
                for (int e = 0; e < edgeCounts.Length && stepIdx < shapeLen; e++)
                {
                    Vector2 edge = chunkPattern.EdgeVectors[e];
                    Vector2 dir = edge.LengthSquared > 1e-6f ? edge.Normalized() : new Vector2(1, 0);
                    for (int k = 0; k < edgeCounts[e] && stepIdx < shapeLen; k++)
                    {
                        float d = Math.Min(baseDistances[offset + stepIdx] * chunkSpacing, maxRapidDistances[offset + stepIdx]);
                        chunkSteps[stepIdx] = dir * d;
                        stepIdx++;
                    }
                }

                int chunkObjStart = start + offset;
                int shapeObjEnd = chunkObjStart + shapeLen;
                int? side = fitStepSequence(objects, chunkObjStart, shapeObjEnd, chunkSteps, chunkRequiredSide,
                    allowShift: chunkIndex == 0, applyOutgoing: isLastChunk && bridgeSteps == 0, alignIncoming: chunkIndex > 0, avoidCenter: prevCenter, out Vector2 center);

                if (side == null)
                    return;

                cycle.RecordChunk(chunkPattern, side.Value, chunkRequiredSide.HasValue);

                prevCenter = center;

                if (bridgeSteps > 0)
                {
                    placeStreamBridge(objects, shapeObjEnd, offset + shapeLen, bridgeSteps,
                        chunkSpacing, remapAnchor: 0f, remapCeiling: 0f, maxRapidDistances, baseDistances, bounded, bounds,
                        origPositions[Math.Min(count, offset + len)], steerMargin: 0f);
                }

                offset += len;
                chunkIndex++;
            }
        }

        private void fitLiteralStreamPattern(OsuBeatmap beatmap, IList<OsuHitObject> objects, int start, int end,
                                             Pattern firstPattern, int? requiredSide, float initialSpacing,
                                             ReadOnlySpan<float> baseDistances, PatternCycle cycle)
        {
            int count = end - start;
            ReadOnlySpan<Vector2> origPositions = copyPositions(objects, start, count);
            bool bounded = isPlayAreaBounded;
            Vector2 bounds = getPlayAreaBounds();

            float circleRadius = getCircleRadius(beatmap);
            float lowSpacingScale = MathF.Min(1f, StreamDistanceMultiplier.Value);
            float baseMinAnchor = 1.35f * circleRadius * lowSpacingScale;
            float baseRemapCeiling = 2.2f * circleRadius * lowSpacingScale;

            float[] sorted = ensureArray(ref literalSortedDistancesBuffer, count);
            baseDistances.CopyTo(sorted);
            Array.Sort(sorted, 0, count);
            float baselineStep = sorted[count / 4];
            float baseJumpThreshold = MathF.Max(1.75f * circleRadius * lowSpacingScale * 1.65f, baselineStep * 1.65f);

            Vector2? prevCenter = null;
            bool afterBridge = false;
            int offset = 0;
            int chunkIndex = 0;
            Span<int> edgeNotesBuffer = stackalloc int[16];

            while (offset < count)
            {
                if (baseDistances[offset] >= baseJumpThreshold)
                {
                    Vector2 cur = objects[start + offset].Position;
                    float jumpDist = baseDistances[offset];
                    Vector2 target = getSafeInteriorTarget(origPositions[offset + 1], bounded, bounds,
                        MathF.Min(120f, bounds.X * 0.25f), MathF.Min(100f, bounds.Y * 0.26f));
                    Vector2 delta = target - cur;
                    Vector2 dir = delta.LengthSquared > 1e-6f ? delta.Normalized() : new Vector2(1, 0);
                    float prefMargin = MathF.Min(bounds.Y * 0.28f, MathF.Max(60f, jumpDist * 0.42f));
                    objects[start + offset + 1].Position = bounded
                        ? steerStepInsideBounds(cur, dir, jumpDist, bounds, prefMargin)
                        : cur + dir * jumpDist;
                    prevCenter = cur;
                    offset++;
                    chunkIndex++;
                    afterBridge = false;
                    continue;
                }

                int burstEnd = offset;
                while (burstEnd < count && baseDistances[burstEnd] < baseJumpThreshold)
                    burstEnd++;
                int burstRemaining = burstEnd - offset;

                var (chunkPattern, chunkRequiredSide, chunkSpacing) = chunkIndex == 0 || !cycle.CanCycleChunks
                    ? (firstPattern, chunkIndex == 0 ? requiredSide : (int?)null, initialSpacing)
                    : cycle.TakeChunk(random);

                var sourceEdges = chunkPattern.IsOpen ? chunkPattern.EdgeVectors : chunkPattern.Steps;
                int edges = sourceEdges.Length;

                // Closed shapes (and open ones whose corners alone would overlap, like a ladder) are traced once with notes along
                // their edges. Closed ones stop one note short of the start so the stream never lands back on a note that is still
                // on screen. Looping the same small shape stacks notes.
                int perEdge = Math.Max(1, Math.Min(chunkPattern.LiteralNotesPerEdge, (burstRemaining + (chunkPattern.IsOpen ? 0 : 1)) / edges));
                bool traced = !chunkPattern.IsOpen || perEdge > 1;
                Span<int> edgeNotes = edges <= edgeNotesBuffer.Length ? edgeNotesBuffer.Slice(0, edges) : new int[edges];
                if (traced)
                    chunkPattern.AllocateEdgeSteps(edges * perEdge, edgeNotes);
                int idealShapeSteps = !traced
                    ? (edges <= 3 ? edges * 2 : edges)
                    : edges * perEdge - (chunkPattern.IsOpen ? 0 : 1);

                int bridgeSteps = 0;
                int shapeLen = burstRemaining;
                if (burstRemaining > idealShapeSteps)
                {
                    int plannedBridge = chunkPattern.IsOpen ? 2 : Math.Clamp(idealShapeSteps / 5, 2, 3);
                    int leftAfter = burstRemaining - idealShapeSteps - plannedBridge;
                    if (leftAfter >= Math.Max(2, Math.Min(3, edges)))
                    {
                        shapeLen = idealShapeSteps;
                        bridgeSteps = plannedBridge;
                    }
                    else if (traced)
                    {
                        shapeLen = idealShapeSteps;
                        bridgeSteps = burstRemaining - idealShapeSteps;
                    }
                }

                float minAnchor = baseMinAnchor * chunkSpacing;
                float remapCeiling = baseRemapCeiling * chunkSpacing;
                float avgEdgeLen = MathF.Max(1e-4f, chunkPattern.AverageEdgeLength);
                float unitLength = MathF.Max(1e-4f, chunkPattern.TotalPathLength / (edges * perEdge));

                Span<Vector2> chunkSteps = rentSpan(ref streamChunkStepsBuffer, shapeLen);
                float avgPlannedStep = 0f;
                int edge = 0;
                int noteOnEdge = 0;
                for (int k = 0; k < shapeLen; k++)
                {
                    Vector2 rawEdge;
                    float relScale;
                    if (!traced)
                    {
                        rawEdge = sourceEdges[k % edges];
                        relScale = Math.Clamp(rawEdge.Length / avgEdgeLen, 0.60f, 1.55f);
                    }
                    else
                    {
                        while (noteOnEdge >= edgeNotes[edge])
                        {
                            edge = (edge + 1) % edges;
                            noteOnEdge = 0;
                        }

                        rawEdge = sourceEdges[edge];
                        relScale = rawEdge.Length / edgeNotes[edge] / unitLength;
                        noteOnEdge++;
                    }

                    float rawLen = rawEdge.Length;
                    Vector2 dir = rawLen > 1e-6f ? rawEdge / rawLen : new Vector2(1, 0);
                    float dist = remapLiteralStepDistance(baseDistances[offset + k] * chunkSpacing, minAnchor, remapCeiling) * relScale;
                    avgPlannedStep += dist;
                    chunkSteps[k] = dir * dist;
                }
                avgPlannedStep /= Math.Max(1, shapeLen);

                spreadLiteralStacks(chunkSteps, avgPlannedStep, circleRadius);

                float grow = literalClearanceScale(chunkSteps, avgPlannedStep, circleRadius, 1.2f * remapCeiling);
                if (grow > 1)
                {
                    for (int k = 0; k < shapeLen; k++)
                        chunkSteps[k] *= grow;
                    avgPlannedStep *= grow;
                }

                stretchLiteralClearance(chunkSteps, avgPlannedStep, circleRadius, 1.5f * remapCeiling, foldBacksOnly: true);

                int len = shapeLen + bridgeSteps;
                int chunkObjStart = start + offset;
                int shapeObjEnd = chunkObjStart + shapeLen;
                bool isFinalEnd = offset + len >= count;
                int? side = fitStepSequence(objects, chunkObjStart, shapeObjEnd, chunkSteps, chunkRequiredSide,
                    allowShift: chunkIndex == 0, applyOutgoing: isFinalEnd, alignIncoming: afterBridge, avoidCenter: prevCenter, out Vector2 center,
                    nextObjectOffset: 1 + bridgeSteps, outgoingDistanceWeight: 2f);

                if (side == null)
                    return;

                cycle.RecordChunk(chunkPattern, side.Value, chunkRequiredSide.HasValue);

                prevCenter = center;

                if (bridgeSteps > 0)
                {
                    float steerMargin = MathF.Min(bounds.Y * 0.30f, avgPlannedStep * 1.25f);
                    placeStreamBridge(objects, shapeObjEnd, offset + shapeLen, bridgeSteps,
                        chunkSpacing, minAnchor, remapCeiling, ReadOnlySpan<float>.Empty, baseDistances, bounded, bounds,
                        origPositions[Math.Min(count, offset + len)], steerMargin);
                }

                afterBridge = bridgeSteps > 0;
                offset += len;
                chunkIndex++;
            }
        }

        /// <summary>
        /// How much a literal shape has to grow so notes that are not next to each other don't cover each other (star points, ladder rungs).
        /// Points the shape puts on the same spot on purpose are skipped. Growth stops once the average step reaches <paramref name="maxAverageStep"/>.
        /// </summary>
        private static float literalClearanceScale(ReadOnlySpan<Vector2> steps, float averageStep, float circleRadius, float maxAverageStep)
        {
            if (steps.Length < 2 || averageStep <= 1e-4f)
                return 1;

            Span<Vector2> points = steps.Length < 64 ? stackalloc Vector2[steps.Length + 1] : new Vector2[steps.Length + 1];
            points[0] = Vector2.Zero;
            for (int i = 0; i < steps.Length; i++)
                points[i + 1] = points[i] + steps[i];

            float closest = closestNonAdjacent(points, 0.05f * averageStep);
            float needed = 1.6f * circleRadius;
            if (closest >= needed)
                return 1;

            return MathF.Min(needed / closest, MathF.Max(1, maxAverageStep / averageStep));
        }

        /// <summary>
        /// Closest distance between points that are not next to each other (up to 16 apart, about what is on screen in a stream).
        /// Points closer than <paramref name="samePoint"/> are put there on purpose and skipped.
        /// </summary>
        private static float closestNonAdjacent(ReadOnlySpan<Vector2> points, float samePoint) => closestNonAdjacent(points, samePoint, out _, out _);

        private static float closestNonAdjacent(ReadOnlySpan<Vector2> points, float samePoint, out Vector2 separation, out int gap)
        {
            float closest = float.PositiveInfinity;
            float closestSq = float.PositiveInfinity;
            separation = Vector2.Zero;
            gap = 0;
            for (int i = 0; i < points.Length; i++)
            {
                int limit = Math.Min(points.Length, i + 17);
                for (int j = i + 2; j < limit; j++)
                {
                    float d2 = Vector2.DistanceSquared(points[i], points[j]);
                    if (d2 > closestSq)
                        continue;

                    float distance = Vector2.Distance(points[i], points[j]);
                    if (distance > samePoint && distance < closest)
                    {
                        closest = distance;
                        closestSq = d2;
                        separation = points[j] - points[i];
                        gap = j - i;
                    }
                }
            }

            return closest;
        }

        private static readonly Vector2[] literal_stretch_directions = createLiteralStretchDirections();

        private static Vector2[] createLiteralStretchDirections()
        {
            var dirs = new Vector2[8];
            for (int d = 0; d < 8; d++)
            {
                float angle = d * MathF.PI / 8;
                dirs[d] = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            }

            return dirs;
        }

        /// <summary>
        /// Zigzags that fold back on themselves (funnel, back and forth) put every other note almost on top of the one before it,
        /// and growing the whole shape can't fix that without making it huge. The shape is stretched along one direction instead,
        /// up to twice per pass, while no step gets longer than <paramref name="maxStep"/> or the longest step already there.
        /// Of 8 directions the one that moves the closest notes apart the most is used (across a zigzag's arms, not along them).
        /// With <paramref name="foldBacksOnly"/> (streams) only a note right after a turn back is fixed: stretching crossings of closed
        /// shapes in long streams makes them big enough to hit the playfield edge.
        /// </summary>
        private static void stretchLiteralClearance(Span<Vector2> steps, float averageStep, float circleRadius, float maxStep, bool foldBacksOnly)
        {
            int count = steps.Length;
            if (count < 2)
                return;

            Span<Vector2> points = count < 64 ? stackalloc Vector2[count + 1] : new Vector2[count + 1];
            float needed = 1.6f * circleRadius;
            for (int i = 0; i < count; i++)
                maxStep = MathF.Max(maxStep, steps[i].Length);

            for (int pass = 0; pass < 3; pass++)
            {
                points[0] = Vector2.Zero;
                for (int i = 0; i < count; i++)
                    points[i + 1] = points[i] + steps[i];

                float closest = closestNonAdjacent(points, 0.05f * averageStep, out Vector2 separation, out int gap);
                if (closest >= needed || !float.IsFinite(closest) || (foldBacksOnly && gap != 2))
                    return;

                Vector2 direction = Vector2.Zero;
                float stretch = 0;
                float shrink = 1;
                float bestSeparation = closest + 0.5f;
                float bestLongest = float.PositiveInfinity;

                for (int d = 0; d < literal_stretch_directions.Length; d++)
                {
                    Vector2 candidate = literal_stretch_directions[d];
                    float separationAlong = MathF.Abs(Vector2.Dot(separation, candidate));
                    if (separationAlong < 0.1f * closest)
                        continue;

                    // Stretching by s along the direction makes a vector with length l and part a along it sqrt(l^2 + ((1 + s)^2 - 1) a^2) long.
                    float candidateStretch = MathF.Min(1, MathF.Sqrt((needed * needed - closest * closest) / (separationAlong * separationAlong) + 1) - 1);
                    float factor = (1 + candidateStretch) * (1 + candidateStretch) - 1;
                    float longestSquared = 0;
                    for (int i = 0; i < count; i++)
                    {
                        float along = Vector2.Dot(steps[i], candidate);
                        longestSquared = MathF.Max(longestSquared, steps[i].LengthSquared + factor * along * along);
                    }

                    // Steps that would get too long shrink the whole shape back instead.
                    float longest = MathF.Sqrt(longestSquared);
                    float candidateShrink = MathF.Min(1, maxStep / MathF.Max(1e-4f, longest));
                    float reached = MathF.Min(needed, MathF.Sqrt(closest * closest + factor * separationAlong * separationAlong) * candidateShrink);
                    if (reached > bestSeparation + 0.5f || (reached > bestSeparation - 0.5f && longest < bestLongest))
                    {
                        bestSeparation = reached;
                        bestLongest = longest;
                        direction = candidate;
                        stretch = candidateStretch;
                        shrink = candidateShrink;
                    }
                }

                if (stretch < 0.01f)
                    return;

                for (int i = 0; i < count; i++)
                    steps[i] = (steps[i] + stretch * Vector2.Dot(steps[i], direction) * direction) * shrink;
            }
        }

        /// <summary>
        /// Shapes that come back to the same point (hub and spoke) would stack every other stream note.
        /// Each return is moved 1.6 radii (the clearance notes need) towards the next point instead, so the hub becomes a small ring.
        /// </summary>
        private static void spreadLiteralStacks(Span<Vector2> steps, float averageStep, float circleRadius)
        {
            int count = steps.Length;
            if (count < 2)
                return;

            Span<Vector2> points = count < 64 ? stackalloc Vector2[count + 1] : new Vector2[count + 1];
            points[0] = Vector2.Zero;
            for (int i = 0; i < count; i++)
                points[i + 1] = points[i] + steps[i];

            // Steps follow the map's own spacing, so a return to the hub can stop a little short of it.
            float samePoint = MathF.Max(0.05f * averageStep, 0.5f * circleRadius);
            for (int p = 2; p <= count; p++)
            {
                bool stacked = false;
                for (int q = Math.Max(0, p - 16); q <= p - 2 && !stacked; q++)
                    stacked = Vector2.Distance(points[q], points[p]) <= samePoint;

                if (!stacked)
                    continue;

                Vector2 away = p < count ? points[p + 1] - points[p] : (points[p] - points[p - 1]).PerpendicularLeft;
                if (away.LengthSquared < 1e-6f)
                    continue;

                Vector2 offset = away.Normalized() * MathF.Min(1.6f * circleRadius, away.Length * 0.5f);
                points[p] += offset;
                steps[p - 1] += offset;
                if (p < count)
                    steps[p] -= offset;
            }
        }

        private static float remapLiteralStepDistance(float rawDist, float minAnchor, float remapCeiling)
        {
            if (remapCeiling <= 1e-4f || rawDist >= remapCeiling)
                return rawDist;

            return minAnchor + (rawDist / remapCeiling) * (remapCeiling - minAnchor);
        }

        private static ReadOnlySpan<Vector2> copyPositions(IList<OsuHitObject> objects, int start, int count)
        {
            Span<Vector2> result = rentSpan(ref streamOrigPositionsBuffer, count + 1);
            for (int i = 0; i <= count; i++)
                result[i] = objects[start + i].Position;
            return result;
        }

        private static Vector2 getSafeInteriorTarget(Vector2 origTarget, bool bounded, Vector2 bounds, float maxMarginX, float maxMarginY)
        {
            if (!bounded)
                return origTarget;

            Vector2 half = bounds * 0.5f;
            Vector2 pulled = (origTarget + half) * 0.5f;
            float marginX = MathF.Min(maxMarginX, bounds.X * 0.30f);
            float marginY = MathF.Min(maxMarginY, bounds.Y * 0.30f);
            return new Vector2(
                Math.Clamp(pulled.X, marginX, bounds.X - marginX),
                Math.Clamp(pulled.Y, marginY, bounds.Y - marginY));
        }

        private static void placeStreamBridge(IList<OsuHitObject> objects, int shapeObjEnd, int distStartOffset,
                                              int bridgeSteps, float chunkSpacing, float remapAnchor, float remapCeiling, ReadOnlySpan<float> maxRapidDistances,
                                              ReadOnlySpan<float> baseDistances, bool bounded, Vector2 bounds, Vector2 rawTarget, float steerMargin)
        {
            Vector2 cur = objects[shapeObjEnd].Position;
            Vector2 prevDir = shapeObjEnd > 0 ? cur - objects[shapeObjEnd - 1].Position : new Vector2(1, 0);
            prevDir = prevDir.LengthSquared > 1e-6f ? prevDir.Normalized() : new Vector2(1, 0);

            Vector2 nextTarget = getSafeInteriorTarget(rawTarget, bounded, bounds, 140f, 110f);

            for (int b = 0; b < bridgeSteps; b++)
            {
                float stepDist = baseDistances[distStartOffset + b] * chunkSpacing;
                if (!maxRapidDistances.IsEmpty)
                    stepDist = MathF.Min(stepDist, maxRapidDistances[distStartOffset + b]);
                stepDist = remapLiteralStepDistance(stepDist, remapAnchor, remapCeiling);

                Vector2 toTarget = nextTarget - cur;
                Vector2 targetDir = toTarget.LengthSquared > 1e-6f ? toTarget.Normalized() : prevDir;
                float weight = (b + 0.6f) / (bridgeSteps + 1.5f);
                if (bounded)
                {
                    float minClear = MathF.Min(MathF.Min(cur.X, bounds.X - cur.X), MathF.Min(cur.Y, bounds.Y - cur.Y));
                    float wallNear = MathF.Max(0f, 70f - minClear) / 70f;
                    weight = MathF.Min(1f, weight + 0.6f * wallNear);
                }

                Vector2 blended = prevDir * (1f - weight) + targetDir * weight;
                Vector2 stepDir = blended.LengthSquared > 1e-6f ? blended.Normalized() : targetDir;
                Vector2 nextPos;
                if (!bounded)
                {
                    nextPos = cur + stepDir * stepDist;
                }
                else if (steerMargin > 0f)
                {
                    nextPos = steerStepInsideBounds(cur, stepDir, stepDist, bounds, steerMargin);
                }
                else
                {
                    nextPos = cur + stepDir * stepDist;
                    nextPos = new Vector2(Math.Clamp(nextPos.X, 0f, bounds.X), Math.Clamp(nextPos.Y, 0f, bounds.Y));
                }

                objects[shapeObjEnd + 1 + b].Position = nextPos;
                Vector2 moved = nextPos - cur;
                if (moved.LengthSquared > 1e-6f)
                    prevDir = moved.Normalized();
                cur = nextPos;
            }
        }

        private static Vector2 steerStepInsideBounds(Vector2 cur, Vector2 desiredDir, float dist, Vector2 bounds, float preferredMargin)
        {
            float clearance(Vector2 p) => MathF.Min(MathF.Min(p.X, bounds.X - p.X), MathF.Min(p.Y, bounds.Y - p.Y));

            Vector2 direct = cur + desiredDir * dist;
            if (clearance(direct) >= preferredMargin)
                return direct;

            Vector2 bestPos = direct;
            float bestScore = float.NegativeInfinity;
            Vector2 half = bounds * 0.5f;
            Vector2 toCenter = half - cur;
            bool hasCenter = toCenter.LengthSquared > 1e-6f;
            Vector2 centerDir = hasCenter ? toCenter.Normalized() : desiredDir;

            for (int step = 0; step <= 24; step++)
            {
                Vector2 dir;
                if (step == 24)
                {
                    if (!hasCenter)
                        continue;
                    dir = centerDir;
                }
                else
                {
                    int mag = (step + 1) / 2;
                    int sign = step % 2 == 0 ? 1 : -1;
                    float rad = mag * sign * (MathF.Tau / 24f);
                    float c = MathF.Cos(rad);
                    float s = MathF.Sin(rad);
                    dir = new Vector2(desiredDir.X * c - desiredDir.Y * s, desiredDir.X * s + desiredDir.Y * c);
                }

                Vector2 cand = cur + dir * dist;
                float clear = clearance(cand);
                float inBounds = clear >= 0f ? 1000f : clear * 10f;
                float marginScore = MathF.Min(clear, preferredMargin);
                float turnPenalty = (1f - Vector2.Dot(desiredDir, dir)) * MathF.Max(10f, preferredMargin * 0.35f);
                float score = inBounds + marginScore - turnPenalty;

                if (score > bestScore)
                {
                    bestScore = score;
                    bestPos = cand;
                }
            }

            return new Vector2(
                Math.Clamp(bestPos.X, 0f, bounds.X),
                Math.Clamp(bestPos.Y, 0f, bounds.Y));
        }

        private static readonly float[] aligned_angle_offsets =
        {
            0f,
            15f * MathF.PI / 180f, -15f * MathF.PI / 180f,
            30f * MathF.PI / 180f, -30f * MathF.PI / 180f,
            45f * MathF.PI / 180f, -45f * MathF.PI / 180f,
        };

        // Precomputed 24-step base rotation table covering baseRot (0..23) + angleOffset (0..23) = 0..46
        // using the exact MathF.Sin/Cos expression so existing replays stay bit-for-bit identical.
        private static readonly float[] base_rotation_sin = createBaseRotationTable(MathF.Sin);
        private static readonly float[] base_rotation_cos = createBaseRotationTable(MathF.Cos);

        private static float[] createBaseRotationTable(Func<float, float> fn)
        {
            var table = new float[47];
            for (int i = 0; i < table.Length; i++)
                table[i] = fn(i * (MathF.Tau / 24));
            return table;
        }

        private int? fitStepSequence(IList<OsuHitObject> objects, int start, int end, ReadOnlySpan<Vector2> steps, int? requiredSide,
                                     bool allowShift, bool applyOutgoing, bool alignIncoming, Vector2? avoidCenter, out Vector2 chosenCenter,
                                     int nextObjectOffset = 1, float outgoingDistanceWeight = 0.5f, float shiftThreshold = 0.70f,
                                     float playfieldMargin = 0f)
        {
            Vector2 entry = objects[start].Position;
            Vector2 oldExit = objects[end].Position;
            Vector2 incoming = start > 0 && objects[start - 1] is not Spinner ? entry - objects[start - 1].EndPosition : Vector2.Zero;
            bool hasIncomingAlign = alignIncoming && incoming.LengthSquared > 1e-4f;
            float incomingAngle = hasIncomingAlign ? MathF.Atan2(incoming.Y, incoming.X) : 0f;
            int nextIndex = end + nextObjectOffset;
            bool hasNext = applyOutgoing && nextIndex < objects.Count && objects[nextIndex] is not Spinner;
            Vector2 nextPosition = hasNext ? objects[nextIndex].Position : Vector2.Zero;
            float originalNextDistance = hasNext ? Vector2.Distance(oldExit, nextPosition) : 0;

            int count = steps.Length;
            Span<Vector2> relative = rentSpan(ref stepRelativeBuffer, count);
            Span<Vector2> candidate = rentSpan(ref stepCandidateBuffer, count);
            Span<Vector2> best = rentSpan(ref stepBestBuffer, count);
            Vector2 bestAnchor = entry;
            Vector2 bestCenter = entry;
            float bestCost = float.PositiveInfinity;
            int bestSide = 1;
            bool bounded = isPlayAreaBounded;
            Vector2 bounds = getPlayAreaBounds();
            Vector2 halfBounds = bounds * 0.5f;
            float halfBoundsDenomX = MathF.Max(1f, halfBounds.X);
            float halfBoundsDenomY = MathF.Max(1f, halfBounds.Y);
            Vector2 innerMin = new Vector2(playfieldMargin);
            Vector2 innerMax = bounds - innerMin;
            Vector2 innerSize = innerMax - innerMin;
            Vector2 entryFromInnerMin = entry - innerMin;
            float extraCap = MathF.Max(0f, 48f - playfieldMargin);
            float incomingWeight = hasIncomingAlign ? 1.2f : 0.35f;
            float nextDistDenom = MathF.Max(8f, originalNextDistance);
            float step0AnglePos = hasIncomingAlign ? MathF.Atan2(steps[0].Y, steps[0].X) : 0f;
            float step0AngleNeg = hasIncomingAlign ? MathF.Atan2(-steps[0].Y, steps[0].X) : 0f;
            int angleOffset = random.Next(24);
            int mirrorOffset = random.Next(2);
            int alignedCount = hasIncomingAlign ? aligned_angle_offsets.Length : 0;
            int angleCount = alignedCount + 24;

            for (int rotation = 0; rotation < angleCount; rotation++)
            {
                bool useAligned = rotation < alignedCount;
                int baseRot = useAligned ? rotation : rotation - alignedCount;
                float baseSin = 0f;
                float baseCos = 0f;
                if (!useAligned)
                {
                    int rotIndex = baseRot + angleOffset;
                    baseSin = base_rotation_sin[rotIndex];
                    baseCos = base_rotation_cos[rotIndex];
                }

                for (int mirror = 0; mirror < 2; mirror++)
                {
                    int side = (mirror + mirrorOffset) % 2 == 0 ? 1 : -1;
                    if (requiredSide.HasValue && side != requiredSide)
                        continue;

                    float sin;
                    float cos;
                    if (useAligned)
                    {
                        float step0Angle = side == 1 ? step0AnglePos : step0AngleNeg;
                        float angle = incomingAngle - step0Angle + aligned_angle_offsets[baseRot];
                        sin = MathF.Sin(angle);
                        cos = MathF.Cos(angle);
                    }
                    else
                    {
                        sin = baseSin;
                        cos = baseCos;
                    }

                    Vector2 relPos = Vector2.Zero;
                    Vector2 minRel = Vector2.Zero;
                    Vector2 maxRel = Vector2.Zero;
                    bool finite = true;

                    for (int i = 0; i < count; i++)
                    {
                        Vector2 step = steps[i];
                        step.Y *= side;
                        relPos += new Vector2(step.X * cos - step.Y * sin, step.X * sin + step.Y * cos);
                        if (!float.IsFinite(relPos.X) || !float.IsFinite(relPos.Y))
                        {
                            finite = false;
                            break;
                        }

                        relative[i] = relPos;
                        minRel = Vector2.ComponentMin(minRel, relPos);
                        maxRel = Vector2.ComponentMax(maxRel, relPos);
                    }

                    if (!finite)
                        continue;

                    float scale = 1f;
                    Vector2 anchor = entry;

                    if (bounded)
                    {
                        float anchoredScale = maxAnchoredScale(entryFromInnerMin, minRel, maxRel, innerSize);
                        if (anchoredScale >= shiftThreshold || !allowShift)
                        {
                            scale = anchoredScale;
                        }
                        else
                        {
                            Vector2 extent = maxRel - minRel;
                            float boxScale = 1f;
                            if (extent.X > 0)
                                boxScale = Math.Min(boxScale, innerSize.X / extent.X);
                            if (extent.Y > 0)
                                boxScale = Math.Min(boxScale, innerSize.Y / extent.Y);

                            if (boxScale > anchoredScale)
                            {
                                scale = boxScale;
                                float marginX = MathF.Min(extraCap, MathF.Max(0f, (innerSize.X - extent.X * scale) * 0.5f));
                                float marginY = MathF.Min(extraCap, MathF.Max(0f, (innerSize.Y - extent.Y * scale) * 0.5f));
                                float minAnchorX = innerMin.X + marginX - minRel.X * scale;
                                float maxAnchorX = innerMax.X - marginX - maxRel.X * scale;
                                float minAnchorY = innerMin.Y + marginY - minRel.Y * scale;
                                float maxAnchorY = innerMax.Y - marginY - maxRel.Y * scale;
                                anchor = new Vector2(
                                    minAnchorX <= maxAnchorX ? Math.Clamp(entry.X, minAnchorX, maxAnchorX) : (minAnchorX + maxAnchorX) * 0.5f,
                                    minAnchorY <= maxAnchorY ? Math.Clamp(entry.Y, minAnchorY, maxAnchorY) : (minAnchorY + maxAnchorY) * 0.5f);
                            }
                            else
                            {
                                scale = anchoredScale;
                            }
                        }
                    }

                    float shiftCost = Vector2.Distance(anchor, entry) / 160f;
                    float scaleCost = (1f - scale) * 6.0f;
                    float baseCost = scaleCost + shiftCost;
                    // Small slack covers worst-case float32 negative rounding in turnCost (~1e-7).
                    if (baseCost >= bestCost + 1e-4f)
                        continue;

                    Vector2 centerSum = anchor;
                    Vector2 minPos = anchor;
                    Vector2 maxPos = anchor;
                    for (int i = 0; i < count; i++)
                    {
                        Vector2 pos = anchor + relative[i] * scale;
                        if (bounded)
                            pos = new Vector2(Math.Clamp(pos.X, 0, bounds.X), Math.Clamp(pos.Y, 0, bounds.Y));
                        candidate[i] = pos;
                        centerSum += pos;
                        minPos = Vector2.ComponentMin(minPos, pos);
                        maxPos = Vector2.ComponentMax(maxPos, pos);
                    }
                    Vector2 center = centerSum / (count + 1);

                    float edgeCost = 0f;
                    float centerCost = 0f;
                    if (bounded)
                    {
                        float clear = MathF.Min(MathF.Min(minPos.X, bounds.X - maxPos.X), MathF.Min(minPos.Y, bounds.Y - maxPos.Y));
                        edgeCost = MathF.Max(0f, 65f - clear) / 65f * 1.5f;
                        centerCost = new Vector2(
                            (center.X - halfBounds.X) / halfBoundsDenomX,
                            (center.Y - halfBounds.Y) / halfBoundsDenomY).Length * 0.9f;
                    }
                    float overlapCost = avoidCenter.HasValue ? MathF.Max(0f, 170f - Vector2.Distance(center, avoidCenter.Value)) / 85f : 0f;
                    float partialCost = baseCost + edgeCost + centerCost + overlapCost;
                    if (partialCost >= bestCost + 1e-4f)
                        continue;

                    float cost = partialCost + incomingWeight * turnCost(incoming, candidate[0] - anchor);

                    if (hasNext)
                    {
                        Vector2 newExit = candidate[^1];
                        Vector2 lastStep = newExit - (count > 1 ? candidate[^2] : anchor);
                        Vector2 outgoing = nextPosition - newExit;
                        float nextDistance = outgoing.Length;
                        cost += 0.35f * turnCost(lastStep, outgoing)
                              + outgoingDistanceWeight * MathF.Abs(nextDistance - originalNextDistance) / nextDistDenom;
                    }

                    if (cost >= bestCost)
                        continue;

                    bestCost = cost;
                    bestSide = side;
                    bestAnchor = anchor;
                    bestCenter = center;
                    var swap = best;
                    best = candidate;
                    candidate = swap;
                }
            }

            if (float.IsPositiveInfinity(bestCost))
            {
                chosenCenter = entry;
                return null;
            }

            objects[start].Position = bestAnchor;
            for (int i = 0; i < count; i++)
                objects[start + i + 1].Position = best[i];

            chosenCenter = bestCenter;
            return bestSide;
        }

        private static float maxAnchoredScale(Vector2 entry, Vector2 minRel, Vector2 maxRel, Vector2 bounds)
        {
            float scale = 1f;
            if (maxRel.X > 0)
                scale = Math.Min(scale, Math.Max(0f, bounds.X - entry.X) / maxRel.X);
            if (minRel.X < 0)
                scale = Math.Min(scale, Math.Max(0f, entry.X) / -minRel.X);
            if (maxRel.Y > 0)
                scale = Math.Min(scale, Math.Max(0f, bounds.Y - entry.Y) / maxRel.Y);
            if (minRel.Y < 0)
                scale = Math.Min(scale, Math.Max(0f, entry.Y) / -minRel.Y);
            return scale;
        }

        private static string formatPatternMask(int mask)
        {
            var names = patterns_by_name.Where(p => (p.Mask & mask) != 0).Select(p => p.Name).ToArray();
            if (names.Length == 0)
                return "None";
            if (names.Length <= 4)
                return string.Join(", ", names);

            return $"{string.Join(", ", names.Take(3))} (+{names.Length - 3} more)";
        }

        private bool isRapidStep(OsuBeatmap beatmap, int index, ref TimingPointCursor timingCursor)
        {
            var current = beatmap.HitObjects[index];
            int divisor = ApplyThresholdToPatterns.Value ? Divisor.Value : 2;
            return current.StartTime - beatmap.HitObjects[index - 1].StartTime + 1 < timingCursor.At(current.StartTime).BeatLength / divisor;
        }

        private static float turnCost(Vector2 before, Vector2 after)
        {
            float lengths = before.Length * after.Length;
            return lengths < 1 ? 0 : 1 - Vector2.Dot(before, after) / lengths;
        }

        private sealed class Pattern
        {
            private const int open_pattern_mask = (1 << 0) | (1 << 3) | (1 << 5) | (1 << 6) | (1 << 7) | (1 << 8) | (1 << 9) | (1 << 15);

            public readonly int Index;
            public readonly int Mask;
            public readonly string Name;
            public readonly Vector2[] Steps;
            public readonly float AverageStep;
            public readonly Vector2[] EdgeVectors;
            public readonly float AverageEdgeLength;
            public readonly float TotalPathLength;
            public readonly float MaxSpan;
            public readonly bool IsOpen;

            /// <summary>
            /// Notes per edge when a literal stream traces this shape: as many as fit in about 12 notes while notes that are not
            /// next to each other stay apart (a star traced with extra notes would put them on its inner crossings).
            /// Open shapes only get extra notes when their corners alone would overlap (ladder rows).
            /// </summary>
            public readonly int LiteralNotesPerEdge = 1;

            public Pattern(int index, string name, params Vector2[] points)
            {
                Index = index;
                Mask = 1 << index;
                Name = name;
                Steps = new Vector2[points.Length];
                for (int i = 0; i < points.Length; i++)
                    Steps[i] = points[(i + 1) % points.Length] - points[i];
                AverageStep = Steps.Average(step => step.Length);

                IsOpen = (Mask & open_pattern_mask) != 0;
                int edgeCount = IsOpen ? Math.Max(1, points.Length - 1) : points.Length;
                EdgeVectors = new Vector2[edgeCount];
                float total = 0f;
                for (int i = 0; i < edgeCount; i++)
                {
                    EdgeVectors[i] = Steps[i];
                    total += EdgeVectors[i].Length;
                }
                TotalPathLength = total;
                AverageEdgeLength = total / edgeCount;

                float minX = points[0].X, maxX = points[0].X;
                float minY = points[0].Y, maxY = points[0].Y;
                for (int i = 1; i < points.Length; i++)
                {
                    minX = MathF.Min(minX, points[i].X);
                    maxX = MathF.Max(maxX, points[i].X);
                    minY = MathF.Min(minY, points[i].Y);
                    maxY = MathF.Max(maxY, points[i].Y);
                }
                MaxSpan = MathF.Max(maxX - minX, maxY - minY);

                int maxNotesPerEdge = Math.Clamp((int)MathF.Round(12f / edgeCount), 1, 3);
                if (!IsOpen)
                {
                    LiteralNotesPerEdge = maxNotesPerEdge;
                    for (int n = maxNotesPerEdge; n >= 1; n--)
                    {
                        if (literalClearanceRatio(n) >= 0.6f)
                        {
                            LiteralNotesPerEdge = n;
                            break;
                        }
                    }
                }
                else if (literalClearanceRatio(1) < 0.6f)
                {
                    for (int n = maxNotesPerEdge; n >= 2; n--)
                    {
                        if (literalClearanceRatio(n) >= 0.6f)
                        {
                            LiteralNotesPerEdge = n;
                            break;
                        }
                    }
                }
            }

            /// <summary>
            /// Closest distance between notes that are not next to each other when the shape is traced once with
            /// <paramref name="notesPerEdge"/> notes per edge, in steps. Notes put on the same spot on purpose are skipped.
            /// </summary>
            private float literalClearanceRatio(int notesPerEdge)
            {
                int edges = EdgeVectors.Length;
                int total = edges * notesPerEdge;
                var counts = new int[edges];
                AllocateEdgeSteps(total, counts);

                // Closed shapes leave out the note that would land back on the start.
                int pointCount = IsOpen ? total + 1 : total;
                var points = new Vector2[pointCount];
                for (int e = 0, p = 0; e < edges; e++)
                {
                    for (int k = 0; k < counts[e] && p + 1 < pointCount; k++, p++)
                        points[p + 1] = points[p] + EdgeVectors[e] / counts[e];
                }

                float unit = TotalPathLength / total;
                return closestNonAdjacent(points, 0.05f * unit) / unit;
            }

            public void AllocateEdgeSteps(int totalSteps, Span<int> counts)
            {
                int edges = EdgeVectors.Length;
                if (totalSteps <= edges)
                {
                    counts.Clear();
                    for (int i = 0; i < totalSteps; i++)
                        counts[i] = 1;
                    return;
                }

                for (int i = 0; i < edges; i++)
                    counts[i] = 1;

                int remaining = totalSteps - edges;
                Span<float> remainders = edges <= 64 ? stackalloc float[edges] : new float[edges];
                float denom = MathF.Max(1e-4f, TotalPathLength);
                int allocated = 0;
                for (int i = 0; i < edges; i++)
                {
                    float exact = remaining * (EdgeVectors[i].Length / denom);
                    int extra = (int)MathF.Floor(exact);
                    counts[i] += extra;
                    allocated += extra;
                    remainders[i] = exact - extra;
                }

                while (allocated < remaining)
                {
                    int best = 0;
                    for (int i = 1; i < edges; i++)
                    {
                        if (remainders[i] > remainders[best])
                            best = i;
                    }
                    counts[best]++;
                    remainders[best] = -1f;
                    allocated++;
                }
            }
        }

        public partial class PatternSetting : SettingsItem<int>
        {
            private IBindable<bool>? separatePatterns;
            private IBindable<bool>? autoRandomize;

            protected virtual bool Separate => false;

            protected virtual BindableBool GetAutoRandomize(OsuModRandomV2 mod) => mod.AutoRandomizePatterns;

            protected override Drawable CreateControl() => new PatternCheckboxes();

            protected override void LoadComplete()
            {
                base.LoadComplete();

                if (SettingSourceObject is OsuModRandomV2 mod)
                {
                    separatePatterns = mod.SeparatePatterns.GetBoundCopy();
                    separatePatterns.BindValueChanged(value =>
                    {
                        if (value.NewValue == Separate)
                            Show();
                        else
                            Hide();
                    }, true);

                    autoRandomize = GetAutoRandomize(mod).GetBoundCopy();
                    autoRandomize.BindValueChanged(value => ((PatternCheckboxes)Control).AutoRandomized = value.NewValue, true);
                }
            }

            protected override void Dispose(bool isDisposing)
            {
                separatePatterns?.UnbindAll();
                autoRandomize?.UnbindAll();
                base.Dispose(isDisposing);
            }
        }

        public partial class CategoryPatternSetting : PatternSetting
        {
            protected override bool Separate => true;
        }

        public partial class JumpPatternSetting : CategoryPatternSetting
        {
            protected override BindableBool GetAutoRandomize(OsuModRandomV2 mod) => mod.AutoRandomizeJumps;
        }

        public partial class StreamPatternSetting : CategoryPatternSetting
        {
            protected override BindableBool GetAutoRandomize(OsuModRandomV2 mod) => mod.AutoRandomizeStreams;
        }

        public partial class BurstPatternSetting : CategoryPatternSetting
        {
            protected override BindableBool GetAutoRandomize(OsuModRandomV2 mod) => mod.AutoRandomizeBursts;
        }

        public partial class SharedAutoRandomizeToggle : SettingsCheckbox
        {
            private IBindable<bool>? separatePatterns;

            protected virtual bool Separate => false;

            protected override void LoadComplete()
            {
                base.LoadComplete();

                if (SettingSourceObject is OsuModRandomV2 mod)
                {
                    separatePatterns = mod.SeparatePatterns.GetBoundCopy();
                    separatePatterns.BindValueChanged(value =>
                    {
                        if (value.NewValue == Separate)
                            Show();
                        else
                            Hide();
                    }, true);
                }
            }

            protected override void Dispose(bool isDisposing)
            {
                separatePatterns?.UnbindAll();
                base.Dispose(isDisposing);
            }
        }

        public partial class CategoryAutoRandomizeToggle : SharedAutoRandomizeToggle
        {
            protected override bool Separate => true;
        }

        public partial class SharedPatternCountRangeSetting : SettingsItem<string>
        {
            private IBindable<bool>? separatePatterns;
            private IBindable<bool>? autoRandomize;

            protected virtual bool Separate => false;

            protected virtual BindableBool GetAutoRandomize(OsuModRandomV2 mod) => mod.AutoRandomizePatterns;

            protected override Drawable CreateControl() => new PatternCountRangeSlider();

            protected override void LoadComplete()
            {
                base.LoadComplete();

                if (SettingSourceObject is OsuModRandomV2 mod)
                {
                    separatePatterns = mod.SeparatePatterns.GetBoundCopy();
                    autoRandomize = GetAutoRandomize(mod).GetBoundCopy();

                    separatePatterns.BindValueChanged(_ => updateVisibility());
                    autoRandomize.BindValueChanged(_ => updateVisibility(), true);
                }
            }

            private void updateVisibility()
            {
                if (separatePatterns!.Value == Separate && autoRandomize!.Value)
                    Show();
                else
                    Hide();
            }

            protected override void Dispose(bool isDisposing)
            {
                separatePatterns?.UnbindAll();
                autoRandomize?.UnbindAll();
                base.Dispose(isDisposing);
            }
        }

        public partial class JumpPatternCountRangeSetting : SharedPatternCountRangeSetting
        {
            protected override bool Separate => true;
            protected override BindableBool GetAutoRandomize(OsuModRandomV2 mod) => mod.AutoRandomizeJumps;
        }

        public partial class StreamPatternCountRangeSetting : SharedPatternCountRangeSetting
        {
            protected override bool Separate => true;
            protected override BindableBool GetAutoRandomize(OsuModRandomV2 mod) => mod.AutoRandomizeStreams;
        }

        public partial class BurstPatternCountRangeSetting : SharedPatternCountRangeSetting
        {
            protected override bool Separate => true;
            protected override BindableBool GetAutoRandomize(OsuModRandomV2 mod) => mod.AutoRandomizeBursts;
        }

        /// <summary>
        /// Dual-thumb rounded slider (0 to 16) matching Mod Customise sliders for picking minimum and maximum random pattern count.
        /// Follows Patch 3's range-slider click rules: right-click moves the furthest nub (holding drags it), double right-click on a nub resets it, middle-click resets both.
        /// </summary>
        internal partial class PatternCountRangeSlider : CompositeDrawable, IHasCurrentValue<string>
        {
            private const float nub_width = 32f;
            private const float nub_height = 18f;
            private const double double_click_time = 250;

            private readonly Bindable<string> current = new Bindable<string>(DEFAULT_PATTERN_COUNT_RANGE);

            public Bindable<string> Current
            {
                get => current;
                set
                {
                    current.UnbindBindings();
                    current.BindTo(value);
                }
            }

            internal readonly BindableInt LowerValue = new BindableInt(0)
            {
                MinValue = 0,
                MaxValue = patterns.Length,
                Default = 0,
                Precision = 1,
            };

            internal readonly BindableInt UpperValue = new BindableInt(patterns.Length)
            {
                MinValue = 0,
                MaxValue = patterns.Length,
                Default = patterns.Length,
                Precision = 1,
            };

            private readonly RangeBoundSliderBar lowerBound;
            private readonly RangeBoundSliderBar upperBound;
            private bool syncing;

            private RangeBoundSliderBar? rightClickTarget;
            private RangeBoundSliderBar? lastRightClickedNubSlider;
            private double lastRightClickOnNubTime;

            internal float ScreenSpaceHalfwayX =>
                (lowerBound.Nub.ScreenSpaceDrawQuad.Centre.X + upperBound.Nub.ScreenSpaceDrawQuad.Centre.X) * 0.5f;

            internal Nub LowerNub => lowerBound.Nub;
            internal Nub UpperNub => upperBound.Nub;

            public PatternCountRangeSlider()
            {
                RelativeSizeAxes = Axes.X;
                Height = nub_height;

                upperBound = new RangeBoundSliderBar(this, isUpper: true)
                {
                    RelativeSizeAxes = Axes.X,
                    KeyboardStep = 1,
                    Current = UpperValue,
                };

                lowerBound = new RangeBoundSliderBar(this, isUpper: false)
                {
                    RelativeSizeAxes = Axes.X,
                    KeyboardStep = 1,
                    Current = LowerValue,
                };

                InternalChildren = new Drawable[]
                {
                    upperBound,
                    lowerBound,
                    upperBound.Nub.CreateProxy(),
                    lowerBound.Nub.CreateProxy(),
                };
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                current.BindValueChanged(e =>
                {
                    if (syncing)
                        return;

                    syncing = true;
                    var (min, max) = ParsePatternCountRange(e.NewValue);
                    LowerValue.Value = min;
                    UpperValue.Value = max;
                    syncing = false;
                }, true);

                current.BindDisabledChanged(disabled =>
                {
                    LowerValue.Disabled = disabled;
                    UpperValue.Disabled = disabled;
                }, true);

                LowerValue.BindValueChanged(e =>
                {
                    if (syncing)
                        return;

                    syncing = true;
                    if (UpperValue.Value < e.NewValue)
                        UpperValue.Value = e.NewValue;
                    current.Value = FormatPatternCountRange(LowerValue.Value, UpperValue.Value);
                    syncing = false;
                });

                UpperValue.BindValueChanged(e =>
                {
                    if (syncing)
                        return;

                    syncing = true;
                    if (LowerValue.Value > e.NewValue)
                        LowerValue.Value = e.NewValue;
                    current.Value = FormatPatternCountRange(LowerValue.Value, UpperValue.Value);
                    syncing = false;
                });
            }

            protected override bool OnMouseDown(MouseDownEvent e)
            {
                switch (e.Button)
                {
                    case MouseButton.Middle:
                        if (LowerValue.Disabled || UpperValue.Disabled)
                            return true;

                        current.SetDefault();
                        return true;

                    case MouseButton.Right:
                        if (!ReceivePositionalInputAt(e.ScreenSpaceMousePosition))
                            break;

                        // Lower nub is drawn on top, so it wins where they overlap.
                        RangeBoundSliderBar? clickedNubSlider = lowerBound.Nub.ScreenSpaceDrawQuad.Contains(e.ScreenSpaceMousePosition) ? lowerBound
                            : upperBound.Nub.ScreenSpaceDrawQuad.Contains(e.ScreenSpaceMousePosition) ? upperBound
                            : null;

                        if (clickedNubSlider != null)
                        {
                            if (clickedNubSlider == lastRightClickedNubSlider && Time.Current - lastRightClickOnNubTime <= double_click_time)
                            {
                                if (!clickedNubSlider.Current.Disabled)
                                    clickedNubSlider.Current.SetDefault();

                                lastRightClickedNubSlider = null;
                            }
                            else
                            {
                                lastRightClickedNubSlider = clickedNubSlider;
                                lastRightClickOnNubTime = Time.Current;
                            }

                            return true;
                        }

                        float cursorX = e.ScreenSpaceMousePosition.X;
                        float lowerDistance = Math.Abs(lowerBound.Nub.ScreenSpaceDrawQuad.Centre.X - cursorX);
                        float upperDistance = Math.Abs(upperBound.Nub.ScreenSpaceDrawQuad.Centre.X - cursorX);

                        rightClickTarget = lowerDistance > upperDistance ? lowerBound : upperBound;
                        rightClickTarget.MoveTo(e.ScreenSpaceMousePosition, e.ShiftPressed);

                        lastRightClickedNubSlider = rightClickTarget;
                        lastRightClickOnNubTime = Time.Current;
                        return true;
                }

                return base.OnMouseDown(e);
            }

            protected override bool OnDragStart(DragStartEvent e)
            {
                if (e.Button != MouseButton.Right)
                    return base.OnDragStart(e);

                return rightClickTarget != null;
            }

            protected override void OnDrag(DragEvent e)
            {
                if (e.Button == MouseButton.Right)
                    rightClickTarget?.MoveTo(e.ScreenSpaceMousePosition, e.ShiftPressed);
                else
                    base.OnDrag(e);
            }

            protected override void OnDragEnd(DragEndEvent e)
            {
                if (e.Button == MouseButton.Right)
                    rightClickTarget = null;
                else
                    base.OnDragEnd(e);
            }

            protected override void OnMouseUp(MouseUpEvent e)
            {
                if (e.Button == MouseButton.Right)
                    rightClickTarget = null;

                base.OnMouseUp(e);
            }

            private partial class RangeBoundSliderBar : RoundedSliderBar<int>
            {
                private readonly PatternCountRangeSlider rangeSlider;
                private readonly bool isUpper;
                private OsuSpriteText nubText = null!;

                public override bool AcceptsFocus => false;

                public new Nub Nub => base.Nub;

                public RangeBoundSliderBar(PatternCountRangeSlider rangeSlider, bool isUpper)
                {
                    this.rangeSlider = rangeSlider;
                    this.isUpper = isUpper;
                    Height = nub_height;
                }

                [BackgroundDependencyLoader(true)]
                private void load(OverlayColourProvider? colourProvider, OsuColour colours)
                {
                    Nub.Size = new Vector2(nub_width, nub_height);
                    RangePadding = nub_width / 2f;

                    Color4 highlight = colourProvider?.Highlight1 ?? colours.Pink;

                    Nub.Add(nubText = new OsuSpriteText
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        UseFullGlyphHeight = false,
                        Colour = OsuColour.ForegroundTextColourFor(highlight),
                        Font = OsuFont.Torus.With(size: 14, weight: FontWeight.Bold),
                    });
                }

                protected override void LoadComplete()
                {
                    base.LoadComplete();

                    if (!isUpper)
                    {
                        AccentColour = BackgroundColour;
                        BackgroundColour = Color4.Transparent;
                    }

                    CurrentNumber.BindValueChanged(e => nubText.Text = e.NewValue.ToString(CultureInfo.InvariantCulture), true);
                    FinishTransforms(true);
                }

                protected override LocalisableString GetTooltipText(int value)
                {
                    if (isUpper)
                    {
                        if (value == 0 && rangeSlider.LowerValue.Value == 0)
                            return "Max: 0 (random)";

                        return FormattableString.Invariant($"Max: {value}");
                    }

                    if (value == 0)
                        return "Min: 0 (random)";

                    return FormattableString.Invariant($"Min: {value}");
                }

                public override bool ReceivePositionalInputAt(Vector2 screenSpacePos)
                {
                    if (!base.ReceivePositionalInputAt(screenSpacePos))
                        return false;

                    return isUpper
                        ? screenSpacePos.X > rangeSlider.ScreenSpaceHalfwayX
                        : screenSpacePos.X <= rangeSlider.ScreenSpaceHalfwayX;
                }

                protected override bool OnDragStart(DragStartEvent e) => e.Button != MouseButton.Right && base.OnDragStart(e);

                public void MoveTo(Vector2 screenSpacePosition, bool snap)
                {
                    if (Current.Disabled)
                        return;

                    float localX = ToLocalSpace(screenSpacePosition).X;
                    float proportion = Math.Clamp((localX - RangePadding) / UsableWidth, 0, 1);

                    int previous = CurrentNumber.Value;
                    CurrentNumber.SetProportional(proportion, snap ? KeyboardStep : 0);

                    if (CurrentNumber.Value != previous)
                        OnUserChange(CurrentNumber.Value);
                }

                protected override bool OnHover(HoverEvent e)
                {
                    base.OnHover(e);
                    return true; // Only one nub shows hover effect at once.
                }

                protected override void UpdateAfterChildren()
                {
                    base.UpdateAfterChildren();

                    if (isUpper)
                    {
                        float lowerRight = RangePadding + rangeSlider.LowerNub.DrawPosition.X + rangeSlider.LowerNub.DrawWidth / 2f - 2f;
                        float upperLeft = RangePadding + Nub.DrawPosition.X - Nub.DrawWidth / 2f - 2f;
                        float maxWidth = Math.Max(0f, DrawWidth);
                        float startX = Math.Clamp(lowerRight, 0f, maxWidth);
                        float endX = Math.Clamp(upperLeft, startX, maxWidth);
                        LeftBox.X = startX;
                        LeftBox.Scale = new Vector2(endX - startX, 1f);
                    }
                }
            }
        }

        /// <summary>
        /// Chooses between one pattern list for every note and separate lists per note type (<see cref="SeparatePatterns"/>).
        /// Switching copies the current selection over, so the newly shown lists never start empty. Switching to per note type also
        /// clears the shared list, which would otherwise be used again once all per note type lists are emptied.
        /// </summary>
        public partial class PatternModeSetting : SettingsDropdown<bool>
        {
            public PatternModeSetting()
            {
                Items = new[] { true, false };
            }


            [BackgroundDependencyLoader]
            private void load() => SettingsSectionHeader.Attach(this, AddInternal, "Patternize");

            protected override OsuDropdown<bool> CreateDropdown() => new PatternModeDropdown();

            protected override void LoadComplete()
            {
                base.LoadComplete();

                if (SettingSourceObject is not OsuModRandomV2 mod)
                    return;

                // Settings from a score made with "Same for all notes" (the old default) only have the shared list. Show them as they play.
                if (Current.Value && !mod.usesSeparatePatterns && (mod.PatternMask.Value != 0 || mod.AutoRandomizePatterns.Value))
                    Current.Value = false;

                Current.BindValueChanged(value =>
                {
                    if (value.NewValue && !mod.hasAnySeparatePatterns)
                    {
                        mod.JumpPatterns.Value = mod.PatternMask.Value;
                        mod.StreamPatterns.Value = mod.PatternMask.Value;
                        mod.BurstPatterns.Value = mod.PatternMask.Value;

                        if (mod.AutoRandomizePatterns.Value)
                        {
                            mod.AutoRandomizeJumps.Value = true;
                            mod.AutoRandomizeStreams.Value = true;
                            mod.AutoRandomizeBursts.Value = true;
                            mod.AutoRandomizeJumpsRange.Value = mod.AutoRandomizePatternsRange.Value;
                            mod.AutoRandomizeStreamsRange.Value = mod.AutoRandomizePatternsRange.Value;
                            mod.AutoRandomizeBurstsRange.Value = mod.AutoRandomizePatternsRange.Value;
                        }
                    }

                    if (value.NewValue)
                    {
                        mod.PatternMask.SetDefault();
                        mod.AutoRandomizePatterns.SetDefault();
                        mod.AutoRandomizePatternsRange.SetDefault();
                    }
                    else if (!value.NewValue && mod.PatternMask.Value == 0 && !mod.AutoRandomizePatterns.Value)
                    {
                        mod.PatternMask.Value = mod.JumpPatterns.Value | mod.StreamPatterns.Value | mod.BurstPatterns.Value;

                        if (mod.AutoRandomizeJumps.Value || mod.AutoRandomizeStreams.Value || mod.AutoRandomizeBursts.Value)
                        {
                            mod.AutoRandomizePatterns.Value = true;
                            mod.AutoRandomizePatternsRange.Value = mod.AutoRandomizeJumps.Value
                                ? mod.AutoRandomizeJumpsRange.Value
                                : mod.AutoRandomizeStreams.Value
                                    ? mod.AutoRandomizeStreamsRange.Value
                                    : mod.AutoRandomizeBurstsRange.Value;
                        }
                    }
                });
            }

            private partial class PatternModeDropdown : DropdownControl
            {
                protected override LocalisableString GenerateItemText(bool item) => item ? "Per note type" : "Same for all notes";
            }
        }

        /// <summary>
        /// Calls back with whether any pattern is selected (or auto-randomized) in the list(s) currently in use.
        /// </summary>
        internal sealed class ActivePatternsWatcher : IDisposable
        {
            private readonly Bindable<int> patternMask;
            private readonly Bindable<int> jumpMask;
            private readonly Bindable<int> streamMask;
            private readonly Bindable<int> burstMask;
            private readonly Bindable<bool> autoShared;
            private readonly Bindable<bool> autoJumps;
            private readonly Bindable<bool> autoStreams;
            private readonly Bindable<bool> autoBursts;
            private readonly Bindable<bool> separate;
            private readonly Action<bool> changed;

            public ActivePatternsWatcher(OsuModRandomV2 mod, Action<bool> changed)
            {
                this.changed = changed;
                patternMask = mod.PatternMask.GetBoundCopy();
                jumpMask = mod.JumpPatterns.GetBoundCopy();
                streamMask = mod.StreamPatterns.GetBoundCopy();
                burstMask = mod.BurstPatterns.GetBoundCopy();
                autoShared = mod.AutoRandomizePatterns.GetBoundCopy();
                autoJumps = mod.AutoRandomizeJumps.GetBoundCopy();
                autoStreams = mod.AutoRandomizeStreams.GetBoundCopy();
                autoBursts = mod.AutoRandomizeBursts.GetBoundCopy();
                separate = mod.SeparatePatterns.GetBoundCopy();

                patternMask.BindValueChanged(_ => update());
                jumpMask.BindValueChanged(_ => update());
                streamMask.BindValueChanged(_ => update());
                burstMask.BindValueChanged(_ => update());
                autoShared.BindValueChanged(_ => update());
                autoJumps.BindValueChanged(_ => update());
                autoStreams.BindValueChanged(_ => update());
                autoBursts.BindValueChanged(_ => update());
                separate.BindValueChanged(_ => update(), true);
            }

            public bool Active => separate.Value
                ? ((jumpMask.Value | streamMask.Value | burstMask.Value) & known_pattern_mask) != 0
                  || autoJumps.Value || autoStreams.Value || autoBursts.Value
                : (patternMask.Value & known_pattern_mask) != 0
                  || autoShared.Value;

            private void update() => changed(Active);

            public void Dispose()
            {
                patternMask.UnbindAll();
                jumpMask.UnbindAll();
                streamMask.UnbindAll();
                burstMask.UnbindAll();
                autoShared.UnbindAll();
                autoJumps.UnbindAll();
                autoStreams.UnbindAll();
                autoBursts.UnbindAll();
                separate.UnbindAll();
            }
        }

        /// <summary>
        /// One dropdown for the angle between notes. It drives two saved settings: "Random" turns <see cref="CustomAngle"/> off
        /// (or, with patterns selected, keeps it on with <see cref="AngleEnum.Custom"/>), the fixed angles turn it on.
        /// Patterns only apply while <see cref="CustomAngle"/> is on, so selecting one turns it on here too.
        /// </summary>
        public partial class AngleStyleSetting : SettingsEnumDropdown<AngleEnum>
        {
            private Bindable<AngleEnum> angle = new Bindable<AngleEnum>();
            private readonly BindableBool customAngle = new BindableBool();
            private readonly BindableFloat sharpness = new BindableFloat();
            private ActivePatternsWatcher? watcher;
            private ModPreviewContent? preview;
            private bool syncing;

            public AngleStyleSetting()
            {
                Items = new[] { AngleEnum.Custom, AngleEnum.Star, AngleEnum.FourtyFive, AngleEnum.Ninety };
                base.Current.Default = AngleEnum.Custom;
                base.Current.Value = AngleEnum.Custom;
            }

            /// <summary>
            /// The mod's <see cref="Angle"/>. The dropdown keeps its own value, see <see cref="updateDisplay"/>.
            /// </summary>
            public override Bindable<AngleEnum> Current
            {
                get => base.Current;
                set
                {
                    angle.UnbindBindings();
                    angle.BindTo(value);
                }
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                if (SettingSourceObject is not OsuModRandomV2 mod)
                    return;

                customAngle.BindTo(mod.CustomAngle);
                sharpness.BindTo(mod.AngleSharpness);

                // Without custom angle, old selections were kept but never used. Clear them so the always visible lists show what applies.
                if (!customAngle.Value)
                {
                    mod.PatternMask.SetDefault();
                    mod.JumpPatterns.SetDefault();
                    mod.StreamPatterns.SetDefault();
                    mod.BurstPatterns.SetDefault();
                }

                watcher = new ActivePatternsWatcher(mod, _ => apply());
                angle.BindValueChanged(_ => updateDisplay());
                customAngle.BindValueChanged(_ => updateDisplay(), true);
                sharpness.BindValueChanged(_ => preview = null);
                base.Current.BindValueChanged(_ =>
                {
                    preview = null;
                    if (!syncing)
                        apply();
                });
            }

            private void apply()
            {
                if (syncing || watcher == null)
                    return;

                syncing = true;

                if (base.Current.Value == AngleEnum.Custom)
                {
                    angle.Value = watcher.Active ? AngleEnum.Custom : angle.Default;
                    customAngle.Value = watcher.Active;
                }
                else
                {
                    angle.Value = base.Current.Value;
                    customAngle.Value = true;
                }

                syncing = false;
            }

            private void updateDisplay()
            {
                if (syncing)
                    return;

                syncing = true;
                base.Current.Value = customAngle.Value ? angle.Value : AngleEnum.Custom;
                syncing = false;
            }

            public override ITooltip GetCustomTooltip() => new ModPreviewTooltip(ColourProvider);

            public override object TooltipContent => preview ??= CreateTurnPreview(
                LabelText.ToString(),
                base.Current.Value.GetLocalisableDescription().ToString(),
                TooltipText.ToString(),
                base.Current.Value == AngleEnum.Custom
                    ? getBaseRelativeAngle(preview_jump_distance, 0, sharpness.Value / sharpness.MaxValue)
                    : getAngleValue(base.Current.Value));

            protected override void Dispose(bool isDisposing)
            {
                watcher?.Dispose();
                base.Dispose(isDisposing);
            }
        }

        /// <summary>
        /// Only shown while angles are random, the only time sharpness is used.
        /// </summary>
        public partial class AngleSharpnessSetting : SettingsSlider<float, PreviewSliderBar<float>>
        {
            private readonly BindableBool customAngle = new BindableBool();
            private readonly Bindable<AngleEnum> angle = new Bindable<AngleEnum>();
            private ModPreviewContent? preview;

            protected virtual float PreviewDistance => preview_jump_distance;

            protected override void LoadComplete()
            {
                base.LoadComplete();

                if (SettingSourceObject is not OsuModRandomV2 mod)
                    return;

                customAngle.BindTo(mod.CustomAngle);
                angle.BindTo(mod.Angle);
                customAngle.BindValueChanged(_ => updateVisibility());
                angle.BindValueChanged(_ => updateVisibility(), true);
                Current.BindValueChanged(_ => preview = null);
            }

            private void updateVisibility()
            {
                if (!customAngle.Value || angle.Value == AngleEnum.Custom)
                    Show();
                else
                    Hide();
            }

            public override ITooltip GetCustomTooltip() => new ModPreviewTooltip(ColourProvider);

            public override object TooltipContent => preview ??= CreateTurnPreview(
                LabelText.ToString(),
                FormattableString.Invariant($"{Current.Value:0.0}"),
                TooltipText.ToString(),
                getBaseRelativeAngle(PreviewDistance, 0, Current.Value / ((BindableNumber<float>)Current).MaxValue));
        }

        public partial class StreamSharpnessSetting : AngleSharpnessSetting
        {
            protected override float PreviewDistance => preview_stream_distance;
        }

        private partial class PatternCheckboxes : FillFlowContainer<OsuCheckbox>, IHasCurrentValue<int>
        {
            private readonly Bindable<int> current = new BindableInt();
            private bool autoRandomized;

            public Bindable<int> Current
            {
                get => current;
                set
                {
                    current.UnbindBindings();
                    current.BindTo(value);
                }
            }

            public bool AutoRandomized
            {
                get => autoRandomized;
                set
                {
                    if (autoRandomized == value)
                        return;

                    autoRandomized = value;
                    updateCheckboxesDisabled();
                }
            }

            public PatternCheckboxes()
            {
                RelativeSizeAxes = Axes.X;
                AutoSizeAxes = Axes.Y;
                Direction = FillDirection.Full;

                // Two-column alphabetical order reading down each column (FillDirection.Full fills left-to-right per row).
                int rows = (patterns_by_name.Length + 1) / 2;
                for (int row = 0; row < rows; row++)
                {
                    for (int col = 0; col < 2; col++)
                    {
                        int index = row + col * rows;
                        if (index >= patterns_by_name.Length)
                            continue;

                        var pattern = patterns_by_name[index];
                        var checkbox = new PatternCheckbox(pattern)
                        {
                            Width = 0.5f,
                            // Padding instead of flow spacing, so there are no gaps that show the "Patterns" tooltip between checkboxes.
                            Padding = new MarginPadding { Vertical = 2 },
                            LabelText = pattern.Name,
                        };

                        checkbox.Current.BindValueChanged(value => current.Value = value.NewValue ? current.Value | pattern.Mask : current.Value & ~pattern.Mask);
                        current.BindValueChanged(value => checkbox.Current.Value = (value.NewValue & pattern.Mask) != 0, true);
                        Add(checkbox);
                    }
                }

                current.BindDisabledChanged(_ => updateCheckboxesDisabled(), true);
            }

            private void updateCheckboxesDisabled()
            {
                bool disabled = current.Disabled || autoRandomized;
                foreach (var checkbox in Children)
                    checkbox.Current.Disabled = disabled;
            }
        }

        private partial class PatternCheckbox : OsuCheckbox, IHasCustomTooltip
        {
            private readonly Pattern pattern;
            private ModPreviewContent? preview;

            [Resolved(canBeNull: true)]
            private OverlayColourProvider? colourProvider { get; set; }

            public PatternCheckbox(Pattern pattern)
                : base(nubOnRight: false, nubSize: 12)
            {
                this.pattern = pattern;
            }

            public ITooltip GetCustomTooltip() => new ModPreviewTooltip(colourProvider);

            public object TooltipContent => preview ??= createPatternPreview(pattern);
        }
    }
}
