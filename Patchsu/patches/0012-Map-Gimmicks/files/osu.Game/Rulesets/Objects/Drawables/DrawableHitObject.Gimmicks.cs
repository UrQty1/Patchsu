// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using osu.Framework.Utils;
using osu.Game.Graphics;
using osu.Game.Rulesets.Objects.Types;
using osuTK.Graphics;

namespace osu.Game.Rulesets.Objects.Drawables
{
    public abstract partial class DrawableHitObject
    {
        protected Color4 GetComboColour()
        {
            if (!(HitObject is IHasComboInformation combo))
                return AccentColour.Value;

            Color4 colour = combo.GetComboColour(CurrentSkin);

            if (comboColourBrightness.Value != 0)
                colour = Interpolation.ValueAt(Math.Abs(comboColourBrightness.Value), colour, new HSPAColour(colour) { P = 0.6f }.ToColor4(), 0, 1);

            return colour;
        }
    }
}
