//Patched for Patchsu

using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Localisation;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays.Settings;

namespace osu.Game.LocalPriority
{
    /// <summary>
    /// Settings → Patchsu → "Patch 501. Random V2".
    /// </summary>
    public partial class RandomV2Settings : PatchSettingsSubsection
    {
        public override int PatchNumber => 501;

        protected override string Summary => @"Random V2";

        public override IEnumerable<LocalisableString> FilterTerms => base.FilterTerms.Concat(new LocalisableString[] { @"random", @"rdv2", @"seed", @"retry" });

        /// <summary>
        /// Whether a retry within 10 seconds of the first hit object keeps the rolled seed and patterns.
        /// </summary>
        public static Bindable<bool> GetKeepSeedOnEarlyRetry() => PatchsuSettings.Current.GetBindable(@"RandomV2", @"KeepSeedOnEarlyRetry", true);

        [BackgroundDependencyLoader]
        private void load()
        {
            Child = new SettingsItemV2(new FormCheckBox
            {
                Caption = @"Keep seed on early retry",
                HintText = @"Retrying within 10 seconds of the first note keeps the same seed and patterns. Later retries roll new ones, except ""Retry same seed"".",
                Current = GetKeepSeedOnEarlyRetry(),
            });
        }
    }
}
