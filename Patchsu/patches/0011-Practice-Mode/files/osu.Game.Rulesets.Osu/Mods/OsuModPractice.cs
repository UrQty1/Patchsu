// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.UI;
using osuTK;

namespace osu.Game.Rulesets.Osu.Mods
{
    public class OsuModPractice : ModPractice
    {
        private static readonly Type[] incompatible_mods = buildIncompatibleMods();

        private static Type[] buildIncompatibleMods()
        {
            var list = new List<Type> { typeof(OsuModTargetPractice) };

            if (System.Type.GetType(@"osu.Game.Rulesets.Osu.Mods.OsuModMafham, osu.Game.Rulesets.Osu") is Type mafham)
                list.Add(mafham);

            return list.ToArray();
        }

        public override Type[] IncompatibleMods => incompatible_mods;

        protected override HitObject? CloneForOffset(HitObject source, double timeOffset, bool forceNewCombo)
        {
            switch (source)
            {
                case HitCircle circle:
                    return new HitCircle
                    {
                        StartTime = circle.StartTime + timeOffset,
                        Position = circle.Position,
                        NewCombo = forceNewCombo || circle.NewCombo,
                        ComboOffset = forceNewCombo ? 0 : circle.ComboOffset,
                        Samples = circle.Samples, // The Samples setter copies the items into the clone's own bindable list.
                    };

                case Slider slider:
                    return new Slider
                    {
                        StartTime = slider.StartTime + timeOffset,
                        Position = slider.Position,
                        NewCombo = forceNewCombo || slider.NewCombo,
                        ComboOffset = forceNewCombo ? 0 : slider.ComboOffset,
                        Path = slider.Path, // Slider.Path setter deep-copies ControlPoints and ExpectedDistance.
                        RepeatCount = slider.RepeatCount,
                        SliderVelocityMultiplier = slider.SliderVelocityMultiplier,
                        TickDistanceMultiplier = slider.TickDistanceMultiplier,
                        GenerateTicks = slider.GenerateTicks,
                        ClassicSliderBehaviour = slider.ClassicSliderBehaviour,
                        Samples = slider.Samples, // The Samples setter copies the items into the clone's own bindable list.
                        NodeSamples = copyNodeSamples(slider.NodeSamples),
                    };

                case Spinner spinner:
                    return new Spinner
                    {
                        StartTime = spinner.StartTime + timeOffset,
                        Duration = spinner.Duration,
                        Position = spinner.Position,
                        NewCombo = forceNewCombo || spinner.NewCombo,
                        ComboOffset = forceNewCombo ? 0 : spinner.ComboOffset,
                        Samples = spinner.Samples, // The Samples setter copies the items into the clone's own bindable list.
                    };

                default:
                    return null;
            }
        }

        public const float MAX_SEAM_BLEND_DISTANCE = 100f;
        private const int max_seam_blend_window = 5;
        private const int max_seam_smooth_window = 2;
        private const int seam_smooth_iterations = 4;
        private const float min_stream_spacing = 12f;
        private const float max_stream_spacing = 80f;
        private const float already_smooth_ratio = 1.15f;
        private const float kink_dot_threshold = 0.80f;

        protected override void ReplaceHitObjects(IBeatmap beatmap, List<HitObject> unrolled)
        {
            if (beatmap is Beatmap<OsuHitObject> osuBeatmap)
                osuBeatmap.HitObjects = unrolled.Cast<OsuHitObject>().ToList();
        }

        protected override void BlendSeams(IBeatmap beatmap, IReadOnlyList<SeamBoundary> seams)
        {
            if (beatmap is not Beatmap<OsuHitObject> osuBeatmap || osuBeatmap.HitObjects.Count < 2)
                return;

            var objects = osuBeatmap.HitObjects;

            for (int i = 0; i < seams.Count; i++)
                blendSeam(objects, beatmap, seams[i]);
        }

