//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Graphics;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Beatmaps;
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

            // The source continuation belongs to the outgoing pass, so reflect it on
            // the same axes as that pass before choosing the next orientation.
            int mirroredEnd = -1;
            Axes axes = Axes.None;

            for (int i = 0; i < seams.Count; i++)
            {
                var seam = seams[i];
                Vector2? target = seam.Continuation is OsuHitObject obj && obj is not Spinner
                    ? reflect(obj.Position, seam.AfterIndex == mirroredEnd ? axes : Axes.None)
                    : null;

                var stream = TransformationVersion.Value >= 6 && (seam.SmoothingStrength > 0 || (seam.MirrorCount > 0 && seam.CyclePass == 0))
                    ? sliderStreamAt(objects, beatmap, seam)
                    : null;

                if (seam.MirrorCount > 0)
                {
                    axes = seam.CyclePass > 0 ? (Axes)(seam.CyclePass % 4) : chooseMirror(objects, beatmap, seam, target, stream);
                    mirroredEnd = seam.AfterIndex + seam.MirrorCount;
                    if (axes != Axes.None)
                    {
                        for (int j = seam.AfterIndex; j < mirroredEnd; j++)
                            mirror(objects[j], axes);
                    }
                }

                if (stream is SliderStream entry)
                {
                    if (seam.SmoothingStrength > 0)
                        blendSliderStream(objects, beatmap, seam, entry);
                }
                else if (!seam.ReplacedStart)
                    blendSeam(objects, beatmap, seam, target, TransformationVersion.Value);

                if (seam.TrimmedSlider)
                    limitSliderTravel(objects, beatmap, seam);
            }
        }

        private static void limitSliderTravel(IReadOnlyList<OsuHitObject> objects, IBeatmap beatmap, SeamBoundary seam)
        {
            int i = seam.AfterIndex;
            var last = objects[i - 1];
            var first = objects[i];

            // Trimming frees time, but a short slider can still demand a cross-field
            // snap. Allow one playfield pixel per ms, moving the shortened copy first.
            float travel = Math.Max(min_stream_spacing, (float)(first.StartTime - GetObjectEndTimeBeforeDefaults(last, beatmap)));
            Vector2 gap = first.Position - last.EndPosition;
            if (gap.Length <= travel)
                return;

            Vector2 shift = gap * (1 - travel / gap.Length);
            float scale = shiftLimit(objects, i - 1, -1, 1, seam.MaxBeforeCount, shift, travel, 0);
            last.Position = clampedPosition(last, shift * scale);

            gap = first.Position - last.EndPosition;
            if (gap.Length > travel + 0.01f && seam.MaxAfterCount > 0)
            {
                shift = gap * (travel / gap.Length - 1);
                scale = shiftLimit(objects, i, 1, 1, seam.MaxAfterCount, shift, travel, 0);
                first.Position = clampedPosition(first, shift * scale);
            }
        }

        private readonly record struct SliderStream(Vector2 Exit, float Spacing);

        private static SliderStream? sliderStreamAt(IReadOnlyList<OsuHitObject> objects, IBeatmap beatmap, SeamBoundary seam)
        {
            int i = seam.AfterIndex;
            if (seam.MaxAfterCount < 3 || objects[i - 1] is not Slider slider || objects[i] is not HitCircle first
                || objects[i + 1] is not HitCircle second || objects[i + 2] is not HitCircle third)
                return null;

            // Only extend smoothing beyond the normal reach with two consecutive
            // stream steps at the same rhythm as the gap from the slider tail.
            double gap = first.StartTime - GetObjectEndTimeBeforeDefaults(slider, beatmap);
            double dt1 = second.StartTime - first.StartTime;
            double dt2 = third.StartTime - second.StartTime;
            if (!isStreamGap(gap, beatmap, first.StartTime) || Math.Abs(dt1 - gap) > 5 || Math.Abs(dt2 - gap) > 5
                || dt1 <= 0 || dt2 <= 0)
                return null;

            float step1 = (second.Position - first.Position).Length;
            float step2 = (third.Position - second.Position).Length;
            if (step1 is < OsuBeatmapProcessor.STACK_DISTANCE or > max_connected_spacing
                || step2 is < OsuBeatmapProcessor.STACK_DISTANCE or > max_connected_spacing)
                return null;

            Vector2 exit = sliderDirection(slider, atEnd: true);
            if (exit.LengthSquared < 1)
                return null;

            float spacing = (float)((step1 / dt1 + step2 / dt2) * gap / 2);
            return new SliderStream(exit.Normalized(), Math.Clamp(spacing, min_stream_spacing, max_connected_spacing));
        }

        private static void blendSliderStream(IReadOnlyList<OsuHitObject> objects, IBeatmap beatmap, SeamBoundary seam, SliderStream stream)
        {
            int i = seam.AfterIndex;
            Vector2 gap = objects[i].Position - objects[i - 1].EndPosition;
            Vector2 entry = (objects[i + 1].Position - objects[i].Position).Normalized();
            if (gap.Length <= stream.Spacing * 1.5f && Vector2.Dot(gap, stream.Exit) >= 0 && Vector2.Dot(gap, entry) >= 0)
                return;

            Vector2 tangent = stream.Exit + entry;
            Vector2 direction = tangent.LengthSquared < 0.01f ? perpendicularTowards(stream.Exit, gap) : tangent.Normalized();
            int before = windowSize(objects, beatmap, i - 1, -1, seam.MaxBeforeCount, 10);
            int after = windowSize(objects, beatmap, i, 1, seam.MaxAfterCount, 10);
            shiftSeam(objects, seam, before, after, direction * stream.Spacing - gap, stream.Spacing, 1);
        }

        private static Axes chooseMirror(IReadOnlyList<OsuHitObject> objects, IBeatmap beatmap, SeamBoundary seam, Vector2? target, SliderStream? stream)
        {
            int i = seam.AfterIndex;
            var last = objects[i - 1];
            var first = objects[i];
            float spacing = 0;
            if (stream == null)
            {
                if (last is Spinner || first is Spinner || seam.MaxBeforeCount < 2 || objects[i - 2] is Spinner)
                    return Axes.None;

                double gap = first.StartTime - GetObjectEndTimeBeforeDefaults(last, beatmap);
                double beat = beatmap.ControlPointInfo.TimingPointAt(last.StartTime).BeatLength;
                if (gap <= 0 || gap > beat / 2 + 5)
                    return Axes.None;

                // Prefer the mapper's next step. Without one, only infer spacing from a matching rhythm.
                var previous = objects[i - 2];
                if (target == null && Math.Abs(last.StartTime - GetObjectEndTimeBeforeDefaults(previous, beatmap) - gap) > 5)
                    return Axes.None;

                float previousStep = (last.Position - previous.EndPosition).Length;
                spacing = target.HasValue ? (target.Value - last.EndPosition).Length : previousStep;
                if (previousStep < OsuBeatmapProcessor.STACK_DISTANCE || spacing < OsuBeatmapProcessor.STACK_DISTANCE)
                    return Axes.None;

                // A shorter step can be deliberate. Only lengthen it with evidence from the source.
                if (!target.HasValue && (first.Position - last.EndPosition).Length <= spacing)
                    return Axes.None;
            }

            Vector2 origin = last.EndPosition;

            float cost(Axes candidate)
            {
                Vector2 position = reflect(first.Position, candidate);
                if (stream is SliderStream run)
                {
                    // A short hop behind the slider can force an immediate reversal.
                    Vector2 travel = position - origin;
                    float distance = travel.Length;
                    if (distance < OsuBeatmapProcessor.STACK_DISTANCE)
                        return float.MaxValue;

                    Vector2 entry = (reflect(objects[i + 1].Position, candidate) - position).Normalized();
                    travel /= distance;
                    float turn = Math.Min(Vector2.Dot(travel, run.Exit), Vector2.Dot(travel, entry));
                    return Math.Abs(distance - run.Spacing) + 2 * run.Spacing * Math.Max(0, -turn);
                }

                float error = Math.Abs((position - origin).Length - spacing);
                return target.HasValue ? error + (position - target.Value).Length * 0.5f : error;
            }

            // Keep the mapped orientation on ties and small differences.
            float best = cost(Axes.None) * 0.8f;
            Axes result = Axes.None;
            for (Axes candidate = Axes.X; candidate <= Axes.Both; candidate++)
            {
                float score = cost(candidate);
                if (score < best)
                {
                    best = score;
                    result = candidate;
                }
            }

            return result;
        }

        private static Vector2 reflect(Vector2 position, Axes axes) => new Vector2(
            (axes & Axes.X) != 0 ? OsuPlayfield.BASE_SIZE.X - position.X : position.X,
            (axes & Axes.Y) != 0 ? OsuPlayfield.BASE_SIZE.Y - position.Y : position.Y);

        private static void mirror(OsuHitObject obj, Axes axes)
        {
            if (obj is Spinner)
                return;

            obj.Position = reflect(obj.Position, axes);
            if (obj is not Slider slider)
                return;

            // CloneForOffset already copied these relative control points for this pass.
            var sign = new Vector2((axes & Axes.X) != 0 ? -1 : 1, (axes & Axes.Y) != 0 ? -1 : 1);
            var points = slider.Path.ControlPoints;
            for (int i = 0; i < points.Count; i++)
                points[i].Position *= sign;
        }

        private static void blendSeam(IReadOnlyList<OsuHitObject> objects, IBeatmap beatmap, SeamBoundary seam, Vector2? target, int version)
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
            if (seamDt > 0 && target is Vector2 continuation)
            {
                if (version >= 3 && prev is HitCircle && next is HitCircle && isStreamGap(seamDt, beatmap, next.StartTime)
                    && (continuation - prev.Position).Length < OsuBeatmapProcessor.STACK_DISTANCE
                    && seam.MaxBeforeCount >= 2 && objects[beforeIdx - 1] is HitCircle preceding
                    && (preceding.Position - prev.Position).Length < OsuBeatmapProcessor.STACK_DISTANCE
                    && isStreamGap(prev.StartTime - preceding.StartTime, beatmap, prev.StartTime))
                {
                    // A stack has no direction to extrapolate. Complete the mapped burst at the same position.
                    Vector2 correction = (prev.Position - next.Position) * (seam.SmoothingStrength / 100f);
                    if (seam.AdjustObjects == AdjustmentSide.Both)
                        correction *= 0.5f;

                    if (seam.AdjustObjects != AdjustmentSide.SectionEnd)
                        shiftStack(objects, beatmap, afterIdx, 1, seam.MaxAfterCount, correction);
                    if (seam.AdjustObjects != AdjustmentSide.SectionStart)
                        shiftStack(objects, beatmap, beforeIdx, -1, seam.MaxBeforeCount, -correction);
                    return;
                }

                // A mirrored burst can already have the right spacing even when the
                // incoming slider bends back. Don't steer it a second time.
                if (seam.MirrorCount > 0 && seam.CyclePass == 0)
                {
                    float spacingToTarget = (continuation - prev.EndPosition).Length;
                    if (Math.Abs((next.Position - prev.EndPosition).Length - spacingToTarget) <= spacingToTarget * 0.15f)
                        return;
                }

                if (tryBlendJump(objects, beatmap, seam, continuation, version >= 5 && seam.CyclePass > 0))
                    return;
            }

            if (!isStreamGap(seamDt, beatmap, next.StartTime))
                return;

            Vector2 prevEndPos = prev.EndPosition;
            Vector2 nextStartPos = next.Position;
            Vector2 seamVec = nextStartPos - prevEndPos;
            float seamDist = seamVec.Length;

            if (!float.IsFinite(seamDist) || seamDist < 1e-3f)
                return;

            // A cut through a burst gives us the exact next step. Require the same
            // rhythm and close spacing on the source map, even if the repeat is far away.
            if (version >= 4 && target is Vector2 mapped && prev is HitCircle && next is HitCircle
                && seam.MaxBeforeCount >= 2 && objects[beforeIdx - 1] is HitCircle previous
                && Math.Abs(prev.StartTime - previous.StartTime - seamDt) <= 5)
            {
                float step = (mapped - prev.Position).Length;
                Vector2 entry = prev.Position - previous.Position;
                float localSpacing = Math.Max(step, entry.Length);
                if (step is >= OsuBeatmapProcessor.STACK_DISTANCE and <= max_connected_spacing
                    && entry.Length is >= OsuBeatmapProcessor.STACK_DISTANCE and <= max_connected_spacing)
                {
                    bool stretched = seamDist > localSpacing * 1.5f;
                    Vector2 correction = stretched ? mapped - next.Position : Vector2.Zero;
                    bool cycle = version >= 5 && seam.CyclePass > 0;
                    if (cycle && seam.MaxAfterCount >= 2 && objects[afterIdx + 1] is HitCircle following && connected(next, following, beatmap))
                    {
                        // The mapped step can lead straight back into a reflected stream.
                        // Keep its length but split a sharp turn across both sides of the join.
                        Vector2 exit = following.Position - next.Position;
                        Vector2 join = stretched ? mapped - prev.Position : seamVec;
                        if (exit.Length >= OsuBeatmapProcessor.STACK_DISTANCE && (Vector2.Dot(join, entry) < 0 || Vector2.Dot(join, exit) < 0))
                        {
                            Vector2 tangent = entry.Normalized() + exit.Normalized();
                            // Opposite runs cancel. Bridge them sideways instead of retracing a step.
                            Vector2 bridge = tangent.LengthSquared < 0.01f ? perpendicularTowards(entry, join) : tangent.Normalized();
                            correction = bridge * step - seamVec;
                        }

                        localSpacing = Math.Max(localSpacing, exit.Length);
                    }

                    if (stretched || correction != Vector2.Zero)
                    {
                        int before = windowSize(objects, beatmap, beforeIdx, -1, seam.MaxBeforeCount, 10);
                        int after = windowSize(objects, beatmap, afterIdx, 1, seam.MaxAfterCount, 10);
                        // Carry a tight finishing burst together so the taper cannot fold it over.
                        int keep = 1;
                        while (cycle && keep + 1 < before && objects[beforeIdx - keep - 1] is HitCircle earlier
                               && (objects[beforeIdx - keep].Position - earlier.Position).Length <= min_stream_spacing)
                            keep++;

                        shiftSeam(objects, seam, before, after, correction, localSpacing, keep);
                        return;
                    }
                }
            }

            if (seamDist > MAX_SEAM_BLEND_DISTANCE)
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

            shiftSeam(objects, seam, beforeCount, afterCount, direction * Math.Min(spacing, seamDist) - seamVec, spacing);
        }

        private static void shiftSeam(IReadOnlyList<OsuHitObject> objects, SeamBoundary seam, int beforeCount, int afterCount, Vector2 shift, float spacing, int keepBefore = 0)
        {
            int beforeIdx = seam.AfterIndex - 1;
            int afterIdx = seam.AfterIndex;
            Vector2 start = seam.AdjustObjects == AdjustmentSide.SectionEnd ? Vector2.Zero : seam.AdjustObjects == AdjustmentSide.Both ? shift * 0.5f : shift;
            Vector2 end = start - shift;

            int keepAfter = Math.Min(keepBefore, 1);
            if (keepBefore > 0)
            {
                // If one stream is already against the edge, let the other take up
                // the remaining travel instead of squeezing circles onto the border.
                if (seam.AdjustObjects == AdjustmentSide.Both)
                {
                    end = constrainShift(objects, beforeIdx, -1, beforeCount, end, keepBefore);
                    start = constrainShift(objects, afterIdx, 1, afterCount, shift + end);
                    end = constrainShift(objects, beforeIdx, -1, beforeCount, start - shift, keepBefore);
                }
                else if (seam.AdjustObjects == AdjustmentSide.SectionStart)
                    start = constrainShift(objects, afterIdx, 1, afterCount, start);
                else
                    end = constrainShift(objects, beforeIdx, -1, beforeCount, end, keepBefore);
            }

            // Keep a correction from simply moving a jump to the next note.
            // Limit both sides together so the strength slider remains proportional.
            float scale = 1;
            if (start != Vector2.Zero)
                scale = Math.Min(scale, shiftLimit(objects, afterIdx, 1, afterCount, seam.MaxAfterCount, start, spacing, keepAfter));
            if (end != Vector2.Zero)
                scale = Math.Min(scale, shiftLimit(objects, beforeIdx, -1, beforeCount, seam.MaxBeforeCount, end, spacing, keepBefore));

            scale *= seam.SmoothingStrength / 100f;
            if (start != Vector2.Zero)
                shiftWindow(objects, afterIdx, 1, afterCount, start * scale, keepAfter);
            if (end != Vector2.Zero)
                shiftWindow(objects, beforeIdx, -1, beforeCount, end * scale, keepBefore);
        }

        private static Vector2 constrainShift(IReadOnlyList<OsuHitObject> objects, int start, int stride, int count, Vector2 shift, int keep = 1)
        {
            for (int i = 0; i < count; i++)
            {
                var obj = objects[start + i * stride];
                float amount = weight(i, count, keep);
                Vector2 move = shift * amount;
                Vector2 clamped = clampedPosition(obj, move);
                if (clamped != obj.Position + move)
                    shift = (clamped - obj.Position) / amount;
            }

            return shift;
        }

        private static void shiftStack(IReadOnlyList<OsuHitObject> objects, IBeatmap beatmap, int start, int stride, int available, Vector2 shift)
        {
            var first = objects[start];
            int count = 1;
            while (count < available && objects[start + count * stride] is HitCircle circle)
            {
                double previous = objects[start + (count - 1) * stride].StartTime;
                if ((circle.Position - first.Position).Length >= OsuBeatmapProcessor.STACK_DISTANCE
                    || !isStreamGap(Math.Abs(circle.StartTime - previous), beatmap, Math.Max(previous, circle.StartTime)))
                    break;

                count++;
            }

            for (int i = 0; i < count; i++)
            {
                var obj = objects[start + i * stride];
                obj.Position = clampedPosition(obj, shift);
            }
        }

        private static Vector2 perpendicularTowards(Vector2 direction, Vector2 target)
        {
            Vector2 normal = new Vector2(-direction.Y, direction.X).Normalized();
            return Vector2.Dot(normal, target) < 0 ? -normal : normal;
        }

        private static bool tryBlendJump(IReadOnlyList<OsuHitObject> objects, IBeatmap beatmap, SeamBoundary seam, Vector2 continuation, bool cycle)
        {
            if (seam.MaxBeforeCount < 2 || seam.MaxAfterCount < 2)
                return false;

            int i = seam.AfterIndex;
            var approach = objects[i - 2];
            var last = objects[i - 1];
            var first = objects[i];
            var following = objects[i + 1];
            if (approach is Spinner || following is Spinner)
                return false;

            // Look for a repeated jump rhythm cut short by the loop. Compare head times
            // for rhythm, but measure cursor travel from the actual slider tails.
            double interval = first.StartTime - last.StartTime;
            double beat = beatmap.ControlPointInfo.TimingPointAt(last.StartTime).BeatLength;
            if (interval > beat / 2 + 5 || Math.Abs(last.StartTime - approach.StartTime - interval) > 5)
                return false;

            Vector2 before = last.Position - approach.EndPosition;
            Vector2 after = following.Position - first.EndPosition;
            Vector2 gap = first.Position - last.EndPosition;
            float spacing = Math.Min(before.Length, (continuation - last.EndPosition).Length);
            if (spacing <= MAX_SEAM_BLEND_DISTANCE)
                return false;

            if (gap.Length >= spacing * 0.65f)
            {
                // When a jump leads into a faster mirrored stream, rotate just far
                // enough to stop it doubling back. Keep the first stream step intact.
                if (!cycle || last is not HitCircle || first is not HitCircle || following is not HitCircle
                    || after.Length < OsuBeatmapProcessor.STACK_DISTANCE || !connected(first, following, beatmap) || Vector2.Dot(gap, after) >= 0)
                    return false;

                Vector2 normal = perpendicularTowards(after, gap);
                int count = windowSize(objects, beatmap, i, 1, seam.MaxAfterCount, 10);
                shiftSeam(objects, seam, 1, count, normal * spacing - gap, spacing, 1);
                return true;
            }

            // Leave some of the original entry intact, even at full strength.
            Vector2 shift = (continuation - first.Position) * 0.75f;
            if (seam.AdjustObjects == AdjustmentSide.Both)
                shift *= 0.5f;

            Vector2 start = seam.AdjustObjects == AdjustmentSide.SectionEnd ? Vector2.Zero : jumpShift(first, -after, shift);
            Vector2 end = seam.AdjustObjects == AdjustmentSide.SectionStart ? Vector2.Zero : jumpShift(last, before, -shift);
            float strength = seam.SmoothingStrength / 100f;
            Vector2 corrected = gap + (start - end) * strength;
            if (corrected.LengthSquared > gap.LengthSquared && Vector2.Dot(start - end, shift) > 0)
            {
                if (start != Vector2.Zero)
                    first.Position += start * strength;
                if (end != Vector2.Zero)
                    last.Position += end * strength;
            }

            return true;
        }

        private static Vector2 jumpShift(OsuHitObject obj, Vector2 fromNeighbour, Vector2 shift)
        {
            // Preserve the neighbouring jump by adjusting its angle before sacrificing
            // its spacing. Never split a stack or move through the neighbouring note.
            Vector2 candidate = fromNeighbour + shift;
            float distance = fromNeighbour.Length;
            if (distance <= 1 || Vector2.Dot(candidate, fromNeighbour) <= 0)
                return Vector2.Zero;

            float length = candidate.Length;
            candidate *= Math.Clamp(length, distance * 0.8f, distance * 1.2f) / length;
            return clampedPosition(obj, candidate - fromNeighbour) - obj.Position;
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

        private static int windowSize(IReadOnlyList<OsuHitObject> objects, IBeatmap beatmap, int start, int stride, int available, int limit = max_seam_blend_window)
        {
            int count = 1;
            while (count < Math.Min(limit, available))
            {
                int right = start + count * stride + (stride < 0 ? 1 : 0);
                if (!connected(objects[right - 1], objects[right], beatmap))
                    break;

                count++;
            }

            return count;
        }

        private static float weight(int step, int count, int keep)
        {
            if (keep > 0 && count > 1)
            {
                step = Math.Max(0, step - keep);
                count -= keep;
            }

            float t = (float)step / count;
            return 1 - t * t * (3 - 2 * t);
        }

        private static float shiftLimit(IReadOnlyList<OsuHitObject> objects, int start, int stride, int count, int available, Vector2 shift, float spacing, int keep)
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

                float current = weight(i, count, keep);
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

        private static void shiftWindow(IReadOnlyList<OsuHitObject> objects, int start, int stride, int count, Vector2 shift, int keep)
        {
            // Work towards the seam so stack checks use the original positions.
            for (int i = count - 1; i >= 0;)
            {
                int step = i;
                while (step > 0)
                {
                    int right = start + step * stride + (stride < 0 ? 1 : 0);
                    if ((objects[right].Position - objects[right - 1].EndPosition).LengthSquared > 1)
                        break;

                    step--;
                }

                Vector2 offset = shift * weight(step, count, keep);
                for (; i >= step; i--)
                {
                    var obj = objects[start + i * stride];
                    obj.Position = clampedPosition(obj, offset);
                }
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

        private static Vector2 clampedPosition(OsuHitObject obj, Vector2 shift)
        {
            if (!float.IsFinite(shift.X) || !float.IsFinite(shift.Y))
                return obj.Position;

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

                return new Vector2(
                    Math.Clamp(pos.X + shift.X, minX, maxX),
                    Math.Clamp(pos.Y + shift.Y, minY, maxY));
            }

            float cMinX = Math.Min(pos.X, 0f);
            float cMaxX = Math.Max(pos.X, OsuPlayfield.BASE_SIZE.X);
            float cMinY = Math.Min(pos.Y, 0f);
            float cMaxY = Math.Max(pos.Y, OsuPlayfield.BASE_SIZE.Y);

            return new Vector2(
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
