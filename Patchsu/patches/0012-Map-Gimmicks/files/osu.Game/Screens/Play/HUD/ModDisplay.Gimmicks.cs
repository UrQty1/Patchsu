// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Framework.Graphics;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Screens.Play.HUD
{
    public partial class ModDisplay
    {
        /// <summary>
        /// Patchsu (0012): pulses icons for mods that are about to activate or deactivate in an upcoming gimmick section.
        /// Pass null to restore all icons to full opacity.
        /// </summary>
        internal void SetTransitioningMods(IReadOnlySet<Mod>? transitioningMods)
        {
            foreach (var icon in iconsContainer)
            {
                icon.ClearTransforms(targetMember: nameof(Alpha));

                if (transitioningMods != null && icon.Mod is Mod mod && transitioningMods.Contains(mod))
                    icon.FadeTo(0.45f).Then().FadeTo(0.95f, 450, Easing.InOutSine).Then().FadeTo(0.45f, 450, Easing.InOutSine).Loop();
                else
                    icon.FadeTo(1, 150, Easing.OutQuint);
            }
        }
    }
}
