// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Graphics.Containers;
using osu.Game.Overlays;
using osu.Game.Overlays.Mods;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Screens.Edit.Gimmicks
{
    /// <summary>
    /// Patchsu (0012): mod select overlay for choosing mods forced by a gimmick section.
    /// Uses a local <see cref="ModSelectOverlay.SelectedMods"/> bindable and filters to the osu! mods supported per section.
    /// </summary>
    public partial class GimmickModSelectOverlay : UserModSelectOverlay
    {
        public GimmickModSelectOverlay()
            : base(OverlayColourScheme.Aquamarine)
        {
            IsValidMod = IsSupportedMod;
        }

        public static bool IsSupportedMod(Mod mod)
            => mod.Acronym is "HD" or "TC" or "HR" or "FL" or "SG" or "AL" or "OE" or "CC" or "ME" or "HS" or "MH" or "DT" or "NC" or "HT" or "DC" or "WU" or "WD"
               || IsExtraMod(mod.Acronym);

        /// <summary>
        /// Mods stored in <see cref="Beatmaps.Gimmicks.GimmickSection.Mods"/>. The osu! ruleset's <c>OsuGimmickMods</c> forces them.
        /// </summary>
        public static bool IsExtraMod(string acronym) => extra_mods.Contains(acronym);

        private static readonly HashSet<string> extra_mods = new HashSet<string>
        {
            "MR",
            "TR", "WG", "SI", "GR", "DF",
            "EZ", "BL", "SO", "RX", "AP", "NF",
            "BR", "NS", "BM", "MG", "RP", "DP", "AD", "FR", "SY", "MU", "BU", "AS",
            // 0500 (Ritsu mods), when built in.
            "DY", "RS", "SL", "SA", "SP",
        };

        [BackgroundDependencyLoader]
        private void load()
        {
            Header.Title = "Force mods";
            Header.Description = "Choose mods forced on players during this section.";
        }

        public override VisibilityContainer CreateFooterContent() => new GimmickModSelectFooterContent(this)
        {
            Beatmap = { BindTarget = Beatmap },
            ActiveMods = { BindTarget = ActiveMods },
            Ruleset = { BindTarget = Ruleset },
        };

        private partial class GimmickModSelectFooterContent : ModSelectFooterContent
        {
            protected override bool ShowModEffects => false;

            public GimmickModSelectFooterContent(ModSelectOverlay overlay)
                : base(overlay)
            {
            }
        }
    }
}
