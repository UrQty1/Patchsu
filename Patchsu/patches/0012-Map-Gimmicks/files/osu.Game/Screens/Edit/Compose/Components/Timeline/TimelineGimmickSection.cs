// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Diagnostics;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Extensions;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;

namespace osu.Game.Screens.Edit.Compose.Components.Timeline
{
    /// <summary>
    /// Patchsu (0012): a gimmick section on the compose timeline: a thin strip in its own colour above the objects (stacked for overlapping sections),
    /// filled and named while selected.
    /// </summary>
    public partial class TimelineGimmickSection : CompositeDrawable
    {
        public const double MIN_DURATION = 100;

        /// <summary>
        /// The height a strip takes, gap included.
        /// </summary>
        public const float STRIP_SPACING = 6;

        public GimmickSection Section { get; }

        public bool IsDraggingHandle => startHandle.IsDragged || endHandle?.IsDragged == true;

        private readonly double trackLength;
        private readonly int lane;

        private readonly Bindable<GimmickSection?> selectedSection = new Bindable<GimmickSection?>();

        private Container boxContainer = null!;
        private Box background = null!;
        private Strip strip = null!;
        private DragHandle startHandle = null!;
        private DragHandle? endHandle;
        private Color4 colour;

        [Resolved]
        private EditorBeatmap beatmap { get; set; } = null!;

        [Resolved]
        private OsuColour colours { get; set; } = null!;

        // lane: which strip row the section takes (see TimelineGimmickSectionDisplay.GetLanes).
        public TimelineGimmickSection(GimmickSection section, double trackLength, int lane)
        {
            Section = section;
            this.trackLength = trackLength;
            this.lane = lane;
        }

        /// <summary>
        /// A section's colour, kept while it's edited.
        /// </summary>
        public static Color4 GetColour(OsuColour colours, GimmickSection section) => (Math.Abs(section.Id) % 6) switch
        {
            0 => colours.Pink,
            1 => colours.Blue,
            2 => colours.Lime,
            3 => colours.Yellow,
            4 => colours.YellowDarker, // not purple: that's kiai.
            _ => colours.Red1,
        };

        public bool StripReceivesPositionalInputAt(Vector2 screenSpacePos) => strip.ReceivePositionalInputAt(screenSpacePos);

        [BackgroundDependencyLoader]
        private void load()
        {
            RelativePositionAxes = Axes.X;
            RelativeSizeAxes = Axes.Both;
            Origin = Anchor.TopLeft;
            Padding = new MarginPadding { Horizontal = -5 };
            colour = GetColour(colours, Section);

            AddInternal(new Container
            {
                RelativeSizeAxes = Axes.Both,
                Padding = new MarginPadding { Horizontal = 5 },
                Children = new Drawable[]
                {
                    boxContainer = new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Masking = true,
                        BorderColour = colour,
                        Alpha = 0,
                        Child = background = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = colour,
                            Alpha = 0.25f,
                        },
                    },
                    strip = new Strip(Section)
                    {
                        Y = lane * STRIP_SPACING,
                        Child = new Box
                        {
                            RelativeSizeAxes = Axes.X,
                            Height = STRIP_SPACING - 2,
                            Colour = colour,
                        },
                    },
                },
            });

            AddInternal(startHandle = new DragHandle(Section, isStartHandle: true)
            {
                Anchor = Anchor.TopLeft,
                Origin = Anchor.TopLeft,
                Colour = colour,
                LabelTop = (lane + 1) * STRIP_SPACING,
                OnTimeChanged = updatePositionAndSize,
            });

