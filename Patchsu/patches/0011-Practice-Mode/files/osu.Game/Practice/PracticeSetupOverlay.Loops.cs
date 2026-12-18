//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Rulesets.Mods;
using osuTK;

namespace osu.Game.Practice
{
    public partial class PracticeSetupOverlay
    {
        internal enum StreamSmoothingMode
        {
            [System.ComponentModel.Description(@"Off")]
            Off,

            [System.ComponentModel.Description(@"Section start")]
            SectionStart,

            [System.ComponentModel.Description(@"Section end")]
            SectionEnd,

            [System.ComponentModel.Description(@"Both")]
            Both,
        }

        // Dropdown constructs its menu before object initialisers run. Limit the
        // menu itself so it never covers the button used to switch back.
        private partial class PracticeDropdown<T> : FormDropdown<T>
        {
            public PracticeDropdown()
            {
                Menu.MaxHeight = 178;
            }

            public void CloseMenu() => Menu.Close();
        }

        private readonly Bindable<ModPractice.MirrorMode> mirrorMode = new Bindable<ModPractice.MirrorMode>();
        private Container mirrorDropdownSlot = null!;
        private PracticeDropdown<ModPractice.MirrorMode> mirrorDropdown = null!;
        private readonly BindableInt smoothingStrength = new BindableInt(100) { MinValue = 0, MaxValue = 100 };
        private readonly Bindable<StreamSmoothingMode> streamSmoothingMode = new Bindable<StreamSmoothingMode>();
        private Container settingsPageContainer = null!;
        private SettingsPage sectionFields = null!;
        private SettingsPage loopFields = null!;
        private Container fadeInDropdownSlot = null!;
        private PracticeDropdown<ModPractice.PracticeFadeStyle> fadeInDropdown = null!;
        private Container streamSmoothingDropdownSlot = null!;
        private PracticeDropdown<StreamSmoothingMode> streamSmoothingDropdown = null!;
        private bool showingLoopFields;

        private partial class SettingsPage : FillFlowContainer
        {
            public bool Active = true;
            public override bool PropagatePositionalInputSubTree => Active && base.PropagatePositionalInputSubTree;
            public override bool PropagateNonPositionalInputSubTree => Active && base.PropagateNonPositionalInputSubTree;
        }

        private static StreamSmoothingMode toSmoothingMode(ModPractice.AdjustmentSide side) => side switch
        {
            ModPractice.AdjustmentSide.SectionEnd => StreamSmoothingMode.SectionEnd,
            ModPractice.AdjustmentSide.Both => StreamSmoothingMode.Both,
            _ => StreamSmoothingMode.SectionStart,
        };

        private static ModPractice.AdjustmentSide toAdjustmentSide(StreamSmoothingMode mode) => mode switch
        {
            StreamSmoothingMode.SectionEnd => ModPractice.AdjustmentSide.SectionEnd,
            StreamSmoothingMode.Both => ModPractice.AdjustmentSide.Both,
            _ => ModPractice.AdjustmentSide.SectionStart,
        };

        private void setLoopFieldsVisible(bool visible)
        {
            if (showingLoopFields == visible)
                return;

            kiaiDropdown.CloseMenu();
            fadeInDropdown.CloseMenu();
            mirrorDropdown.CloseMenu();
            streamSmoothingDropdown.CloseMenu();

            showingLoopFields = visible;
            var from = visible ? sectionFields : loopFields;
            var to = visible ? loopFields : sectionFields;
            float offset = visible ? 12 : -12;

            from.Active = false;
            to.Active = true;
            loopSettings.SetOpen(visible);
            from.FadeOut(90, Easing.OutQuint).MoveToX(-offset, 120, Easing.OutQuint);
            if (!to.IsPresent)
                to.X = offset;

            to.FadeIn(180, Easing.OutQuint).MoveToX(0, 180, Easing.OutQuint);
        }

        private void syncSmoothingControls(ModPractice.PracticePart part)
        {
            mirrorMode.Value = part.Mirror;
            smoothTransition.Value = part.BlendSeam;
            streamSmoothingMode.Value = part.BlendSeam ? toSmoothingMode(part.AdjustObjects) : StreamSmoothingMode.Off;

            if (smoothingStrength.Value != part.SmoothingStrength)
            {
                smoothingStrength.Disabled = false;
                smoothingStrength.Value = part.SmoothingStrength;
            }

            smoothingStrength.Disabled = !part.BlendSeam;
        }

