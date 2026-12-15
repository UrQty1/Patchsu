//Created for Patchsu. Not affiliated with ppy Pty Ltd

using osu.Framework.Graphics.Sprites;

namespace osu.Game.Graphics
{
    public static partial class OsuIcon
    {
        // Ritsu mod icons (embedded in osu.Game: Textures/Icons/Mods/ritsu-*.png).
        public static IconUsage ModPitchAdjust { get; } = FromTexture(@"Mods/ritsu-pitch-adjust");
        public static IconUsage ModHitSounder { get; } = FromTexture(@"Mods/ritsu-hit-sounder");
        public static IconUsage ModStreamline { get; } = FromTexture(@"Mods/ritsu-streamline");
        public static IconUsage ModNoSliding { get; } = FromTexture(@"Mods/ritsu-no-sliding");
        public static IconUsage ModDecoyCircles { get; } = FromTexture(@"Mods/ritsu-decoy-circles");
        public static IconUsage ModReversedSliders { get; } = FromTexture(@"Mods/ritsu-reversed-sliders");
        public static IconUsage ModOneEye { get; } = FromTexture(@"Mods/ritsu-one-eye");
        public static IconUsage ModSpacingAdjust { get; } = FromTexture(@"Mods/ritsu-spacing-adjust");
        public static IconUsage ModSpacingOvertime { get; } = FromTexture(@"Mods/ritsu-spacing-overtime");
        public static IconUsage ModCircleGeneration { get; } = FromTexture(@"Mods/ritsu-circle-generation");
        public static IconUsage ModMissChallenge { get; } = FromTexture(@"Mods/ritsu-miss-challenge");
    }
}
