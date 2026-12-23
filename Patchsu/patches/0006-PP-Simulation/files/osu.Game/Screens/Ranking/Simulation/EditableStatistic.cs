//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using osu.Framework.Allocation;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Screens.Ranking.Expanded.Accuracy;
using osu.Game.Screens.Ranking.Expanded.Statistics;
using osu.Game.Utils;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;

namespace osu.Game.Screens.Ranking.Simulation
{
    /// <summary>
    /// Patchsu: a results screen statistic that can be typed into.
    /// It shows the results screen's own rolling counter (same font, format and roll); clicking it (or Tab) swaps in a text box until focus leaves.
    /// </summary>
    public partial class EditableStatistic : StatisticDisplay, IHasTooltip
    {
        /// <summary>
        /// Called with the text on every keystroke.
        /// </summary>
        public Action<string>? Typed;

        /// <summary>
        /// The value the counter rolls to.
        /// </summary>
        public Func<double> Value = () => 0;

        /// <summary>
        /// The text put into the box when editing starts.
        /// </summary>
        public Func<string> EditText = () => string.Empty;

        /// <summary>
        /// Text after the counter, like the results screen's "/123" maximums.
        /// </summary>
        public Func<string?>? SuffixText;

        /// <summary>
        /// Shows the value like the results screen's accuracy ("98.76%", not rounded up), and allows decimals.
        /// </summary>
        public bool IsAccuracy { get; init; }

        public bool AllowDecimal { get; init; }

        public Color4? HeaderColour { get; init; }

        public LocalisableString TooltipText { get; set; }

        public SimulationNumberBox Box { get; private set; } = null!;

        private Drawable display = null!;
        private Drawable counterDrawable = null!;
        private OsuSpriteText? suffix;
        private Drawable? extra;

        private Action<double> setCounter = null!;
        private bool appeared;
        private bool updatingText;
        private long lastCounterLayoutId = -1;
        private float lastBoxTextTop = float.NaN;

        public EditableStatistic(LocalisableString header)
            : base(header)
        {
        }

        /// <summary>
        /// Something shown after the counter (like the combo's "PERFECT").
        /// </summary>
        public Drawable? Extra
        {
            init => extra = value;
        }

