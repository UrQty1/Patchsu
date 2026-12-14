// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Graphics;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Rulesets.Osu.UI;
using osu.Game.Rulesets.UI;
using osuTK;

namespace osu.Game.Rulesets.Osu.Mods
{
    /// <summary>
    /// Patchsu (0012): Barrel Roll during its gimmick sections. The playfield starts rolling from upright at a section's start,
    /// and rolls and shrinks in and back over the first and last 200 ms, so it's upright again at the section's end.
    /// </summary>
    public class GimmickBarrelRoll : OsuModBarrelRoll, IUpdatableByPlayfield, IApplicableToDrawableRuleset<OsuHitObject>, IApplicableToDrawableHitObject, IGimmickSectionMod
    {
        public required GimmickPeriods Periods { get; init; }

        private PlayfieldAdjustmentContainer playfieldAdjustmentContainer = null!;
        private float rolledScale;
        private float rotation;

        void IApplicableToDrawableRuleset<OsuHitObject>.ApplyToDrawableRuleset(DrawableRuleset<OsuHitObject> drawableRuleset)
        {
            // what Barrel Roll scales the playfield to, so its objects stay visible.
            var playfieldSize = drawableRuleset.Playfield.DrawSize;
            rolledScale = MathF.Min(playfieldSize.X, playfieldSize.Y) / MathF.Max(playfieldSize.X, playfieldSize.Y);
            playfieldAdjustmentContainer = drawableRuleset.PlayfieldAdjustmentContainer;
        }

        void IApplicableToDrawableHitObject.ApplyToDrawableHitObject(DrawableHitObject d)
        {
            d.OnUpdate += _ =>
            {
                if (d is DrawableHitCircle circle)
                    circle.CirclePiece.Rotation = -rotation;
            };
        }

        void IUpdatableByPlayfield.Update(Playfield playfield)
        {
            double time = playfield.Clock.CurrentTime;
            float weight = Periods.WeightAt(time);

            rotation = weight * (Direction.Value == RotationDirection.Counterclockwise ? -1 : 1) * 360 * (float)(Periods.TimeIntoPeriod(time) / 60000 * SpinSpeed.Value);

            playfieldAdjustmentContainer.Rotation = rotation;
            playfieldAdjustmentContainer.Scale = new Vector2(1 + (rolledScale - 1) * weight);
            ((OsuPlayfield)playfield).Cursor!.ActiveCursor.Rotation = -rotation;
        }
    }
}