        private static void blendSeam(IReadOnlyList<OsuHitObject> objects, IBeatmap beatmap, SeamBoundary seam)
        {
            int beforeIdx = seam.AfterIndex - 1;
            int afterIdx = seam.AfterIndex;

            if (beforeIdx < 0 || afterIdx >= objects.Count)
                return;

            var prev = objects[beforeIdx];
            var next = objects[afterIdx];

            if (prev is Spinner || next is Spinner)
                return;

            double seamDt = next.StartTime - GetObjectEndTimeBeforeDefaults(prev, beatmap);
            if (!isStreamGap(seamDt, beatmap, next.StartTime))
                return;

            Vector2 prevEndPos = prev.EndPosition;
            Vector2 nextStartPos = next.Position;
            Vector2 seamVec = nextStartPos - prevEndPos;
            float seamDist = seamVec.Length;

            if (!float.IsFinite(seamDist) || seamDist < 1e-3f || seamDist > MAX_SEAM_BLEND_DISTANCE)
                return;

            int maxBefore = Math.Min(seam.MaxBeforeCount, max_seam_blend_window);
            int maxAfter = Math.Min(seam.MaxAfterCount, max_seam_blend_window);
            if (maxBefore <= 0 || maxAfter <= 0)
                return;

            int beforeCount = 1;
            while (beforeCount < maxBefore)
            {
                int cur = beforeIdx - beforeCount + 1;
                int earlier = cur - 1;
                if (earlier < 0 || objects[earlier] is Spinner)
                    break;

                double dt = objects[cur].StartTime - GetObjectEndTimeBeforeDefaults(objects[earlier], beatmap);
                if (!isStreamGap(dt, beatmap, objects[cur].StartTime))
                    break;

                beforeCount++;
            }

            int afterCount = 1;
            while (afterCount < maxAfter)
            {
                int cur = afterIdx + afterCount - 1;
                int later = cur + 1;
                if (later >= objects.Count || objects[later] is Spinner)
                    break;

                double dt = objects[later].StartTime - GetObjectEndTimeBeforeDefaults(objects[cur], beatmap);
                if (!isStreamGap(dt, beatmap, objects[later].StartTime))
                    break;

                afterCount++;
            }

            float targetSpacing = estimateStreamSpacing(objects, beatmap, beforeIdx, beforeCount, afterIdx, afterCount);
            Vector2 chordDir = seamVec / seamDist;
            Vector2 targetDir = computeTargetSeamDirection(objects, beatmap, beforeIdx, afterIdx, chordDir, out bool hasKink);

            bool distanceNeedsBlend = seamDist > targetSpacing * already_smooth_ratio;
            if (!distanceNeedsBlend && !hasKink)
                return;

            // Step 1: close any excess seam distance along the blended flow direction across the stream window.
            if (seamDist > targetSpacing)
            {
                Vector2 excess = seamVec - targetDir * targetSpacing;
                int totalIntervals = beforeCount + afterCount + 1;

                for (int k = 0; k < beforeCount; k++)
                {
                    float weight = (float)(beforeCount - k) / totalIntervals;
                    shiftObjectClamped(objects[beforeIdx - k], excess * weight);
                }

                for (int k = 0; k < afterCount; k++)
                {
                    float weight = (float)(afterCount - k) / totalIntervals;
                    shiftObjectClamped(objects[afterIdx + k], -excess * weight);
                }
            }

            // Step 2: locally relax the closest notes across the seam to iron out S-kinks and angle snaps.
            smoothSeamCurve(objects, beatmap, beforeIdx, beforeCount, afterIdx, afterCount, targetSpacing);
        }

