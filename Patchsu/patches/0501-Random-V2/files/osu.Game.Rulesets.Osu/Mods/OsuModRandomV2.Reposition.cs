// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.
//Patched for Patchsu. Not affiliated with ppy Pty Ltd
// Adapted from Modosu (Azuuryy), GPL-3.0. See LICENCE-Modosu-RandomV2.txt.

using System;
using System.Collections.Generic;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Utils;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.UI;
using osu.Game.Rulesets.Osu.Utils;
using osuTK;
using ObjectPositionInfo = osu.Game.Rulesets.Osu.Utils.OsuHitObjectGenerationUtils.ObjectPositionInfo;

namespace osu.Game.Rulesets.Osu.Mods.RandomV2Utils
{
    internal static partial class RandomV2HitObjectGenerationUtils
    {
        private static readonly Vector2 playfield_centre = OsuPlayfield.BASE_SIZE / 2;

        /// <summary>
        /// Reposition the hit objects according to the information in <paramref name="objectPositionInfos"/>.
        /// No padding (hardcore-style).
        /// </summary>
        /// <param name="objectPositionInfos">Position information for each hit object.</param>
        /// <param name="extendPlayArea">Extend Play area</param>
        /// <param name="infinitePlayArea">Infinite play area</param>
        /// <returns>The repositioned hit objects.</returns>
        public static List<OsuHitObject> RepositionHitObjects(List<ObjectPositionInfo> objectPositionInfos,
                                                              bool extendPlayArea = false,
                                                              bool infinitePlayArea = false)
        {
            int count = objectPositionInfos.Count;
            var result = new List<OsuHitObject>(count);

            WorkingObject previous = default;
            bool hasPrevious = false;

            for (int i = 0; i < count; i++)
            {
                var current = new WorkingObject(objectPositionInfos[i]);
                var hitObject = current.HitObject;
                result.Add(hitObject);

                if (hitObject is Spinner)
                {
                    previous = current;
                    hasPrevious = true;
                    continue;
                }

                computeModifiedPosition(ref current, hasPrevious, in previous, i > 1 ? objectPositionInfos[i - 2].HitObject : null);

                // Move hit objects back into the playfield if they are outside of it (earlier objects are never shifted here).
                switch (hitObject)
                {
                    case HitCircle:
                        clampHitCircleToPlayfield(ref current, extendPlayArea, infinitePlayArea);
                        break;

                    case Slider:
                        clampSliderToPlayfield(ref current);
                        break;
                }

                previous = current;
                hasPrevious = true;
            }

            return result;
        }

        /// <summary>
        /// Compute the modified position of a hit object while attempting to keep it inside the playfield.
        /// </summary>
        /// <param name="current">The <see cref="WorkingObject"/> representing the hit object to have the modified position computed for.</param>
        /// <param name="hasPrevious">Whether a preceding <see cref="WorkingObject"/> exists.</param>
        /// <param name="previous">The <see cref="WorkingObject"/> representing the hit object immediately preceding the current one.</param>
        /// <param name="beforePrevious">The <see cref="OsuHitObject"/> immediately preceding the <paramref name="previous"/> one.</param>
        private static void computeModifiedPosition(ref WorkingObject current, bool hasPrevious, in WorkingObject previous, OsuHitObject? beforePrevious)
        {
            float previousAbsoluteAngle = 0f;

            if (hasPrevious)
            {
                if (previous.HitObject is Slider s)
                {
                    previousAbsoluteAngle = getSliderRotation(s);
                }
                else
                {
                    Vector2 earliestPosition = beforePrevious?.EndPosition ?? playfield_centre;
                    Vector2 relativePosition = previous.HitObject.Position - earliestPosition;
                    previousAbsoluteAngle = MathF.Atan2(relativePosition.Y, relativePosition.X);
                }
            }

            float absoluteAngle = previousAbsoluteAngle + current.PositionInfo.RelativeAngle;

            var posRelativeToPrev = new Vector2(
                current.PositionInfo.DistanceFromPrevious * MathF.Cos(absoluteAngle),
                current.PositionInfo.DistanceFromPrevious * MathF.Sin(absoluteAngle)
            );

            Vector2 lastEndPosition = hasPrevious ? previous.EndPositionModified : playfield_centre;

            posRelativeToPrev = OsuHitObjectGenerationUtils.RotateAwayFromEdge(lastEndPosition, posRelativeToPrev);

            current.PositionModified = lastEndPosition + posRelativeToPrev;

            if (!(current.HitObject is Slider slider))
                return;

            absoluteAngle = MathF.Atan2(posRelativeToPrev.Y, posRelativeToPrev.X);

            Vector2 centreOfMassOriginal = calculateCentreOfMass(slider);
            Vector2 centreOfMassModified = rotateVector(centreOfMassOriginal, current.PositionInfo.Rotation + absoluteAngle - current.RotationOriginal);
            centreOfMassModified = OsuHitObjectGenerationUtils.RotateAwayFromEdge(current.PositionModified, centreOfMassModified);

            float relativeRotation = MathF.Atan2(centreOfMassModified.Y, centreOfMassModified.X) - MathF.Atan2(centreOfMassOriginal.Y, centreOfMassOriginal.X);
            if (!Precision.AlmostEquals(relativeRotation, 0))
                OsuHitObjectGenerationUtils.RotateSlider(slider, relativeRotation);
        }

