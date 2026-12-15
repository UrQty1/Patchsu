//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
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
using osu.Game.Skinning;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Play.HUD
{
    /// <summary>
    /// Patchsu (0012): skinnable gameplay HUD element displaying the active or upcoming map gimmick section's
    /// mods, difficulty values, HP rules, fail rules and timer.
    /// </summary>
    [SkinComponentGroup(@"Map Gimmicks")]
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

        private readonly GimmickSectionState state = new GimmickSectionState();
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
        private double lastIdleSectionEnd;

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

        /// <summary>
        /// Creates the display for a skin's default layout, anchored to the top left at <paramref name="defaultPosition"/>.
        /// </summary>
        public GameplayGimmickDisplay(Vector2 defaultPosition)
            : this()
        {
            Anchor = Anchor.TopLeft;
            Origin = Anchor.TopLeft;
            Position = defaultPosition;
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
            state.Update(timeline, time);
            var activeSections = state.ActiveSections;
            var activeFailSections = state.ActiveFailSections;

            // Keep the ended section on screen for a moment; the next section may start right after it.
            if (displayMode == DisplayMode.Active && state.IsHolding(time, rate))
            {
                setTimer("Ends in: ", 0);
                setProgress(1f, animate: false);
                return;
            }

            if (!state.IsActive)
            {
                bool enteringIdle = displayMode != DisplayMode.Idle;
                displayMode = DisplayMode.Idle;

                if (enteringIdle)
                {
                    resetCachedLines();
                    setOptionalLine(modsText, null, ref modsVisible, immediate);
                    setOptionalLine(hpRulesText, null, ref hpRulesVisible, immediate);
                    setOptionalLine(failRulesText, null, ref failRulesVisible, immediate);
                }

                // Kept values are constant between sections, including when seeking across a section.
                if (enteringIdle || lastIdleSectionEnd != state.LastEndedTime)
                {
                    lastIdleSectionEnd = state.LastEndedTime;
                    updateDifficulty(timeline.GetDifficultyAt(time), immediate);
                }

                setContentAlpha(isSkinEditorOpen ? skin_editor_idle_alpha : IDLE_ALPHA, immediate);

                if (state.NextSection != null)
                {
                    string nextName = !string.IsNullOrWhiteSpace(state.NextSection.Name) ? state.NextSection.Name : "Gimmick";
                    setName(nextName);
                    setTimer("Next in: ", state.RemainingSeconds(time, rate));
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
            setName(state.ActiveName.Length > 0 ? state.ActiveName : "Gimmick");

            // 2. Mods line (forced gimmick mods + removed selected mods, with fallback to section mod flags).
            int modIntervalIdx = timeline.GetModIntervalIndexAt(time);
            if (!hasInitialModsCheck || modIntervalIdx != lastModIntervalIndex || !listsMatchByRef(activeSections, lastModFallbackSections))
            {
                hasInitialModsCheck = true;
                lastModIntervalIndex = modIntervalIdx;
                lastModFallbackSections.Clear();
                lastModFallbackSections.AddRange(activeSections);

                string? formattedMods = GimmickSectionState.FormatMods(builder, timeline, modIntervalIdx, activeSections);
                setOptionalLine(modsText, formattedMods != null ? "Mods: " + formattedMods : null, ref modsVisible, immediate);
            }

            // 3. Difficulty line (current section difficulty values, including gradual ramps, ignoring per-object overrides).
            updateDifficulty(timeline.GetDifficultyAt(time), immediate);

            // 4. HP Rules line (latest started active section with HP rules).
            var hpSection = state.HPSection;
            if (!hasInitialHpCheck || !ReferenceEquals(hpSection, lastHpSection))
            {
                hasInitialHpCheck = true;
                lastHpSection = hpSection;

                string? hpText = hpSection != null ? GimmickSectionState.FormatHPRules(builder, hpSection) : null;
                setOptionalLine(hpRulesText, hpText != null ? "HP Rules: " + hpText : null, ref hpRulesVisible, immediate);
            }

            // 5. Fail Rules line (union of all active sections with fail rules).
            if (!hasInitialFailCheck || !listsMatchByRef(activeFailSections, lastFailSections))
            {
                hasInitialFailCheck = true;
                lastFailSections.Clear();
                lastFailSections.AddRange(activeFailSections);

                string? failText = activeFailSections.Count > 0 ? GimmickSectionState.FormatFailRules(builder, activeFailSections) : null;
                setOptionalLine(failRulesText, failText != null ? "Fail on: " + failText : null, ref failRulesVisible, immediate);
            }

            // 6. Ends in line + bottom section progress bar (tracking earliest ending active section).
            setTimer("Ends in: ", state.RemainingSeconds(time, rate));
            setProgress(state.Progress(time), animate: false);
        }

        private void updateDifficulty(GimmickDifficultySnapshot diff, bool immediate)
        {
            int csKey = GimmickSectionState.QuantiseDifficulty(diff.CircleSize, diff.IsGradual);
            int arKey = GimmickSectionState.QuantiseDifficulty(diff.ApproachRate, diff.IsGradual);
            int odKey = GimmickSectionState.QuantiseDifficulty(diff.OverallDifficulty, diff.IsGradual);
            int hpKey = GimmickSectionState.QuantiseDifficulty(diff.DrainRate, diff.IsGradual);
            int trKey = diff.ModifiesSliderTickRate ? GimmickSectionState.QuantiseDifficulty(diff.SliderTickRate, diff.IsGradual) : int.MinValue;

            var diffKey = new DifficultyKey(diff.ModifiesDifficulty, diff.ModifiesSliderTickRate, diff.IsGradual, csKey, arKey, odKey, hpKey, trKey);
            if (!lastDifficultyKey.HasValue || !lastDifficultyKey.Value.Equals(diffKey))
            {
                lastDifficultyKey = diffKey;
                string? diffText = diff.ModifiesDifficulty ? "Difficulty: " + GimmickSectionState.FormatDifficulty(builder, diff) : null;
                setOptionalLine(difficultyText, diffText, ref difficultyVisible, immediate);
            }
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
