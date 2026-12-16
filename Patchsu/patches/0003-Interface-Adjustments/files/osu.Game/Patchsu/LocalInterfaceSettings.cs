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
        /// Whether the break skip button needs two presses in quick succession to skip.
        /// </summary>
        public static Bindable<bool> GetDoublePressBreakSkip() => PatchsuSettings.Current.GetBindable(@"Interface", @"DoublePressBreakSkip", true);

        /// <summary>
        /// Whether the toolbar music button mutes on right-click and ducks on middle-click, instead of the other way around.
        /// </summary>
        public static Bindable<bool> GetSwapMusicButtonClicks() => PatchsuSettings.Current.GetBindable(@"Interface", @"SwapMusicButtonClicks", false);

        /// <summary>
        /// The music volume saved when the toolbar music button muted it, or 0 when the button is not holding a mute.
        /// </summary>
        public static Bindable<double> GetMusicVolumeBeforeMute() => PatchsuSettings.Current.GetBindable(@"Interface", @"MusicVolumeBeforeMute", 0.0);

        [BackgroundDependencyLoader]
        private void load()
        {
            Children = new Drawable[]
            {
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = @"Allow skipping breaks longer than 3 seconds",
                    HintText = @"Shows the skip button in long breaks during solo plays and replays. Skipping leaves 3 seconds of pause anyway.",
                    Current = GetSkipBreaks(),
                }),
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = @"Press twice to skip breaks",
                    HintText = @"The break skip button only skips after two quick presses or clicks.",
                    Current = GetDoublePressBreakSkip(),
                }),
                new SettingsItemV2(new FormCheckBox
                {
                    Caption = @"Swap middle and right click on the music button",
                    HintText = @"Default: middle-click mutes the music, right-click muffles it. This'll invert that",
                    Current = GetSwapMusicButtonClicks(),
                }),
            };
        }
    }
}
