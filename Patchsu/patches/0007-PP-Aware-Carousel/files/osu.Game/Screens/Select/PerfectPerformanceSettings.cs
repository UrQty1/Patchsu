//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Localisation;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays.Settings;
using osu.Game.Patchsu;

namespace osu.Game.Screens.Select
{
    /// <summary>
    /// Settings → Patchsu → "Patch 7. PP aware beatmap carousel".
    /// </summary>
    public partial class PerfectPerformanceSettings : PatchSettingsSubsection
    {
        public override int PatchNumber => 7;

        protected override string Summary => @"PP aware beatmap carousel";

        /// <summary>
        /// This patch's section of PatchsuSettings.json (the PP slider's cap, "PP step" and "PP calc" in song select).
        /// </summary>
        public const string SECTION = @"PPAwareCarousel";

        public const string UNCAPPED = @"SongSelectPerformanceUncapped";

        public override IEnumerable<LocalisableString> FilterTerms => base.FilterTerms.Concat(new LocalisableString[] { @"pp", @"performance", @"perfect", @"song select", @"carousel" });

        [BackgroundDependencyLoader]
        private void load()
        {
            Children = new Drawable[]
            {
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = @"Remove the 1,000 pp cap of the PP slider",
                    HintText = @"When off, the PP slider goes up to 1,000 pp and maps above that are grouped as ""1,000+ pp"".",
                    Current = PatchsuSettings.Current.GetBindable(SECTION, UNCAPPED, false, UNCAPPED),
                })
                {
                    Keywords = new[] { @"uncap", @"limit", @"1000" }
                },
            };
        }
    }
}
