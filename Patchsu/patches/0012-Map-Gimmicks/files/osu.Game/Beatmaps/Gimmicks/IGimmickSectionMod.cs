// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Beatmaps.Gimmicks
{
    /// <summary>
    /// Patchsu (0012): a mod forced by <see cref="GimmickSection.Mods"/>, limited to its sections.
    /// Unlike selected mods, the player applies its <see cref="Rulesets.Mods.IApplicableToPlayer"/> and <see cref="Rulesets.Mods.IApplicableToHUD"/> from the gimmick mods.
    /// </summary>
    public interface IGimmickSectionMod
    {
    }
}
