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
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Extensions;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Scoring;
using osu.Game.Screens.Edit;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit
{
    /// <summary>
    /// Patchsu (0012): edits the beatmap's gimmick sections (<see cref="IBeatmap.Gimmicks"/>).
    /// </summary>
    public partial class GimmickSectionToolboxGroup : EditorToolboxGroup
    {
        [Resolved]
        private EditorBeatmap editorBeatmap { get; set; } = null!;

        [Resolved]
        private EditorClock editorClock { get; set; } = null!;

        private readonly Bindable<GimmickSection?> selected = new Bindable<GimmickSection?>();

        // refreshes every field from the selected section.
        private readonly List<Action<GimmickSection>> refreshActions = new List<Action<GimmickSection>>();

        private SectionDropdown dropdown = null!;
        private RoundedButton removeButton = null!;
        private FillFlowContainer settings = null!;
        private FillFlowContainer flashlightSettings = null!;
        private FillFlowContainer hpSettings = null!;
        private FillFlowContainer accuracySettings = null!;
        private FillFlowContainer countSettings = null!;
        private FormTextBox missBox = null!;
        private FormTextBox csBox = null!;
        private FormTextBox arBox = null!;
        private FormTextBox odBox = null!;
        private FormTextBox tickRateBox = null!;

        // true while fields are filled from a section, so that doesn't count as an edit.
        private bool refreshing;

        public GimmickSectionToolboxGroup()
            : base("gimmick sections")
        {
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            Children = new Drawable[]
            {
                dropdown = new SectionDropdown { Caption = "Section" },
                new GridContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    ColumnDimensions = new[] { new Dimension(), new Dimension(GridSizeMode.Absolute, 5), new Dimension() },
                    RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
                    Content = new[]
                    {
                        new Drawable?[]
                        {
                            new RoundedButton { RelativeSizeAxes = Axes.X, Text = "Add here", Action = addSection },
                            null,
                            removeButton = new RoundedButton { RelativeSizeAxes = Axes.X, Text = "Remove", Action = removeSection },
                        }
                    }
                },
                settings = new FillFlowContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(5),
                    Children = new Drawable[]
                    {
                        text("Name", s => s.Name, (s, v) => s.Name = GimmickSection.SanitiseName(v)),
                        time("Start (ms)", s => s.StartTime, (s, v) => s.StartTime = v),
                        new RoundedButton { RelativeSizeAxes = Axes.X, Text = "Start at current time", Action = () => edit(s => s.StartTime = currentTime) },
                        time("End (ms, -1 for map end)", s => s.EndTime, (s, v) => s.EndTime = v < 0 ? -1 : v),
                        new RoundedButton { RelativeSizeAxes = Axes.X, Text = "End at current time", Action = () => edit(s => s.EndTime = currentTime) },
                        check("Force Hidden", s => s.ForceHidden, (s, v) => (s.ForceHidden, s.HideApproachCircles, s.ForceTraceable) = (v, false, s.ForceTraceable && !v)),
                        check("Hide approach circles", s => s.HideApproachCircles, (s, v) => (s.HideApproachCircles, s.ForceHidden, s.ForceTraceable) = (v, false, s.ForceTraceable && !v),
                            "Hidden with \"Only fade approach circles\"."),
                        check("Force Traceable", s => s.ForceTraceable, (s, v) => (s.ForceTraceable, s.ForceHidden, s.HideApproachCircles) = (v, s.ForceHidden && !v, s.HideApproachCircles && !v)),
                        check("Force Hard Rock", s => s.ForceHardRock, (s, v) => s.ForceHardRock = v),
                        check("Force Flashlight", s => s.ForceFlashlight, (s, v) => s.ForceFlashlight = v),
                        flashlightSettings = group(
                            number("Flashlight size", s => s.FlashlightSize, (s, v) => s.FlashlightSize = float.IsNaN(v) ? v : Math.Clamp(v, 0.1f, 4), "1x", "x",
                                "Of the default size. Players who selected Flashlight keep theirs."),
                            check("Fade in over the section", s => s.FlashlightFadeIn, (s, v) => s.FlashlightFadeIn = v)),
                        check("Force Single Tap", s => s.ForceSingleTap, (s, v) => (s.ForceSingleTap, s.ForceAlternate) = (v, s.ForceAlternate && !v)),
                        check("Force Alternate", s => s.ForceAlternate, (s, v) => (s.ForceAlternate, s.ForceSingleTap) = (v, s.ForceSingleTap && !v)),
                        check("Invert if player has it", s => s.RemoveSelectedMods, (s, v) => s.RemoveSelectedMods = v,
                            "Players who already selected a forced mod play this section without it."),
                        csBox = number("Circle size", s => s.CircleSize, (s, v) => s.CircleSize = clamp(v, 0, 11), default, string.Empty),
                        arBox = number("Approach rate", s => s.ApproachRate, (s, v) => s.ApproachRate = clamp(v, -10, 11), default, string.Empty),
                        odBox = number("Overall difficulty", s => s.OverallDifficulty, (s, v) => s.OverallDifficulty = clamp(v, 0, 11), default, string.Empty),
                        tickRateBox = number("Slider tick rate", s => s.SliderTickRate, (s, v) => s.SliderTickRate = clamp(v, 0.1f, 8), default, string.Empty),
                        check("Change gradually", s => s.Gradual, (s, v) => s.Gradual = v,
                            "Difficulty and flashlight size go from the values before the section to these by its end."),
                        check("HP rules", s => s.EnableHP, (s, v) => s.EnableHP = v),
                        hpSettings = group(
                            hpChange("HP on 300", s => s.HP300, (s, v) => s.HP300 = v, 0.03, "Of full HP. Empty keeps lazer's value."),
                            hpChange("HP on 100", s => s.HP100, (s, v) => s.HP100 = v, 0.011),
                            hpChange("HP on 50", s => s.HP50, (s, v) => s.HP50 = v, 0.002),
                            // lazer's miss HP depends on the beatmap's HP drain, see updateDefaults().
                            missBox = hpChange("HP on miss", s => s.HPMiss, (s, v) => s.HPMiss = v, double.NaN),
                            number("Off-beat window (ms)", s => s.OffBeatWindow, (s, v) => s.OffBeatWindow = float.IsNaN(v) ? v : Math.Max(v, 0), "none", string.Empty,
                                "Hits off by more than this also get the HP below."),
                            hpChange("HP on off-beat hits", s => s.OffBeatHP, (s, v) => s.OffBeatHP = v, double.NaN),
                            percent("HP at section start", s => s.HPStart, (s, v) => s.HPStart = clamp(v, 0, 100), "unchanged"),
                            percent("HP cap", s => s.HPCap, (s, v) => s.HPCap = clamp(v, 0, 100), "100%"),
                            check("No drain", s => s.NoDrain, (s, v) => s.NoDrain = v),
                            routing("Slider hits count as", s => s.HPSliders.Hits, (s, v) => s.HPSliders.Hits = v),
                            check("Slider misses count as misses", s => s.HPSliders.Misses, (s, v) => s.HPSliders.Misses = v)),
                        check("No miss", s => s.NoMiss, (s, v) => s.NoMiss = v),
                        check("No slider break", s => s.NoSliderBreak, (s, v) => s.NoSliderBreak = v, "Fails on a missed slider tick, repeat or end."),
                        check("Accuracy requirement", s => s.EnableAccuracy, (s, v) => s.EnableAccuracy = v),
                        accuracySettings = group(
                            percent("Section accuracy", s => s.SectionAccuracy, (s, v) => s.SectionAccuracy = clamp(v, 0, 100), "none",
                                "Fails when the section ends if the accuracy of its notes is lower."),
                            percent("Accuracy up to this point", s => s.PlayAccuracy, (s, v) => s.PlayAccuracy = clamp(v, 0, 100), "none",
                                "Fails when the section ends if the accuracy of the whole play so far is lower.")),
                        check("Count limits", s => s.EnableCountLimits, (s, v) => s.EnableCountLimits = v),
                        countSettings = group(
                            count("Max 300s", s => s.Max300s, (s, v) => s.Max300s = v, "A count, or a percent of the section's notes like 40%."),
                            count("Max 100s", s => s.Max100s, (s, v) => s.Max100s = v),
                            count("Max 50s", s => s.Max50s, (s, v) => s.Max50s = v),
                            count("Max misses", s => s.MaxMisses, (s, v) => s.MaxMisses = v),
                            routing("Slider hits count as", s => s.CountSliders.Hits, (s, v) => s.CountSliders.Hits = v),
                            check("Slider misses count as misses", s => s.CountSliders.Misses, (s, v) => s.CountSliders.Misses = v)),
                    }
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            editorBeatmap.GimmicksChanged += onGimmicksChanged;
            editorBeatmap.BeatmapReprocessed += updateDefaults;
            updateDefaults();
            selected.BindTo(editorBeatmap.SelectedGimmickSection);
            selected.BindValueChanged(_ => refresh());
            dropdown.Current.BindValueChanged(s =>
            {
                if (!refreshing)
                    selected.Value = s.NewValue;
            });

            onGimmicksChanged();
        }

        private List<GimmickSection> sections => ((IBeatmap)editorBeatmap).Gimmicks?.Sections ?? new List<GimmickSection>();

        private double currentTime => Math.Round(editorClock.CurrentTime);

        private void onGimmicksChanged()
        {
            // undo / redo replaces every section: keep the one with the same id selected.
            int? id = selected.Value?.Id;
            var list = sections;

            refreshing = true;
            dropdown.Items = list;
            refreshing = false;

            var match = list.FirstOrDefault(s => s.Id == id) ?? (id == null ? null : list.FirstOrDefault());

            if (selected.Value != match)
                selected.Value = match;
            else
                refresh();
        }

        private void refresh()
        {
            var section = selected.Value;

            dropdown.Alpha = sections.Count > 0 ? 1 : 0;
            removeButton.Enabled.Value = section != null;
            settings.Alpha = section != null ? 1 : 0;

            if (section == null)
                return;

            refreshing = true;

            dropdown.Current.Value = section;

            foreach (var action in refreshActions)
                action(section);

            flashlightSettings.Alpha = section.ForceFlashlight ? 1 : 0;
            hpSettings.Alpha = section.EnableHP ? 1 : 0;
            accuracySettings.Alpha = section.EnableAccuracy ? 1 : 0;
            countSettings.Alpha = section.EnableCountLimits ? 1 : 0;

            refreshing = false;
        }

        private void addSection()
        {
            var list = sections;
            double time = currentTime;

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
            editorBeatmap.NotifyGimmicksChanged();
            selected.Value = section;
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

        /// <summary>
        /// Changes the selected section as one undoable edit.
        /// </summary>
        private void edit(Action<GimmickSection> change)
        {
            var section = selected.Value;
            if (refreshing || section == null)
                return;

            editorBeatmap.BeginChange();

            double startTime = section.StartTime;
            change(section);

            if (section.EndTime >= 0 && section.EndTime <= section.StartTime)
                section.EndTime = -1;

            // keep the sections ordered.
            if (section.StartTime != startTime)
            {
                var gimmicks = ((IBeatmap)editorBeatmap).Gimmicks!;
                gimmicks.Sections.Remove(section);
                gimmicks.Add(section);
            }

            editorBeatmap.EndChange();
            editorBeatmap.NotifyGimmicksChanged();
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (editorBeatmap.IsNotNull())
            {
                editorBeatmap.GimmicksChanged -= onGimmicksChanged;
                editorBeatmap.BeatmapReprocessed -= updateDefaults;
            }
        }

        // the setup screen changing the difficulty reprocesses the beatmap.
        private void updateDefaults()
        {
            var difficulty = editorBeatmap.Difficulty;

            missBox.PlaceholderText = defaultText(IBeatmapDifficultyInfo.DifficultyRange(difficulty.DrainRate, -0.03, -0.125, -0.2));
            csBox.PlaceholderText = formatNumber(difficulty.CircleSize, string.Empty);
            arBox.PlaceholderText = formatNumber(difficulty.ApproachRate, string.Empty);
            odBox.PlaceholderText = formatNumber(difficulty.OverallDifficulty, string.Empty);
            tickRateBox.PlaceholderText = formatNumber((float)difficulty.SliderTickRate, string.Empty);
        }

        private static string defaultText(double hpChange) => $"{formatNumber((float)(hpChange * 100), "%", true)} (default)";

        private static float clamp(float value, float min, float max) => float.IsNaN(value) ? value : Math.Clamp(value, min, max);

        #region Fields

        private static FillFlowContainer group(params Drawable[] children) => new FillFlowContainer
        {
            RelativeSizeAxes = Axes.X,
            AutoSizeAxes = Axes.Y,
            Direction = FillDirection.Vertical,
            Spacing = new Vector2(5),
            Padding = new MarginPadding { Left = 10 },
            Children = children,
        };

        private FormCheckBox check(LocalisableString caption, Func<GimmickSection, bool> get, Action<GimmickSection, bool> set, LocalisableString hint = default)
        {
            var checkBox = new FormCheckBox { Caption = caption, HintText = hint };
            checkBox.Current.BindValueChanged(v => edit(s => set(s, v.NewValue)));
            refreshActions.Add(s => checkBox.Current.Value = get(s));
            return checkBox;
        }

        private FormTextBox text(LocalisableString caption, Func<GimmickSection, string> get, Action<GimmickSection, string> set)
        {
            var textBox = new FormTextBox { Caption = caption };
            textBox.OnCommit += (_, _) => edit(s => set(s, textBox.Current.Value));
            refreshActions.Add(s => textBox.Current.Value = get(s));
            return textBox;
        }

        // number fields are plain text boxes: FormNumberBox only takes the system culture's decimal separator, these always use ".".
        private FormTextBox time(LocalisableString caption, Func<GimmickSection, double> get, Action<GimmickSection, double> set)
        {
            var box = new FormTextBox { Caption = caption };
            box.OnCommit += (_, _) =>
            {
                if (double.TryParse(box.Current.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && GimmickSection.IsValidTime(value))
                    edit(s => set(s, Math.Round(value)));
                else
                    refresh();
            };
            refreshActions.Add(s => box.Current.Value = Math.Round(get(s)).ToString(CultureInfo.InvariantCulture));
            return box;
        }

        /// <summary>
        /// A HP change in percent of full HP, positive gives HP.
        /// </summary>
        private FormTextBox hpChange(LocalisableString caption, Func<GimmickSection, float> get, Action<GimmickSection, float> set, double lazerValue, LocalisableString hint = default)
            => number(caption, get, (s, v) => set(s, clamp(v, -100, 100)), double.IsNaN(lazerValue) ? "unchanged" : defaultText(lazerValue), "%", hint, true);

        private FormTextBox percent(LocalisableString caption, Func<GimmickSection, float> get, Action<GimmickSection, float> set, LocalisableString placeholder, LocalisableString hint = default)
            => number(caption, get, set, placeholder, "%", hint);

        // the suffix is optional when typing. Empty is NaN.
        private FormTextBox number(LocalisableString caption, Func<GimmickSection, float> get, Action<GimmickSection, float> set, LocalisableString placeholder, string suffix,
                                   LocalisableString hint = default, bool signed = false)
        {
            var box = new FormTextBox { Caption = caption, HintText = hint, PlaceholderText = placeholder };
            box.OnCommit += (_, _) => edit(s => set(s, parseNumber(box.Current.Value, suffix)));
            refreshActions.Add(s => box.Current.Value = formatNumber(get(s), suffix, signed));
            return box;
        }

        // a count, or a percent of the section's notes. Empty is unlimited.
        private FormTextBox count(LocalisableString caption, Func<GimmickSection, CountLimit> get, Action<GimmickSection, CountLimit> set, LocalisableString hint = default)
        {
            var box = new FormTextBox { Caption = caption, HintText = hint, PlaceholderText = "unlimited" };
            box.OnCommit += (_, _) => edit(s => set(s, CountLimit.Parse(box.Current.Value)));
            refreshActions.Add(s => box.Current.Value = get(s).ToString() ?? string.Empty);
            return box;
        }

        private static float parseNumber(string text, string suffix)
        {
            text = text.Trim();
            if (suffix.Length > 0 && text.EndsWith(suffix, StringComparison.Ordinal))
                text = text[..^suffix.Length];

            return GimmickSection.ParseNumber(text.Trim());
        }

        private static string formatNumber(float value, string suffix, bool signed = false)
        {
            if (float.IsNaN(value))
                return string.Empty;

            value = MathF.Round(value, 3);
            if (value == 0)
                value = 0; // no "-0".

            return $"{(signed && value > 0 ? "+" : string.Empty)}{value.ToString(CultureInfo.InvariantCulture)}{suffix}";
        }

        private FormDropdown<HitResult> routing(LocalisableString caption, Func<GimmickSection, HitResult> get, Action<GimmickSection, HitResult> set)
        {
            var routingDropdown = new RoutingDropdown { Caption = caption, Items = new[] { HitResult.None, HitResult.Great, HitResult.Ok, HitResult.Meh } };
            routingDropdown.Current.BindValueChanged(v => edit(s => set(s, v.NewValue)));
            refreshActions.Add(s => routingDropdown.Current.Value = get(s));
            return routingDropdown;
        }

        private partial class RoutingDropdown : FormDropdown<HitResult>
        {
            protected override LocalisableString GenerateItemText(HitResult item) => item switch
            {
                HitResult.Great => "300",
                HitResult.Ok => "100",
                HitResult.Meh => "50",
                _ => "Nothing"
            };
        }

        private partial class SectionDropdown : FormDropdown<GimmickSection?>
        {
            protected override LocalisableString GenerateItemText(GimmickSection? item)
            {
                if (item == null)
                    return string.Empty;

                string time = item.StartTime.ToEditorFormattedString();
                return string.IsNullOrEmpty(item.Name) ? time : $"{time} {item.Name}";
            }
        }

        #endregion
    }
}