        protected override Drawable CreateContent()
        {
            Drawable counter;

            if (IsAccuracy)
            {
                var accuracyCounter = new AccuracyCounter { Anchor = Anchor.TopCentre, Origin = Anchor.TopCentre };
                setCounter = v => accuracyCounter.Current.Value = v;
                counter = accuracyCounter;
            }
            else
            {
                var intCounter = new StatisticCounter { Anchor = Anchor.TopCentre, Origin = Anchor.TopCentre };
                setCounter = v => intCounter.Current.Value = (int)Math.Round(v, MidpointRounding.AwayFromZero);
                counter = intCounter;
            }

            // laid out like CounterStatistic / ComboStatistic.
            var counterFlow = new FillFlowContainer
            {
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Child = counterDrawable = counter,
            };

            if (SuffixText != null)
            {
                counterFlow.Add(suffix = new OsuSpriteText
                {
                    Anchor = Anchor.BottomCentre,
                    Origin = Anchor.BottomCentre,
                    Font = OsuFont.Torus.With(size: 12, fixedWidth: true),
                    Spacing = new Vector2(-2, 0),
                });
            }

            if (extra != null)
            {
                counterFlow.Anchor = counterFlow.Origin = Anchor.CentreLeft;
                extra.Anchor = extra.Origin = Anchor.CentreLeft;

                display = new FillFlowContainer
                {
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(10, 0),
                    Children = new[] { counterFlow, extra },
                };
            }
            else
                display = counterFlow;

            // only the number hides behind the box (the "/max" and PERFECT stay visible), and it stays laid out so nothing moves.
            display.AlwaysPresent = true;
            counter.AlwaysPresent = true;

            return new Container
            {
                AutoSizeAxes = Axes.Both,
                Children = new[]
                {
                    display,
                    Box = new SimulationNumberBox(AllowDecimal || IsAccuracy)
                    {
                        // positioned in Update so its text sits exactly on the counter's text.
                        Anchor = Anchor.TopLeft,
                        Origin = Anchor.TopLeft,
                        BypassAutoSizeAxes = Axes.Both,
                        Alpha = 0,
                        AlwaysPresent = true,
                    },
                }
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (HeaderColour != null)
                HeaderText.Colour = HeaderColour.Value;

            Box.Current.BindValueChanged(text =>
            {
                if (updatingText || !Box.HasFocus)
                    return;

                Typed?.Invoke(text.NewValue);
            });

            Box.Focused = () =>
            {
                SetText(EditText());
                Box.Alpha = 1;
                counterDrawable.Alpha = 0;
            };

            Box.FocusLost = () =>
            {
                Box.Alpha = 0;
                counterDrawable.Alpha = 1;

                if (suffix != null && suffix.Margin.Left != 0)
                    suffix.Margin = default;

                Refresh();
            };

            Refresh();
        }

        protected override void Update()
        {
            base.Update();

            long counterLayoutId = counterDrawable.InvalidationID;
            float boxTextTop = Box.TextTop;

            if (Box.HasFocus || counterLayoutId != lastCounterLayoutId || boxTextTop != lastBoxTextTop)
            {
                lastCounterLayoutId = counterLayoutId;
                lastBoxTextTop = boxTextTop;

                // the typed number starts exactly where the counter's number starts (and grows to the right).
                var counterTopLeft = counterDrawable.ToSpaceOfOtherDrawable(Vector2.Zero, Box.Parent!);
                Box.X = counterTopLeft.X - Box.TextLeft;
                Box.Y = counterTopLeft.Y - boxTextTop;
            }

            // the box (and a typed number longer than the counter's) pushes the "/max" along instead of covering it.
            if (Box.HasFocus && suffix != null)
            {
                float push = Math.Max(0, Box.TextWidth - counterDrawable.DrawWidth) + Box.TextLeft;

                if (suffix.Margin.Left != push)
                    suffix.Margin = new MarginPadding { Left = push };
            }
        }

        protected override bool OnClick(ClickEvent e)
        {
            // anywhere on the statistic (like the "/max" part) starts editing too.
            if (!Box.HasFocus && !Box.Current.Disabled)
                GetContainingFocusManager()?.ChangeFocus(Box);

            return true;
        }

        public override void Appear()
        {
            base.Appear();

            appeared = true;
            Refresh();
        }

        /// <summary>
        /// Rolls the counter to the current value (once the statistic has appeared, like on the results screen).
        /// </summary>
        public void Refresh()
        {
            if (suffix != null)
                suffix.Text = SuffixText?.Invoke() ?? string.Empty;

            if (appeared)
                setCounter(Value());
        }

        /// <summary>
        /// Replaces the box's text without it counting as typing.
        /// </summary>
        public void SetText(string text)
        {
            if (Box.Text == text)
                return;

            updatingText = true;
            Box.Text = text;
            updatingText = false;
        }

        /// <summary>
        /// The results screen's accuracy counter (<see cref="AccuracyStatistic"/>'s).
        /// </summary>
        private partial class AccuracyCounter : RollingCounter<double>
        {
            protected override double RollingDuration => AccuracyCircle.ACCURACY_TRANSFORM_DURATION / 2;
            protected override Easing RollingEasing => Easing.OutQuad;

            protected override LocalisableString FormatCount(double count) => count.FormatAccuracy();

            protected override OsuSpriteText CreateSpriteText() => base.CreateSpriteText().With(s =>
            {
                s.Font = OsuFont.Torus.With(size: 20, fixedWidth: true);
                s.Spacing = new Vector2(-2, 0);
            });
        }
    }

