//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Localisation;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays.Settings;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Patchsu
{
    /// <summary>
    /// Settings → Patchsu → "Patch 8. Mod compatability": lets normally incompatible mod combinations be used together,
    /// one toggle per combination.
    /// </summary>
    public partial class ModCompatibilitySettings : PatchSettingsSubsection
    {
        public override int PatchNumber => 8;

        protected override string Summary => @"Mod compatability";

        public override IEnumerable<LocalisableString> FilterTerms => base.FilterTerms.Concat(new LocalisableString[] { @"mod", @"incompatible", @"compatible", @"compatibility", @"combination" });

        [BackgroundDependencyLoader]
        private void load()
        {
            Children = ModCompatibilityOverrides.All.Select(o => new SettingsItemV2(new FormCheckBox
            {
                Caption = o.Name,
                HintText = o.Description,
                Current = o.GetSetting(),
            })
            {
                Keywords = o.Keywords,
            }).ToArray();
        }
    }
}
