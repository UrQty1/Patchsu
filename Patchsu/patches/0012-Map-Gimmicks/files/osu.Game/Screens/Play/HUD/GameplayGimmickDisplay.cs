// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Overlays.SkinEditor;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Skinning;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Play.HUD
{
    /// <summary>
    /// Patchsu (0012): skinnable gameplay HUD element displaying the active or upcoming map gimmick section's
    /// mods, difficulty values, HP rules, fail rules and timer.
    /// </summary>
    public partial class GameplayGimmickDisplay : CompositeDrawable, ISerialisableDrawable
    {
        public const float IDLE_ALPHA = 0.3f;

        private const float skin_editor_idle_alpha = 0.85f;
        private const double panel_fade_duration = 300;
        private const double panel_resize_duration = 250;
        private const double line_fade_in_duration = 220;
        private const double line_fade_out_duration = 120;
        private const float min_panel_width = 140;
        private const float max_line_width = 380;

        /// <summary>
        /// Real time (ms) the panel keeps showing an ended section before dimming, so small gaps between sections
        /// (e.g. sections bound to notes) don't make it flicker.
        /// </summary>
        private const double idle_hold_duration = 1000;

        public bool UsesFixedAnchor { get; set; }

        [Resolved]
        private HUDOverlay hudOverlay { get; set; } = null!;

        [Resolved(CanBeNull = true)]
        private IGameplayClock? gameplayClock { get; set; }

        [Resolved(CanBeNull = true)]
        private SkinEditor? skinEditor { get; set; }

        [Resolved(CanBeNull = true)]
        private SkinEditorOverlay? skinEditorOverlay { get; set; }

        private readonly IBindable<Visibility> skinEditorState = new Bindable<Visibility>();

        private Container content = null!;
        private OsuSpriteText nameText = null!;
        private OsuSpriteText modsText = null!;
        private OsuSpriteText difficultyText = null!;
        private OsuSpriteText hpRulesText = null!;
        private OsuSpriteText failRulesText = null!;
        private OsuSpriteText timerLabelText = null!;
        private OsuSpriteText timerValueText = null!;
        private Box progressFill = null!;

        private readonly List<GimmickSection> activeSections = new List<GimmickSection>();
        private readonly List<GimmickSection> activeFailSections = new List<GimmickSection>();
        private readonly List<GimmickSection> lastFailSections = new List<GimmickSection>();
        private readonly List<GimmickSection> lastModFallbackSections = new List<GimmickSection>();
        private readonly StringBuilder builder = new StringBuilder(128);

        private DisplayMode displayMode = DisplayMode.Uninitialized;
        private float targetContentAlpha = -1f;
        private bool modsVisible;
        private bool difficultyVisible;
        private bool hpRulesVisible;
        private bool failRulesVisible;
        private bool timerValueVisible;
        private string? lastName;
        private string? lastTimerLabel;
        private int lastTimerSeconds = int.MinValue;
        private int lastModIntervalIndex = int.MinValue;
        private GimmickSection? lastHpSection;
        private bool hasInitialHpCheck;
        private bool hasInitialFailCheck;
        private bool hasInitialModsCheck;
        private float lastProgress = -1f;
        private DifficultyKey? lastDifficultyKey;

        internal bool IsActiveForLayout => displayMode is DisplayMode.Active or DisplayMode.Idle or DisplayMode.Preview;
        internal bool IsPanelVisible => displayMode is DisplayMode.Active or DisplayMode.Idle or DisplayMode.Preview;
        internal bool IsPanelActive => displayMode == DisplayMode.Active;
        internal float PanelTargetAlpha => targetContentAlpha < 0 ? content.Alpha : targetContentAlpha;
        internal float PanelDrawWidth => content.DrawWidth;
        internal string SectionNameText => nameText.Text.ToString();
        internal string ModsText => modsVisible ? modsText.Text.ToString() : string.Empty;
        internal string DifficultyText => difficultyVisible ? difficultyText.Text.ToString() : string.Empty;
        internal string HPRulesText => hpRulesVisible ? hpRulesText.Text.ToString() : string.Empty;
        internal string FailRulesText => failRulesVisible ? failRulesText.Text.ToString() : string.Empty;
        internal string EndsInText => timerValueVisible ? $"{timerLabelText.Text}{timerValueText.Text}" : timerLabelText.Text.ToString();
        internal float SectionProgress => progressFill.Width;

        public GameplayGimmickDisplay()
        {
            AutoSizeAxes = Axes.Both;
            AlwaysPresent = true;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            InternalChild = content = new Container
            {
                AutoSizeAxes = Axes.Both,
                AutoSizeDuration = (float)panel_resize_duration,
                AutoSizeEasing = Easing.OutQuint,
                CornerRadius = 6,
                Masking = true,
                Alpha = 0,
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Color4.Black.Opacity(0.58f),
                    },
                    new Container
                    {
                        Width = min_panel_width,
                        Height = 1,
                        Alpha = 0,
                    },
                    new FillFlowContainer
                    {
                        AutoSizeAxes = Axes.Both,
                        Direction = FillDirection.Vertical,
                        LayoutDuration = (float)panel_resize_duration,
                        LayoutEasing = Easing.OutQuint,
                        Padding = new MarginPadding { Horizontal = 10, Top = 6, Bottom = 9 },
                        Spacing = new Vector2(0, 2),
                        Children = new Drawable[]
                        {
                            nameText = new TruncatingSpriteText
                            {
                                Font = OsuFont.GetFont(size: 16, weight: FontWeight.SemiBold),
                                Colour = Color4.White,
                                Shadow = true,
                                ShowTooltip = false,
                                MaxWidth = max_line_width,
                            },
                            modsText = new TruncatingSpriteText
                            {
                                Font = OsuFont.GetFont(size: 14, weight: FontWeight.Medium),
                                Colour = Color4.White.Opacity(0.92f),
                                Shadow = true,
                                ShowTooltip = false,
                                MaxWidth = max_line_width,
                                Alpha = 0,
                                BypassAutoSizeAxes = Axes.Both,
                            },
                            difficultyText = new TruncatingSpriteText
                            {
                                Font = OsuFont.GetFont(size: 14, weight: FontWeight.Medium),
                                Colour = Color4.White.Opacity(0.92f),
                                Shadow = true,
                                ShowTooltip = false,
                                MaxWidth = max_line_width,
                                Alpha = 0,
                                BypassAutoSizeAxes = Axes.Both,
                            },
                            hpRulesText = new TruncatingSpriteText
                            {
                                Font = OsuFont.GetFont(size: 14, weight: FontWeight.Medium),
                                Colour = Color4.White.Opacity(0.92f),
                                Shadow = true,
                                ShowTooltip = false,
                                MaxWidth = max_line_width,
                                Alpha = 0,
                                BypassAutoSizeAxes = Axes.Both,
                            },
                            failRulesText = new TruncatingSpriteText
                            {
                                Font = OsuFont.GetFont(size: 14, weight: FontWeight.Medium),
                                Colour = Color4.White.Opacity(0.92f),
                                Shadow = true,
                                ShowTooltip = false,
                                MaxWidth = max_line_width,
                                Alpha = 0,
                                BypassAutoSizeAxes = Axes.Both,
                            },
                            new FillFlowContainer
                            {
                                AutoSizeAxes = Axes.Both,
                                Direction = FillDirection.Horizontal,
                                Children = new Drawable[]
                                {
                                    timerLabelText = new OsuSpriteText
                                    {
                                        Font = OsuFont.GetFont(size: 14, weight: FontWeight.Medium),
                                        Colour = Color4.White.Opacity(0.88f),
                                        Shadow = true,
                                    },
                                    timerValueText = new OsuSpriteText
                                    {
                                        Font = OsuFont.GetFont(size: 14, weight: FontWeight.Medium, fixedWidth: true),
                                        Colour = Color4.White.Opacity(0.88f),
                                        Shadow = true,
                                        Alpha = 0,
                                        BypassAutoSizeAxes = Axes.Both,
                                    },
                                },
                            },
                        },
                    },
                    new Container
                    {
                        Anchor = Anchor.BottomLeft,
                        Origin = Anchor.BottomLeft,
                        RelativeSizeAxes = Axes.X,
                        Height = 3,
                        Children = new Drawable[]
                        {
                            new Box
                            {
                                RelativeSizeAxes = Axes.Both,
                                Colour = Color4.White.Opacity(0.16f),
                            },
                            progressFill = new Box
                            {
                                RelativeSizeAxes = Axes.Both,
                                Width = 0,
                                Colour = Color4.White.Opacity(0.85f),
                            },
                        },
                    },
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (skinEditorOverlay != null)
            {
                skinEditorState.BindTo(skinEditorOverlay.State);
                skinEditorState.BindValueChanged(_ => updateState(immediate: false));
            }

            updateState(immediate: true);
            content.FinishTransforms(true);
        }

        protected override void Update()
        {
            base.Update();
            updateState(immediate: false);
        }

        private bool isSkinEditorOpen => skinEditor != null || skinEditorState.Value == Visibility.Visible;

        private void updateState(bool immediate)
        {
            // Toolbox thumbnails always show the sample preview so the component is readable in SkinComponentToolbox.
            if (skinEditor != null)
            {
                applyPreviewState(immediate);
                return;
            }

            var timeline = hudOverlay.GimmickTimeline;
            if (timeline == null)
            {
                if (skinEditorState.Value == Visibility.Visible)
                    applyPreviewState(immediate);
                else
                    applyHiddenState(immediate);

                return;
            }

            double time = gameplayClock?.CurrentTime ?? Clock.CurrentTime;
            double rate = gameplayClock != null ? Math.Max(0.1, Math.Abs(gameplayClock.GetTrueGameplayRate())) : 1.0;

            updatePanel(timeline, time, rate, immediate);
        }

        private void applyHiddenState(bool immediate)
        {
            if (displayMode == DisplayMode.Hidden)
                return;

            displayMode = DisplayMode.Hidden;
            setContentAlpha(0, immediate);
        }

        private void applyPreviewState(bool immediate)
        {
            if (displayMode == DisplayMode.Preview)
                return;

            displayMode = DisplayMode.Preview;
            resetCachedLines();

            setName("Gimmick");
            setOptionalLine(modsText, "Mods: HD, FL", ref modsVisible, immediate);
            setOptionalLine(difficultyText, "Difficulty: CS5 AR9 OD9 HP6", ref difficultyVisible, immediate);
            setOptionalLine(hpRulesText, null, ref hpRulesVisible, immediate);
            setOptionalLine(failRulesText, null, ref failRulesVisible, immediate);
            setTimer("Ends in: ", 15);
            setProgress(0.5f, animate: false);
            setContentAlpha(1f, immediate);
        }

        private void updatePanel(GimmickGameplayTimeline timeline, double time, double rate, bool immediate)
        {
            activeSections.Clear();
            activeFailSections.Clear();

            var sections = timeline.Gimmicks.Sections;
            GimmickSection? hpSection = null;
            GimmickSection? nextSection = null;
            string activeName = string.Empty;
            double earliestStart = 0;
            double earliestEnd = double.PositiveInfinity;
            double lastEndedTime = double.NegativeInfinity;

            for (int i = 0; i < sections.Count; i++)
            {
                var s = sections[i];
                if (!s.ForcesMods && !s.ChangesDifficulty && !s.HasHealthRules)
                    continue;

                if (s.StartTime > time)
                {
                    nextSection = s;
                    break;
                }

                if (!s.Contains(time))
                {
                    lastEndedTime = Math.Max(lastEndedTime, s.EndTime < 0 ? timeline.LastObjectEndTime : s.EndTime);
                    continue;
                }

                activeSections.Add(s);

                if (!string.IsNullOrWhiteSpace(s.Name))
                    activeName = s.Name;

                if (s.EnableHP)
                    hpSection = s;

                if (hasAnyFailRule(s))
                    activeFailSections.Add(s);

                double sectionEnd = s.EndTime < 0 ? timeline.LastObjectEndTime : s.EndTime;
                if (sectionEnd < earliestEnd)
                {
                    earliestStart = s.StartTime;
                    earliestEnd = sectionEnd;
                }
            }

            // Keep the ended section on screen for a moment; the next section may start right after it.
            if (activeSections.Count == 0 && displayMode == DisplayMode.Active && time >= lastEndedTime && time - lastEndedTime < idle_hold_duration * rate)
            {
                setTimer("Ends in: ", 0);
                setProgress(1f, animate: false);
                return;
            }

            if (activeSections.Count == 0)
            {
                bool enteringIdle = displayMode != DisplayMode.Idle;
                displayMode = DisplayMode.Idle;

                if (enteringIdle)
                {
                    resetCachedLines();
                    setOptionalLine(modsText, null, ref modsVisible, immediate);
                    setOptionalLine(difficultyText, null, ref difficultyVisible, immediate);
                    setOptionalLine(hpRulesText, null, ref hpRulesVisible, immediate);
                    setOptionalLine(failRulesText, null, ref failRulesVisible, immediate);
                }

                setContentAlpha(isSkinEditorOpen ? skin_editor_idle_alpha : IDLE_ALPHA, immediate);

                if (nextSection != null)
                {
                    string nextName = !string.IsNullOrWhiteSpace(nextSection.Name) ? nextSection.Name : "Gimmick";
                    setName(nextName);

                    double remainingRealMs = Math.Max(0, nextSection.StartTime - time) / rate;
                    int remainingSeconds = (int)Math.Ceiling(remainingRealMs / 1000.0);
                    setTimer("Next in: ", remainingSeconds);
                }
                else
                {
                    setName("Gimmick");
                    setTimer("None", null);
                }

                setProgress(0f, animate: enteringIdle && !immediate);
                return;
            }

            bool enteringActive = displayMode != DisplayMode.Active;
            displayMode = DisplayMode.Active;
            if (enteringActive)
                resetCachedLines();

            setContentAlpha(1f, immediate);

            // 1. Section name header line.
            setName(activeName.Length > 0 ? activeName : "Gimmick");

            // 2. Mods line (forced gimmick mods + removed selected mods, with fallback to section mod flags).
            int modIntervalIdx = timeline.GetModIntervalIndexAt(time);
            if (!hasInitialModsCheck || modIntervalIdx != lastModIntervalIndex || !listsMatchByRef(activeSections, lastModFallbackSections))
            {
                hasInitialModsCheck = true;
                lastModIntervalIndex = modIntervalIdx;
                lastModFallbackSections.Clear();
                lastModFallbackSections.AddRange(activeSections);

                string? formattedMods = formatMods(timeline, modIntervalIdx, activeSections);
                setOptionalLine(modsText, formattedMods, ref modsVisible, immediate);
            }

            // 3. Difficulty line (current section difficulty values, including gradual ramps, ignoring per-object overrides).
            var diff = timeline.GetDifficultyAt(time);
            int csKey = quantiseDifficulty(diff.CircleSize, diff.IsGradual);
            int arKey = quantiseDifficulty(diff.ApproachRate, diff.IsGradual);
            int odKey = quantiseDifficulty(diff.OverallDifficulty, diff.IsGradual);
            int hpKey = quantiseDifficulty(diff.DrainRate, diff.IsGradual);
            int trKey = diff.ModifiesSliderTickRate ? quantiseDifficulty(diff.SliderTickRate, diff.IsGradual) : int.MinValue;

            var diffKey = new DifficultyKey(diff.ModifiesDifficulty, diff.ModifiesSliderTickRate, diff.IsGradual, csKey, arKey, odKey, hpKey, trKey);
            if (!lastDifficultyKey.HasValue || !lastDifficultyKey.Value.Equals(diffKey))
            {
                lastDifficultyKey = diffKey;
                string? diffText = diff.ModifiesDifficulty ? formatDifficulty(diff) : null;
                setOptionalLine(difficultyText, diffText, ref difficultyVisible, immediate);
            }

            // 4. HP Rules line (latest started active section with HP rules).
            if (!hasInitialHpCheck || !ReferenceEquals(hpSection, lastHpSection))
            {
                hasInitialHpCheck = true;
                lastHpSection = hpSection;

                string? hpText = hpSection != null ? formatHPRules(hpSection) : null;
                setOptionalLine(hpRulesText, hpText, ref hpRulesVisible, immediate);
            }

            // 5. Fail Rules line (union of all active sections with fail rules).
            if (!hasInitialFailCheck || !listsMatchByRef(activeFailSections, lastFailSections))
            {
                hasInitialFailCheck = true;
                lastFailSections.Clear();
                lastFailSections.AddRange(activeFailSections);

                string? failText = activeFailSections.Count > 0 ? formatFailRules(activeFailSections) : null;
                setOptionalLine(failRulesText, failText, ref failRulesVisible, immediate);
            }

            // 6. Ends in line + bottom section progress bar (tracking earliest ending active section).
            double endsRemainingRealMs = Math.Max(0, earliestEnd - time) / rate;
            int endsRemainingSeconds = (int)Math.Ceiling(endsRemainingRealMs / 1000.0);
            setTimer("Ends in: ", endsRemainingSeconds);

            double duration = earliestEnd - earliestStart;
            float progress = duration > 0 ? (float)Math.Clamp((time - earliestStart) / duration, 0, 1) : 1f;
            setProgress(progress, animate: false);
        }

        private void resetCachedLines()
        {
            hasInitialModsCheck = false;
            hasInitialHpCheck = false;
            hasInitialFailCheck = false;
            lastDifficultyKey = null;
            lastModIntervalIndex = int.MinValue;
            lastHpSection = null;
            lastFailSections.Clear();
            lastModFallbackSections.Clear();
        }

        private void setContentAlpha(float alpha, bool immediate)
        {
            if (MathF.Abs(alpha - targetContentAlpha) <= 0.001f && !immediate)
                return;

            targetContentAlpha = alpha;
            content.ClearTransforms(targetMember: nameof(Alpha));
            content.FadeTo(alpha, immediate ? 0 : panel_fade_duration, Easing.OutQuint);
        }

        private void setName(string displayName)
        {
            if (string.Equals(displayName, lastName, StringComparison.Ordinal))
                return;

            lastName = displayName;
            nameText.Text = displayName;
        }

        private void setTimer(string label, int? seconds)
        {
            if (!string.Equals(label, lastTimerLabel, StringComparison.Ordinal))
            {
                lastTimerLabel = label;
                timerLabelText.Text = label;
            }

            if (seconds.HasValue)
            {
                int clamped = Math.Max(0, seconds.Value);
                if (!timerValueVisible || clamped != lastTimerSeconds)
                {
                    lastTimerSeconds = clamped;
                    int mins = clamped / 60;
                    int secs = clamped % 60;
                    timerValueText.Text = $"{mins}:{secs:D2}";
                    timerValueText.Alpha = 1;
                    timerValueText.BypassAutoSizeAxes = Axes.None;
                    timerValueVisible = true;
                }
            }
            else if (timerValueVisible || lastTimerSeconds != int.MinValue)
            {
                lastTimerSeconds = int.MinValue;
                timerValueText.Alpha = 0;
                timerValueText.BypassAutoSizeAxes = Axes.Both;
                timerValueVisible = false;
            }
        }

        private void setProgress(float progress, bool animate)
        {
            if (MathF.Abs(progress - lastProgress) <= 0.0005f)
                return;

            lastProgress = progress;
            progressFill.ClearTransforms(targetMember: nameof(Width));

            if (animate)
                progressFill.ResizeWidthTo(progress, panel_resize_duration, Easing.OutQuint);
            else
                progressFill.Width = progress;
        }

        private string? formatMods(GimmickGameplayTimeline timeline, int modIntervalIdx, List<GimmickSection> sections)
        {
            builder.Clear();

            void add(string acronym)
            {
                if (builder.Length > 0)
                    builder.Append(", ");
                builder.Append(acronym);
            }

            if (modIntervalIdx >= 0 && modIntervalIdx < timeline.ModIntervals.Count)
            {
                var interval = timeline.ModIntervals[modIntervalIdx];

                for (int i = 0; i < interval.ForcedMods.Count; i++)
                    add(interval.ForcedMods[i].Acronym);

                var selected = timeline.SelectedMods;
                for (int i = 0; i < selected.Count; i++)
                {
                    if (!containsMod(interval.Mods, selected[i]))
                        add("-" + selected[i].Acronym);
                }
            }

            if (builder.Length > 0)
                return $"Mods: {builder}";

            // Fallback if active sections force mods that the player already selected (no net interval diff).
            bool hd = false, tc = false, hr = false, fl = false, sg = false, at = false, oe = false, cc = false, me = false, hs = false, mh = false;
            GimmickSpeedMod speed = GimmickSpeedMod.None;

            for (int i = 0; i < sections.Count; i++)
            {
                var s = sections[i];
                if (!s.ForcesMods)
                    continue;

                hd |= s.ForceHidden || s.HideApproachCircles;
                tc |= s.ForceTraceable;
                hr |= s.ForceHardRock;
                fl |= s.ForceFlashlight;
                sg |= s.ForceSingleTap;
                at |= s.ForceAlternate;
                oe |= s.ForceOneEye;
                cc |= s.ForceClickControl;
                me |= s.ForceMetronome;
                hs |= s.ForceHitSounder;
                mh |= s.ForceMafham;
                if (s.SpeedMod != GimmickSpeedMod.None)
                    speed = s.SpeedMod;
            }

            if (hd) add("HD");
            if (tc) add("TC");
            if (hr) add("HR");
            if (fl) add("FL");
            if (sg) add("SG");
            if (at) add("AT");
            if (oe) add("OE");
            if (cc) add("CC");
            if (me) add("ME");
            if (hs) add("HS");
            if (mh) add("MH");

            string? speedAcronym = speed switch
            {
                GimmickSpeedMod.DoubleTime => "DT",
                GimmickSpeedMod.Nightcore => "NC",
                GimmickSpeedMod.HalfTime => "HT",
                GimmickSpeedMod.Daycore => "DC",
                GimmickSpeedMod.WindUp => "WU",
                GimmickSpeedMod.WindDown => "WD",
                _ => null,
            };

            if (speedAcronym != null)
                add(speedAcronym);

            return builder.Length > 0 ? $"Mods: {builder}" : null;
        }

        private string formatDifficulty(GimmickDifficultySnapshot diff)
        {
            builder.Clear();
            builder.Append("Difficulty: CS");
            appendDifficultyValue(builder, diff.CircleSize, diff.IsGradual);
            builder.Append(" AR");
            appendDifficultyValue(builder, diff.ApproachRate, diff.IsGradual);
            builder.Append(" OD");
            appendDifficultyValue(builder, diff.OverallDifficulty, diff.IsGradual);
            builder.Append(" HP");
            appendDifficultyValue(builder, diff.DrainRate, diff.IsGradual);

            if (diff.ModifiesSliderTickRate)
            {
                builder.Append(" Tick");
                appendDifficultyValue(builder, diff.SliderTickRate, diff.IsGradual);
            }

            return builder.ToString();
        }

        private string? formatHPRules(GimmickSection s)
        {
            builder.Clear();

            void add(string part)
            {
                if (builder.Length > 0)
                    builder.Append(", ");
                builder.Append(part);
            }

            if (s.NoDrain)
                add("No drain");

            if (!float.IsNaN(s.HPStart))
                add($"Start {formatNumber(s.HPStart)}%");

            if (!float.IsNaN(s.HPCap))
                add($"Cap {formatNumber(s.HPCap)}%");

            if (!float.IsNaN(s.HP300))
                add($"300: {formatSignedNumber(s.HP300)}%");

            if (!float.IsNaN(s.HP100))
                add($"100: {formatSignedNumber(s.HP100)}%");

            if (!float.IsNaN(s.HP50))
                add($"50: {formatSignedNumber(s.HP50)}%");

            if (!float.IsNaN(s.HPMiss))
                add($"Miss: {formatSignedNumber(s.HPMiss)}%");

            if (!float.IsNaN(s.OffBeatHP) && s.OffBeatWindow >= 0)
                add($"Off-beat (>{formatNumber(s.OffBeatWindow)}ms): {formatSignedNumber(s.OffBeatHP)}%");

            if (s.HPSliders.Hits != HitResult.None || s.HPSliders.Misses)
                add(formatSliderRouting(s.HPSliders));

            return builder.Length > 0 ? $"HP Rules: {builder}" : null;
        }

        private string? formatFailRules(List<GimmickSection> sections)
        {
            builder.Clear();

            bool noMiss = false;
            bool noSliderBreak = false;

            for (int i = 0; i < sections.Count; i++)
            {
                noMiss |= sections[i].NoMiss;
                noSliderBreak |= sections[i].NoSliderBreak;
            }

            void add(string part)
            {
                if (builder.Length > 0)
                    builder.Append(", ");
                builder.Append(part);
            }

            if (noMiss)
                add("No miss");

            if (noSliderBreak)
                add("No slider break");

            for (int i = 0; i < sections.Count; i++)
            {
                var s = sections[i];

                if (s.EnableAccuracy)
                {
                    if (!float.IsNaN(s.SectionAccuracy))
                        add($"Sec acc ≥{formatNumber(s.SectionAccuracy)}%");
                    if (!float.IsNaN(s.PlayAccuracy))
                        add($"Play acc ≥{formatNumber(s.PlayAccuracy)}%");
                }

                if (s.EnableCountLimits)
                {
                    if (s.Max300s.Value.HasValue)
                        add($"Max {s.Max300s} 300s");
                    if (s.Max100s.Value.HasValue)
                        add($"Max {s.Max100s} 100s");
                    if (s.Max50s.Value.HasValue)
                        add($"Max {s.Max50s} 50s");
                    if (s.MaxMisses.Value is float maxMiss)
                        add($"Max {s.MaxMisses} {(maxMiss == 1 && !s.MaxMisses.IsPercent ? "miss" : "misses")}");
                }
            }

            return builder.Length > 0 ? $"Fail Rules: {builder}" : null;
        }

        private static bool hasAnyFailRule(GimmickSection s)
            => s.NoMiss
               || s.NoSliderBreak
               || (s.EnableAccuracy && (!float.IsNaN(s.SectionAccuracy) || !float.IsNaN(s.PlayAccuracy)))
               || (s.EnableCountLimits && (s.Max300s.Value.HasValue || s.Max100s.Value.HasValue || s.Max50s.Value.HasValue || s.MaxMisses.Value.HasValue));

        private static void setOptionalLine(OsuSpriteText text, string? value, ref bool visible, bool immediate)
        {
            if (value != null)
            {
                text.Text = value;
                text.BypassAutoSizeAxes = Axes.None;

                if (!visible || immediate)
                {
                    text.ClearTransforms(targetMember: nameof(Alpha));
                    text.FadeTo(1, immediate ? 0 : line_fade_in_duration, Easing.OutQuint);
                }

                visible = true;
            }
            else
            {
                text.BypassAutoSizeAxes = Axes.Both;

                if (visible || immediate)
                {
                    text.ClearTransforms(targetMember: nameof(Alpha));
                    text.FadeTo(0, immediate ? 0 : line_fade_out_duration, Easing.OutQuint);
                }

                visible = false;
            }
        }

        private static int quantiseDifficulty(float value, bool isGradual)
            => (int)MathF.Round(value * (isGradual ? 10f : 100f));

        private static void appendDifficultyValue(StringBuilder sb, float value, bool isGradual)
        {
            float rounded = isGradual ? MathF.Round(value, 1) : MathF.Round(value, 2);
            if (rounded == 0)
                rounded = 0;

            sb.Append(rounded.ToString(isGradual ? "0.#" : "0.##", CultureInfo.InvariantCulture));
        }

        private static string formatNumber(float value)
        {
            value = MathF.Round(value, 2);
            if (value == 0)
                value = 0;

            return value.ToString("0.##", CultureInfo.InvariantCulture);
        }

        private static string formatSignedNumber(float value)
        {
            value = MathF.Round(value, 2);
            if (value == 0)
                value = 0;

            return (value > 0 ? "+" : string.Empty) + value.ToString("0.##", CultureInfo.InvariantCulture);
        }

        private static string formatSliderRouting(SliderRouting routing)
        {
            string hits = routing.Hits switch
            {
                HitResult.Great => "300",
                HitResult.Ok => "100",
                HitResult.Meh => "50",
                _ => string.Empty,
            };

            if (hits.Length > 0 && routing.Misses)
                return $"Sliders→{hits}/Miss";
            if (hits.Length > 0)
                return $"Sliders→{hits}";

            return "Slider miss→Miss";
        }

        private static bool containsMod(IReadOnlyList<Mod> list, Mod target)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (ReferenceEquals(list[i], target))
                    return true;
            }

            return false;
        }

        private static bool listsMatchByRef(List<GimmickSection> a, List<GimmickSection> b)
        {
            if (a.Count != b.Count)
                return false;

            for (int i = 0; i < a.Count; i++)
            {
                if (!ReferenceEquals(a[i], b[i]))
                    return false;
            }

            return true;
        }

        private enum DisplayMode
        {
            Uninitialized,
            Hidden,
            Preview,
            Idle,
            Active,
        }

        private readonly record struct DifficultyKey(
            bool ModifiesDifficulty,
            bool ModifiesSliderTickRate,
            bool IsGradual,
            int CS,
            int AR,
            int OD,
            int HP,
            int TR);
    }
}
