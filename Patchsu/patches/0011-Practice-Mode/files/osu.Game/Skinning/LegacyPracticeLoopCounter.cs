//Created for Patchsu. Not affiliated with ppy Pty Ltd

using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Screens.Play.HUD;
using osuTK;

namespace osu.Game.Skinning
{
    [SkinComponentGroup(@"Practice")]
    public partial class LegacyPracticeLoopCounter : PracticeLoopCounter
    {
        private LoopPair section = null!;
        private LoopPair total = null!;

        public LegacyPracticeLoopCounter()
        {
            Anchor = Anchor.TopRight;
            Origin = Anchor.TopRight;

            Scale = new Vector2(0.96f);
        }

        protected override Drawable CreateContent() => new FillFlowContainer
        {
            AutoSizeAxes = Axes.Both,
            Direction = FillDirection.Horizontal,
            Spacing = new Vector2(24, 0),
            Children = new Drawable[]
            {
                section = new LoopPair(),
                total = new LoopPair(),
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
        /// "done x total" in the skin's score font, with the "x" scaled down and centred between them.
        /// </summary>
        private partial class LoopPair : FillFlowContainer
        {
            private readonly LegacySpriteText done;
            private readonly LegacySpriteText amount;

            private int shownDone = -1, shownAmount = -1;

            public LoopPair()
            {
                AutoSizeAxes = Axes.Both;
                Direction = FillDirection.Horizontal;

                Children = new Drawable[]
                {
                    done = createText(),
                    new LegacySpriteText(LegacyFont.Score)
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Text = @"x",
                        Scale = new Vector2(0.58f),
                        // score-x is drawn slightly low in its texture, lift it to the digits' centre.
                        Margin = new MarginPadding { Horizontal = 2, Bottom = 4 },
                    },
                    amount = createText(),
                };
            }

            public void Set(int doneValue, int amountValue)
            {
                if (doneValue != shownDone)
                    done.Text = (shownDone = doneValue).ToString();

                if (amountValue != shownAmount)
                    amount.Text = (shownAmount = amountValue).ToString();
            }

            private static LegacySpriteText createText() => new LegacySpriteText(LegacyFont.Score)
            {
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
            };
        }
    }
}
