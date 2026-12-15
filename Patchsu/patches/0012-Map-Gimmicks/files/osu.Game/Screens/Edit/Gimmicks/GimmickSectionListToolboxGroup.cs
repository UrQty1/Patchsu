// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Extensions;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays;
using osu.Game.Rulesets.Edit;
using osu.Game.Screens.Edit.Compose.Components.Timeline;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Edit.Gimmicks
{
    /// <summary>
    /// Patchsu (0012): left sidebar on <see cref="GimmicksScreen"/> listing all gimmick sections with add/remove controls.
    /// </summary>
    public partial class GimmickSectionListToolboxGroup : EditorToolboxGroup
    {
        [Resolved]
        private EditorBeatmap editorBeatmap { get; set; } = null!;

        [Resolved]
        private EditorClock editorClock { get; set; } = null!;

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        [Resolved]
        private OsuColour colours { get; set; } = null!;

        private readonly Bindable<GimmickSection?> selected = new Bindable<GimmickSection?>();

        private RoundedButton removeButton = null!;
        private OsuSpriteText emptyText = null!;
        private FillFlowContainer<SectionRow> rows = null!;

        // the add / remove buttons (top of the sidebar, so they don't move), or the list of sections.
        private readonly bool buttons;

        public GimmickSectionListToolboxGroup(bool buttons)
            : base(buttons ? "create gimmick" : "gimmick list")
        {
            this.buttons = buttons;
            Spacing = new Vector2(0, 8);
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            if (!buttons)
            {
                Children = new Drawable[]
                {
                    emptyText = new TruncatingSpriteText
                    {
                        RelativeSizeAxes = Axes.X,
                        Text = "No gimmick sections yet.",
                        Font = OsuFont.GetFont(size: 13),
                        Colour = colourProvider.Content2,
                    },
                    rows = new FillFlowContainer<SectionRow>
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(0, 4),
                    },
                };
                return;
            }

            Children = new Drawable[]
            {
                new GridContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    ColumnDimensions = new[]
                    {
                        new Dimension(GridSizeMode.Relative, 0.56f),
                        new Dimension(GridSizeMode.Absolute, 5),
                        new Dimension(),
                    },
                    RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
                    Content = new[]
                    {
                        new Drawable?[]
                        {
                            new RoundedButton
                            {
                                RelativeSizeAxes = Axes.X,
                                Height = 30,
                                Text = "Add section",
                                Action = addSection,
                            },
                            null,
                            removeButton = new RoundedButton
                            {
                                RelativeSizeAxes = Axes.X,
                                Height = 30,
                                Text = "Remove",
                                BackgroundColour = colours.Red3,
                                Action = removeSection,
                            },
                        }
                    }
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            editorBeatmap.GimmicksChanged += onGimmicksChanged;
            selected.BindTo(editorBeatmap.SelectedGimmickSection);
            selected.BindValueChanged(_ => updateSelection());

            onGimmicksChanged();
        }

        private List<GimmickSection> sections => ((IBeatmap)editorBeatmap).Gimmicks?.Sections ?? new List<GimmickSection>();

        private void onGimmicksChanged()
        {
            // undo / redo replaces every section instance: keep the one with the same id selected.
            int? id = selected.Value?.Id;
            var list = sections;
            var match = list.FirstOrDefault(s => s.Id == id) ?? (id == null ? null : list.FirstOrDefault());

            if (!ReferenceEquals(selected.Value, match))
                selected.Value = match;

            rebuildRows(list);
        }

        private void rebuildRows(List<GimmickSection> list)
        {
            if (buttons)
            {
                removeButton.Enabled.Value = selected.Value != null;
                return;
            }

            rows.Clear();
            emptyText.Alpha = list.Count == 0 ? 1 : 0;

            foreach (var section in list)
            {
                rows.Add(new SectionRow(section, selectSection)
                {
                    Selected = ReferenceEquals(section, selected.Value),
                });
            }

        }

        private void updateSelection()
        {
            var current = selected.Value;

            if (buttons)
            {
                removeButton.Enabled.Value = current != null;
                return;
            }

            foreach (var row in rows)
                row.Selected = ReferenceEquals(row.Section, current);
        }

        private void selectSection(GimmickSection section)
        {
            // schedule so any focused setting textbox commits its pending edit to the previous section before switching.
            Schedule(() =>
            {
                editorBeatmap.SelectedGimmickSection.Value = section;
                editorClock.SeekSmoothlyTo(section.StartTime);
            });
        }

        private void addSection()
        {
            var list = sections;
            double time = Math.Round(editorClock.CurrentTime);

            // don't start two sections at the same time.
            while (list.Any(s => s.StartTime == time))
                time++;

            var section = new GimmickSection
            {
                Id = list.Count > 0 ? list.Max(s => s.Id) + 1 : 0,
                StartTime = time,
                EndTime = list.FirstOrDefault(s => s.StartTime > time)?.StartTime ?? -1,
            };

            editorBeatmap.BeginChange();

            (((IBeatmap)editorBeatmap).Gimmicks ??= new BeatmapGimmicks()).Add(section);

            editorBeatmap.EndChange();
            selected.Value = section;
            editorBeatmap.NotifyGimmicksChanged();
        }

        private void removeSection()
        {
            var section = selected.Value;
            if (section == null)
                return;

            var gimmicks = ((IBeatmap)editorBeatmap).Gimmicks!;
            int index = gimmicks.Sections.IndexOf(section);

            editorBeatmap.BeginChange();

            gimmicks.Sections.Remove(section);
            if (gimmicks.Sections.Count == 0)
                ((IBeatmap)editorBeatmap).Gimmicks = null;

            editorBeatmap.EndChange();

            selected.Value = gimmicks.Sections.Count > 0 ? gimmicks.Sections[Math.Min(index, gimmicks.Sections.Count - 1)] : null;
            editorBeatmap.NotifyGimmicksChanged();
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (editorBeatmap.IsNotNull())
                editorBeatmap.GimmicksChanged -= onGimmicksChanged;
        }

        private static string summarise(GimmickSection s)
        {
            var parts = new List<string>();

            if (s.ForceHidden) parts.Add("HD");
            if (s.HideApproachCircles) parts.Add("No approach");
            if (s.ForceTraceable) parts.Add("TC");
            if (s.ForceHardRock) parts.Add("HR");
            if (s.ForceFlashlight)
                parts.Add(float.IsNaN(s.FlashlightSize) ? "FL" : $"FL {format(s.FlashlightSize)}x");
            if (s.ForceSingleTap) parts.Add("SG");
            if (s.ForceAlternate) parts.Add("AL");
            if (s.ForceOneEye) parts.Add("OE");
            if (s.ForceClickControl) parts.Add("CC");
            if (s.ForceMetronome) parts.Add("ME");
            if (s.ForceHitSounder) parts.Add("HS");
            if (s.ForceMafham) parts.Add("MH");

            string? speed = s.SpeedMod switch
            {
                GimmickSpeedMod.DoubleTime => "DT",
                GimmickSpeedMod.Nightcore => "NC",
                GimmickSpeedMod.HalfTime => "HT",
                GimmickSpeedMod.Daycore => "DC",
                GimmickSpeedMod.WindUp => "WU",
                GimmickSpeedMod.WindDown => "WD",
                _ => null,
            };

            if (speed != null) parts.Add(speed);
            foreach (var mod in s.ParsedMods) parts.Add(mod.Acronym);
            if (s.RemoveSelectedMods && s.ForcesMods) parts.Add("Invert");
            if (s.RemoveClashingMods && s.ForcesMods) parts.Add("Remove clashing");

            if (!float.IsNaN(s.CircleSize)) parts.Add($"CS {format(s.CircleSize)}");
            if (!float.IsNaN(s.ApproachRate)) parts.Add($"AR {format(s.ApproachRate)}");
            if (!float.IsNaN(s.OverallDifficulty)) parts.Add($"OD {format(s.OverallDifficulty)}");
            if (!float.IsNaN(s.DrainRate)) parts.Add($"HP {format(s.DrainRate)}");
            if (!float.IsNaN(s.SliderTickRate)) parts.Add($"Tick {format(s.SliderTickRate)}");
            if (s.Gradual && (s.ChangesDifficulty || (s.ForceFlashlight && !float.IsNaN(s.FlashlightSize))))
                parts.Add("Gradual");

            if (s.EnableHP) parts.Add("HP");
            if (s.NoMiss) parts.Add("No miss");
            if (s.NoSliderBreak) parts.Add("No SB");
            if (s.EnableAccuracy) parts.Add("Acc");
            if (s.EnableCountLimits) parts.Add("Limits");

            return parts.Count > 0 ? string.Join(", ", parts) : "No effects";
        }

        private static string format(float value)
        {
            value = MathF.Round(value, 2);
            if (value == 0)
                value = 0;

            return value.ToString(CultureInfo.InvariantCulture);
        }

        private partial class SectionRow : OsuClickableContainer
        {
            public GimmickSection Section { get; }

            private readonly string summary;
            private bool selected;

            public bool Selected
            {
                get => selected;
                set
                {
                    if (selected == value)
                        return;

                    selected = value;
                    if (IsLoaded)
                        updateState();
                }
            }

            [Resolved]
            private OverlayColourProvider colourProvider { get; set; } = null!;

            [Resolved]
            private OsuColour colours { get; set; } = null!;

            private Box background = null!;
            private TruncatingSpriteText nameText = null!;
            private TruncatingSpriteText timeText = null!;
            private TruncatingSpriteText summaryText = null!;

            public override LocalisableString TooltipText => summary == "No effects"
                ? TimelineGimmickSection.GimmickSectionTooltip(Section)
                : $"{TimelineGimmickSection.GimmickSectionTooltip(Section)} ({summary})";

            public SectionRow(GimmickSection section, Action<GimmickSection> onClick)
            {
                Section = section;
                summary = summarise(section);

                RelativeSizeAxes = Axes.X;
                AutoSizeAxes = Axes.Y;
                CornerRadius = 4;
                Masking = true;

                Action = () => onClick(Section);
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                string name = string.IsNullOrWhiteSpace(Section.Name) ? "Gimmick section" : Section.Name;
                string timeRange = $"{Section.StartTime.ToEditorFormattedString()} - {(Section.EndTime < 0 ? "end" : Section.EndTime.ToEditorFormattedString())}";

                Children = new Drawable[]
                {
                    background = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = colourProvider.Background3,
                    },
                    new Box
                    {
                        RelativeSizeAxes = Axes.Y,
                        Width = 4,
                        Colour = TimelineGimmickSection.GetColour(colours, Section),
                    },
                    new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Padding = new MarginPadding { Left = 10, Right = 8, Vertical = 6 },
                        Spacing = new Vector2(0, 2),
                        Children = new Drawable[]
                        {
                            nameText = new TruncatingSpriteText
                            {
                                RelativeSizeAxes = Axes.X,
                                Text = name,
                                Font = OsuFont.GetFont(size: 14, weight: FontWeight.Bold),
                            },
                            timeText = new TruncatingSpriteText
                            {
                                RelativeSizeAxes = Axes.X,
                                Text = timeRange,
                                Font = OsuFont.GetFont(size: 12),
                            },
                            summaryText = new TruncatingSpriteText
                            {
                                RelativeSizeAxes = Axes.X,
                                Text = summary,
                                Font = OsuFont.GetFont(size: 11),
                            },
                        }
                    },
                };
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
                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                base.OnHoverLost(e);
                updateState();
            }

            private void updateState()
            {
                Color4 bg = selected
                    ? colourProvider.Colour4
                    : IsHovered ? colourProvider.Background2 : colourProvider.Background3;

                background.FadeColour(bg, 100, Easing.OutQuint);
                nameText.Colour = selected ? Color4.White : colourProvider.Content1;
                timeText.Colour = selected ? colourProvider.Content1 : colourProvider.Content2;
                summaryText.Colour = selected ? colourProvider.Light1 : colourProvider.Light3;
            }
        }
    }
}