        private static void smoothSeamCurve(
            IReadOnlyList<OsuHitObject> objects,
            IBeatmap beatmap,
            int beforeIdx,
            int beforeCount,
            int afterIdx,
            int afterCount,
            float targetSpacing)
        {
            int smoothBefore = Math.Min(beforeCount, max_seam_smooth_window);
            int smoothAfter = Math.Min(afterCount, max_seam_smooth_window);

            // Shrink each side until its fixed outer anchor is a real stream-connected non-spinner note.
            while (smoothBefore > 0)
            {
                int anchor = beforeIdx - smoothBefore;
                if (anchor >= 0 && objects[anchor] is not Spinner
                    && isStreamGap(objects[anchor + 1].StartTime - GetObjectEndTimeBeforeDefaults(objects[anchor], beatmap), beatmap, objects[anchor + 1].StartTime))
                    break;

                smoothBefore--;
            }

            while (smoothAfter > 0)
            {
                int anchor = afterIdx + smoothAfter;
                if (anchor < objects.Count && objects[anchor] is not Spinner
                    && isStreamGap(objects[anchor].StartTime - GetObjectEndTimeBeforeDefaults(objects[anchor - 1], beatmap), beatmap, objects[anchor].StartTime))
                    break;

                smoothAfter--;
            }

            if (smoothBefore == 0 && smoothAfter == 0)
                return;

            int anchorBefore = beforeIdx - smoothBefore;
            int anchorAfter = afterIdx + smoothAfter;
            int movableCount = smoothBefore + smoothAfter;
            int intervalCount = anchorAfter - anchorBefore;

            if (anchorBefore < 0 || anchorAfter >= objects.Count || movableCount <= 0 || movableCount > max_seam_smooth_window * 2)
                return;

            Vector2 totalSliderTravel = Vector2.Zero;
            for (int idx = anchorBefore + 1; idx < anchorAfter; idx++)
                totalSliderTravel += objects[idx].EndPosition - objects[idx].Position;

            float anchorSpan = (objects[anchorAfter].Position - objects[anchorBefore].EndPosition - totalSliderTravel).Length;
            float avgSpanSpacing = anchorSpan / intervalCount;

            // Guard against hairpin reversals / tight rings: only relax when the anchor span supports natural stream spacing.
            float strength = Math.Clamp((avgSpanSpacing / targetSpacing - 0.55f) / 0.35f, 0f, 1f);
            if (strength <= 0.01f)
                return;

            int firstMovable = anchorBefore + 1;
            Span<Vector2> nextPositions = stackalloc Vector2[movableCount];

            for (int iter = 0; iter < seam_smooth_iterations; iter++)
            {
                for (int idx = firstMovable; idx < anchorAfter; idx++)
                {
                    int distFromSeam = idx <= beforeIdx ? beforeIdx - idx : idx - afterIdx;
                    int sideLen = idx <= beforeIdx ? smoothBefore : smoothAfter;
                    float t = 1f - distFromSeam / (sideLen + 0.5f);
                    float alpha = 0.85f * MathF.Pow(t, 1.3f) * strength;

                    Vector2 prevEnd = objects[idx - 1].EndPosition;
                    Vector2 nextStart = objects[idx + 1].Position;
                    Vector2 selfOffset = objects[idx].EndPosition - objects[idx].Position;
                    Vector2 targetPos = 0.5f * (prevEnd + nextStart - selfOffset);

                    nextPositions[idx - firstMovable] = Vector2.Lerp(objects[idx].Position, targetPos, alpha);
                }

                for (int idx = firstMovable; idx < anchorAfter; idx++)
                    shiftObjectClamped(objects[idx], nextPositions[idx - firstMovable] - objects[idx].Position);
            }
        }

        private static bool isStreamGap(double dt, IBeatmap beatmap, double time)
        {
            if (!double.IsFinite(dt) || dt <= 0)
                return false;

            double beatLength = beatmap.ControlPointInfo.TimingPointAt(time).BeatLength;
            if (!double.IsFinite(beatLength) || beatLength <= 0)
                return false;

            // 1/4 beat or faster, with small tolerance for legacy millisecond rounding while rejecting 1/3 triplets.
            double maxDt = Math.Min(beatLength / 4.0 + 5.0, beatLength * 0.29);
            return dt <= maxDt;
        }

        private static float estimateStreamSpacing(
            IReadOnlyList<OsuHitObject> objects,
            IBeatmap beatmap,
            int beforeIdx,
            int beforeCount,
            int afterIdx,
            int afterCount)
        {
            float sum = 0f;
            int count = 0;

            // Include up to one extra stream step past the movable window so short windows still know the local spacing.
            int beforeScan = Math.Min(beforeCount, beforeIdx);
            for (int k = 0; k < beforeScan; k++)
            {
                int cur = beforeIdx - k;
                int earlier = cur - 1;
                if (earlier < 0 || objects[earlier] is Spinner)
                    break;

                double dt = objects[cur].StartTime - GetObjectEndTimeBeforeDefaults(objects[earlier], beatmap);
                if (!isStreamGap(dt, beatmap, objects[cur].StartTime))
                    break;

                float dist = (objects[cur].Position - objects[earlier].EndPosition).Length;
                if (float.IsFinite(dist) && dist > 1f)
                {
                    sum += dist;
                    count++;
                }
            }

            int afterScan = Math.Min(afterCount, objects.Count - 1 - afterIdx);
            for (int k = 0; k < afterScan; k++)
            {
                int cur = afterIdx + k;
                int later = cur + 1;
                if (later >= objects.Count || objects[later] is Spinner)
                    break;

                double dt = objects[later].StartTime - GetObjectEndTimeBeforeDefaults(objects[cur], beatmap);
                if (!isStreamGap(dt, beatmap, objects[later].StartTime))
                    break;

                float dist = (objects[later].Position - objects[cur].EndPosition).Length;
                if (float.IsFinite(dist) && dist > 1f)
                {
                    sum += dist;
                    count++;
                }
            }

            if (count > 0)
                return Math.Clamp(sum / count, min_stream_spacing, max_stream_spacing);

            float radius = OsuHitObject.OBJECT_RADIUS * (1f - 0.7f * (beatmap.Difficulty.CircleSize - 5f) / 5f);
            return Math.Clamp(radius * 0.9f, 20f, 40f);
        }

