//Created for Patchsu. Not affiliated with ppy Pty Ltd

using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.LocalProfiles;
using osu.Game.Screens.Play;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Skinning.Components
{
    /// <summary>
    /// Patchsu: pause counter for the skin layout editor (taken from the Ritsu client).
    ///
    /// Shows how many times the current play was paused (every pause), and by default turns red as soon as there is one.
    /// With Settings → Patchsu "Reduce PP for pauses" on, every pause costs 7% of the play's PP (compounding,
    /// see <see cref="LocalPausePenalty"/>), except pauses before the first hit object, in breaks or after the last hit object.
    /// "Show PP penalty" shows what the pauses that cost PP take off, so it is visible during gameplay and not only on the results screen.
    ///
    /// Pauses are recorded on <c>ScoreInfo.Pauses</c> by <c>SubmittingPlayer.Pause()</c>; this only reads them.
    /// Without gameplay (the skin editor itself) there is no <see cref="GameplayState"/> and the count shows 0.
    /// </summary>
    [SkinComponentGroup(@"Pause reduction patch")]
    public partial class PauseCountCounter : CompositeDrawable, ISerialisableDrawable
    {
        public bool UsesFixedAnchor { get; set; }

        [SettingSource("Show label", "Show the small \"PAUSES\" header above the count.")]
        public Bindable<bool> ShowLabel { get; } = new BindableBool(true);

        [SettingSource("Label text", "What the header above the count reads.")]
        public Bindable<string> LabelText { get; } = new Bindable<string>(@"PAUSES");

        [SettingSource("Highlight when paused", "Turn the count red once at least one pause has been used.")]
        public Bindable<bool> HighlightWhenPaused { get; } = new BindableBool(true);

        [SettingSource("Show PP penalty", "Show how much PP the pauses cost (\"-7%\") next to the count, while \"Reduce PP for pauses\" is on.")]
        public Bindable<bool> ShowPenalty { get; } = new BindableBool();

        [Resolved(canBeNull: true)]
        private GameplayState? gameplayState { get; set; }

        [Resolved]
        private OsuColour colours { get; set; } = null!;

        private OsuSpriteText label = null!;
        private InnerCounter counter = null!;
        private OsuSpriteText penalty = null!;

        private int lastRecorded = -1;
        private int lastCount = -1;
        private int penalisedCount;
        private bool lastPenaltyEnabled;

        public PauseCountCounter()
        {
            AutoSizeAxes = Axes.Both;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            InternalChild = new FillFlowContainer
            {
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(0, 1),
                Children = new Drawable[]
                {
                    label = new OsuSpriteText
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                        Font = OsuFont.Torus.With(size: 12, weight: FontWeight.SemiBold),
                    },
                    new FillFlowContainer
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                        AutoSizeAxes = Axes.Both,
                        Direction = FillDirection.Horizontal,
                        Spacing = new Vector2(4, 0),
                        Children = new Drawable[]
                        {
                            counter = new InnerCounter
                            {
                                Anchor = Anchor.BottomLeft,
                                Origin = Anchor.BottomLeft,
                            },
                            penalty = new OsuSpriteText
                            {
                                Anchor = Anchor.BottomLeft,
                                Origin = Anchor.BottomLeft,
                                Font = OsuFont.Torus.With(size: 12, weight: FontWeight.SemiBold),
                                Margin = new MarginPadding { Bottom = 3 },
                            },
                        },
                    },
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            ShowLabel.BindValueChanged(v => label.Alpha = v.NewValue ? 1 : 0, true);
            LabelText.BindValueChanged(t => label.Text = t.NewValue.ToUpperInvariant(), true);
            HighlightWhenPaused.BindValueChanged(_ => updateColour(), true);
            ShowPenalty.BindValueChanged(_ => updatePenalty(), true);

            updateCount();
        }

        protected override void Update()
        {
            base.Update();
            updateCount();
        }

        private void updateCount()
        {
            var pauses = gameplayState?.Score.ScoreInfo.Pauses;
            int recorded = pauses?.Count ?? 0;

            if (recorded == lastRecorded && LocalPausePenalty.Enabled == lastPenaltyEnabled)
                return;

            int count = recorded;
            bool newPause = count > lastCount && lastCount >= 0;

            penalisedCount = recorded == 0 || !LocalPausePenalty.Enabled ? 0 : LocalPausePenalty.CountPenalisedPauses(pauses!, gameplayState!.Beatmap);

            lastRecorded = recorded;
            lastCount = count;
            lastPenaltyEnabled = LocalPausePenalty.Enabled;
            counter.Current.Value = count;

            // A short pop on every new pause, so the eye catches it.
            if (newPause)
                counter.ScaleTo(1.25f, 60, Easing.OutQuint).Then().ScaleTo(1f, 300, Easing.OutQuint);

            updateColour();
            updatePenalty();
        }

        private void updateColour()
        {
            bool highlight = HighlightWhenPaused.Value && lastCount > 0;
            counter.FadeColour(highlight ? colours.Red1 : Color4.White, 150, Easing.OutQuint);
        }

        private void updatePenalty()
        {
            bool show = ShowPenalty.Value && LocalPausePenalty.Enabled && penalisedCount > 0;

            penalty.Alpha = show ? 1 : 0;
            penalty.Colour = colours.Red1;

            if (show)
                penalty.Text = $@"-{LocalPausePenalty.TotalPercentLost(penalisedCount):0.#}%";
        }

        private partial class InnerCounter : RollingCounter<int>
        {
            protected override double RollingDuration => 250;

            protected override OsuSpriteText CreateSpriteText() => new OsuSpriteText
            {
                Font = OsuFont.Torus.With(size: 20, weight: FontWeight.SemiBold, fixedWidth: true),
            };
        }
    }
}
