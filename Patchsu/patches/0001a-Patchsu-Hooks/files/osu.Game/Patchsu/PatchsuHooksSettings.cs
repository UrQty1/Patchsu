//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Localisation;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays.Settings;

namespace osu.Game.Patchsu
{
    /// <summary>
    /// Settings → Patchsu → "Patch 1a. Patchsu Hooks".
    /// </summary>
    public partial class PatchsuHooksSettings : PatchSettingsSubsection
    {
        public override int PatchNumber => 1;

        protected override string PatchNumberLabel => @"1a";

        protected override string Summary => @"Patchsu Hooks";

        public override IEnumerable<LocalisableString> FilterTerms => base.FilterTerms.Concat(new LocalisableString[] { @"seasonal", @"christmas", @"intro", @"animation" });

        /// <summary>
        /// Whether to skip the seasonal intro (e.g. Christmas) and use the user's configured intro sequence instead.
        /// </summary>
        public static Bindable<bool> GetRevertSeasonalIntro() => PatchsuSettings.Current.GetBindable(@"PatchsuHooks", @"RevertSeasonalIntro", false);

        [BackgroundDependencyLoader]
        private void load()
        {
            Children = new Drawable[]
            {
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = @"Revert seasonal Intro",
                    HintText = @"Works on next launch",
                    Current = GetRevertSeasonalIntro(),
                }),
            };
        }
    }
}
