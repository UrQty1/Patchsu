// Patched for fun and personal needs. I suggest playing osu!lazer instead of this client. All modifications are done with AI from personal interest.
// Peppy openly stated that he does not like using AI and we completely respect it. I only do it for research purposes and to see what features I would love in lazer.
// To use it you'll need to compile it on your PC using provided .sh / .cmd files.
// This client modification does not break any osu! rules or terms of service and do not conflict with osu! rules for account banning
// However, I do not take any liablity if your account will be banned for accessing beatmap, leaderboard and metadata downloading
// Use responsibly and preferably local-only.

using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Localisation;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays.Settings;

namespace osu.Game.LocalPriority
{
    /// <summary>
    /// Settings → Patchsu → "Patch 3. Interface Improvements".
    /// </summary>
    public partial class LocalInterfaceSettings : PatchSettingsSubsection
    {
        public override int PatchNumber => 3;

        protected override string Summary => @"Interface Improvements";

        public override IEnumerable<LocalisableString> FilterTerms => base.FilterTerms.Concat(new LocalisableString[] { @"skip", @"break", @"music", @"mute", @"duck" });

        /// <summary>
        /// Whether solo plays and replays show a skip button in breaks that have more than 3 seconds left.
        /// </summary>
        public static Bindable<bool> GetSkipBreaks() => PatchsuSettings.Current.GetBindable(@"Interface", @"SkipBreaks", true);

        /// <summary>
        /// Whether the toolbar music button mutes on right-click and ducks on middle-click, instead of the other way around.
        /// </summary>
        public static Bindable<bool> GetSwapMusicButtonClicks() => PatchsuSettings.Current.GetBindable(@"Interface", @"SwapMusicButtonClicks", false);

        [BackgroundDependencyLoader]
        private void load()
        {
            Children = new Drawable[]
            {
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = @"Allow skipping breaks longer than 3 seconds",
                    HintText = @"Shows the skip button in breaks during solo plays and replays. Skipping leaves 3 seconds of the break.",
                    Current = GetSkipBreaks(),
                }),
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = @"Swap middle and right click on the music button",
                    HintText = @"By default, middle-clicking the toolbar music button mutes the music and right-clicking muffles it.",
                    Current = GetSwapMusicButtonClicks(),
                }),
            };
        }
    }
}