            if (Section.EndTime >= 0)
            {
                AddInternal(endHandle = new DragHandle(Section, isStartHandle: false)
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.TopRight,
                    Colour = colour,
                    OnTimeChanged = updatePositionAndSize,
                });
            }

            selectedSection.BindTo(beatmap.SelectedGimmickSection);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            updatePositionAndSize();
            selectedSection.BindValueChanged(_ => updateSelectionState(), true);
            FinishTransforms(true);
        }

        private void updatePositionAndSize()
        {
            double endTime = Section.EndTime < 0 ? trackLength : Section.EndTime;
            X = (float)Section.StartTime;
            Width = (float)Math.Max(0, endTime - Section.StartTime);
        }

        private void updateSelectionState()
        {
            bool selected = ReferenceEquals(selectedSection.Value, Section);

            boxContainer.FadeTo(selected ? 1 : 0, 150, Easing.OutQuint);
            boxContainer.BorderThickness = selected ? 2 : 0;
            startHandle.ShowLabel = selected;
        }

        private partial class Strip : Container, IHasTooltip
        {
            private readonly GimmickSection section;

            public Strip(GimmickSection section)
            {
                this.section = section;
                RelativeSizeAxes = Axes.X;
                Height = STRIP_SPACING;
            }

            public LocalisableString TooltipText => GimmickSectionTooltip(section);
        }

        public static LocalisableString GimmickSectionTooltip(GimmickSection section) =>
            $"{section.StartTime.ToEditorFormattedString()} - {(section.EndTime < 0 ? "end" : section.EndTime.ToEditorFormattedString())} {(string.IsNullOrWhiteSpace(section.Name) ? "gimmick section" : section.Name)}";

        private partial class DragHandle : FillFlowContainer
        {
            public new Anchor Anchor
            {
                get => base.Anchor;
                init => base.Anchor = value;
            }

            public Action? OnTimeChanged { get; init; }

            public float LabelTop { get; init; }

            public bool ShowLabel
            {
                set => label?.FadeTo(value ? 1 : 0, 150, Easing.OutQuint);
            }

            private readonly GimmickSection section;
            private readonly bool isStartHandle;

            private Container handle = null!;
            private OsuSpriteText? label;
            private (double min, double max)? allowedDragRange;
            private bool dragInProgress;

            [Resolved]
            private EditorBeatmap beatmap { get; set; } = null!;

            [Resolved]
            private EditorClock editorClock { get; set; } = null!;

            [Resolved]
            private Timeline timeline { get; set; } = null!;

            public DragHandle(GimmickSection section, bool isStartHandle)
            {
                this.section = section;
                this.isStartHandle = isStartHandle;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                AutoSizeAxes = Axes.X;
                RelativeSizeAxes = Axes.Y;
                Direction = FillDirection.Horizontal;
                Spacing = new Vector2(5);

                Child = handle = new Container
                {
                    Anchor = Anchor,
                    Origin = Anchor,
                    RelativeSizeAxes = Axes.Y,
                    CornerRadius = 4,
                    Masking = true,
                    Child = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Colour4.White,
                    },
                };

                if (isStartHandle)
                {
                    Add(label = new OsuSpriteText
                    {
                        BypassAutoSizeAxes = Axes.X,
                        Anchor = Anchor,
                        Origin = Anchor,
                        Text = string.IsNullOrWhiteSpace(section.Name) ? "Gimmick" : section.Name,
                        Margin = new MarginPadding { Top = LabelTop },
                        Alpha = 0,
                    });
                }
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                updateState();
                FinishTransforms(true);
            }

            protected override bool OnHover(HoverEvent e)
            {
                updateState();
                return true;
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                updateState();
                base.OnHoverLost(e);
            }

            protected override bool OnClick(ClickEvent e)
            {
                if (e.Button != MouseButton.Left)
                    return false;

                beatmap.SelectedGimmickSection.Value = section;
                return true;
            }

            protected override bool OnDragStart(DragStartEvent e)
            {
                beatmap.BeginChange();
                dragInProgress = true;
                beatmap.SelectedGimmickSection.Value = section;
                updateState();

                double trackLength = Math.Max(1, editorClock.TrackLength);
                double min;
                double max;

                if (isStartHandle)
                {
                    min = Math.Min(0, section.StartTime);
                    double end = section.EndTime < 0 ? trackLength : section.EndTime;
                    max = Math.Max(min, end - MIN_DURATION);
                }
                else
                {
                    min = section.StartTime + MIN_DURATION;
                    max = Math.Max(min, Math.Max(trackLength, section.EndTime));
                }

                allowedDragRange = (min, max);

                return true;
            }

            protected override void OnDrag(DragEvent e)
            {
                base.OnDrag(e);

                Debug.Assert(allowedDragRange != null);

                if (timeline.FindSnappedPositionAndTime(e.ScreenSpaceMousePosition).Time is double time
                    && time >= allowedDragRange.Value.min
                    && time <= allowedDragRange.Value.max)
                {
                    if (isStartHandle)
                    {
                        if (section.StartTime != time)
                        {
                            section.StartTime = time;
                            OnTimeChanged?.Invoke();
                        }
                    }
                    else
                    {
                        if (section.EndTime != time)
                        {
                            section.EndTime = time;
                            OnTimeChanged?.Invoke();
                        }
                    }
                }

                updateState();
            }

            protected override void OnDragEnd(DragEndEvent e)
            {
                if (dragInProgress)
                {
                    dragInProgress = false;

                    // keep the sections ordered by start time.
                    if (isStartHandle && ((IBeatmap)beatmap).Gimmicks is BeatmapGimmicks gimmicks)
                    {
                        gimmicks.Sections.Remove(section);
                        gimmicks.Add(section);
                    }

                    beatmap.EndChange();
                    beatmap.NotifyGimmicksChanged();
                }

                updateState();
                base.OnDragEnd(e);
            }

            private void updateState()
            {
                bool active = IsHovered || IsDragged;

                // tinted by the section's colour through Colour.
                handle.FadeColour(active ? Colour4.White : Colour4.White.Darken(0.15f), 400, Easing.OutQuint);
                handle.ResizeWidthTo(active ? 10 : 8, 400, Easing.OutElasticHalf);
            }

            protected override void Dispose(bool isDisposing)
            {
                base.Dispose(isDisposing);

                if (dragInProgress)
                {
                    dragInProgress = false;
                    beatmap.EndChange();
                }
            }
        }
    }
}
