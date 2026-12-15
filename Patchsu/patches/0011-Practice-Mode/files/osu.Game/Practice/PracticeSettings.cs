//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Localisation;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays.Settings;
using osu.Game.Patchsu;

namespace osu.Game.Practice
{
    /// <summary>
    /// Settings → Patchsu → "Patch 11. Practice mode".
    /// </summary>
    public partial class PracticeSettings : PatchSettingsSubsection
    {
        public override int PatchNumber => 11;

        protected override string Summary => @"Practice mode";

        public override IEnumerable<LocalisableString> FilterTerms => base.FilterTerms.Concat(new LocalisableString[] { @"practice", @"offset", @"sync" });

        [BackgroundDependencyLoader]
        private void load()
        {
            Children = new Drawable[]
            {
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = @"Sync [Practice] maps offset with their parent",
                    HintText = @"Changing the offset on a [Practice] difficulty also changes it on the difficulty it was made from. Changes on the original always reach its [Practice] difficulties.",
                    Current = PatchsuSettings.Current.GetBindable(PracticeScoreHelper.SETTINGS_SECTION, PracticeBeatmapSaver.SYNC_OFFSET_KEY, true),
                }),
            };
        }
    }
}
