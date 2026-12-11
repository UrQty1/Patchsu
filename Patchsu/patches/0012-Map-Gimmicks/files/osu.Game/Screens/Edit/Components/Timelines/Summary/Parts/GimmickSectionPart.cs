// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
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
    /// The part of the timeline that displays gimmick sections in the song.
    /// </summary>
    public partial class GimmickSectionPart : TimelinePart
    {
        private DrawablePool<GimmickSectionVisualisation> pool = null!;

        [Resolved]
        private OsuColour colours { get; set; } = null!;

        private EditorBeatmap? subscribedBeatmap;
        private bool hasOpenEndedSection;
        private float lastTrackLength;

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
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            updateParts();
        }

        protected override void Update()
        {
            base.Update();

            if (hasOpenEndedSection && lastTrackLength != Content.RelativeChildSize.X)
                updateParts();
        }

        private void onGimmicksChanged() => Scheduler.AddOnce(updateParts);

        private void updateParts()
        {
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

                // thin bars at the top, overlapping sections stacked like on the compose timeline.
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
