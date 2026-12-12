// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Pooling;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Graphics;
using osu.Game.Screens.Edit.Compose.Components.Timeline;
using osuTK.Graphics;

namespace osu.Game.Screens.Edit.Components.Timelines.Summary.Parts
{
    /// <summary>
    /// Patchsu (0012): the part of the summary timeline that displays gimmick sections while the gimmicks tab is active.
    /// </summary>
    public partial class GimmickSectionPart : TimelinePart
    {
        private DrawablePool<GimmickSectionVisualisation> pool = null!;

        [Resolved]
        private OsuColour colours { get; set; } = null!;

        [Resolved]
        private Editor? editor { get; set; }

        private IBindable<EditorScreenMode>? editorMode;
        private EditorBeatmap? subscribedBeatmap;
        private bool hasOpenEndedSection;
        private float lastTrackLength;
        private bool partsDirty = true;

        private bool isActive => editorMode?.Value == EditorScreenMode.Gimmicks;

        [BackgroundDependencyLoader]
        private void load()
        {
            AddInternal(pool = new DrawablePool<GimmickSectionVisualisation>(10));
        }

        protected override void LoadBeatmap(EditorBeatmap beatmap)
        {
            base.LoadBeatmap(beatmap);

            if (subscribedBeatmap != null)
                subscribedBeatmap.GimmicksChanged -= onGimmicksChanged;

            subscribedBeatmap = beatmap;
            subscribedBeatmap.GimmicksChanged += onGimmicksChanged;
            partsDirty = true;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (editor != null)
            {
                editorMode = editor.Mode.GetBoundCopy();
                editorMode.BindValueChanged(onModeChanged, true);
            }
            else
            {
                Alpha = 0;
            }
        }

        protected override void Update()
        {
            base.Update();

            if (hasOpenEndedSection && lastTrackLength != Content.RelativeChildSize.X)
                updateParts();
        }

        private void onModeChanged(ValueChangedEvent<EditorScreenMode> e)
        {
            bool active = e.NewValue == EditorScreenMode.Gimmicks;
            Alpha = active ? 1 : 0;

            if (active && partsDirty)
                Scheduler.AddOnce(updateParts);
        }

        private void onGimmicksChanged()
        {
            partsDirty = true;

            if (isActive)
                Scheduler.AddOnce(updateParts);
        }

        private void updateParts()
        {
            if (!isActive)
                return;

            partsDirty = false;
            Clear(disposeChildren: false);

            hasOpenEndedSection = false;
            lastTrackLength = Content.RelativeChildSize.X;

            var sections = ((IBeatmap)EditorBeatmap).Gimmicks?.Sections;
            if (sections == null || sections.Count == 0)
                return;

            double trackLength = lastTrackLength;
            int[] lanes = TimelineGimmickSectionDisplay.GetLanes(sections, trackLength);

            for (int i = 0; i < sections.Count; i++)
            {
                var section = sections[i];
                int lane = lanes[i];

                if (section.EndTime < 0)
                    hasOpenEndedSection = true;

                var colour = TimelineGimmickSection.GetColour(colours, section);
                Add(pool.Get(v => v.SetSection(section, trackLength, lane, colour)));
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            editorMode?.UnbindAll();

            if (subscribedBeatmap != null)
            {
                subscribedBeatmap.GimmicksChanged -= onGimmicksChanged;
                subscribedBeatmap = null;
            }
        }

        private partial class GimmickSectionVisualisation : PoolableDrawable, IHasTooltip
        {
            private GimmickSection section = null!;

            public void SetSection(GimmickSection section, double trackLength, int lane, Color4 colour)
            {
                this.section = section;
                double endTime = section.EndTime < 0 ? trackLength : section.EndTime;
                X = (float)section.StartTime;
                Width = (float)Math.Max(0, endTime - section.StartTime);

                // thin bars at the top, overlapping sections stacked like on the gimmicks timeline.
                Y = lane * 0.1f;
                Colour = colour;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                RelativePositionAxes = Axes.Both;
                RelativeSizeAxes = Axes.Both;
                Height = 0.08f;

                InternalChild = new FastCircle { RelativeSizeAxes = Axes.Both };
            }

            public LocalisableString TooltipText => TimelineGimmickSection.GimmickSectionTooltip(section);
        }
    }
}