    /// <summary>
    /// Patchsu: the text box of an <see cref="EditableStatistic"/>, in the results screen's number font. It sizes itself to its text.
    /// </summary>
    public partial class SimulationNumberBox : OsuTextBox
    {
        private readonly bool allowDecimal;
        private readonly float fontSize;

        /// <summary>
        /// Optional maximum width to keep the box inside resized Results V2 cells.
        /// </summary>
        public float? MaxWidth { get; set; }

        /// <summary>
        /// Called when Tab (or Shift+Tab) is pressed, with +1 or -1.
        /// </summary>
        public Action<SimulationNumberBox, int>? TabPressed;

        public Action? Focused;

        public Action? FocusLost;

        /// <summary>
        /// Where the text starts, from the top of the box.
        /// </summary>
        public float TextTop => (DrawHeight - TextContainer.DrawHeight) / 2;

        /// <summary>
        /// Where the text starts, from the left of the box.
        /// </summary>
        public float TextLeft => LeftRightPadding;

        /// <summary>
        /// The width of the typed text.
        /// </summary>
        public float TextWidth => measure.DrawWidth;

        private OsuSpriteText measure = null!;
        private float lastMeasureWidth = -1;
        private float? lastMaxWidth;

        public SimulationNumberBox(bool allowDecimal = false, float fontSize = 20)
        {
            this.allowDecimal = allowDecimal;
            this.fontSize = fontSize;

            DrawBorder = false;
            Height = fontSize + 2;
            TextContainer.Height = fontSize / (fontSize + 2);
            CornerRadius = 4;
            LengthLimit = 9;
            SelectAllOnFocus = true;
            CommitOnFocusLost = true;
            // "Decimal" only accepts the system locale's separator, so decimals use plain text and CanAddCharacter does the filtering.
            InputProperties = new TextInputProperties(allowDecimal ? TextInputType.Text : TextInputType.Number, false);
            Width = 30;
        }

        protected override float LeftRightPadding => 4;

        protected override FontUsage Font => OsuFont.Torus.With(size: fontSize, fixedWidth: true);

        protected override bool CanAddCharacter(char character) => char.IsAsciiDigit(character) || (allowDecimal && (character == '.' || character == ','));

        [BackgroundDependencyLoader]
        private void load()
        {
            BackgroundUnfocused = Color4.Black.Opacity(0);
            BackgroundFocused = Color4.Black.Opacity(0.35f);
            BackgroundCommit = Color4.White.Opacity(0.2f);

            TextFlow.Spacing = new Vector2(-2, 0);

            AddInternal(measure = new OsuSpriteText
            {
                Font = Font,
                Spacing = new Vector2(-2, 0),
                Alpha = 0,
                AlwaysPresent = true,
                BypassAutoSizeAxes = Axes.Both,
            });

            Current.BindValueChanged(t => measure.Text = string.IsNullOrEmpty(t.NewValue) ? "0" : t.NewValue, true);
        }

        protected override void Update()
        {
            base.Update();

            float measureWidth = measure.DrawWidth;
            float? maxWidth = MaxWidth;

            if (measureWidth != lastMeasureWidth || maxWidth != lastMaxWidth)
            {
                lastMeasureWidth = measureWidth;
                lastMaxWidth = maxWidth;
                float targetWidth = measureWidth + LeftRightPadding * 2;
                Width = maxWidth.HasValue ? Math.Min(targetWidth, Math.Max(20, maxWidth.Value)) : targetWidth;
            }
        }

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            if (e.Key == Key.Tab && TabPressed != null)
            {
                TabPressed(this, e.ShiftPressed ? -1 : 1);
                return true;
            }

            return base.OnKeyDown(e);
        }

        protected override void OnFocus(FocusEvent e)
        {
            // the text is set before the base selects all of it.
            Focused?.Invoke();
            base.OnFocus(e);
        }

        protected override void OnFocusLost(FocusLostEvent e)
        {
            base.OnFocusLost(e);
            FocusLost?.Invoke();
        }
    }
}
