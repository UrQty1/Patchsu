//Created for Patchsu. Not affiliated with ppy Pty Ltd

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
        protected bool IsSilentFakeNote => HitObject?.IsSilentFakeNote == true || ParentHitObject?.HitObject?.IsSilentFakeNote == true;

        protected bool CheckFakeNoteResult(bool userTriggered, double timeOffset)
        {
            if (!HitObject.IsFakeNote)
                return false;

            if (!userTriggered && timeOffset >= 0)
                ApplyMaxResult();

            return true;
        }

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
