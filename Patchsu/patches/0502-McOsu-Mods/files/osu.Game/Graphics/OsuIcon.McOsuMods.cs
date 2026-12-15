//Created for Patchsu. Not affiliated with ppy Pty Ltd

using osu.Framework.Graphics.Sprites;

namespace osu.Game.Graphics
{
    public static partial class OsuIcon
    {
        // McOsu mod icons (embedded in osu.Game: Textures/Icons/Mods/mcosu-*.png).
        public static IconUsage ModClickControl { get; } = FromTexture(@"Mods/mcosu-click-control");
        public static IconUsage ModMafham { get; } = FromTexture(@"Mods/mcosu-mafham");
    }
}
