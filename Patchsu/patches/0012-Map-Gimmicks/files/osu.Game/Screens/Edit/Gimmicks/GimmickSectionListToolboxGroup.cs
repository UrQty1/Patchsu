//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Extensions;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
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
    public partial class GimmickSectionListToolboxGroup : EditorToolboxGroup, ExpandingToolboxContainer.IHasScrollAnchor
    {
        [Resolved]
        private EditorBeatmap editorBeatmap { get; set; } = null!;

        [Resolved]
        private EditorClock editorClock { get; set; } = null!;

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        [Resolved]
        private OsuColour colours { get; set; } = null!;

        [Resolved]
        private IExpandingContainer? expandingContainer { get; set; }

        private readonly Bindable<GimmickSection?> selected = new Bindable<GimmickSection?>();
        private readonly BindableBool expanded = new BindableBool(true);

        private ToolboxButton removeButton = null!;
        private OsuSpriteText emptyText = null!;
        private FillFlowContainer<SectionRow> rows = null!;

        // the add / remove buttons (top of the sidebar, so they don't move), or the list of sections.
        private readonly bool buttons;

        public GimmickSectionListToolboxGroup(bool buttons)
            : base(buttons ? "create" : "list")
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

            Spacing = new Vector2(0, 5);
            Children = new Drawable[]
            {
                new ToolboxButton("Add section", "Add", FontAwesome.Solid.Plus) { Action = addSection },
                removeButton = new ToolboxButton("Remove section", "Remove", FontAwesome.Solid.Trash) { Action = removeSection },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            editorBeatmap.GimmicksChanged += onGimmicksChanged;
            selected.BindTo(editorBeatmap.SelectedGimmickSection);
            selected.BindValueChanged(_ => updateSelection());

            onGimmicksChanged();

            if (!buttons && expandingContainer != null)
            {
                expanded.BindTo(expandingContainer.Expanded);
                expanded.BindValueChanged(e =>
                {
                    emptyText.Text = e.NewValue ? "No gimmick sections yet." : "none";

                    foreach (var row in rows)
                        row.Contracted = !e.NewValue;
                }, true);
            }
        }

        // keep the hovered section in place while the sidebar expands or contracts.
        public Drawable? GetScrollAnchor(Vector2 screenSpacePosition) => buttons ? null : rows.FirstOrDefault(r => r.Contains(screenSpacePosition));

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
                rows.Add(new SectionRow(section, rows.Count + 1, selectSection)
                {
                    Selected = ReferenceEquals(section, selected.Value),
                    Contracted = !expanded.Value,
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

            GimmickContractedSummary.AddForcedModAcronyms(s, parts);
            if (s.RemoveSelectedMods && s.ForcesMods) parts.Add("Invert");
            if (s.RemoveClashingMods && s.ForcesMods) parts.Add("Remove clashing");

            if (!float.IsNaN(s.CircleSize)) parts.Add($"CS {GimmickContractedSummary.Format(s.CircleSize)}");
            if (!float.IsNaN(s.ApproachRate)) parts.Add($"AR {GimmickContractedSummary.Format(s.ApproachRate)}");
            if (!float.IsNaN(s.OverallDifficulty)) parts.Add($"OD {GimmickContractedSummary.Format(s.OverallDifficulty)}");
            if (!float.IsNaN(s.DrainRate)) parts.Add($"HP {GimmickContractedSummary.Format(s.DrainRate)}");
            if (!float.IsNaN(s.SliderTickRate)) parts.Add($"Tick {GimmickContractedSummary.Format(s.SliderTickRate)}");
            if (s.Gradual && (s.ChangesDifficulty || (s.ForceFlashlight && !float.IsNaN(s.FlashlightSize))))
                parts.Add("Gradual");

            if (s.EnableHP) parts.Add("HP");
            if (s.NoMiss) parts.Add("No miss");
            if (s.NoSliderBreak) parts.Add("No SB");
            if (s.EnableAccuracy) parts.Add("Acc");
            if (s.EnableCountLimits) parts.Add("Limits");

            return parts.Count > 0 ? string.Join(", ", parts) : "No effects";
        }

        /// <summary>
        /// A button styled like the Compose tab's toolbox buttons (<see cref="Components.EditorToolButton"/>), with a shorter label while the sidebar is contracted.
        /// </summary>
        private partial class ToolboxButton : OsuButton
        {
            [Resolved]
            private IExpandingContainer? expandingContainer { get; set; }

            private readonly BindableBool expanded = new BindableBool(true);
            private readonly LocalisableString expandedText;
            private readonly LocalisableString contractedText;
            private readonly IconUsage iconUsage;

            public ToolboxButton(LocalisableString expandedText, LocalisableString contractedText, IconUsage icon)
            {
                this.expandedText = expandedText;
                this.contractedText = contractedText;
                iconUsage = icon;

                RelativeSizeAxes = Axes.X;
                Text = expandedText;
            }

            [BackgroundDependencyLoader]
            private void load(OverlayColourProvider colourProvider)
            {
                BackgroundColour = colourProvider.Background3;

                Add(new SpriteIcon
                {
                    Icon = iconUsage,
                    Blending = BlendingParameters.Additive,
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Size = new Vector2(20),
                    X = 10,
                    Colour = colourProvider.Background3.Darken(0.5f),
                });
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                if (expandingContainer != null)
                    expanded.BindTo(expandingContainer.Expanded);

                expanded.BindValueChanged(e => Text = e.NewValue ? expandedText : contractedText, true);
            }

            protected override SpriteText CreateText() => new OsuSpriteText
            {
                Depth = -1,
                Origin = Anchor.CentreLeft,
                Anchor = Anchor.CentreLeft,
                X = 40f
            };
        }

        private partial class SectionRow : OsuClickableContainer
        {
            public GimmickSection Section { get; }

            private readonly string summary;
            private readonly int number;
            private bool selected;
            private bool contracted;

            /// <summary>
            /// Shows only the section's number, for the contracted sidebar.
            /// </summary>
            public bool Contracted
            {
                get => contracted;
                set
                {
                    if (contracted == value)
                        return;

                    contracted = value;
                    if (IsLoaded)
                        updateContracted();
                }
            }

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
            private FillFlowContainer details = null!;
            private Container compact = null!;
            private OsuSpriteText numberText = null!;
            private TruncatingSpriteText compactNameText = null!;

            public override LocalisableString TooltipText => summary == "No effects"
                ? TimelineGimmickSection.GimmickSectionTooltip(Section)
                : $"{TimelineGimmickSection.GimmickSectionTooltip(Section)} ({summary})";

            public SectionRow(GimmickSection section, int number, Action<GimmickSection> onClick)
            {
                Section = section;
                this.number = number;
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
                    compact = new Container
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Padding = new MarginPadding { Left = 10, Right = 6, Vertical = 6 },
                        Children = new Drawable[]
                        {
                            numberText = new OsuSpriteText
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Text = number.ToString(CultureInfo.InvariantCulture),
                                Font = OsuFont.GetFont(size: 14, weight: FontWeight.Bold),
                            },
                            new Container
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Padding = new MarginPadding { Left = number < 10 ? 14 : 22 },
                                Child = compactNameText = new TruncatingSpriteText
                                {
                                    RelativeSizeAxes = Axes.X,
                                    Text = name,
                                    Font = OsuFont.GetFont(size: 12),
                                },
                            },
                        },
                    },
                    details = new FillFlowContainer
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

                updateContracted();
                updateState();
                FinishTransforms(true);
            }

            private void updateContracted()
            {
                compact.Alpha = contracted ? 1 : 0;
                compact.BypassAutoSizeAxes = contracted ? Axes.None : Axes.Y;
                details.Alpha = contracted ? 0 : 1;
                details.BypassAutoSizeAxes = contracted ? Axes.Y : Axes.None;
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
                nameText.Colour = numberText.Colour = selected ? Color4.White : colourProvider.Content1;
                timeText.Colour = compactNameText.Colour = selected ? colourProvider.Content1 : colourProvider.Content2;
                summaryText.Colour = selected ? colourProvider.Light1 : colourProvider.Light3;
            }
        }
    }
}
