//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using System.Globalization;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Overlays;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Edit.Gimmicks
{
    /// <summary>
    /// Patchsu (0012): short value labels shown instead of a toolbox group's settings while the editor sidebar is contracted,
    /// like lazer's <c>ExpandableSlider.ContractedLabelText</c>.
    /// </summary>
    public partial class GimmickContractedSummary : FillFlowContainer<TruncatingSpriteText>
    {
        [Resolved]
        private IExpandingContainer? expandingContainer { get; set; }

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        private readonly BindableBool expanded = new BindableBool(true);
        private readonly Drawable expandedContent;
        private readonly List<string> lines = new List<string>();
        private string emptyText = "none";

        /// <param name="expandedContent">The full settings, hidden while contracted.</param>
        /// <param name="toolboxWidth">The expanded width of the sidebar.</param>
        public GimmickContractedSummary(Drawable expandedContent, float toolboxWidth)
        {
            this.expandedContent = expandedContent;

            // keep the settings at the expanded width (the group masks them while it is narrower):
            // text boxes only scroll their text when it changes, so text set while narrow would stay scrolled after expanding.
            expandedContent.RelativeSizeAxes = Axes.None;
            expandedContent.Width = toolboxWidth - 20; // SettingsToolboxGroup's horizontal padding.

            RelativeSizeAxes = Axes.X;
            AutoSizeAxes = Axes.Y;
            Direction = FillDirection.Vertical;
            Spacing = new Vector2(0, 10);
            Alpha = 0;
        }

        /// <summary>
        /// Wraps the settings and this summary into one container, so only the visible one takes up height.
        /// </summary>
        public Container CreateHolder() => new Container
        {
            RelativeSizeAxes = Axes.X,
            AutoSizeAxes = Axes.Y,
            Children = new[] { expandedContent, this },
        };

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (expandingContainer != null)
                expanded.BindTo(expandingContainer.Expanded);

            // like ExpandableSlider: the labels switch at once and the settings fade in, so the two never overlap.
            expanded.BindValueChanged(e =>
            {
                Alpha = e.NewValue ? 0 : 1;
                BypassAutoSizeAxes = e.NewValue ? Axes.Y : Axes.None;

                if (e.NewValue)
                    expandedContent.FadeInFromZero(500, Easing.OutQuint);
                else
                    expandedContent.FadeOut();

                expandedContent.BypassAutoSizeAxes = e.NewValue ? Axes.None : Axes.Y;
            }, true);

            updateLabels();
        }

        /// <summary>
        /// Starts a new set of labels. Add them with <see cref="AddLine"/>, then call <see cref="Commit"/>.
        /// </summary>
        public GimmickContractedSummary Begin(string empty = "none")
        {
            lines.Clear();
            emptyText = empty;
            return this;
        }

        public void AddLine(string line) => lines.Add(line);

        public void Commit()
        {
            if (IsLoaded)
                updateLabels();
        }

        private void updateLabels()
        {
            int count = Math.Max(lines.Count, 1);

            while (Count < count)
            {
                Add(new TruncatingSpriteText
                {
                    RelativeSizeAxes = Axes.X,
                    Font = OsuFont.GetFont(size: OsuFont.DEFAULT_FONT_SIZE),
                });
            }

            for (int i = 0; i < Count; i++)
            {
                var label = Children[i];

                if (i < lines.Count)
                {
                    label.Text = lines[i];
                    label.Colour = Color4.White;
                    label.Alpha = 1;
                }
                else if (i == 0)
                {
                    label.Text = emptyText;
                    label.Colour = colourProvider.Content2;
                    label.Alpha = 1;
                }
                else
                {
                    label.Alpha = 0;
                }
            }
        }

        #region Labels

        public void AddNumber(string name, float value, string suffix = "", bool signed = false)
        {
            if (!float.IsNaN(value))
                lines.Add($"{name}: {Format(value, suffix, signed)}");
        }

        /// <summary>
        /// Adds the acronyms of a section's forced mods, a few per line.
        /// </summary>
        public void AddForcedMods(GimmickSection s)
        {
            var acronyms = new List<string>();
            AddForcedModAcronyms(s, acronyms);

            const int max_line_length = 10;
            string line = string.Empty;

            foreach (string acronym in acronyms)
            {
                if (line.Length > 0 && line.Length + 2 + acronym.Length > max_line_length)
                {
                    lines.Add(line);
                    line = string.Empty;
                }

                line = line.Length > 0 ? $"{line}, {acronym}" : acronym;
            }

            if (line.Length > 0)
                lines.Add(line);
        }

        /// <summary>
        /// Short names of the mods a section forces (also used by the section list).
        /// </summary>
        public static void AddForcedModAcronyms(GimmickSection s, List<string> parts)
        {
            if (s.ForceHidden) parts.Add("HD");
            if (s.HideApproachCircles) parts.Add("No approach");
            if (s.ForceTraceable) parts.Add("TC");
            if (s.ForceHardRock) parts.Add("HR");
            if (s.ForceFlashlight)
                parts.Add(float.IsNaN(s.FlashlightSize) ? "FL" : $"FL {Format(s.FlashlightSize, "x")}");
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
        }

        public static string Format(float value, string suffix = "", bool signed = false)
        {
            value = MathF.Round(value, 2);
            if (value == 0)
                value = 0; // no "-0".

            return $"{(signed && value > 0 ? "+" : string.Empty)}{value.ToString(CultureInfo.InvariantCulture)}{suffix}";
        }

        #endregion
    }
}