        private static Vector2 computeTargetSeamDirection(
            IReadOnlyList<OsuHitObject> objects,
            IBeatmap beatmap,
            int beforeIdx,
            int afterIdx,
            Vector2 chordDir,
            out bool hasKink)
        {
            hasKink = false;
            Vector2 flowSum = Vector2.Zero;

            if (beforeIdx > 0 && objects[beforeIdx - 1] is not Spinner)
            {
                double dt = objects[beforeIdx].StartTime - GetObjectEndTimeBeforeDefaults(objects[beforeIdx - 1], beatmap);
                if (isStreamGap(dt, beatmap, objects[beforeIdx].StartTime))
                {
                    Vector2 vIn = objects[beforeIdx].Position - objects[beforeIdx - 1].EndPosition;
                    if (vIn.LengthSquared > 1f)
                    {
                        Vector2 dirIn = Vector2.Normalize(vIn);
                        flowSum += dirIn;
                        if (Vector2.Dot(dirIn, chordDir) < kink_dot_threshold)
                            hasKink = true;
                    }
                }
            }

            if (afterIdx + 1 < objects.Count && objects[afterIdx + 1] is not Spinner)
            {
                double dt = objects[afterIdx + 1].StartTime - GetObjectEndTimeBeforeDefaults(objects[afterIdx], beatmap);
                if (isStreamGap(dt, beatmap, objects[afterIdx + 1].StartTime))
                {
                    Vector2 vOut = objects[afterIdx + 1].Position - objects[afterIdx].EndPosition;
                    if (vOut.LengthSquared > 1f)
                    {
                        Vector2 dirOut = Vector2.Normalize(vOut);
                        flowSum += dirOut;
                        if (Vector2.Dot(chordDir, dirOut) < kink_dot_threshold)
                            hasKink = true;
                    }
                }
            }

            if (flowSum.LengthSquared > 1e-4f)
            {
                Vector2 flowDir = Vector2.Normalize(flowSum);
                float alignment = Vector2.Dot(chordDir, flowDir);

                if (alignment > 0.15f)
                {
                    Vector2 blended = Vector2.Lerp(chordDir, flowDir, Math.Min(0.85f, alignment * 0.85f));
                    if (blended.LengthSquared > 1e-4f)
                        return Vector2.Normalize(blended);
                }
            }

            return chordDir;
        }

        private static void shiftObjectClamped(OsuHitObject obj, Vector2 shift)
        {
            if (!float.IsFinite(shift.X) || !float.IsFinite(shift.Y))
                return;

            Vector2 pos = obj.Position;

            if (obj is Slider slider)
            {
                Vector2 minOff = Vector2.Zero;
                Vector2 maxOff = Vector2.Zero;
                const int samples = 8;

                for (int i = 1; i <= samples; i++)
                {
                    Vector2 p = slider.Path.PositionAt((double)i / samples);
                    minOff = Vector2.ComponentMin(minOff, p);
                    maxOff = Vector2.ComponentMax(maxOff, p);
                }

                float minX = Math.Min(pos.X, -minOff.X);
                float maxX = Math.Max(pos.X, OsuPlayfield.BASE_SIZE.X - maxOff.X);
                float minY = Math.Min(pos.Y, -minOff.Y);
                float maxY = Math.Max(pos.Y, OsuPlayfield.BASE_SIZE.Y - maxOff.Y);

                slider.Position = new Vector2(
                    Math.Clamp(pos.X + shift.X, minX, maxX),
                    Math.Clamp(pos.Y + shift.Y, minY, maxY));
                return;
            }

            float cMinX = Math.Min(pos.X, 0f);
            float cMaxX = Math.Max(pos.X, OsuPlayfield.BASE_SIZE.X);
            float cMinY = Math.Min(pos.Y, 0f);
            float cMaxY = Math.Max(pos.Y, OsuPlayfield.BASE_SIZE.Y);

            obj.Position = new Vector2(
                Math.Clamp(pos.X + shift.X, cMinX, cMaxX),
                Math.Clamp(pos.Y + shift.Y, cMinY, cMaxY));
        }

        private static IList<HitSampleInfo> copySamples(IList<HitSampleInfo> samples)
        {
            var copy = new List<HitSampleInfo>(samples.Count);

            for (int i = 0; i < samples.Count; i++)
                copy.Add(samples[i]);

            return copy;
        }

        private static IList<IList<HitSampleInfo>> copyNodeSamples(IList<IList<HitSampleInfo>> nodeSamples)
        {
            var copy = new List<IList<HitSampleInfo>>(nodeSamples.Count);

            for (int i = 0; i < nodeSamples.Count; i++)
                copy.Add(copySamples(nodeSamples[i]));

            return copy;
        }
    }
}
