// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Extensions;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Events;
using osu.Game.Graphics;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Rulesets.Objects;
using osu.Game.Screens.Edit.Gimmicks;
using osuTK;

namespace osu.Game.Screens.Edit.Compose.Components.Timeline
{
    /// <summary>
    /// Patchsu (0012): green dot under timeline hit objects on the gimmicks tab when per-object gimmicks are set.
    /// Clicking opens a popover to edit that hit object's (or the current selection's) gimmick overrides.
    /// </summary>
    public partial class GimmickPointPiece : Circle, IHasPopover
    {
        public readonly HitObject HitObject;

        [Resolved]
        private EditorBeatmap? beatmap { get; set; }

        private bool hasGimmick;
        private Popover? activePopover;

        public GimmickPointPiece(HitObject hitObject)
        {
            HitObject = hitObject;
            Size = new Vector2(12);
            Y = 2.5f;
        }

        [BackgroundDependencyLoader]
        private void load(OsuColour colours)
        {
            Colour = colours.Green1;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            HitObject.DefaultsApplied += onDefaultsApplied;

            if (beatmap != null)
            {
                beatmap.GimmicksChanged += updateVisibility;
                beatmap.BeatmapReprocessed += updateVisibility;
            }

            updateVisibility();
        }

        private void onDefaultsApplied(HitObject _) => updateVisibility();

        private void updateVisibility()
        {
            hasGimmick = HitObject.Gimmick != null && !HitObject.Gimmick.IsEmpty;
            Alpha = hasGimmick ? 1 : 0;
        }

        public override bool ReceivePositionalInputAt(Vector2 screenSpacePos) => hasGimmick && base.ReceivePositionalInputAt(screenSpacePos);

        protected override bool OnClick(ClickEvent e)
        {
            if (!hasGimmick)
                return false;

            this.ShowPopover();
            return true;
        }

        public Popover GetPopover()
        {
            var popover = new GimmickEditPopover(HitObject);
            activePopover = popover;
            AlwaysPresent = true;
            popover.State.BindValueChanged(state =>
            {
                if (state.NewValue == Visibility.Hidden && ReferenceEquals(activePopover, popover))
                {
                    activePopover = null;
                    AlwaysPresent = false;
                }
            });
            return popover;
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            HitObject.DefaultsApplied -= onDefaultsApplied;

            if (beatmap.IsNotNull())
            {
                beatmap.GimmicksChanged -= updateVisibility;
                beatmap.BeatmapReprocessed -= updateVisibility;
            }
        }

        public partial class GimmickEditPopover : OsuPopover
        {
            private readonly HitObject hitObject;

            [Resolved]
            private EditorBeatmap beatmap { get; set; } = null!;

            private HitObject[] relevantObjects = null!;
            private HitObjectGimmickSettingsFlow settings = null!;

            public GimmickEditPopover(HitObject hitObject)
            {
                this.hitObject = hitObject;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                // if the piece belongs to a currently selected object, assume that the user wants to change all selected objects.
                // if the piece belongs to an unselected object, operate on that object alone, independently of the selection.
                relevantObjects = beatmap.SelectedHitObjects.Contains(hitObject)
                    ? beatmap.SelectedHitObjects.ToArray()
                    : new[] { hitObject };

                Child = settings = new HitObjectGimmickSettingsFlow(() => relevantObjects)
                {
                    RelativeSizeAxes = Axes.None,
                    Width = 250,
                };
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                beatmap.GimmicksChanged += refresh;
                beatmap.BeatmapReprocessed += refresh;
                refresh();
            }

            private void refresh() => settings.Refresh();

            protected override void PopOut()
            {
                GetContainingFocusManager()?.TriggerFocusContention(this);
                base.PopOut();
            }

            protected override void Dispose(bool isDisposing)
            {
                base.Dispose(isDisposing);

                if (beatmap.IsNotNull())
                {
                    beatmap.GimmicksChanged -= refresh;
                    beatmap.BeatmapReprocessed -= refresh;
                }
            }
        }
    }
}
