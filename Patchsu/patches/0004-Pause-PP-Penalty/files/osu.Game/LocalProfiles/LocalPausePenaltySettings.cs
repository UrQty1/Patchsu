//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Localisation;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays.Settings;
using osu.Game.Patchsu;

namespace osu.Game.LocalProfiles
{
    /// <summary>
    /// Settings → Patchsu → "Patch 4. Pause PP penalty".
    /// </summary>
    public partial class LocalPausePenaltySettings : PatchSettingsSubsection
    {
        public override int PatchNumber => 4;

        protected override string Summary => @"Pause PP penalty";

        public override IEnumerable<LocalisableString> FilterTerms => base.FilterTerms.Concat(new LocalisableString[] { @"pause", @"pp", @"performance", @"ritsu" });

        [Resolved]
        private LocalProfileManager manager { get; set; } = null!;

        [BackgroundDependencyLoader]
        private void load()
        {
            Children = new Drawable[]
            {
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = @"Reduce PP for pauses",
                    HintText = @"Every pause during a play reduces its PP by 7% (compounding), on every beatmap, ranked or not.",
                    Current = manager.PausePenalty,
                }),
            };
        }
    }
}
