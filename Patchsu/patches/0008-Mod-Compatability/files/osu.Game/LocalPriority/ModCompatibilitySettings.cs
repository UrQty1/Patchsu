// Patched for fun and personal needs. I suggest playing osu!lazer instead of this client. All modifications are done with AI from personal interest.
// Peppy openly stated that he does not like using AI and we completely respect it. I only do it for research purposes and to see what features I would love in lazer.
// To use it you'll need to compile it on your PC using provided .sh / .cmd files.
// This client modification does not break any osu! rules or terms of service and do not conflict with osu! rules for account banning
// However, I do not take any liablity if your account will be banned for accessing beatmap, leaderboard and metadata downloading
// Use responsibly and preferably local-only.

using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Localisation;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays.Settings;
using osu.Game.Rulesets.Mods;

namespace osu.Game.LocalPriority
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