        /// <summary>
        /// Move the modified position of a <see cref="HitCircle"/> so that it fits inside the playfield.
        /// </summary>
        private static void clampHitCircleToPlayfield(ref WorkingObject workingObject, bool extendPlayArea = false, bool infinitePlayArea = false)
        {
            if (!infinitePlayArea && !extendPlayArea)
            {
                workingObject.EndPositionModified = workingObject.PositionModified = new Vector2(
                    Math.Clamp(workingObject.PositionModified.X, 0f, OsuPlayfield.BASE_SIZE.X),
                    Math.Clamp(workingObject.PositionModified.Y, 0f, OsuPlayfield.BASE_SIZE.Y));
            }

            if (extendPlayArea)
            {
                workingObject.EndPositionModified = workingObject.PositionModified = new Vector2(
                    Math.Clamp(workingObject.PositionModified.X, 0, OsuPlayfield.BASE_SIZE.X + 40),
                    Math.Clamp(workingObject.PositionModified.Y, 0, OsuPlayfield.BASE_SIZE.Y + 30));
            }

            workingObject.HitObject.Position = workingObject.PositionModified;
        }

        /// <summary>
        /// Moves the <see cref="Slider"/> and all necessary nested <see cref="OsuHitObject"/>s into the <see cref="OsuPlayfield"/> if they aren't already.
        /// </summary>
        private static void clampSliderToPlayfield(ref WorkingObject workingObject)
        {
            var slider = (Slider)workingObject.HitObject;
            var possibleMovementBounds = CalculatePossibleMovementBounds(slider);

            // The slider rotation applied in computeModifiedPosition might make it impossible to fit the slider into the playfield
            // For example, a long horizontal slider will be off-screen when rotated by 90 degrees
            // In this case, limit the rotation to either 0 or 180 degrees
            if (possibleMovementBounds.Width < 0 || possibleMovementBounds.Height < 0)
            {
                float currentRotation = getSliderRotation(slider);
                float diff1 = getAngleDifference(workingObject.RotationOriginal, currentRotation);
                float diff2 = getAngleDifference(workingObject.RotationOriginal + MathF.PI, currentRotation);

                if (diff1 < diff2)
                    OsuHitObjectGenerationUtils.RotateSlider(slider, workingObject.RotationOriginal - currentRotation);
                else
                    OsuHitObjectGenerationUtils.RotateSlider(slider, workingObject.RotationOriginal + MathF.PI - currentRotation);

                possibleMovementBounds = CalculatePossibleMovementBounds(slider);
            }

            var previousPosition = workingObject.PositionModified;

            // Clamp slider position to the placement area
            // If the slider is larger than the playfield, at least make sure that the head circle is inside the playfield
            float newX = possibleMovementBounds.Width < 0
                ? Math.Clamp(possibleMovementBounds.Left, 0, OsuPlayfield.BASE_SIZE.X)
                : Math.Clamp(previousPosition.X, possibleMovementBounds.Left, possibleMovementBounds.Right);

            float newY = possibleMovementBounds.Height < 0
                ? Math.Clamp(possibleMovementBounds.Top, 0, OsuPlayfield.BASE_SIZE.Y)
                : Math.Clamp(previousPosition.Y, possibleMovementBounds.Top, possibleMovementBounds.Bottom);

            slider.Position = workingObject.PositionModified = new Vector2(newX, newY);
            workingObject.EndPositionModified = slider.EndPosition;
        }

        [ThreadStatic]
        private static List<Vector2>? pathPositionsBuffer;

        internal static List<Vector2> GetPathPositionsBuffer() => pathPositionsBuffer ??= new List<Vector2>();

