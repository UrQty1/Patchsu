//Created for Patchsu. Not affiliated with ppy Pty Ltd
using System;
using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Extensions;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Events;
using osu.Framework.Utils;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.LocalProfiles
{
    /// <summary>
    /// A single row that scrolls sideways (mouse wheel or dragging empty space) when its content is wider than the space.
    /// Items fade out towards an edge while there is more to scroll to on that side.
    /// </summary>
    public partial class FadingHorizontalScroll : CompositeDrawable
    {
        private const float fade_width = 60;

        /// <summary>
        /// How far each fade reaches past the row's edge, with a solid strip there: the clipped items' soft (anti-aliased) edge
        /// draws a pixel or two outside the row, which would otherwise show as a thin line next to the fade.
        /// </summary>
        private const float edge_overlap = 4;

        private readonly OsuScrollContainer scroll;
        private readonly Container leftFade;
        private readonly Container rightFade;

        public FadingHorizontalScroll(Drawable content, Color4 background)
        {
            InternalChildren = new Drawable[]
            {
                scroll = new OsuScrollContainer(Direction.Horizontal)
                {
                    RelativeSizeAxes = Axes.Both,
                    ScrollbarVisible = false,
                    Child = content,
                },
                leftFade = new Container
                {
                    RelativeSizeAxes = Axes.Y,
                    Width = fade_width + edge_overlap * 2,
                    X = -edge_overlap * 2,
                    Alpha = 0,
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Y,
                            Width = edge_overlap * 3,
                            Colour = background,
                        },
                        new Box
                        {
                            RelativeSizeAxes = Axes.Y,
                            Width = fade_width,
                            X = edge_overlap * 2,
                            Colour = ColourInfo.GradientHorizontal(background, background.Opacity(0)),
                        },
                    },
                },
                rightFade = new Container
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.TopRight,
                    RelativeSizeAxes = Axes.Y,
                    Width = fade_width + edge_overlap * 2,
                    X = edge_overlap * 2,
                    Alpha = 0,
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            Anchor = Anchor.TopRight,
                            Origin = Anchor.TopRight,
                            RelativeSizeAxes = Axes.Y,
                            Width = edge_overlap * 3,
                            Colour = background,
                        },
                        new Box
                        {
                            Anchor = Anchor.TopRight,
                            Origin = Anchor.TopRight,
                            RelativeSizeAxes = Axes.Y,
                            Width = fade_width,
                            X = -edge_overlap * 2,
                            Colour = ColourInfo.GradientHorizontal(background.Opacity(0), background),
                        },
                    },
                },
            };
        }

        protected override void Update()
        {
            base.Update();

            bool moreLeft = scroll.Current > 1;
            bool moreRight = scroll.Current < scroll.ScrollableExtent - 1;

            leftFade.Alpha = (float)Interpolation.DampContinuously(leftFade.Alpha, moreLeft ? 1 : 0, 50, Time.Elapsed);
            rightFade.Alpha = (float)Interpolation.DampContinuously(rightFade.Alpha, moreRight ? 1 : 0, 50, Time.Elapsed);
        }
    }

    /// <summary>
    /// Clickable container with a translucent white hover tint box. Call <see cref="CreateHoverBox"/> where the tint sits in the child tree.
    /// </summary>
    public abstract partial class HoverHighlightButton : OsuClickableContainer
    {
        protected virtual float HoverAlpha => 0.1f;

        protected virtual double HoverFadeIn => 100;

        protected virtual double HoverFadeOut => 200;

        private Box? hover;

        protected Box CreateHoverBox() => hover = new Box
        {
            RelativeSizeAxes = Axes.Both,
            Colour = Color4.White.Opacity(HoverAlpha),
            Alpha = 0,
        };

        protected override bool OnHover(HoverEvent e)
        {
            hover?.FadeIn(HoverFadeIn);
            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            hover?.FadeOut(HoverFadeOut);
            base.OnHoverLost(e);
        }
    }

    // IconSize: osu! mod glyphs have empty space around them, so they need a bigger size to look as big as a FontAwesome icon.
    public record LocalProfileCreateOption(string Text, IconUsage Icon, Action Action, float IconSize = 15);

    /// <summary>
    /// "⋮" button next to "+" / "New local profile". A left click opens a menu with the other kinds of profile that can be created.
    /// </summary>
    public partial class LocalProfileMoreCreateButton : HoverHighlightButton, IHasPopover
    {
        private readonly Func<IEnumerable<LocalProfileCreateOption>> options;

        [Resolved]
        private OverlayColourProvider? colourProvider { get; set; }

        public LocalProfileMoreCreateButton(Func<IEnumerable<LocalProfileCreateOption>> options)
        {
            this.options = options;

            Size = new Vector2(36);
            Masking = true;
            CornerRadius = 18;
            Action = toggle;
            TooltipText = @"Special local profiles";
        }

        /// <summary>
        /// Standard entries of the "⋮" menu: mod rules (only when enabled in settings), Sudden Death, Perfect Death and Speedrun.
        /// </summary>
        internal static IEnumerable<LocalProfileCreateOption> CreateOptions(LocalProfileManager manager, IDialogOverlay? dialogs, IOverlayManager? overlays,
                                                                          Action<LocalDeathMode> createDeath, Action createSpeedrun, Action? hideOthers = null)
        {
            if (manager.ProfilesWithModRules.Value)
            {
                yield return new LocalProfileCreateOption(@"New local profile with mod rules", FontAwesome.Solid.ExchangeAlt,
                    () => LocalProfileModRulesOverlay.CreateProfileWithRules(overlays, manager, dialogs, hideOthers));
            }

            yield return new LocalProfileCreateOption(@"New 'Sudden Death' profile", OsuIcon.ModSuddenDeath, () => createDeath(LocalDeathMode.SuddenDeath), 27);
            yield return new LocalProfileCreateOption(@"New 'Perfect Death' profile", OsuIcon.ModPerfect, () => createDeath(LocalDeathMode.PerfectDeath), 27);
            yield return new LocalProfileCreateOption(@"New 'Speedrun' profile", OsuIcon.ModClassic, createSpeedrun, 27);
        }

        private Popover? popover;

        /// <summary>
        /// When (game clock time) the menu last closed. Pressing the button closes an open menu before the click arrives
        /// (it loses focus), so this tells a click that the menu was open.
        /// </summary>
        private double? popoverClosedAt;

        private bool popoverWasOpen;

        protected override bool OnMouseDown(MouseDownEvent e)
        {
            popoverWasOpen = popover?.State.Value == Visibility.Visible || popoverClosedAt == Time.Current;
            return base.OnMouseDown(e);
        }

        /// <summary>
        /// A click opens the menu, or closes it when it's open.
        /// </summary>
        private void toggle()
        {
            if (popoverWasOpen)
            {
                popoverWasOpen = false;
                popover?.Hide();
                return;
            }

            this.ShowPopover();
        }

        [BackgroundDependencyLoader]
        private void load(OverlayColourProvider colours)
        {
            Children = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = colours.Background2,
                },
                CreateHoverBox(),
                new SpriteIcon
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Icon = FontAwesome.Solid.EllipsisV,
                    Size = new Vector2(14),
                },
            };
        }

        public Popover GetPopover()
        {
            var created = new CreateOptionsPopover(options(), colourProvider);
            created.State.BindValueChanged(state =>
            {
                if (state.NewValue == Visibility.Hidden)
                    popoverClosedAt = Time.Current;
            });
            return popover = created;
        }

        /// <summary>
        /// The "⋮" menu: one row (icon and text) per option, highlighted on hover; picking one closes the menu.
        /// </summary>
        private partial class CreateOptionsPopover : OsuPopover
        {
            private readonly IEnumerable<LocalProfileCreateOption> options;
            private readonly OverlayColourProvider? colourProvider;

            public CreateOptionsPopover(IEnumerable<LocalProfileCreateOption> options, OverlayColourProvider? colourProvider)
            {
                this.options = options;
                this.colourProvider = colourProvider;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                if (colourProvider != null)
                    Background.Colour = Arrow.Colour = colourProvider.Background4;

                Content.Padding = new MarginPadding(5);

                var rows = new FillFlowContainer
                {
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Vertical,
                };

                foreach (var option in options)
                {
                    rows.Add(new CreateOptionRow(option, () =>
                    {
                        this.HidePopover();
                        option.Action();
                    }));
                }

                Child = rows;
            }
        }

        private partial class CreateOptionRow : HoverHighlightButton
        {
            private readonly LocalProfileCreateOption option;

            public CreateOptionRow(LocalProfileCreateOption option, Action action)
            {
                this.option = option;
                Action = action;

                Size = new Vector2(250, 34);
                Masking = true;
                CornerRadius = 6;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                Children = new Drawable[]
                {
                    CreateHoverBox(),
                    new SpriteIcon
                    {
                        // Centred where a 15 px icon's centre is, whatever its size.
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.Centre,
                        X = 12 + 15 / 2f,
                        Icon = option.Icon,
                        Size = new Vector2(option.IconSize),
                    },
                    new OsuSpriteText
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        X = 38,
                        Text = option.Text,
                        Font = OsuFont.GetFont(size: 15, weight: FontWeight.SemiBold),
                    },
                };
            }
        }
    }
}