        private void updateSmoothingMode()
        {
            if (updatingInputs || parts.Count == 0)
                return;

            var mode = streamSmoothingMode.Value;
            if (mode == StreamSmoothingMode.Off)
            {
                setTransition(activePartIndex, parts[activePartIndex] with { BlendSeam = false });
                return;
            }

            setTransition(activePartIndex, parts[activePartIndex] with
            {
                BlendSeam = true,
                AdjustObjects = toAdjustmentSide(mode),
            });
        }

        private void updateSmoothingStrength()
        {
            if (updatingInputs || parts.Count == 0)
                return;

            setTransition(activePartIndex, parts[activePartIndex] with
            {
                SmoothingStrength = smoothingStrength.Value,
            });
        }

        private partial class LoopSettingsButton : OsuButton
        {
            private readonly OsuSpriteText summary;
            private readonly SpriteIcon chevron;
            private (int, ModPractice.PracticeFadeStyle, bool, ModPractice.MirrorMode) previous;

            public LoopSettingsButton(PracticeSetupOverlay owner)
            {
                RelativeSizeAxes = Axes.X;
                Height = 54;
                BackgroundColour = owner.colourProvider.Background3;
                Action = () => owner.setLoopFieldsVisible(!owner.showingLoopFields);

                AddRange(new Drawable[]
                {
                    new SpriteIcon
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        X = 13,
                        Icon = FontAwesome.Solid.Cog,
                        Colour = owner.colourProvider.Highlight1,
                        Size = new Vector2(22),
                    },
                    new FillFlowContainer
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        X = 46,
                        Direction = FillDirection.Vertical,
                        AutoSizeAxes = Axes.Both,
                        Children = new Drawable[]
                        {
                            new OsuSpriteText { Text = @"Loop settings", Font = OsuFont.Default.With(size: 18) },
                            summary = new OsuSpriteText { Font = OsuFont.Default.With(size: 15), Colour = owner.colourProvider.Content2 },
                        },
                    },
                    chevron = new SpriteIcon
                    {
                        Anchor = Anchor.CentreRight,
                        Origin = Anchor.Centre,
                        X = -22,
                        Icon = FontAwesome.Solid.ChevronRight,
                        Size = new Vector2(14),
                    },
                });
            }

            public void SetOpen(bool open)
                => chevron.ScaleTo(open ? new Vector2(-1f, 1f) : Vector2.One, 300, Easing.OutQuint);

