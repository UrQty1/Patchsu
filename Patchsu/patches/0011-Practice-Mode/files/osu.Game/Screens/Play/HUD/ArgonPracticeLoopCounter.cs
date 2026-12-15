//Created for Patchsu. Not affiliated with ppy Pty Ltd

using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Localisation.SkinComponents;
using osu.Game.Skinning;
using osuTK;

namespace osu.Game.Screens.Play.HUD
{
    [SkinComponentGroup(@"Practice")]
    public partial class ArgonPracticeLoopCounter : PracticeLoopCounter
    {
        [SettingSource("Wireframe opacity", "Controls the opacity of the wireframes behind the digits.")]
        public BindableFloat WireframeOpacity { get; } = new BindableFloat(0.25f)
        {
            Precision = 0.01f,
            MinValue = 0,
            MaxValue = 1,
        };

        [SettingSource(typeof(SkinnableComponentStrings), nameof(SkinnableComponentStrings.ShowLabel))]
        public Bindable<bool> ShowLabel { get; } = new BindableBool(true);

        private LoopPair section = null!;
        private LoopPair total = null!;

        protected override Drawable CreateContent() => new FillFlowContainer
        {
            AutoSizeAxes = Axes.Both,
            Direction = FillDirection.Horizontal,
            Spacing = new Vector2(12, 0),
            Children = new Drawable[]
            {
                section = new LoopPair(@"SECTION", WireframeOpacity, ShowLabel),
                total = new LoopPair(@"TOTAL", WireframeOpacity, ShowLabel),
            },
        };

        protected override void UpdateLayout(PracticeLoopCounterMode mode)
        {
            section.Alpha = mode != PracticeLoopCounterMode.Total ? 1 : 0;
            total.Alpha = mode != PracticeLoopCounterMode.Section ? 1 : 0;
        }

        protected override void UpdateValues(int sectionDone, int sectionAmount, int loopsDone, int loopsTotal)
        {
            section.Set(sectionDone, sectionAmount);
            total.Set(loopsDone, loopsTotal);
        }

        /// <summary>
        /// "done x total" in argon counter digits, with the "x" scaled down and centred between them.
        /// </summary>
        private partial class LoopPair : FillFlowContainer
        {
            private readonly string labelText;
            private readonly IBindable<float> wireframeOpacity;
            private readonly IBindable<bool> showLabel;

            private OsuSpriteText label = null!;
            private ArgonCounterTextComponent done = null!;
            private ArgonCounterTextComponent amount = null!;

            private int shownDone = -1, shownAmount = -1;

            public LoopPair(string labelText, IBindable<float> wireframeOpacity, IBindable<bool> showLabel)
            {
                this.labelText = labelText;
                this.wireframeOpacity = wireframeOpacity.GetBoundCopy();
                this.showLabel = showLabel.GetBoundCopy();

                AutoSizeAxes = Axes.Both;
                Direction = FillDirection.Vertical;
            }

            [BackgroundDependencyLoader]
            private void load(OsuColour colours)
            {
                Children = new Drawable[]
                {
                    label = new OsuSpriteText
                    {
                        Text = labelText,
                        Font = OsuFont.Torus.With(size: 12, weight: FontWeight.Bold),
                        Colour = colours.Blue0,
                        Margin = new MarginPadding { Left = 2.5f },
                    },
                    new FillFlowContainer
                    {
                        AutoSizeAxes = Axes.Both,
                        Direction = FillDirection.Horizontal,
                        Children = new Drawable[]
                        {
                            done = createDigits(),
                            new ArgonCounterTextComponent(Anchor.TopLeft)
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Text = @"x",
                                Scale = new Vector2(0.58f),
                                Alpha = 0.85f,
                            },
                            amount = createDigits(),
                        },
                    },
                };
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();
                showLabel.BindValueChanged(s => label.Alpha = s.NewValue ? 1 : 0, true);
            }

            public void Set(int doneValue, int amountValue)
            {
                if (doneValue == shownDone && amountValue == shownAmount)
                    return;

                // Both sides keep the width of the total, so the counter doesn't move while counting up.
                if (amountValue != shownAmount)
                {
                    string template = new string('#', digits(amountValue));

                    if (template.Length != amount.WireframeTemplate.Length)
                        done.WireframeTemplate = amount.WireframeTemplate = template;

                    amount.Text = amountValue.ToString();
                }

                if (doneValue != shownDone)
                    done.Text = doneValue.ToString();

                shownDone = doneValue;
                shownAmount = amountValue;
            }

            private ArgonCounterTextComponent createDigits() => new ArgonCounterTextComponent(Anchor.TopLeft)
            {
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                WireframeOpacity = { BindTarget = wireframeOpacity },
            };

            private static int digits(int value)
            {
                int count = 1;
                while ((value /= 10) > 0)
                    count++;
                return count;
            }
        }
    }
}
