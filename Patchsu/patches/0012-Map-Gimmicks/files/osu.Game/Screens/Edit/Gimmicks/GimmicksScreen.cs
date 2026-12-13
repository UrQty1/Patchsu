// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Screens;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Overlays;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Edit;
using osu.Game.Screens.Edit.Compose;
using osu.Game.Screens.Edit.Compose.Components.Timeline;
using osuTK;

namespace osu.Game.Screens.Edit.Gimmicks
{
    /// <summary>
    /// Patchsu (0012): editor screen for creating, listing and configuring map gimmick sections.
    /// Reuses <see cref="ComposeScreen"/> and the ruleset's <see cref="HitObjectComposer"/> in select-only mode with custom sidebars.
    /// </summary>
    public partial class GimmicksScreen : ComposeScreen
    {
        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        [Resolved]
        private IOverlayManager? overlayManager { get; set; }

        public GimmickModSelectOverlay? ModSelectOverlay { get; private set; }

        private IDisposable? modSelectOverlayRegistration;

        public GimmicksScreen()
            : base(EditorScreenMode.Gimmicks)
        {
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            if (Ruleset?.SupportsGimmicks == true)
                LoadComponent(ModSelectOverlay = new GimmickModSelectOverlay());
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (ModSelectOverlay != null)
            {
                if (overlayManager != null)
                    modSelectOverlayRegistration = overlayManager.RegisterBlockingOverlay(ModSelectOverlay);
                else
                    AddInternal(ModSelectOverlay);
            }
        }

        protected override HitObjectComposer? CreateHitObjectComposer(Ruleset? ruleset)
        {
            if (ruleset?.SupportsGimmicks != true)
                return null;

            var composer = ruleset.CreateHitObjectComposer();
            if (composer == null)
                return null;

            composer.PreviewGimmicks = true;

            composer.CreateLeftSidebar = () => new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(5),
                Children = new Drawable[]
                {
                    new GimmickSectionListToolboxGroup(buttons: true),
                    new GimmickSectionToolboxGroup(GimmickSettingsPart.Basics),
                    new GimmickSectionListToolboxGroup(buttons: false),
                },
            };
            composer.CreateRightSidebar = () => new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(5),
                Children = new Drawable[]
                {
                    new GimmickSectionToolboxGroup(GimmickSettingsPart.Mods, ModSelectOverlay),
                    new GimmickSectionToolboxGroup(GimmickSettingsPart.Difficulty),
                    new GimmickSectionToolboxGroup(GimmickSettingsPart.HP),
                    new HitObjectGimmickToolboxGroup(),
                    new GimmickSectionToolboxGroup(GimmickSettingsPart.FailRules),
                },
            };
            return composer;
        }

        protected override Drawable CreateMainContent()
        {
            if (Ruleset?.SupportsGimmicks != true)
            {
                return new Container
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    AutoSizeAxes = Axes.Both,
                    CornerRadius = 10,
                    Masking = true,
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = colourProvider.Background4,
                            Alpha = 0.9f,
                        },
                        new OsuSpriteText
                        {
                            Text = "Map gimmicks are only supported in osu! for now.",
                            Font = OsuFont.GetFont(size: 18),
                            Colour = colourProvider.Content1,
                            Padding = new MarginPadding { Horizontal = 20, Vertical = 12 },
                        },
                    }
                };
            }

            return base.CreateMainContent();
        }

        protected override Drawable CreateTimelineContent()
        {
            if (Ruleset == null || Composer == null)
                return base.CreateTimelineContent();

            var breakDisplay = new TimelineBreakDisplay
            {
                RelativeSizeAxes = Axes.Both,
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                Height = 0.75f,
            };

            var gimmickDisplay = new TimelineGimmickSectionDisplay
            {
                RelativeSizeAxes = Axes.Both,
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                Height = 0.75f,
            };

            return WrapSkinnableContent(new Container
            {
                RelativeSizeAxes = Axes.Both,
                Children = new Drawable[]
                {
                    breakDisplay.CreateProxy(),
                    // Draw gimmick sections below hitobjects while handling edge drags above them.
                    gimmickDisplay.CreateProxy(),
                    new TimelineBlueprintContainer(Composer, gimmickMode: true),
                    breakDisplay,
                    gimmickDisplay,
                }
            });
        }

        protected override void PopOut()
        {
            ModSelectOverlay?.Hide();
            // Commit any focused setting textbox before switching to another tab.
            GetContainingFocusManager()?.TriggerFocusContention(this);
            base.PopOut();
        }

        public override void OnExiting(ScreenExitEvent e)
        {
            ModSelectOverlay?.Hide();
            base.OnExiting(e);
            GetContainingFocusManager()?.TriggerFocusContention(this);
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (!isDisposing || ModSelectOverlay == null)
                return;

            ModSelectOverlay.Hide();

            if (modSelectOverlayRegistration != null)
            {
                modSelectOverlayRegistration.Dispose();
                modSelectOverlayRegistration = null;
            }
            else if (ModSelectOverlay.Parent == null)
            {
                ModSelectOverlay.Dispose();
            }
        }
    }
}
