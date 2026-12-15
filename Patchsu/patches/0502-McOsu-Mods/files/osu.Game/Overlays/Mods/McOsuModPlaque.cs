//Created for Patchsu. Not affiliated with ppy Pty Ltd

using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets.Mods;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Overlays.Mods
{
    /// <summary>
    /// The "from McOsu" plaque in the top-right corner of a mod panel (Patchsu patch 502), like patch 500's "from Modosu" one.
    /// </summary>
    public static class McOsuModPlaque
    {
        private static readonly Color4 mcosu_green = new Color4(140, 220, 110, 255);
        private static readonly Color4 mcosu_badge_active = new Color4(30, 60, 25, 255);

        private const double transition_duration = 150;

        public static void TryAttach(Mod mod, Container target, IBindable<bool> active)
        {
            if (mod is not IMcOsuMod)
                return;

            // The same white "M" circle as patch 500's "from Modosu" plaque.
            var icon = new Container
            {
                Size = new Vector2(9),
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                Children = new Drawable[]
                {
                    new Circle
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Color4.White,
                    },
                    new OsuSpriteText
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Colour = Color4.Black,
                        Text = "M",
                        Font = OsuFont.Default.With(size: 7, weight: FontWeight.Bold)
                    }
                }
            };

            var text = new OsuSpriteText
            {
                Text = "from McOsu",
                Font = OsuFont.Default.With(size: 9, weight: FontWeight.SemiBold),
                Colour = mcosu_green,
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
            };

            target.Add(new FillFlowContainer
            {
                Anchor = Anchor.TopRight,
                Origin = Anchor.TopRight,
                AutoSizeAxes = Axes.Both,
                Margin = new MarginPadding { Right = 6, Top = 5 },
                Shear = -OsuGame.SHEAR,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(3, 0),
                Children = new Drawable[] { icon, text },
            });

            // Bind to the panel's own Active: a GetBoundCopy() is only weakly referenced, gets garbage collected and the colour then stops following selection.
            active.BindValueChanged(_ => text.FadeColour(active.Value ? mcosu_badge_active : mcosu_green, transition_duration, Easing.OutQuint), true);
        }
    }
}
