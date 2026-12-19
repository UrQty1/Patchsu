//Created for Patchsu. Not affiliated with ppy Pty Ltd
using System;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Effects;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Events;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Overlays;
using osu.Game.Rulesets;
using osu.Game.Users.Drawables;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.LocalProfiles
{
    /// <summary>
    /// Opened by right-clicking the account button in the top bar: pick the online account or one of the local profiles.
    /// </summary>
    public partial class LocalProfileSwitcher : OsuFocusedOverlayContainer
    {
        private const float transition_time = 300;
        private const float width = 320;

        [Cached]
        private OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Purple);

        [Resolved]
        private LocalProfileManager manager { get; set; } = null!;

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        [Resolved]
        private LocalProfileOverlay? profileOverlay { get; set; }

        [Resolved]
        private LoginOverlay? loginOverlay { get; set; }

        [Resolved]
        private SettingsOverlay? settings { get; set; }

        [Resolved]
        private IDialogOverlay? dialogs { get; set; }

        [Resolved]
        private IOverlayManager? overlayManager { get; set; }

        [Resolved]
        private IBindable<RulesetInfo> gameRuleset { get; set; } = null!;

        private readonly IBindable<int> revision = new Bindable<int>();
        private readonly IBindable<APIUser> localUser = new Bindable<APIUser>();
        private readonly IBindable<APIState> apiState = new Bindable<APIState>();

        private FillFlowContainer rows = null!;
        private RowsScrollContainer rowsScroll = null!;

        private const float row_height = 48;
        private const float row_spacing = 4;
        private const int visible_rows = 10;

        private Guid? lastActiveProfileId;
        private bool hasActiveSnapshot;
        private int? activeRowIndex;
        private bool ensureActiveOnNextRefresh;

        protected override double PopInOutSampleBalance => OsuGameBase.SFX_STEREO_STRENGTH * 0.75f;

        public LocalProfileSwitcher()
        {
            AutoSizeAxes = Axes.Both;
            Masking = true;
            CornerRadius = 6;
            EdgeEffect = new EdgeEffectParameters
            {
                Colour = Color4.Black,
                Type = EdgeEffectType.Shadow,
                Radius = 10,
                Hollow = true,
            };
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            Children = new Drawable[]
            {
                new Container
                {
                    Width = width,
                    AutoSizeAxes = Axes.Y,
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
                            Padding = new MarginPadding(10),
                            Spacing = new Vector2(0, 6),
                            Children = new Drawable[]
                            {
                                new OsuSpriteText
                                {
                                    Text = @"Switch profile",
                                    Font = OsuFont.GetFont(size: 18, weight: FontWeight.Bold),
                                    Margin = new MarginPadding { Bottom = 2 },
                                },
                                // Up to 10 rows (online account + 9 profiles) are shown; with more, the list scrolls.
                                rowsScroll = new RowsScrollContainer
                                {
                                    RelativeSizeAxes = Axes.X,
                                    Child = rows = new FillFlowContainer
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        AutoSizeAxes = Axes.Y,
                                        Direction = FillDirection.Vertical,
                                        Spacing = new Vector2(0, row_spacing),
                                    },
                                },
                                // "New local profile", with the "⋮" button (mod rules, Sudden Death, Perfect Death, Speedrun) next to it.
                                new GridContainer
                                {
                                    RelativeSizeAxes = Axes.X,
                                    Height = 40,
                                    ColumnDimensions = new[]
                                    {
                                        new Dimension(),
                                        new Dimension(GridSizeMode.AutoSize),
                                    },
                                    Content = new[]
                                    {
                                        new Drawable[]
                                        {
                                            new RoundedButton
                                            {
                                                RelativeSizeAxes = Axes.X,
                                                Text = @"New local profile",
                                                Action = () =>
                                                {
                                                    var profile = manager.CreateDefaultProfile();
                                                    manager.Switch(profile.Id);
                                                    LocalProfileSyncDialog.Offer(manager, dialogs, profile.Id);
                                                },
                                            },
                                            new LocalProfileMoreCreateButton(() => LocalProfileMoreCreateButton.CreateOptions(
                                                manager,
                                                dialogs,
                                                overlayManager,
                                                mode =>
                                                {
                                                    var created = manager.CreateDefaultProfile(mode);
                                                    manager.Switch(created.Id);
                                                },
                                                () => LocalSpeedrunGoalWindow.Open(overlayManager, manager, gameRuleset.Value, Hide),
                                                Hide))
                                            {
                                                Size = new Vector2(40),
                                                CornerRadius = 5,
                                                Margin = new MarginPadding { Left = 6 },
                                            },
                                        },
                                    },
                                },
                                new RoundedButton
                                {
                                    RelativeSizeAxes = Axes.X,
                                    Text = @"Patchsu settings",
                                    Action = () =>
                                    {
                                        Hide();
                                        settings?.ShowAtControl<LocalOnlineLookupSettings>();
                                    },
                                },
                                new OsuTextFlowContainer(t => t.Font = OsuFont.GetFont(size: 12))
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Colour = colourProvider.Content2,
                                    Text = @"osu!web requests (except signing in) are disabled "
                                           + @"unless turned on in Settings → Patchsu. "
                                           + @"Scores are never submitted from Patchsu to osu!web regardless of this setting.",
                                },
                            },
                        },
                    },
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            revision.BindTo(manager.Revision);
            localUser.BindTo(api.LocalUser);
            apiState.BindTo(api.State);

            revision.BindValueChanged(_ => Scheduler.AddOnce(refresh));
            localUser.BindValueChanged(_ => Scheduler.AddOnce(refresh));
            apiState.BindValueChanged(_ => Scheduler.AddOnce(refresh), true);
        }

        private void refresh()
        {
            double savedScroll = rowsScroll.CurrentScroll;

            rows.Clear();

            var active = manager.ActiveProfile.Value;
            Guid? activeId = active?.Id;
            bool activeChanged = !hasActiveSnapshot || lastActiveProfileId != activeId;
            lastActiveProfileId = activeId;
            hasActiveSnapshot = true;

            int activeIndex = 0;

            string onlineName = active == null && api.State.Value != APIState.Offline
                ? api.LocalUser.Value.Username
                : string.IsNullOrEmpty(api.ProvidedUsername) ? @"Not signed in" : api.ProvidedUsername;

            rows.Add(new ProfileRow(@"Online account", onlineName, active == null, () =>
            {
                manager.Switch(null);

                // Not signed in yet: offer the login panel right away.
                if (string.IsNullOrEmpty(api.ProvidedUsername))
                {
                    Hide();
                    loginOverlay?.Show();
                }
            })
            {
                Avatar = new UpdateableAvatar(active == null ? api.LocalUser.Value : null, isInteractive: false) { RelativeSizeAxes = Axes.Both },
                Icon = FontAwesome.Solid.Globe,
            });

            // The online account always stays on top; local profiles below it can be dragged into any order.
            rows.SetLayoutPosition(rows.Children[^1], -1);

            int position = 0;

            foreach (var profile in manager.GetProfiles())
            {
                Guid id = profile.Id;
                string name = profile.Name;
                bool isActive = active?.Id == id;

                if (isActive)
                    activeIndex = position + 1;

                var row = new ProfileRow(profile.ModRules?.HasAnyRule == true ? @"Local profile · mod rules" : @"Local profile", profile.Name, isActive, () =>
                {
                    if (isActive)
                    {
                        Hide();
                        profileOverlay?.Show();
                        return;
                    }

                    manager.Switch(id);
                })
                {
                    Avatar = new LocalProfileAvatar(profile.AvatarFile) { RelativeSizeAxes = Axes.Both },
                    Flag = new UpdateableFlag(profile.Country) { RelativeSizeAxes = Axes.Both },
                    Icon = FontAwesome.Solid.PowerOff,
                    ProfileId = id,
                    Delete = () => LocalProfileDeletion.RequestWithChoice(manager, dialogs, id, name),
                    Dragging = (dragged, mouse) => LocalProfileDragReorder.DragTo(rows, dragged, mouse),
                    DragEnded = () => manager.Reorder(LocalProfileDragReorder.CurrentOrder(rows)),
                    // Same right-click menu as on the profile page.
                    ContextMenuItems = LocalProfileMenu.Create(manager, dialogs, overlayManager, profile,
                        () =>
                        {
                            Hide();
                            profileOverlay?.ShowAutoSwitchRules(id);
                        },
                        Hide),
                    TooltipText = LocalProfileMenu.Tooltip(profile, @"right-click for options · drag to reorder"),
                };

                rows.Add(row);
                rows.SetLayoutPosition(row, position++);
            }

            // Grow with the rows up to 10 of them, then scroll.
            int rowCount = rows.Count;
            float contentHeight = rowCount > 0 ? rowCount * row_height + (rowCount - 1) * row_spacing : 0;
            const float max_height = visible_rows * row_height + (visible_rows - 1) * row_spacing;
            rowsScroll.Height = Math.Min(contentHeight, max_height);

            activeRowIndex = activeIndex;
            bool ensureActive = ensureActiveOnNextRefresh || activeChanged;
            ensureActiveOnNextRefresh = false;

            rowsScroll.Restore(savedScroll, ensureActive ? activeIndex : null);
        }

        protected override void PopIn()
        {
            ensureActiveOnNextRefresh = true;

            if (activeRowIndex is int index)
                rowsScroll.EnsureRowVisible(index);

            this.FadeIn(transition_time, Easing.OutQuint);
            FadeEdgeEffectTo(WaveContainer.SHADOW_OPACITY, WaveContainer.APPEAR_DURATION, Easing.Out);
        }

        private partial class RowsScrollContainer : OsuScrollContainer
        {
            private double? pendingScroll;
            private int? pendingEnsureRow;
            private float lastAvailableContent = -1;
            private float lastDisplayableContent = -1;

            public double CurrentScroll => pendingScroll ?? Current;

            public void Restore(double? position, int? ensureRowIndex = null)
            {
                pendingScroll = position;
                pendingEnsureRow = ensureRowIndex;
                lastAvailableContent = -1;
                lastDisplayableContent = -1;
            }

            public void EnsureRowVisible(int rowIndex)
            {
                pendingEnsureRow = rowIndex;
                lastAvailableContent = -1;
                lastDisplayableContent = -1;
            }

            protected override void OnUserScroll(double value, bool animated = true, double? distanceDecay = null)
            {
                pendingScroll = null;
                pendingEnsureRow = null;
                base.OnUserScroll(value, animated, distanceDecay);
            }

            protected override void UpdateAfterChildren()
            {
                base.UpdateAfterChildren();

                if ((!pendingScroll.HasValue && !pendingEnsureRow.HasValue)
                    || DisplayableContent <= 0 || AvailableContent <= 0)
                {
                    return;
                }

                bool layoutSettled = Math.Abs(AvailableContent - lastAvailableContent) < 0.5f
                                     && Math.Abs(DisplayableContent - lastDisplayableContent) < 0.5f;

                lastAvailableContent = AvailableContent;
                lastDisplayableContent = DisplayableContent;

                double extent = ScrollableExtent;
                double current = Current;
                bool changed = false;

                if (pendingScroll is double pos)
                {
                    double clamped = Math.Clamp(pos, 0, extent);

                    if (Math.Abs(current - clamped) > 0.5)
                    {
                        current = clamped;
                        ScrollTo(current, false);
                        changed = true;
                    }

                    if (layoutSettled)
                        pendingScroll = null;
                }

                if (pendingEnsureRow is int index)
                {
                    double minPos = index * (row_height + row_spacing);
                    double maxPos = minPos + row_height;

                    if (minPos < current || maxPos > current + DisplayableContent)
                    {
                        double centred = minPos + row_height / 2 - DisplayableContent / 2;
                        double target = Math.Clamp(centred, 0, extent);

                        if (Math.Abs(current - target) > 0.5)
                        {
                            ScrollTo(target, false);
                            changed = true;
                        }
                    }

                    if (layoutSettled)
                        pendingEnsureRow = null;
                }

                if (changed)
                    base.UpdateAfterChildren();
            }
        }

        protected override void PopOut()
        {
            base.PopOut();
            this.FindClosestParent<PopoverContainer>()?.HidePopover();
            this.FadeOut(transition_time);
            FadeEdgeEffectTo(0, WaveContainer.DISAPPEAR_DURATION, Easing.In);
        }

        private partial class ProfileRow : HoverHighlightButton, IReorderableProfileItem, IHasContextMenu
        {
            protected override float HoverAlpha => 0.08f;
            public MenuItem[]? ContextMenuItems { get; init; }

            public Drawable? Avatar { get; init; }
            public Drawable? Flag { get; init; }
            public IconUsage Icon { get; init; }

            /// <summary>
            /// Local profiles: draggable to reorder, with a trash button on the right.
            /// </summary>
            public Guid? ProfileId { get; init; }

            public Action? Delete { get; init; }
            public Action<Drawable, Vector2>? Dragging { get; init; }
            public Action? DragEnded { get; init; }

            protected override bool OnDragStart(DragStartEvent e)
            {
                if (ProfileId == null || e.Button != osuTK.Input.MouseButton.Left)
                    return false;

                this.ScaleTo(1.03f, 150, Easing.OutQuint).FadeTo(0.8f, 150);
                return true;
            }

            protected override void OnDrag(DragEvent e) => Dragging?.Invoke(this, e.ScreenSpaceMousePosition);

            protected override void OnDragEnd(DragEndEvent e)
            {
                this.ScaleTo(1, 200, Easing.OutQuint).FadeTo(1, 200);
                DragEnded?.Invoke();
            }

            private readonly string kind;
            private readonly string name;
            private readonly bool isActive;

            public ProfileRow(string kind, string name, bool isActive, Action action)
            {
                this.kind = kind;
                this.name = name;
                this.isActive = isActive;
                Action = action;

                RelativeSizeAxes = Axes.X;
                Height = 48;
                Masking = true;
                CornerRadius = 5;
            }

            [BackgroundDependencyLoader]
            private void load(OverlayColourProvider colours, OsuColour osuColour)
            {
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = isActive ? colours.Background2 : colours.Background5,
                    },
                    CreateHoverBox(),
                    new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        Direction = FillDirection.Horizontal,
                        Padding = new MarginPadding(6),
                        Spacing = new Vector2(8, 0),
                        Children = new Drawable[]
                        {
                            new Container
                            {
                                Size = new Vector2(36),
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Masking = true,
                                CornerRadius = 5,
                                Child = Avatar ?? Empty(),
                            },
                            new FillFlowContainer
                            {
                                AutoSizeAxes = Axes.Both,
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Direction = FillDirection.Vertical,
                                Children = new Drawable[]
                                {
                                    new FillFlowContainer
                                    {
                                        AutoSizeAxes = Axes.Both,
                                        Direction = FillDirection.Horizontal,
                                        Spacing = new Vector2(5, 0),
                                        Children = new Drawable[]
                                        {
                                            new Container
                                            {
                                                Size = new Vector2(20, 14),
                                                Anchor = Anchor.CentreLeft,
                                                Origin = Anchor.CentreLeft,
                                                Alpha = Flag == null ? 0 : 1,
                                                Child = Flag ?? Empty(),
                                            },
                                            new OsuSpriteText
                                            {
                                                Anchor = Anchor.CentreLeft,
                                                Origin = Anchor.CentreLeft,
                                                Text = name,
                                                Font = OsuFont.GetFont(size: 16, weight: FontWeight.SemiBold),
                                            },
                                        },
                                    },
                                    new FillFlowContainer
                                    {
                                        AutoSizeAxes = Axes.Both,
                                        Direction = FillDirection.Horizontal,
                                        Spacing = new Vector2(4, 0),
                                        Children = new Drawable[]
                                        {
                                            new SpriteIcon
                                            {
                                                Icon = Icon,
                                                Size = new Vector2(10),
                                                Anchor = Anchor.CentreLeft,
                                                Origin = Anchor.CentreLeft,
                                                Colour = colours.Content2,
                                            },
                                            new OsuSpriteText
                                            {
                                                Anchor = Anchor.CentreLeft,
                                                Origin = Anchor.CentreLeft,
                                                Text = isActive ? $@"{kind} · active" : kind,
                                                Font = OsuFont.GetFont(size: 12),
                                                Colour = isActive ? osuColour.Lime1 : colours.Content2,
                                            },
                                        },
                                    },
                                },
                            },
                        },
                    },
                };

                if (Delete != null)
                {
                    Add(new TrashButton
                    {
                        Anchor = Anchor.CentreRight,
                        Origin = Anchor.CentreRight,
                        Margin = new MarginPadding { Right = 8 },
                        Action = Delete,
                    });
                }
            }
        }

        /// <summary>
        /// Dark with a white trash icon; on hover it grows a little and turns bright red.
        /// </summary>
        private partial class TrashButton : OsuClickableContainer
        {
            private Box background = null!;

            private Color4 idleColour;
            private Color4 hoverColour;

            public TrashButton()
            {
                Size = new Vector2(30);
                Masking = true;
                CornerRadius = 5;
                TooltipText = @"Delete profile";
            }

            [BackgroundDependencyLoader]
            private void load(OsuColour osuColour)
            {
                idleColour = osuColour.Red.Darken(1.2f);
                hoverColour = osuColour.Red.Lighten(0.2f);

                Children = new Drawable[]
                {
                    background = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = idleColour,
                    },
                    new SpriteIcon
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Icon = FontAwesome.Solid.TrashAlt,
                        Size = new Vector2(13),
                        Colour = Color4.White,
                    },
                };
            }

            protected override bool OnHover(HoverEvent e)
            {
                this.ScaleTo(1.15f, 150, Easing.OutQuint);
                background.FadeColour(hoverColour, 150, Easing.OutQuint);
                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                this.ScaleTo(1, 250, Easing.OutQuint);
                background.FadeColour(idleColour, 250, Easing.OutQuint);
                base.OnHoverLost(e);
            }
        }
    }
}
