// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Game.Rulesets.Objects.Drawables;
using osuTK;

namespace osu.Game.Rulesets.Osu.Skinning
{
    /// <summary>
    /// Patchsu (0012): base of the approach circles, standing in for their <see cref="Sprite"/> base so a required-key circle can show
    /// a green/red split copy of the texture instead (see <see cref="RequiredKeyVisuals"/>).
    /// <see cref="Texture"/> and <see cref="Colour"/> go to the normal sprite (hiding <see cref="Drawable.Colour"/>, so the derived classes'
    /// accent colour line stays as upstream wrote it) and the split halves keep their pure colours.
    /// </summary>
    public abstract partial class RequiredKeyApproachCircle : CompositeDrawable
    {
        [Resolved]
        private DrawableHitObject requiredKeyObject { get; set; } = null!;

        private readonly Sprite normalSprite;
        private SplitTextureSprite? splitSprite;

        protected RequiredKeyApproachCircle()
        {
            Anchor = Anchor.Centre;
            Origin = Anchor.Centre;

            InternalChild = normalSprite = new Sprite
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
            };
        }

        public Texture? Texture
        {
            get => normalSprite.Texture;
            set
            {
                normalSprite.Texture = value;
                Size = value?.DisplaySize ?? Vector2.Zero;
            }
        }

        public new ColourInfo Colour
        {
            get => normalSprite.Colour;
            set => normalSprite.Colour = value;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            requiredKeyObject.ApplyCustomUpdateState += onUpdateState;
            updateRequiredKey();
        }

        private void onUpdateState(DrawableHitObject _, ArmedState __) => updateRequiredKey();

        private void updateRequiredKey()
        {
            if (RequiredKeyVisuals.Apply(RequiredKeyVisuals.GetRequiredKey(requiredKeyObject), normalSprite, Texture, ref splitSprite) is SplitTextureSprite created)
                AddInternal(created);
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (requiredKeyObject.IsNotNull())
                requiredKeyObject.ApplyCustomUpdateState -= onUpdateState;
        }
    }
}
