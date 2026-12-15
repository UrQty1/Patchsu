// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.
//Patched for Patchsu. Not affiliated with ppy Pty Ltd
// Adapted from Modosu (Azuuryy), GPL-3.0. See LICENCE-Modosu.txt.

using System;
using System.Collections.Generic;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Utils;
using osu.Game.Audio;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.UI;
using osu.Game.Rulesets.Osu.Utils;
using osuTK;
using ObjectPositionInfo = osu.Game.Rulesets.Osu.Utils.OsuHitObjectGenerationUtils.ObjectPositionInfo;

namespace osu.Game.Rulesets.Modosu.Utils
{
    /// <summary>
    /// What Modosu adds to <see cref="OsuHitObjectGenerationUtils"/>. Everything shared with upstream
    /// is used from there instead of duplicated.
    /// </summary>
    public static partial class ModosuHitObjectGenerationUtils
    {
        private static readonly Vector2 playfield_centre = OsuPlayfield.BASE_SIZE / 2;

        [ThreadStatic]
        private static List<Vector2>? pathPositionsBuffer;

        public static float ScaleSpacing(float distance, float multiplier)
            => multiplier >= 1f
                ? distance * MathF.Pow(multiplier, 1f - distance / 640f)
                : distance * MathF.Pow(multiplier, distance / 640f);

        internal static List<HitSampleInfo> CloneSamples(IList<HitSampleInfo> samples)
        {
            var copy = new List<HitSampleInfo>(samples.Count);
            for (int i = 0; i < samples.Count; i++)
                copy.Add(samples[i].With());
            return copy;
        }

        /// <summary>
        /// Scale distances between hit objects using <paramref name="objectPositionInfos"/>,
        /// apply edge-aware rotation via <see cref="OsuHitObjectGenerationUtils.RotateAwayFromEdge"/>,
        /// then only clamp objects that fall outside the playfield.
        /// </summary>
        public static List<OsuHitObject> RepositionHitObjectsClampOnly(List<ObjectPositionInfo> objectPositionInfos)
        {
            Vector2 originalPreviousEndPosition = playfield_centre;
            Vector2 newPreviousEndPosition = playfield_centre;
            var result = new List<OsuHitObject>(objectPositionInfos.Count);

            for (int i = 0; i < objectPositionInfos.Count; i++)
            {
                var info = objectPositionInfos[i];
                var hitObject = info.HitObject;
                result.Add(hitObject);

                if (hitObject is Spinner)
                {
                    originalPreviousEndPosition = hitObject.EndPosition;
                    newPreviousEndPosition = hitObject.EndPosition;
                    continue;
                }

                // Original direction from ORIGINAL previous end position (not the new one).
                Vector2 originalPos = hitObject.Position;
                Vector2 originalDirection = originalPos - originalPreviousEndPosition;
                float originalDistance = originalDirection.Length;

                bool distanceChanged = !Precision.AlmostEquals(info.DistanceFromPrevious, originalDistance);

                Vector2 posRelativeToPrev;
                float rotationRatio;
                if (originalDistance > 0)
                {
                    // Scale direction by new distance (no drift when distance unchanged).
                    float ratio = info.DistanceFromPrevious / originalDistance;
                    posRelativeToPrev = originalDirection * ratio;
                    // Ramp rotation smoothly from 0 (tiny change) up to the original 0.5 cap (large change),
                    // so a 0.001 spacing tweak barely rotates while spacing 3 behaves like before.
                    rotationRatio = 0.5f * MathF.Min(1f, MathF.Abs(ratio - 1f));
                }
                else
                {
                    // Degenerate
                    float angle = MathF.Atan2(originalDirection.Y, originalDirection.X);
                    posRelativeToPrev = new Vector2(
                        info.DistanceFromPrevious * MathF.Cos(angle),
                        info.DistanceFromPrevious * MathF.Sin(angle)
                    );
                    rotationRatio = 0.5f;
                }

                // Only apply edge-aware rotation when distance changed, ramped smoothly.
                if (distanceChanged && rotationRatio > 0)
                    posRelativeToPrev = OsuHitObjectGenerationUtils.RotateAwayFromEdge(newPreviousEndPosition, posRelativeToPrev, rotationRatio);

                Vector2 newPos = newPreviousEndPosition + posRelativeToPrev;

                if (hitObject is HitCircle)
                {
                    Vector2 finalPos = newPos;

                    // No padding (hardcore-style)
                    if (newPos.X < 0 || newPos.X > OsuPlayfield.BASE_SIZE.X ||
                        newPos.Y < 0 || newPos.Y > OsuPlayfield.BASE_SIZE.Y)
                    {
                        finalPos = new Vector2(
                            Math.Clamp(newPos.X, 0, OsuPlayfield.BASE_SIZE.X),
                            Math.Clamp(newPos.Y, 0, OsuPlayfield.BASE_SIZE.Y)
                        );
                    }

                    hitObject.Position = finalPos;
                    originalPreviousEndPosition = originalPos;
                    newPreviousEndPosition = finalPos;
                }
                else if (hitObject is Slider slider)
                {
                    slider.Position = newPos;

                    var bounds = calculatePossibleMovementBounds(slider);
                    if (bounds.Width < 0 || bounds.Height < 0)
                    {
                        float r = getSliderRotation(slider);
                        OsuHitObjectGenerationUtils.RotateSlider(slider, r - r);
                        bounds = calculatePossibleMovementBounds(slider);
                    }

                    var sliderPos = slider.Position;
                    if (sliderPos.X < bounds.Left || sliderPos.X > bounds.Right ||
                        sliderPos.Y < bounds.Top || sliderPos.Y > bounds.Bottom)
                    {
                        float newX = bounds.Width < 0
                            ? Math.Clamp(bounds.Left, 0, OsuPlayfield.BASE_SIZE.X)
                            : Math.Clamp(sliderPos.X, bounds.Left, bounds.Right);
                        float newY = bounds.Height < 0
                            ? Math.Clamp(bounds.Top, 0, OsuPlayfield.BASE_SIZE.Y)
                            : Math.Clamp(sliderPos.Y, bounds.Top, bounds.Bottom);
                        slider.Position = new Vector2(newX, newY);
                    }

                    originalPreviousEndPosition = slider.EndPosition;
                    newPreviousEndPosition = slider.EndPosition;
                }
            }

            return result;
        }

