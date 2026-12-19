//Created for Patchsu. Not affiliated with ppy Pty Ltd
using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Effects;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Extensions;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Input.Bindings;
using osu.Game.Overlays;
using osu.Game.Overlays.Notifications;
using osu.Game.Rulesets;
using Newtonsoft.Json;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.LocalProfiles
{
    /// <summary>
    /// A Speedrun profile's goal and time: PP and / or an estimated global rank to reach, timed by how long the profile was active.
    /// </summary>
    public class LocalSpeedrun
    {
        /// <summary>
        /// The ruleset whose PP counts (the one selected when the profile was made).
        /// </summary>
        public string Ruleset { get; set; } = @"osu";

        public double? TargetPP { get; set; }

        /// <summary>
        /// Estimated global rank to reach.
        /// </summary>
        public int? TargetRank { get; set; }

        /// <summary>
        /// How long the profile was active so far (IGT), in seconds; the final IGT once <see cref="Completed"/>.
        /// </summary>
        public double Seconds { get; set; }

        /// <summary>
        /// When the run started (for RTA, which keeps ticking even while another profile is active or the game is closed).
        /// </summary>
        public DateTimeOffset? Started { get; set; }

        /// <summary>
        /// Final RTA time in seconds once <see cref="Completed"/>, or null while running (live RTA comes from <see cref="Started"/>) or for older runs.
        /// </summary>
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public double? RtaSeconds { get; set; }

        /// <summary>
        /// When the run ended (goal reached, or <see cref="Failed"/>), or null while the run goes on.
        /// </summary>
        public DateTimeOffset? Completed { get; set; }

        /// <summary>
        /// The run was ended by hand (its timer clicked) before the goal was reached.
        /// </summary>
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool Failed { get; set; }

        public LocalSpeedrun Clone() => (LocalSpeedrun)MemberwiseClone();

        /// <summary>
        /// Real time elapsed since the run started, or the saved final RTA once ended.
        /// Falls back to <paramref name="profileCreated"/> for runs started before <see cref="Started"/> existed,
        /// and to <see cref="Seconds"/> for older completed runs without <see cref="RtaSeconds"/>.
        /// </summary>
        public double GetRtaSeconds(DateTimeOffset? profileCreated = null, DateTimeOffset? now = null)
        {
            if (Completed != null)
                return RtaSeconds ?? Seconds;

            DateTimeOffset? start = Started ?? profileCreated;
            if (start is not DateTimeOffset s)
                return Seconds;

            return Math.Max(0, ((now ?? DateTimeOffset.Now) - s).TotalSeconds);
        }

        /// <summary>
        /// Whether a PP total reaches every goal that is set. PP counts as shown on the profile page (whole numbers).
        /// </summary>
        public bool IsReachedBy(double pp)
        {
            if (TargetPP == null && TargetRank == null)
                return false;

            if (TargetPP is double targetPP && Math.Round(pp) < targetPP)
                return false;

            if (TargetRank is int targetRank && (pp <= 0 || !(LocalProfilePolicy.EstimateGlobalRank(Ruleset, pp) <= targetRank)))
                return false;

            return true;
        }

        /// <summary>
        /// "#10,000 • 8,550pp": the goal, with the other half estimated (the rank for a PP goal, the PP for a rank goal).
        /// </summary>
        public string DescribeGoal() => DescribeGoal(Ruleset, TargetPP, TargetRank);

        /// <summary>
        /// The PP the goal needs: the PP goal, or the PP estimated for a rank goal.
        /// </summary>
        public double? GoalPP => TargetPP ?? (TargetRank is int r ? LocalProfilePolicy.EstimatePPForRank(Ruleset, r) : null);

        public static string DescribeGoal(string ruleset, double? targetPP, int? targetRank)
        {
            int? rank = targetRank ?? (targetPP is double p && p > 0 ? LocalProfilePolicy.EstimateGlobalRank(ruleset, p) : null);
            double? pp = targetPP ?? (targetRank is int r ? LocalProfilePolicy.EstimatePPForRank(ruleset, r) : null);

            string ppText = pp is double ppValue ? $@"{ppValue:N0}pp" : string.Empty;
            string rankText = rank is int rankValue ? $@"#{rankValue:N0}" : string.Empty;
            return ppText.Length > 0 && rankText.Length > 0 ? $@"{rankText} • {ppText}" : ppText + rankText;
        }

        /// <summary>
        /// Speedrun-timer style: "4:07.32", "1:04:07.32".
        /// </summary>
        public static string FormatTime(double seconds)
        {
            long centiseconds = (long)Math.Floor(Math.Max(0, seconds) * 100);
            return FormatCentiseconds(centiseconds);
        }

        public static string FormatCentiseconds(long centiseconds)
        {
            long totalSeconds = centiseconds / 100;
            long hours = totalSeconds / 3600;
            long minutes = totalSeconds / 60 % 60;
            long secs = totalSeconds % 60;
            long cs = centiseconds % 100;

            return hours > 0
                ? $@"{hours}:{minutes:00}:{secs:00}.{cs:00}"
                : $@"{minutes}:{secs:00}.{cs:00}";
        }
    }

    /// <summary>
    /// The small window in the middle of the profile page after "New 'Speedrun' profile": the run's goal (PP and / or estimated rank).
    /// The profile is made once a goal is confirmed; cancelling makes nothing.
    /// </summary>
    public partial class LocalSpeedrunGoalWindow : VisibilityContainer, IKeyBindingHandler<GlobalAction>
    {
        private readonly RulesetInfo ruleset;
        private readonly Action<LocalSpeedrun> start;

        private Container panel = null!;
        private OsuTextFlowContainer description = null!;
        private GoalTextBox goalBox = null!;
        private OsuSpriteText estimate = null!;
        private OsuSpriteText error = null!;

        private bool rankAvailable => LocalProfilePolicy.HasRankEstimate(ruleset.ShortName);

        /// <summary>
        /// Opens the speedrun goal window on top of everything (used from the profile switcher, outside the profile page).
        /// </summary>
        internal static void Open(IOverlayManager? overlays, LocalProfileManager manager, RulesetInfo? ruleset, Action? hideOthers = null)
        {
            if (overlays == null || ruleset == null)
                return;

            hideOthers?.Invoke();

            var host = new StandaloneOverlay(ruleset, goal =>
            {
                var created = manager.CreateSpeedrunProfile(goal);
                manager.Switch(created.Id);
            });
            host.registration = overlays.RegisterBlockingOverlay(host);
            host.Show();
        }

        private partial class StandaloneOverlay : OverlayContainer
        {
            [Cached]
            private OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Purple);

            internal IDisposable? registration;
            private bool wasShown;
            private readonly LocalSpeedrunGoalWindow window;

            public StandaloneOverlay(RulesetInfo ruleset, Action<LocalSpeedrun> start)
            {
                RelativeSizeAxes = Axes.Both;
                Child = window = new LocalSpeedrunGoalWindow(ruleset, start)
                {
                    State = { Value = Visibility.Visible },
                };
                window.State.BindValueChanged(s =>
                {
                    if (s.OldValue == Visibility.Visible && s.NewValue == Visibility.Hidden)
                        Hide();
                });
            }

            protected override void PopIn()
            {
                wasShown = true;
                this.FadeIn();
            }

            protected override void PopOut()
            {
                if (!wasShown)
                    return;

                wasShown = false;
                window.Hide();
                Scheduler.AddDelayed(() => registration?.Dispose(), 200);
            }
        }

        public LocalSpeedrunGoalWindow(RulesetInfo ruleset, Action<LocalSpeedrun> start)
        {
            this.ruleset = ruleset;
            this.start = start;

            RelativeSizeAxes = Axes.Both;
        }

        [BackgroundDependencyLoader]
        private void load(OverlayColourProvider colourProvider, OsuColour colours)
        {
            Children = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = Color4.Black.Opacity(0.5f),
                },
                panel = new Container
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Width = 380,
                    AutoSizeAxes = Axes.Y,
                    Masking = true,
                    CornerRadius = 10,
                    EdgeEffect = new EdgeEffectParameters
                    {
                        Type = EdgeEffectType.Shadow,
                        Colour = Color4.Black.Opacity(0.4f),
                        Radius = 16,
                    },
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = colourProvider.Background4,
                        },
                        new FillFlowContainer
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Direction = FillDirection.Vertical,
                            Padding = new MarginPadding(20),
                            Spacing = new Vector2(0, 10),
                            Children = new Drawable[]
                            {
                                new FillFlowContainer
                                {
                                    AutoSizeAxes = Axes.Both,
                                    Direction = FillDirection.Horizontal,
                                    Spacing = new Vector2(8, 0),
                                    Children = new Drawable[]
                                    {
                                        new SpriteIcon
                                        {
                                            Anchor = Anchor.CentreLeft,
                                            Origin = Anchor.CentreLeft,
                                            Icon = OsuIcon.ModClassic,
                                            Size = new Vector2(28),
                                        },
                                        new OsuSpriteText
                                        {
                                            Anchor = Anchor.CentreLeft,
                                            Origin = Anchor.CentreLeft,
                                            Text = @"New 'Speedrun' profile",
                                            Font = OsuFont.GetFont(size: 18, weight: FontWeight.Bold),
                                        },
                                    },
                                },
                                description = new OsuTextFlowContainer(t => t.Font = OsuFont.GetFont(size: 12))
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Alpha = 0.75f,
                                },
                                field(rankAvailable ? @"PP, or #rank" : $@"PP ({ruleset.Name})", goalBox = new GoalTextBox
                                {
                                    RelativeSizeAxes = Axes.X,
                                    PlaceholderText = rankAvailable ? @"1000 or #10000" : @"1000",
                                }),
                                // One fixed-height line under the box, so the window never resizes while typing: the typed goal with its
                                // estimated other half ("#10,000 • 8,550pp"), "#NaN • NaNpp" while there's no valid goal, or the error
                                // in its place after a failed start.
                                new Container
                                {
                                    RelativeSizeAxes = Axes.X,
                                    Height = 18,
                                    Children = new Drawable[]
                                    {
                                        estimate = new OsuSpriteText
                                        {
                                            Anchor = Anchor.Centre,
                                            Origin = Anchor.Centre,
                                            Font = OsuFont.GetFont(size: 14, weight: FontWeight.SemiBold),
                                            Colour = colourProvider.Content2,
                                        },
                                        error = new OsuSpriteText
                                        {
                                            Anchor = Anchor.Centre,
                                            Origin = Anchor.Centre,
                                            Font = OsuFont.GetFont(size: 12, weight: FontWeight.SemiBold),
                                            Colour = colours.Red1,
                                            Alpha = 0,
                                        },
                                    },
                                },
                                new GridContainer
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    ColumnDimensions = new[]
                                    {
                                        new Dimension(),
                                        new Dimension(GridSizeMode.Absolute, 10),
                                        new Dimension(),
                                    },
                                    RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
                                    Content = new[]
                                    {
                                        new Drawable[]
                                        {
                                            new RoundedButton
                                            {
                                                RelativeSizeAxes = Axes.X,
                                                Text = @"Start the run",
                                                Action = tryStart,
                                            },
                                            Empty(),
                                            new RoundedButton
                                            {
                                                RelativeSizeAxes = Axes.X,
                                                Text = @"Cancel",
                                                BackgroundColour = colours.Gray5,
                                                Action = Hide,
                                            },
                                        },
                                    },
                                },
                            },
                        },
                    },
                },
            };

            description.AddText(@"Set a goal. RTA counts continuously until the goal is reached; IGT counts only while this profile is ");
            description.AddText(@"active", t => t.Font = OsuFont.GetFont(size: 12, weight: FontWeight.Bold));
            description.AddText(@".");

            goalBox.OnCommit += (_, _) => tryStart();
            goalBox.Current.BindValueChanged(_ => updateEstimate(), true);
        }

        private void updateEstimate()
        {
            estimate.Text = tryParseGoal(out double? pp, out int? rank, out _)
                ? LocalSpeedrun.DescribeGoal(ruleset.ShortName, pp, rank)
                : rankAvailable ? @"#NaN • NaNpp" : @"NaNpp";

            // Typing again replaces a shown error with the estimate.
            error.FadeOut(100);
            estimate.FadeIn(100);
        }

        private static Drawable field(string label, Drawable control) => new FillFlowContainer
        {
            RelativeSizeAxes = Axes.X,
            AutoSizeAxes = Axes.Y,
            Direction = FillDirection.Vertical,
            Spacing = new Vector2(0, 4),
            Children = new[]
            {
                new OsuSpriteText
                {
                    Text = label,
                    Font = OsuFont.GetFont(size: 12, weight: FontWeight.SemiBold),
                },
                control,
            },
        };

        private bool started;

        private void tryStart()
        {
            if (started)
                return;

            if (!tryParseGoal(out double? pp, out int? rank, out string? problem))
            {
                showError(problem);
                return;
            }

            started = true;

            start(new LocalSpeedrun
            {
                Ruleset = ruleset.ShortName,
                TargetPP = pp,
                TargetRank = rank,
            });

            Hide();
        }

        /// <summary>
        /// One goal: a number is PP, "#" and a number is an estimated global rank (PP and rank go hand in hand anyway).
        /// </summary>
        private bool tryParseGoal(out double? pp, out int? rank, [NotNullWhen(false)] out string? problem)
        {
            string text = goalBox.Text.Trim();
            bool isRank = text.StartsWith('#');
            string number = isRank ? text[1..] : text;

            pp = null;
            rank = null;
            problem = null;

            if (text.Length == 0)
                problem = rankAvailable ? @"Type in PP, or a rank after a #." : @"Type in the PP to reach.";
            else if (isRank && !rankAvailable)
                problem = @"The rank isn't estimated for this ruleset.";
            else if (number.Length == 0 || !number.All(char.IsAsciiDigit))
                problem = isRank ? @"Type the rank as #10000." : @"PP must be a whole number.";
            else if (isRank)
            {
                if (int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out int value) && value >= 1)
                    rank = value;
                else
                    problem = @"Rank must be #1 or lower.";
            }
            else
            {
                if (double.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out double value) && value > 0)
                    pp = value;
                else
                    problem = @"PP must be a number above 0.";
            }

            return problem == null;
        }

        private void showError(string text)
        {
            error.Text = text;
            error.FadeIn(100);
            estimate.FadeOut(100);
            panel.Shake();
        }

        protected override void PopIn()
        {
            this.FadeIn(150, Easing.OutQuint);
            panel.ScaleTo(0.9f).ScaleTo(1, 400, Easing.OutElasticHalf);
            Schedule(() => GetContainingFocusManager()?.ChangeFocus(goalBox));
        }

        protected override void PopOut()
        {
            this.FadeOut(150, Easing.OutQuint).Expire();
        }

        // Everything behind the window waits until it is closed.
        protected override bool OnMouseDown(MouseDownEvent e) => true;

        protected override bool OnScroll(ScrollEvent e) => true;

        protected override bool OnHover(HoverEvent e) => true;

        protected override bool OnClick(ClickEvent e)
        {
            // A click next to the window cancels it.
            if (!panel.ReceivePositionalInputAt(e.ScreenSpaceMousePosition))
                Hide();

            return true;
        }

        public bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
        {
            if (e.Repeat || State.Value != Visibility.Visible)
                return false;

            if (e.Action == GlobalAction.Back)
            {
                Hide();
                return true;
            }

            return false;
        }

        public void OnReleased(KeyBindingReleaseEvent<GlobalAction> e)
        {
        }

        /// <summary>
        /// Digits, and "#" for a rank.
        /// </summary>
        private partial class GoalTextBox : OsuTextBox
        {
            protected override bool CanAddCharacter(char character) => char.IsAsciiDigit(character) || character == '#';

            // The typed goal (and the placeholder) sit in the middle of the box and grow out from it evenly.
            protected override void LoadComplete()
            {
                base.LoadComplete();

                TextContainer.Anchor = Anchor.Centre;
                TextContainer.Origin = Anchor.Centre;
            }

            protected override void UpdateAfterChildren()
            {
                base.UpdateAfterChildren();

                // The framework keeps the text a padding's width in from the left edge (and scrolls it for long text, which
                // a goal never is); centred, that would push it off the middle.
                TextContainer.X = 0;
            }
        }
    }

    /// <summary>
    /// A Speedrun profile's timer on its page ("1:04:07.32"): fixed-width digits like the dying profiles' countdown, with a little room
    /// around each ":". Only the parts that changed are updated. Clicking it ends a running run (<see cref="StopAction"/>).
    /// </summary>
    public partial class LocalSpeedrunTimeDisplay : FillFlowContainer, IHasTooltip
    {
        /// <summary>
        /// Ends the run when the timer is clicked; null while the run isn't going.
        /// </summary>
        public Action? StopAction;

        /// <summary>
        /// Short label shown in the hover tooltip (e.g. "RTA" or "IGT").
        /// </summary>
        public string? TimerLabel { get; init; }

        public LocalisableString TooltipText => StopAction != null
            ? (TimerLabel != null ? $@"{TimerLabel} • Click to end the run" : @"Click to end the run")
            : (TimerLabel ?? string.Empty);

        protected override bool OnClick(ClickEvent e)
        {
            if (StopAction == null)
                return false;

            StopAction();
            return true;
        }

        private readonly OsuSpriteText hours;
        private readonly OsuSpriteText hoursColon;
        private readonly OsuSpriteText minutes;
        private readonly OsuSpriteText seconds;
        private readonly OsuSpriteText centiseconds;

        private long shown = -1;
        private long shownSeconds = -1;

        /// <summary>
        /// The time as shown.
        /// </summary>
        public string Text => shown < 0 ? string.Empty : LocalSpeedrun.FormatCentiseconds(shown);

        public LocalSpeedrunTimeDisplay(float fontSize = 40, FontWeight weight = FontWeight.Bold)
        {
            float scale = fontSize / 40f;
            float spacing = -4f * scale;
            float colonMargin = 4f * scale;

            AutoSizeAxes = Axes.Both;
            Direction = FillDirection.Horizontal;
            // The same spacing as between the characters inside each part, so only the ":" get their extra room.
            Spacing = new Vector2(spacing, 0);

            Children = new Drawable[]
            {
                hours = part(fontSize, weight, spacing),
                hoursColon = part(fontSize, weight, spacing, @":", colonMargin),
                minutes = part(fontSize, weight, spacing),
                part(fontSize, weight, spacing, @":", colonMargin),
                seconds = part(fontSize, weight, spacing),
                part(fontSize, weight, spacing, @"."),
                centiseconds = part(fontSize, weight, spacing),
            };
        }

        private static OsuSpriteText part(float fontSize, FontWeight weight, float spacing, string text = @"", float margin = 0) => new OsuSpriteText
        {
            Text = text,
            Margin = new MarginPadding { Horizontal = margin },
            Font = OsuFont.GetFont(size: fontSize, weight: weight, fixedWidth: true),
            // Fixed-width digits (so the numbers don't jiggle), pulled a little closer together.
            Spacing = new Vector2(spacing, 0),
        };

        public void SetTime(long totalCentiseconds)
        {
            if (totalCentiseconds == shown)
                return;

            shown = totalCentiseconds;

            long totalSeconds = totalCentiseconds / 100;

            if (totalSeconds != shownSeconds)
            {
                shownSeconds = totalSeconds;
                long h = totalSeconds / 3600;

                hours.Alpha = hoursColon.Alpha = h > 0 ? 1 : 0;
                hours.Text = h.ToString(CultureInfo.InvariantCulture);
                minutes.Text = h > 0 ? $@"{totalSeconds / 60 % 60:00}" : $@"{totalSeconds / 60 % 60}";
                seconds.Text = $@"{totalSeconds % 60:00}";
            }

            centiseconds.Text = $@"{totalCentiseconds % 100:00}";
        }
    }

    /// <summary>
    /// "DONE!": a Speedrun profile reached its goal, or "FAILED... :(": its run was ended by hand (big classic icon, the final time below).
    /// </summary>
    public partial class LocalSpeedrunCompletedNotification : SimpleNotification
    {
        private readonly string message;
        private readonly int animationDelay;

        public override string PopInSampleName { get; }

        /// <summary>
        /// The line under the title ("You've completed the run in 4:07.32!").
        /// </summary>
        public override LocalisableString Text
        {
            get => message;
            set { }
        }

        public LocalSpeedrunCompletedNotification(double seconds)
            : this(false, $@"You've completed the run in {LocalSpeedrun.FormatTime(seconds)}!")
        {
        }

        /// <summary>
        /// The run was ended by hand. <paramref name="ppShort"/>: how much PP the goal still needed, null if it couldn't be calculated.
        /// </summary>
        public static LocalSpeedrunCompletedNotification Failed(double seconds, double? ppShort) => new LocalSpeedrunCompletedNotification(true,
            ppShort is double pp
                ? $@"You stopped your run after {LocalSpeedrun.FormatTime(seconds)}, being {pp:N0}pp short of your goal"
                : $@"You stopped your run after {LocalSpeedrun.FormatTime(seconds)}");

        private LocalSpeedrunCompletedNotification(bool failed, string message)
        {
            this.message = message;

            Icon = OsuIcon.ModClassic;
            IconDrawable.Size = new Vector2(30);

            TextFlow.TextAnchor = Anchor.TopCentre;

            if (LocalProfileBehaviourSettings.GetCustomSpeedrunResultEffects().Value)
            {
                animationDelay = failed ? 200 : 70;
                PopInSampleName = failed ? @"UI/notification-speedrun-failed" : @"UI/notification-speedrun-done";
                ((OsuTextFlowContainer)TextFlow).AddArbitraryDrawable(new ResultTitle(this, failed));
            }
            else
            {
                PopInSampleName = base.PopInSampleName;
                TextFlow.AddText(failed ? @"FAILED..." : @"DONE!", t => t.Font = OsuFont.GetFont(size: 20, weight: FontWeight.Bold));
            }

            TextFlow.NewLine();
            TextFlow.AddText(message, t => t.Font = OsuFont.GetFont(size: 12, weight: FontWeight.Medium));
        }

        private double startTime;

        protected override void LoadComplete()
        {
            base.LoadComplete();
            // Match the leading silence in the corresponding sample.
            startTime = Time.Current + animationDelay;
        }

        private partial class ResultTitle : CompositeDrawable
        {
            private readonly LocalSpeedrunCompletedNotification notification;
            private readonly bool failed;
            private readonly Container<OsuSpriteText> letters;

            public ResultTitle(LocalSpeedrunCompletedNotification notification, bool failed)
            {
                this.notification = notification;
                this.failed = failed;

                // Keep the title's layout bounds fixed while its contents move.
                Height = 26;
                InternalChild = letters = new Container<OsuSpriteText>
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    RelativeSizeAxes = Axes.Both,
                };

                foreach (char c in failed ? @"FAILED... :(" : @"DONE!")
                {
                    letters.Add(new OsuSpriteText
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.Centre,
                        Text = c.ToString(),
                        Font = OsuFont.GetFont(size: 20, weight: FontWeight.Bold),
                    });
                }
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                foreach (var letter in letters)
                {
                    letter.X = Width + letter.Width / 2;
                    Width += letter.Width;
                }

                if (failed)
                {
                    using (BeginAbsoluteSequence(notification.startTime))
                        animateFailure();
                }
                else
                    OnUpdate += animateSuccess;
            }

            private void animateFailure()
            {
                letters.Colour = ColourInfo.GradientVertical(Colour4.FromHex(@"FFD0C4"), Colour4.FromHex(@"FF798C"));

                // Tip on the low chord in notification-speedrun-failed.wav.
                letters.Delay(1000).RotateTo(4, 150, Easing.In).MoveToY(1.5f, 150, Easing.In);
                foreach (var letter in letters)
                    letter.Delay(1000).RotateTo(Random.Shared.NextSingle() * 14 - 7, 150, Easing.In);
            }

            private void animateSuccess(Drawable _)
            {
                // Peak on each attack in notification-speedrun-done.wav (ms after the lead-in).
                ReadOnlySpan<int> peaks = [63, 136, 193, 274, 337];
                double elapsed = Math.Max(0, Time.Current - notification.startTime);
                bool settled = elapsed >= 750 && !notification.IsInToastTray;
                const float saturation = 0.48f;
                float hue = (float)(elapsed % 6500 / 6500);
                var right = Colour4.FromHSV(hue, saturation, 1);

                for (int i = letters.Count - 1; i >= 0; i--)
                {
                    var letter = letters[i];

                    // The first letter peaks 133 ms into the slide-in.
                    float sincePeak = (float)(elapsed - peaks[i]);
                    float wave = settled ? 0 : 1.2f * MathF.Sin((float)(elapsed / 310) - i * 0.85f);
                    letter.Y = sincePeak < 0
                        ? -3.5f * smoothStep(1 + sincePeak / peaks[0])
                        : float.Lerp(-3.5f, wave, smoothStep(sincePeak / 220));

                    // Neighbouring glyphs share a colour stop, including across the narrow exclamation mark.
                    hue += letter.Width / Width * 0.85f;
                    var left = Colour4.FromHSV(hue % 1, saturation, 1);
                    letter.Colour = ColourInfo.GradientHorizontal(left, right);
                    right = left;
                }

                if (settled)
                    OnUpdate -= animateSuccess;

                static float smoothStep(float t)
                {
                    t = Math.Clamp(t, 0, 1);
                    return t * t * (3 - 2 * t);
                }
            }
        }
    }
}
