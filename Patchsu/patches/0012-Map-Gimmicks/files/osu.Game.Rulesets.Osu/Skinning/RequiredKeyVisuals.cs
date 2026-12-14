// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Skinning;
using osuTK.Graphics;

namespace osu.Game.Rulesets.Osu.Skinning
{
    /// <summary>
    /// Patchsu (0012): shared colours and split-texture helper for rendering per-object required-key circles and approach circles
    /// (left half = K1/M1, right half = K2/M2; green = allowed, red = miss).
    /// </summary>
    internal static class RequiredKeyVisuals
    {
        public static readonly Color4 AllowedGreen = new Color4(65, 220, 95, 255);
        public static readonly Color4 MissRed = new Color4(235, 55, 55, 255);

        public static HitObjectRequiredKey GetRequiredKey(DrawableHitObject? drawableObject)
            => (drawableObject as DrawableHitCircle)?.GetRequiredKey() ?? HitObjectRequiredKey.None;

        public static (Color4 Left, Color4 Right) GetHalfColours(HitObjectRequiredKey key) => key switch
        {
            HitObjectRequiredKey.Left => (AllowedGreen, MissRed),
            HitObjectRequiredKey.Right => (MissRed, AllowedGreen),
            _ => (Color4.White, Color4.White),
        };

        /// <summary>
        /// Shows <paramref name="normal"/> for <see cref="HitObjectRequiredKey.None"/>, otherwise a split copy of <paramref name="texture"/>
        /// coloured for <paramref name="key"/>, created on first use.
        /// </summary>
        /// <returns>The split sprite if it was just created, for the caller to add next to <paramref name="normal"/>.</returns>
        public static SplitTextureSprite? Apply(HitObjectRequiredKey key, Drawable normal, Texture? texture, ref SplitTextureSprite? split)
        {
            if (key == HitObjectRequiredKey.None)
            {
                normal.Alpha = 1;

                if (split != null)
                    split.Alpha = 0;

                return null;
            }

            SplitTextureSprite? created = null;

            if (split == null && texture != null)
                split = created = new SplitTextureSprite(texture);

            normal.Alpha = 0;

            if (split == null)
                return null;

            (Color4 left, Color4 right) = GetHalfColours(key);
            split.SetColours(left, right);
            split.Alpha = 1;
            return created;
        }
    }

    internal partial class SplitTextureSprite : CompositeDrawable
    {
        private readonly Sprite leftSprite;
        private readonly Sprite rightSprite;

        public SplitTextureSprite(Texture texture)
        {
            Anchor = Anchor.Centre;
            Origin = Anchor.Centre;
            Size = texture.DisplaySize;

            float halfWidth = texture.Width / 2f;

            var leftTexture = texture.Crop(new RectangleF(0, 0, halfWidth, texture.Height));
            leftTexture.ScaleAdjust = texture.ScaleAdjust;

            var rightTexture = texture.Crop(new RectangleF(halfWidth, 0, texture.Width - halfWidth, texture.Height));
            rightTexture.ScaleAdjust = texture.ScaleAdjust;

            InternalChildren = new Drawable[]
            {
                leftSprite = new Sprite
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.CentreRight,
                    Texture = leftTexture,
                },
                rightSprite = new Sprite
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.CentreLeft,
                    Texture = rightTexture,
                },
            };
        }

        public void SetColours(Color4 left, Color4 right)
        {
            leftSprite.Colour = LegacyColourCompatibility.DisallowZeroAlpha(left);
            rightSprite.Colour = LegacyColourCompatibility.DisallowZeroAlpha(right);
        }
    }
}
