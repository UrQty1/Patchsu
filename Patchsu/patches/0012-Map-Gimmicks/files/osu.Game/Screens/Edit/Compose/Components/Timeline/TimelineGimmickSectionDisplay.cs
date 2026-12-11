// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Caching;
using osu.Framework.Input.Events;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Screens.Edit.Components.Timelines.Summary.Parts;
using osuTK.Input;

namespace osu.Game.Screens.Edit.Compose.Components.Timeline
{
    public partial class TimelineGimmickSectionDisplay : TimelinePart<TimelineGimmickSection>
    {
        [Resolved]
        private Timeline timeline { get; set; } = null!;

        /// <summary>
        /// The visible time/position range of the timeline.
        /// </summary>
        private (float min, float max) visibleRange = (float.MinValue, float.MaxValue);

        private float lastTrackLength;

        private readonly Cached sectionCache = new Cached();

        private EditorBeatmap? subscribedBeatmap;

        protected override void LoadBeatmap(EditorBeatmap beatmap)
        {
            base.LoadBeatmap(beatmap);

            if (subscribedBeatmap != null)
                subscribedBeatmap.GimmicksChanged -= onGimmicksChanged;

            subscribedBeatmap = beatmap;
            subscribedBeatmap.GimmicksChanged += onGimmicksChanged;
            sectionCache.Invalidate();
        }

        private void onGimmicksChanged() => sectionCache.Invalidate();

        protected override void Update()
        {
            base.Update();

            if (DrawWidth <= 0) return;

            float trackLength = Content.RelativeChildSize.X;

            if (lastTrackLength != trackLength)
            {
                lastTrackLength = trackLength;
                sectionCache.Invalidate();
            }

            (float, float) newRange = (
                ToLocalSpace(timeline.ScreenSpaceDrawQuad.TopLeft).X / DrawWidth * trackLength,
                ToLocalSpace(timeline.ScreenSpaceDrawQuad.TopRight).X / DrawWidth * trackLength);

            if (visibleRange != newRange)
            {
                visibleRange = newRange;
                sectionCache.Invalidate();
            }

            // not while a handle is dragged, it would end the drag.
            if (!sectionCache.IsValid && !isDraggingHandle())
            {
                recreateSections();
                sectionCache.Validate();
            }
        }

        protected override bool OnClick(ClickEvent e)
        {
            if (e.Button != MouseButton.Left)
                return false;

            // a section's strip, or the latest starting section under the click.
            var clicked = this.LastOrDefault(s => s.StripReceivesPositionalInputAt(e.ScreenSpaceMousePosition))
                          ?? this.LastOrDefault(s => s.ReceivePositionalInputAt(e.ScreenSpaceMousePosition));

            if (clicked != null)
                EditorBeatmap.SelectedGimmickSection.Value = clicked.Section;

            // Allow hitobject selection / deselection underneath to still process the click.
            return false;
        }

        private bool isDraggingHandle()
        {
            for (int i = 0; i < Count; i++)
            {
                if (Children[i].IsDraggingHandle)
                    return true;
            }

            return false;
        }

        private void recreateSections()
        {
            Clear();

            var sections = ((IBeatmap)EditorBeatmap).Gimmicks?.Sections;
            if (sections == null || sections.Count == 0)
                return;

            double trackLength = Content.RelativeChildSize.X;

            // lanes of every section, so they don't change while scrolling.
            int[] lanes = GetLanes(sections, trackLength);

            for (int i = 0; i < sections.Count; i++)
            {
                var section = sections[i];

                if (!shouldBeVisible(section))
                    continue;

                Add(new TimelineGimmickSection(section, trackLength, lanes[i]));
            }
        }

        /// <summary>
        /// The strip row of each section (ordered by start time): the first one free at its start, so overlapping sections stack.
        /// </summary>
        public static int[] GetLanes(IReadOnlyList<GimmickSection> sections, double trackLength)
        {
            int[] lanes = new int[sections.Count];
            var laneEnds = new List<double>();

            for (int i = 0; i < sections.Count; i++)
            {
                double end = sections[i].EndTime < 0 ? trackLength : sections[i].EndTime;
                int lane = laneEnds.FindIndex(e => e <= sections[i].StartTime);

                if (lane < 0)
                {
                    lane = laneEnds.Count;
                    laneEnds.Add(end);
                }
                else
                    laneEnds[lane] = end;

                lanes[i] = lane;
            }

            return lanes;
        }

        private bool shouldBeVisible(GimmickSection section) => (section.EndTime < 0 || section.EndTime >= visibleRange.min) && section.StartTime <= visibleRange.max;

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (subscribedBeatmap != null)
            {
                subscribedBeatmap.GimmicksChanged -= onGimmicksChanged;
                subscribedBeatmap = null;
            }
        }
    }
}
