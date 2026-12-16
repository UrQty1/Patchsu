//Created for Patchsu. Not affiliated with ppy Pty Ltd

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

        public const float MAX_SEAM_BLEND_DISTANCE = 175f;
        private const float max_connected_spacing = 100f;
        private const int max_seam_blend_window = 5;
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

            if (seam.SmoothingStrength <= 0 || beforeIdx < 0 || afterIdx >= objects.Count)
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

            int beforeCount = windowSize(objects, beatmap, beforeIdx, -1, seam.MaxBeforeCount);
            int afterCount = windowSize(objects, beatmap, afterIdx, 1, seam.MaxAfterCount);

            Vector2 approach = beforeCount > 1 ? prev.Position - objects[beforeIdx - 1].EndPosition : Vector2.Zero;
            Vector2 departure = afterCount > 1 ? objects[afterIdx + 1].Position - next.EndPosition : Vector2.Zero;
            double speed = 0;
            int samples = 0;

            // Estimate travel over the actual gap. A slider's own velocity is a fallback
            // when there are no nearby circle steps, including at slider-to-slider joins.
            if (approach.LengthSquared > 1)
            {
                speed += approach.Length / (prev.StartTime - GetObjectEndTimeBeforeDefaults(objects[beforeIdx - 1], beatmap));
                samples++;
            }

            if (departure.LengthSquared > 1)
            {
                speed += departure.Length / (objects[afterIdx + 1].StartTime - GetObjectEndTimeBeforeDefaults(next, beatmap));
                samples++;
            }

            if (prev is Slider ending)
                approach = sliderDirection(ending, atEnd: true);

            if (next is Slider starting)
                departure = sliderDirection(starting, atEnd: false);

            if (samples == 0)
            {
                if (prev is Slider from)
                {
                    speed += sliderSpeed(from, beatmap);
                    samples++;
                }

                if (next is Slider to)
                {
                    speed += sliderSpeed(to, beatmap);
                    samples++;
                }
            }

            if (samples == 0 || !double.IsFinite(speed) || speed <= 0)
                return;

            float spacing = Math.Clamp((float)(speed / samples * seamDt), min_stream_spacing, max_stream_spacing);
            Vector2 incoming = approach.LengthSquared > 1 ? Vector2.Normalize(approach) : Vector2.Zero;
            Vector2 outgoing = departure.LengthSquared > 1 ? Vector2.Normalize(departure) : Vector2.Zero;
            Vector2 direction = incoming + outgoing;
            Vector2 chord = seamVec / seamDist;

            // Extend the reach only for abrupt reversals. A long step continuing
            // in the mapped direction is likely an intentional jump.
            bool reversal = Vector2.Dot(incoming, chord) < -0.5f || Vector2.Dot(outgoing, chord) < -0.5f;
            float reach = Math.Max(80f, spacing * (reversal ? 3.6f : 3f));
            if (seamDist > reach || (!reversal && seamDist > max_connected_spacing))
                return;

            // Opposing tangents have no useful bisector. Preserve tight rings.
            if (direction.LengthSquared < 0.01f)
            {
                if (seamDist <= spacing * already_smooth_ratio)
                    return;

                direction = chord;
            }
            else
                direction.Normalize();

            if (seamDist <= spacing * already_smooth_ratio && Vector2.Dot(direction, chord) >= kink_dot_threshold)
                return;

            Vector2 shift = direction * Math.Min(spacing, seamDist) - seamVec;
            float startShare = seam.AdjustObjects == AdjustmentSide.SectionEnd ? 0 : seam.AdjustObjects == AdjustmentSide.Both ? 0.5f : 1;
            float endShare = 1 - startShare;

            // Keep a correction from simply moving a jump to the next note.
            // Limit both sides together so the strength slider remains proportional.
            float scale = 1;
            if (startShare > 0)
                scale = Math.Min(scale, shiftLimit(objects, afterIdx, 1, afterCount, seam.MaxAfterCount, shift * startShare, spacing));
            if (endShare > 0)
                scale = Math.Min(scale, shiftLimit(objects, beforeIdx, -1, beforeCount, seam.MaxBeforeCount, -shift * endShare, spacing));

            shift *= scale * (seam.SmoothingStrength / 100f);
            if (startShare > 0)
                shiftWindow(objects, afterIdx, 1, afterCount, shift * startShare);
            if (endShare > 0)
                shiftWindow(objects, beforeIdx, -1, beforeCount, -shift * endShare);
        }

        private static Vector2 sliderDirection(Slider slider, bool atEnd)
        {
            // Sample a short piece of the curve even on long sliders. The final
            // span of a reversing slider approaches the head from the other side.
            double step = Math.Min(0.1, 12 / Math.Max(1, slider.Path.Distance));
            bool atTail = atEnd && slider.RepeatCount % 2 == 0;
            Vector2 point = slider.Path.PositionAt(atTail ? 1 - step : step);
            return atEnd ? slider.EndPosition - slider.Position - point : point - slider.Path.PositionAt(0);
        }

        private static double sliderSpeed(Slider slider, IBeatmap beatmap)
        {
            double duration = GetObjectEndTimeBeforeDefaults(slider, beatmap) - slider.StartTime;
            return duration > 0 ? slider.Path.Distance * (slider.RepeatCount + 1) / duration : 0;
        }

        private static int windowSize(IReadOnlyList<OsuHitObject> objects, IBeatmap beatmap, int start, int stride, int available)
        {
            int count = 1;
            while (count < Math.Min(max_seam_blend_window, available))
            {
                int right = start + count * stride + (stride < 0 ? 1 : 0);
                if (!connected(objects[right - 1], objects[right], beatmap))
                    break;

                count++;
            }

            return count;
        }

        private static float weight(int step, int count)
        {
            float t = (float)step / count;
            return 1 - t * t * (3 - 2 * t);
        }

        private static float shiftLimit(IReadOnlyList<OsuHitObject> objects, int start, int stride, int count, int available, Vector2 shift, float spacing)
        {
            float limit = 1;
            float previous = 1;
            for (int i = 1; i <= count && i < available; i++)
            {
                int right = start + i * stride + (stride < 0 ? 1 : 0);
                if (objects[right - 1] is Spinner || objects[right] is Spinner)
                    break;

                Vector2 gap = objects[right].Position - objects[right - 1].EndPosition;
                float distance = gap.Length;
                if (distance <= 1)
                {
                    if (i == count)
                        return 0; // Never split a stack at the edge of the window.

                    continue;
                }

                float current = weight(i, count);
                Vector2 change = shift * ((current - previous) * stride);
                float maxDistance = distance + Math.Max(spacing, distance * 0.55f);
                float moved = (gap + change).Length;
                if (moved > maxDistance)
                    limit = Math.Min(limit, (maxDistance - distance) / (moved - distance));

                // Avoid folding a fast run back over itself.
                float along = Vector2.Dot(change, gap);
                if (along < 0 && i < count)
                    limit = Math.Min(limit, 0.65f * gap.LengthSquared / -along);

                previous = current;
            }

            return limit;
        }

        private static void shiftWindow(IReadOnlyList<OsuHitObject> objects, int start, int stride, int count, Vector2 shift)
        {
            // Work towards the seam so stack checks use the original positions.
            for (int i = count - 1; i >= 0; i--)
            {
                int step = i;
                while (step > 0)
                {
                    int right = start + step * stride + (stride < 0 ? 1 : 0);
                    if ((objects[right].Position - objects[right - 1].EndPosition).LengthSquared > 1)
                        break;

                    step--;
                }

                shiftObjectClamped(objects[start + i * stride], shift * weight(step, count));
            }
        }

        private static bool connected(OsuHitObject first, OsuHitObject second, IBeatmap beatmap) =>
            first is not Spinner && second is not Spinner
            && (second.Position - first.EndPosition).LengthSquared <= max_connected_spacing * max_connected_spacing
            && isStreamGap(second.StartTime - GetObjectEndTimeBeforeDefaults(first, beatmap), beatmap, second.StartTime);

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

        private static void shiftObjectClamped(OsuHitObject obj, Vector2 shift)
        {
            if (!float.IsFinite(shift.X) || !float.IsFinite(shift.Y))
                return;

            Vector2 pos = obj.Position;

            if (obj is Slider slider)
            {
                Vector2 minOff = Vector2.Zero;
                Vector2 maxOff = Vector2.Zero;
                var path = slider.Path.CalculatedPath;

                for (int i = 0; i < path.Count; i++)
                {
                    Vector2 p = path[i];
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
