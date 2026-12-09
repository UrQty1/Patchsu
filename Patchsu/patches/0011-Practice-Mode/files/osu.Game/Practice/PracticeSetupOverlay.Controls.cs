// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Globalization;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Input.Bindings;
using osu.Game.Overlays;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Mods;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;

namespace osu.Game.Practice
{
    public partial class PracticeSetupOverlay
    {
        /// <summary>
        /// Parses Practice setup time input: <c>mm:ss:fff</c>, <c>mm:ss.fff</c>, <c>m:ss</c>, plain milliseconds,
        /// or osu! editor timestamps like <c>01:12:448 (1,2,3) - </c>.
        /// When <paramref name="allowHours"/> is true (target duration), also accepts <c>h:mm:ss</c>.
        /// When <paramref name="bareNumberIsSeconds"/> is true, bare numbers are interpreted as seconds instead of milliseconds.
        /// Rejects negative values and out-of-range minutes/seconds (e.g. <c>1:-5</c>, <c>1:92</c>).
        /// </summary>
        internal static bool TryParseTimeMs(string? raw, out double ms, bool allowHours = false, bool bareNumberIsSeconds = false)
        {
            ms = 0;
            if (string.IsNullOrWhiteSpace(raw))
                return false;

            string trimmed = raw.Trim();

            if (!trimmed.Contains(':'))
            {
                if (!double.TryParse(trimmed, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double plain)
                    || !double.IsFinite(plain)
                    || plain < 0)
                    return false;

                double scaled = bareNumberIsSeconds ? plain * 1000.0 : plain;
                if (!double.IsFinite(scaled) || scaled < 0)
                    return false;

                ms = scaled;
                return true;
            }

            if (allowHours)
            {
                string[] parts = trimmed.Split(':');

                if (parts.Length == 3)
                {
                    if (int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int hours)
                        && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int minutes)
                        && double.TryParse(parts[2], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double seconds)
                        && minutes < 60
                        && double.IsFinite(seconds)
                        && seconds >= 0
                        && seconds < 60)
                    {
                        double total = (hours * 3600.0 + minutes * 60.0 + seconds) * 1000.0;
                        if (double.IsFinite(total) && total >= 0)
                        {
                            ms = total;
                            return true;
                        }
                    }

                    return false;
                }
            }

