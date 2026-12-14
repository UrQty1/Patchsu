// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Sprites;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Objects.Drawables;
using osuTK;

namespace osu.Game.Rulesets.Osu.Skinning.Legacy
{
    public partial class LegacyMainCirclePiece
    {
        private SplitTextureSprite? splitCircle;

        private void updateRequiredKeyVisuals(ArmedState state)
        {
            var key = RequiredKeyVisuals.GetRequiredKey(drawableObject);

            if (RequiredKeyVisuals.Apply(key, CircleSprite, (CircleSprite.FlashingDrawable as Sprite)?.Texture, ref splitCircle) is SplitTextureSprite created)
            {
                created.Depth = 1;
                AddInternal(created);
            }

            if (splitCircle == null || key == HitObjectRequiredKey.None)
                return;

            splitCircle.ClearTransforms();
            splitCircle.Alpha = 1;
            splitCircle.Scale = Vector2.One;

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
