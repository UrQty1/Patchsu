//Created for Patchsu. Not affiliated with ppy Pty Ltd
// Adapted from Modosu (Azuuryy), GPL-3.0. See LICENCE-Modosu-RandomV2.txt.

using System;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Localisation;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Overlays;

namespace osu.Game.Rulesets.Osu.Mods
{
    /// <summary>
    /// Title that starts a group of Random V2 settings ("Randomize": spacing and angles, "Patternize": patterns).
    /// It is drawn in the top margin of the group's first setting, so lazer's revert button stays next to that setting's label.
    /// </summary>
    public partial class SettingsSectionHeader : CompositeDrawable
    {
        public const float HEIGHT = 32;

        /// <summary>
        /// The first section sits right under the mod's name, so it needs less space above it.
        /// </summary>
        public const float FIRST_HEIGHT = 20;

        private readonly LocalisableString text;

        public SettingsSectionHeader(LocalisableString text, float height = HEIGHT)
        {
            this.text = text;
            RelativeSizeAxes = Axes.X;
            Height = height;
            Y = -height;
            Padding = new MarginPadding { Horizontal = SettingsPanel.CONTENT_MARGINS, Bottom = 6 };
        }

        /// <summary>
        /// Puts a header above <paramref name="setting"/>, which has to be the first setting of its group.
        /// </summary>
        public static void Attach(Drawable setting, Action<Drawable> addInternal, LocalisableString text, float height = HEIGHT)
        {
            setting.Margin = new MarginPadding { Top = height };
            addInternal(new SettingsSectionHeader(text, height));
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            InternalChild = new OsuSpriteText
            {
                Anchor = Anchor.BottomCentre,
                Origin = Anchor.BottomCentre,
                Text = text,
                Font = OsuFont.Torus.With(size: 24, weight: FontWeight.Bold),
            };
        }
    }
}