        private static RectangleF calculatePossibleMovementBounds(Slider slider)
        {
            // Kept as Modosu calculates it (the path up to its full progress, not osu!'s calculated path) so beatmap variants stay exactly
            // the same; the list is reused instead of allocated for every slider.
            var pathPositions = pathPositionsBuffer ??= new List<Vector2>();
            slider.Path.GetPathToProgress(pathPositions, 0, 1);

            float minX = float.PositiveInfinity;
            float maxX = float.NegativeInfinity;
            float minY = float.PositiveInfinity;
            float maxY = float.NegativeInfinity;

            for (int i = 0; i < pathPositions.Count; i++)
            {
                var pos = pathPositions[i];
                minX = MathF.Min(minX, pos.X);
                maxX = MathF.Max(maxX, pos.X);
                minY = MathF.Min(minY, pos.Y);
                maxY = MathF.Max(maxY, pos.Y);
            }

            float radius = (float)slider.Radius;

            minX -= radius;
            minY -= radius;
            maxX += radius;
            maxY += radius;

            float left = -minX;
            float right = OsuPlayfield.BASE_SIZE.X - maxX;
            float top = -minY;
            float bottom = OsuPlayfield.BASE_SIZE.Y - maxY;

            return new RectangleF(left, top, right - left, bottom - top);
        }

        public static Vector2 ClampToPlayfieldWithPadding(Vector2 position, float padding)
        {
            return new Vector2(
                Math.Clamp(position.X, padding, OsuPlayfield.BASE_SIZE.X - padding),
                Math.Clamp(position.Y, padding, OsuPlayfield.BASE_SIZE.Y - padding)
            );
        }

        private static float getSliderRotation(Slider slider)
        {
            var endPositionVector = slider.Path.PositionAt(1);
            return MathF.Atan2(endPositionVector.Y, endPositionVector.X);
        }

        /// <summary>
        /// Creates a stream along a slider's path, appending circles directly to <paramref name="destination"/>.
        /// </summary>
        public static void ConvertSliderToStream(Slider slider, double beatLength, double beatDivisor, List<OsuHitObject> destination)
        {
            double streamSpacing = beatLength / beatDivisor;
            double endTime = slider.GetEndTime();
            int spanCount = slider.SpanCount();
            var headSamples = slider.HeadCircle.Samples;

            int i = 0;
            double time = slider.StartTime;

            while (!Precision.DefinitelyBigger(time, endTime, 1))
            {
                double positionWithRepeats = (time - slider.StartTime) / slider.Duration * spanCount;
                double pathPosition = positionWithRepeats - (int)positionWithRepeats;
                if (positionWithRepeats % 2 >= 1)
                    pathPosition = 1 - pathPosition;

                destination.Add(new HitCircle
                {
                    StartTime = time,
                    Position = slider.Position + slider.Path.PositionAt(pathPosition),
                    NewCombo = i == 0 && slider.NewCombo,
                    Samples = CloneSamples(headSamples)
                });

                i += 1;
                time = slider.StartTime + i * streamSpacing;
            }
        }

        /// <summary>
        /// Creates a stream along a slider's path ignoring its span count, appending circles directly to <paramref name="destination"/>.
        /// </summary>
        public static void ConvertSliderToStreamIgnoringRepeats(Slider slider, double streamSpacing, List<OsuHitObject> destination)
        {
            double endTime = slider.GetEndTime();
            var headSamples = slider.HeadCircle.Samples;

            int i = 0;
            double time = slider.StartTime;

            while (!Precision.DefinitelyBigger(time, endTime, 1))
            {
                double pathPosition = (time - slider.StartTime) / slider.Duration;

                destination.Add(new HitCircle
                {
                    StartTime = time,
                    Position = slider.Position + slider.Path.PositionAt(pathPosition),
                    NewCombo = i == 0 && slider.NewCombo,
                    Samples = CloneSamples(headSamples)
                });

                i += 1;
                time = slider.StartTime + i * streamSpacing;
            }
        }
    }
}
