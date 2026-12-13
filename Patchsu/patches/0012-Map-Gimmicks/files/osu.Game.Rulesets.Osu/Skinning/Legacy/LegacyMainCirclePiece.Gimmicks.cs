// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Objects.Drawables;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Rulesets.Osu.Skinning.Legacy
{
    public partial class LegacyMainCirclePiece
    {
        private SplitTextureSprite? splitCircle;

        private void updateRequiredKeyVisuals(ArmedState state)
        {
            var key = RequiredKeyVisuals.GetRequiredKey(drawableObject);

            if (key == HitObjectRequiredKey.None)
            {
                CircleSprite.Alpha = 1;

                if (splitCircle != null)
                    splitCircle.Alpha = 0;

                return;
            }

            if (splitCircle == null && circleTexture != null)
            {
                splitCircle = new SplitTextureSprite(circleTexture)
                {
                    Depth = 1,
                };
                AddInternal(splitCircle);
            }

            CircleSprite.Alpha = 0;

            if (splitCircle == null)
                return;

            (Color4 left, Color4 right) = RequiredKeyVisuals.GetHalfColours(key);
            splitCircle.ClearTransforms();
            splitCircle.Alpha = 1;
            splitCircle.Scale = Vector2.One;
            splitCircle.SetColours(left, right);

            const double legacy_fade_duration = 240;

            using (BeginAbsoluteSequence(drawableObject.AsNonNull().HitStateUpdateTime))
            {
                if (state == ArmedState.Hit)
                {
                    splitCircle.FadeOut(legacy_fade_duration);
                    splitCircle.ScaleTo(1.4f, legacy_fade_duration, Easing.Out);
                }
            }
        }
    }
}