            try
            {
                if (!EditorTimestampParser.TryParse(trimmed, out TimeSpan? parsedTime, out _) || parsedTime == null)
                    return false;

                double totalMs = parsedTime.Value.TotalMilliseconds;
                if (!double.IsFinite(totalMs) || totalMs < 0)
                    return false;

                ms = totalMs;
                return true;
            }
            catch (OverflowException)
            {
                return false;
            }
        }

        internal readonly record struct KiaiOption(int Index, string Label)
        {
            public override string ToString() => Label;
        }

        internal sealed partial class ClockDisplayControl : OsuClickableContainer
        {
            public Action<string>? OnTimeCommitted;
            public Func<string>? GetInitialEditText;

            private Container hoverLayer = null!;
            private OsuSpriteText clockText = null!;
            private ClockTextBox inputTextBox = null!;
            private bool isEditing;
            private bool showingHoverLayer;

            public bool IsEditing => isEditing;
            internal OsuTextBox InputTextBox => inputTextBox;

            public string Text
            {
                get => clockText.Text.ToString();
                set => clockText.Text = value;
            }

            public ClockDisplayControl()
                : base(HoverSampleSet.Button)
            {
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                RelativeSizeAxes = Axes.X;
                Height = 24;

                AddRangeInternal(new Drawable[]
                {
                    hoverLayer = new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Horizontal = -3 },
                        Child = new Container
                        {
                            RelativeSizeAxes = Axes.Both,
                            CornerRadius = 4,
                            Masking = true,
                            Child = new Box { RelativeSizeAxes = Axes.Both },
                        },
                        Alpha = 0,
                    },
                    clockText = new OsuSpriteText
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Font = OsuFont.Torus.With(size: 22, fixedWidth: true, weight: FontWeight.Light),
                        Spacing = new Vector2(-1.5f, 0),
                        Colour = Color4.White,
                        Text = @"00:00:000",
                    },
                    inputTextBox = new ClockTextBox
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        RelativeSizeAxes = Axes.X,
                        Height = 24,
                        Alpha = 0,
                        CommitOnFocusLost = false,
                        ReleaseFocusOnCommit = false,
                        SelectAllOnFocus = true,
                        OnCancelRequested = CancelEdit,
                    },
                });

                Action = BeginEdit;

                inputTextBox.OnCommit += (sender, _) =>
                {
                    if (!isEditing)
                        return;

                    string submitted = sender.Text;
                    endEdit();

                    if (inputTextBox.HasFocus)
                        GetContainingFocusManager()?.ChangeFocus(null);

                    OnTimeCommitted?.Invoke(submitted);
                };
            }

            public void BeginEdit()
            {
                if (isEditing)
                    return;

                isEditing = true;
                clockText.Alpha = 0;
                inputTextBox.Alpha = 1;
                inputTextBox.Text = GetInitialEditText?.Invoke() ?? Text;
                updateHoverLayer();

                Schedule(() =>
                {
                    if (!isEditing)
                        return;

                    GetContainingFocusManager()?.ChangeFocus(inputTextBox);
                    inputTextBox.SelectAll();
                });
            }

            public void CancelEdit()
            {
                if (!isEditing)
                    return;

                endEdit();

                if (inputTextBox.HasFocus)
                    GetContainingFocusManager()?.ChangeFocus(null);
            }

            private void endEdit()
            {
                isEditing = false;
                clockText.Alpha = 1;
                inputTextBox.Alpha = 0;
                updateHoverLayer();
            }

            protected override bool OnHover(HoverEvent e)
            {
                bool handled = base.OnHover(e);
                updateHoverLayer();
                return handled;
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                base.OnHoverLost(e);
                updateHoverLayer();
            }

            private void updateHoverLayer()
            {
                bool shouldShowHover = IsHovered && !isEditing;

                if (shouldShowHover != showingHoverLayer)
                {
                    hoverLayer.FadeTo(shouldShowHover ? 0.2f : 0, 200, Easing.OutQuint);
                    showingHoverLayer = shouldShowHover;
                }
            }

            private sealed partial class ClockTextBox : OsuTextBox, IKeyBindingHandler<GlobalAction>
            {
                public Action? OnCancelRequested;

                protected override float LeftRightPadding => 3;

                protected override float CaretWidth => 2;

                protected override FontUsage Font => OsuFont.Torus.With(size: 22, fixedWidth: true, weight: FontWeight.Light);

                public ClockTextBox()
                {
                    CornerRadius = 4;
                    TextContainer.Height = 0.9f;
                    TextFlow.Spacing = new Vector2(-1.5f, 0);
                }

                protected override void OnFocusLost(FocusLostEvent e)
                {
                    base.OnFocusLost(e);
                    OnCancelRequested?.Invoke();
                }

                protected override bool OnKeyDown(KeyDownEvent e)
                {
                    if (e.Key == Key.Escape)
                    {
                        OnCancelRequested?.Invoke();
                        return true;
                    }

                    return base.OnKeyDown(e);
                }

                public bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
                {
                    if (e.Action == GlobalAction.Back)
                    {
                        OnCancelRequested?.Invoke();
                        return true;
                    }

                    return false;
                }

                public void OnReleased(KeyBindingReleaseEvent<GlobalAction> e)
                {
                }
            }
        }

        private sealed partial class SectionTimeFormTextBox : FormTextBox, IHasContextMenu
        {
            public Action<int>? OnNudgeRequested { get; init; }
            public Action? OnResetRequested { get; init; }
            public Action? OnBringToPlayheadRequested { get; init; }
            public Action? OnMoveToSectionRequested { get; init; }

            public MenuItem[] ContextMenuItems => new MenuItem[]
            {
                new OsuMenuItem(@"Reset", MenuItemType.Standard, () => OnResetRequested?.Invoke()),
                new OsuMenuItem(@"Bring to playhead", MenuItemType.Standard, () => OnBringToPlayheadRequested?.Invoke()),
                new OsuMenuItem(@"Move to section", MenuItemType.Standard, () => OnMoveToSectionRequested?.Invoke()),
            };

            internal override InnerTextBox CreateTextBox() => new SectionTimeInnerTextBox
            {
                OnNudgeRequested = dir => OnNudgeRequested?.Invoke(dir),
            };

            private sealed partial class SectionTimeInnerTextBox : InnerTextBox
            {
                public Action<int>? OnNudgeRequested { get; init; }

                public override bool OnPressed(KeyBindingPressEvent<PlatformAction> e)
                {
                    if (e.Action is PlatformAction.MoveBackwardWord or PlatformAction.MoveForwardWord
                        && GetContainingInputManager()?.CurrentState.Keyboard.ControlPressed == true)
                    {
                        OnNudgeRequested?.Invoke(e.Action == PlatformAction.MoveBackwardWord ? -1 : 1);
                        return true;
                    }

                    return base.OnPressed(e);
                }

                protected override bool OnKeyDown(KeyDownEvent e)
                {
                    if (e.ControlPressed && !e.ShiftPressed && !e.AltPressed && (e.Key == Key.Left || e.Key == Key.Right))
                    {
                        OnNudgeRequested?.Invoke(e.Key == Key.Left ? -1 : 1);
                        return true;
                    }

                    return base.OnKeyDown(e);
                }
            }
        }

        private sealed partial class FooterSummaryRow : FillFlowContainer, IHasTooltip
        {
            public readonly TruncatingSpriteText FormulaText;
            public readonly OsuSpriteText EqualsText;
            public readonly OsuSpriteText TotalText;
            public readonly OsuSpriteText RateText;

            public string FullSummaryText { get; set; } = string.Empty;

            public bool IsFormulaTruncated => FormulaText.IsTruncated;

            public LocalisableString TooltipText => IsFormulaTruncated ? FullSummaryText : default(LocalisableString);

            public override bool HandlePositionalInput => IsFormulaTruncated;

            public FooterSummaryRow(OverlayColourProvider colourProvider)
            {
                RelativeSizeAxes = Axes.X;
                AutoSizeAxes = Axes.Y;
                Direction = FillDirection.Horizontal;

                Children = new Drawable[]
                {
                    FormulaText = new TruncatingSpriteText
                    {
                        Font = OsuFont.Style.Body,
                        Colour = colourProvider.Content2,
                        ShowTooltip = false,
                    },
                    EqualsText = new OsuSpriteText
                    {
                        Font = OsuFont.Style.Body,
                        Colour = colourProvider.Content2,
                        Text = @" = ",
                    },
                    TotalText = new OsuSpriteText
                    {
                        Font = OsuFont.Style.Body.With(weight: FontWeight.Bold),
                        Colour = Color4.White,
                    },
                    RateText = new OsuSpriteText
                    {
                        Font = OsuFont.Style.Body,
                        Colour = colourProvider.Content2,
                        Alpha = 0,
                    },
                };
            }

            protected override void UpdateAfterChildren()
            {
                base.UpdateAfterChildren();

                float available = DrawWidth;
                if (available <= 1)
                    return;

                float suffixWidth = EqualsText.DrawWidth
                                    + TotalText.DrawWidth
                                    + (RateText.Alpha > 0 ? RateText.DrawWidth : 0);
                float maxFormula = Math.Max(40f, available - suffixWidth);

                if (Math.Abs(FormulaText.MaxWidth - maxFormula) > 0.25f)
                    FormulaText.MaxWidth = maxFormula;
            }
        }

        /// <summary>
        /// Caption-less <see cref="FormNumberBox"/> so it lines up with the check boxes next to it; the placeholder explains it.
        /// Text that doesn't parse is cleared on commit.
        /// </summary>
        private partial class EndSkipTextBox : FormNumberBox
        {
            protected override void LoadComplete()
            {
                base.LoadComplete();

                CaptionContainer.Hide();
                OnCommit += (_, _) =>
                {
                    string text = Current.Value?.Trim() ?? string.Empty;

                    if (text.Length > 0 && !ModPractice.TryParseEndSkip(text, out _))
                        Current.Value = string.Empty;
                };
            }
        }
    }
}
