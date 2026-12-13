// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Beatmaps.Gimmicks;
using osuTK.Graphics;

namespace osu.Game.Rulesets.Osu.Skinning.Default
{
    public partial class MainCirclePiece
    {
        private bool requiredKeyAccentBound;
        private HitObjectRequiredKey activeRequiredKey;

        private void updateRequiredKeyVisuals()
        {
            if (!requiredKeyAccentBound)
            {
                requiredKeyAccentBound = true;
                accentColour.BindValueChanged(_ => applyRequiredKeyColours());
            }

            activeRequiredKey = RequiredKeyVisuals.GetRequiredKey(drawableObject);
            circle.UpdateRequiredKey(activeRequiredKey);
            applyRequiredKeyColours();
        }

        private void applyRequiredKeyColours()
        {
            if (activeRequiredKey == HitObjectRequiredKey.None)
            {
                circle.Colour = accentColour.Value;
                glow.Colour = accentColour.Value;
                explode.Colour = accentColour.Value;
                return;
            }

            circle.Colour = Color4.White;
            glow.Colour = RequiredKeyVisuals.AllowedGreen;
            explode.Colour = RequiredKeyVisuals.AllowedGreen;
        }
    }
}