            public void UpdateSummary(int count, ModPractice.PracticeFadeStyle fade, bool smooth, ModPractice.MirrorMode mirror)
            {
                if (previous == (count, fade, smooth, mirror))
                    return;

                previous = (count, fade, smooth, mirror);
                string mode = mirror switch
                {
                    ModPractice.MirrorMode.Auto => smooth ? @"Smoothing + auto" : @"Auto mirror",
                    ModPractice.MirrorMode.Cycle => smooth ? @"Smoothing + cycle" : @"Cycle mirrors",
                    _ => smooth ? @"Transition smoothing" : string.Empty,
                };
                summary.Text = $@"{count}×  ·  {fade.GetDescription()}" + (mode.Length > 0 ? @"  ·  " + mode : string.Empty);
            }
        }

        private SettingsPage createLoopFields()
        {
            FormNumberBox loopCountBox;
            FormTextBox targetLengthBox;
            var form = new SettingsPage
            {
                RelativeSizeAxes = Axes.X,
                Active = false,
                Alpha = 0,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(0, 6),
                Children = new Drawable[]
                {
                    new GridContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        Depth = -2,
                        AutoSizeAxes = Axes.Y,
                        RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
                        ColumnDimensions = new[]
                        {
                            new Dimension(),
                            new Dimension(GridSizeMode.Absolute, 5),
                            new Dimension(),
                        },
                        Content = new[]
                        {
                            new Drawable[]
                            {
                                fadeInDropdownSlot = new Container
                                {
                                    RelativeSizeAxes = Axes.X,
                                    Height = 51,
                                    Child = fadeInDropdown = new PracticeDropdown<ModPractice.PracticeFadeStyle>
                                    {
                                        Caption = @"Fade in",
                                        Current = fadeStyle,
                                        HintText = @"How the audio fades into the selected section.",
                                        Items = new[]
                                        {
                                            ModPractice.PracticeFadeStyle.Beat,
                                            ModPractice.PracticeFadeStyle.BeatTail,
                                            ModPractice.PracticeFadeStyle.TwoBeat,
                                            ModPractice.PracticeFadeStyle.TwoBeatTail,
                                            ModPractice.PracticeFadeStyle.ThreeBeat,
                                            ModPractice.PracticeFadeStyle.ThreeBeatTail,
                                            ModPractice.PracticeFadeStyle.FourBeat,
                                            ModPractice.PracticeFadeStyle.FourBeatTail,
                                            ModPractice.PracticeFadeStyle.BassFirst,
                                            ModPractice.PracticeFadeStyle.Tail,
                                            ModPractice.PracticeFadeStyle.Smooth,
                                            ModPractice.PracticeFadeStyle.CrossfadeTail,
                                            ModPractice.PracticeFadeStyle.Cut,
                                            ModPractice.PracticeFadeStyle.Blend,
                                            ModPractice.PracticeFadeStyle.HighTail,
                                            ModPractice.PracticeFadeStyle.Punchy,
                                            ModPractice.PracticeFadeStyle.PunchyTail,
                                            ModPractice.PracticeFadeStyle.Stagger,
                                            ModPractice.PracticeFadeStyle.VocalTail,
                                            ModPractice.PracticeFadeStyle.OutIn,
                                        },
                                    },
                                },
                                Empty(),
                                mirrorDropdownSlot = new Container
                                {
                                    RelativeSizeAxes = Axes.X,
                                    Height = 51,
                                    Child = mirrorDropdown = new PracticeDropdown<ModPractice.MirrorMode>
                                    {
                                        Caption = @"Mirror",
                                        HintText = @"Auto flips repeats for smoother transitions. Cycle repeats the original, horizontal, vertical and double flips in order.",
                                        Items = Enum.GetValues<ModPractice.MirrorMode>(),
                                        Current = mirrorMode,
                                    },
                                },
                            },
                        },
                    },
                    new GridContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
                        ColumnDimensions = new[]
                        {
                            new Dimension(),
                            new Dimension(GridSizeMode.Absolute, 5),
                            new Dimension(),
                        },
                        Content = new[]
                        {
                            new Drawable[]
                            {
                                loopCountBox = new FormNumberBox
                                {
                                    Caption = @"Loop count",
                                    Current = loopText,
                                    HintText = @"Number of times the selected section repeats back-to-back.",
                                },
                                Empty(),
                                targetLengthBox = new FormTextBox
                                {
                                    Caption = @"Target duration",
                                    Current = targetText,
                                    HintText = @"Adjust loop counts across all sections to match the total practice time.",
                                    PlaceholderText = @"e.g. 10:00",
                                    SelectAllOnFocus = true,
                                },
                            },
                        },
                    },
                    new GridContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Depth = -1,
                        RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
                        ColumnDimensions = new[]
                        {
                            new Dimension(),
                            new Dimension(GridSizeMode.Absolute, 5),
                            new Dimension(),
                        },
                        Content = new[]
                        {
                            new Drawable[]
                            {
                                new EndSkipTextBox
                                {
                                    Caption = @"Skip last objects",
                                    PlaceholderText = @"0",
                                    SelectAllOnFocus = true,
                                    Current = endSkip,
                                },
                                Empty(),
                                streamSmoothingDropdownSlot = new Container
                                {
                                    RelativeSizeAxes = Axes.X,
                                    Height = 51,
                                    Child = streamSmoothingDropdown = new PracticeDropdown<StreamSmoothingMode>
                                    {
                                        Caption = @"Transition smoothing",
                                        HintText = @"Adjust nearby circles and sliders to follow the movement across a loop or a jump between sections.",
                                        Items = Enum.GetValues<StreamSmoothingMode>(),
                                        Current = streamSmoothingMode,
                                    },
                                },
                            },
                        },
                    },
                    new FormSliderBar<int>
                    {
                        Caption = @"Smoothing strength",
                        Current = smoothingStrength,
                        TransferValueOnCommit = true,
                        LabelFormat = value => $@"{value}%",
                        KeyboardStep = 1,
                    },
                },
            };

            loopCountBox.TabbableContentContainer = form;
            targetLengthBox.TabbableContentContainer = form;
            loopCountBox.OnCommit += (_, _) => parseLoopBox();
            targetLengthBox.OnCommit += (_, _) => parseTargetLengthBox();
            return form;
        }
    }
}
