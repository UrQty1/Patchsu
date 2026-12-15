//Created for Patchsu. Not affiliated with ppy Pty Ltd

using osu.Framework.Graphics.Sprites;
using osu.Game.Beatmaps.Gimmicks;

namespace osu.Game.Rulesets.Osu.Skinning.Default
{
    public partial class CirclePiece
    {
        private Sprite discSprite = null!;
        private SplitTextureSprite? splitDisc;

        /// <summary>
        /// Patchsu (0012): shows the disc split green/red for a required-key circle (see <see cref="RequiredKeyVisuals"/>).
        /// </summary>
        internal void UpdateRequiredKey(HitObjectRequiredKey key)
        {
            if (RequiredKeyVisuals.Apply(key, discSprite, discSprite.Texture, ref splitDisc) is SplitTextureSprite created)
            {
                created.Depth = 1;
                AddInternal(created);
            }
        }
    }
}