        /// <summary>
        /// Calculates a <see cref="RectangleF"/> which contains all of the possible movements of the slider (in relative X/Y coordinates)
        /// such that the entire slider is inside the playfield.
        /// </summary>
        /// <param name="slider">The <see cref="Slider"/> for which to calculate a movement bounding box.</param>
        /// <returns>A <see cref="RectangleF"/> which contains all of the possible movements of the slider such that the entire slider is inside the playfield.</returns>
        /// <remarks>
        /// If the slider is larger than the playfield, the returned <see cref="RectangleF"/> may have negative width/height.
        /// </remarks>
        public static RectangleF CalculatePossibleMovementBounds(Slider slider)
        {
            // Kept as Modosu calculates it (the path up to its full progress, not osu!'s calculated path) so beatmap variants stay exactly
            // the same; the list is reused instead of allocated for every slider.
            var pathPositions = GetPathPositionsBuffer();
            slider.Path.GetPathToProgress(pathPositions, 0, 1);

            float minX = float.PositiveInfinity;
            float maxX = float.NegativeInfinity;

            float minY = float.PositiveInfinity;
            float maxY = float.NegativeInfinity;

            // Compute the bounding box of the slider.
            foreach (var pos in pathPositions)
            {
                minX = MathF.Min(minX, pos.X);
                maxX = MathF.Max(maxX, pos.X);

                minY = MathF.Min(minY, pos.Y);
                maxY = MathF.Max(maxY, pos.Y);
            }

            // Take the circle radius into account.
            float radius = (float)slider.Radius;

            minX -= radius;
            minY -= radius;

            maxX += radius;
            maxY += radius;

            // Given the bounding box of the slider (via min/max X/Y),
            // the amount that the slider can move to the left is minX (with the sign flipped, since positive X is to the right),
            // and the amount that it can move to the right is WIDTH - maxX.
            // Same calculation applies for the Y axis.
            float left = -minX;
            float right = OsuPlayfield.BASE_SIZE.X - maxX;
            float top = -minY;
            float bottom = OsuPlayfield.BASE_SIZE.Y - maxY;

            return new RectangleF(left, top, right - left, bottom - top);
        }

        /// <summary>
        /// Rotate a vector by the specified angle.
        /// </summary>
        private static Vector2 rotateVector(Vector2 vector, float rotation)
        {
            float angle = MathF.Atan2(vector.Y, vector.X) + rotation;
            float length = vector.Length;
            return new Vector2(
                length * MathF.Cos(angle),
                length * MathF.Sin(angle)
            );
        }

        /// <summary>
        /// Estimate the centre of mass of a slider relative to its start position.
        /// </summary>
        /// <param name="slider">The slider to process.</param>
        /// <returns>The centre of mass of the slider.</returns>
        private static Vector2 calculateCentreOfMass(Slider slider)
        {
            const double sample_step = 50;

            // just sample the start and end positions if the slider is too short
            if (slider.Distance <= sample_step)
            {
                return Vector2.Divide(slider.Path.PositionAt(1), 2);
            }

            int count = 0;
            Vector2 sum = Vector2.Zero;
            double pathDistance = slider.Distance;

            for (double i = 0; i < pathDistance; i += sample_step)
            {
                sum += slider.Path.PositionAt(i / pathDistance);
                count++;
            }

            return sum / count;
        }

        /// <summary>
        /// Get the absolute rotation of a slider, defined as the angle from its start position to the end of its path.
        /// </summary>
        /// <param name="slider">The slider to process.</param>
        /// <returns>The angle in radians.</returns>
        private static float getSliderRotation(Slider slider)
        {
            var endPositionVector = slider.Path.PositionAt(1);
            return MathF.Atan2(endPositionVector.Y, endPositionVector.X);
        }

        /// <summary>
        /// Get the absolute difference between 2 angles measured in Radians.
        /// </summary>
        /// <param name="angle1">The first angle</param>
        /// <param name="angle2">The second angle</param>
        /// <returns>The absolute difference with interval <c>[0, MathF.PI)</c></returns>
        private static float getAngleDifference(float angle1, float angle2)
        {
            float diff = MathF.Abs(angle1 - angle2) % (MathF.PI * 2);
            return MathF.Min(diff, MathF.PI * 2 - diff);
        }

        private struct WorkingObject
        {
            public float RotationOriginal { get; }
            public Vector2 PositionModified { get; set; }
            public Vector2 EndPositionModified { get; set; }

            public ObjectPositionInfo PositionInfo { get; }
            public OsuHitObject HitObject => PositionInfo.HitObject;

            public WorkingObject(ObjectPositionInfo positionInfo)
            {
                PositionInfo = positionInfo;
                RotationOriginal = positionInfo.HitObject is Slider slider ? getSliderRotation(slider) : 0;
                PositionModified = positionInfo.HitObject.Position;
                EndPositionModified = positionInfo.HitObject.EndPosition;
            }
        }
    }
}
