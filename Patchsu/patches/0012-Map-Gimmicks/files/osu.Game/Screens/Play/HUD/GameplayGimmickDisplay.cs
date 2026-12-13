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
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Play.HUD
{
    /// <summary>
    /// Patchsu (0012): displays the active map gimmick section's difficulty values, HP rules, fail rules and remaining time
    /// in the top-left corner of gameplay, and drives <see cref="HUDOverlay.ModDisplay"/> to append forced gimmick mods
    /// ~2.5 seconds before and ~2.5 seconds after each mod change.
    /// </summary>
    public partial class GameplayGimmickDisplay : CompositeDrawable
    {
        /// <summary>
        /// Real-time lead-in and linger duration (ms) around a gimmick mod change.
        /// </summary>
        public const double MOD_CHANGE_WINDOW_MS = 2500;

        private const double panel_fade_duration = 150;
        private const double mod_fade_duration = 200;
        private const double initial_mod_display_duration = 2000;
        private const float max_line_width = 380;

        private readonly GimmickGameplayTimeline timeline;
        private readonly ModDisplay modDisplay;
        private readonly IBindable<bool> replayLoaded = new BindableBool();

        [Resolved(CanBeNull = true)]
        private IGameplayClock? gameplayClock { get; set; }

        private Container content = null!;
        private OsuSpriteText gimmickText = null!;
        private OsuSpriteText hpRulesText = null!;
        private OsuSpriteText failRulesText = null!;
        private OsuSpriteText endsInText = null!;

        private readonly List<GimmickSection> activeSections = new List<GimmickSection>();
        private readonly List<GimmickSection> activeFailSections = new List<GimmickSection>();
        private readonly List<GimmickSection> lastFailSections = new List<GimmickSection>();
        private readonly HashSet<Mod> transitioningMods = new HashSet<Mod>();
        private readonly StringBuilder builder = new StringBuilder(128);

        private bool panelVisible;
        private bool hpRulesVisible;
        private bool failRulesVisible;
        private GimmickSection? lastHpSection;
        private bool hasInitialHpCheck;
        private bool hasInitialFailCheck;
        private int lastRemainingSeconds = int.MinValue;
        private GimmickHeaderKey? lastHeaderKey;

        private int lastModIntervalIndex = int.MinValue;
        private bool lastModUpcoming;
        private bool hasInitialModSync;
        private bool modDisplayVisible;
        private IReadOnlyList<Mod> currentDisplayedMods = Array.Empty<Mod>();
        private double initialShowUntilUiTime;

        internal bool IsPanelVisible => panelVisible;
        internal bool IsModDisplayVisible => modDisplayVisible;
        internal string GimmickText => gimmickText.Text.ToString();
        internal string HPRulesText => hpRulesVisible ? hpRulesText.Text.ToString() : string.Empty;
        internal string FailRulesText => failRulesVisible ? failRulesText.Text.ToString() : string.Empty;
        internal string EndsInText => endsInText.Text.ToString();

        public GameplayGimmickDisplay(GimmickGameplayTimeline timeline, ModDisplay modDisplay, IBindable<bool> replayLoaded)
        {
            this.timeline = timeline;
            this.modDisplay = modDisplay;
            this.replayLoaded.BindTo(replayLoaded);

            AutoSizeAxes = Axes.Both;
            // Stay updated even when HUDOverlay fades us out via ShowHud so ModDisplay and panel text remain synced.
            AlwaysPresent = true;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            InternalChild = content = new Container
            {
                AutoSizeAxes = Axes.Both,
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
                    new FillFlowContainer
                    {
                        AutoSizeAxes = Axes.Both,
                        Direction = FillDirection.Vertical,
                        Padding = new MarginPadding { Horizontal = 10, Vertical = 6 },
                        Spacing = new Vector2(0, 2),
                        Children = new Drawable[]
                        {
                            gimmickText = new TruncatingSpriteText
                            {
                                Font = OsuFont.GetFont(size: 16, weight: FontWeight.SemiBold),
                                Colour = Color4.White,
                                Shadow = true,
                                ShowTooltip = false,
                                MaxWidth = max_line_width,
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
                            endsInText = new OsuSpriteText
                            {
                                Font = OsuFont.GetFont(size: 14, weight: FontWeight.Medium),
                                Colour = Color4.White.Opacity(0.88f),
                                Shadow = true,
                            },
                        },
                    },
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            initialShowUntilUiTime = Clock.CurrentTime + initial_mod_display_duration;

            replayLoaded.BindValueChanged(_ =>
            {
                hasInitialModSync = false;
                if (IsLoaded)
                    updateState(immediate: true);
            });

            updateState(immediate: true);
        }

        protected override void Update()
        {
            base.Update();
            updateState(immediate: false);
        }

        private void updateState(bool immediate)
        {
            double time = gameplayClock?.CurrentTime ?? Clock.CurrentTime;
            double rate = gameplayClock != null ? Math.Max(0.1, Math.Abs(gameplayClock.GetTrueGameplayRate())) : 1.0;

            updatePanel(time, rate, immediate);

            if (timeline.HasModChanges)
                updateModDisplay(time, rate, immediate);
        }

        private void updatePanel(double time, double rate, bool immediate)
        {
            activeSections.Clear();

            var sections = timeline.Gimmicks.Sections;
            GimmickSection? hpSection = null;
            string activeName = string.Empty;
            double earliestEnd = double.PositiveInfinity;

            activeFailSections.Clear();

            for (int i = 0; i < sections.Count && sections[i].StartTime <= time; i++)
            {
                var s = sections[i];
                if (!s.Contains(time))
                    continue;

                if (!s.ForcesMods && !s.ChangesDifficulty && !s.HasHealthRules)
                    continue;

                activeSections.Add(s);

                if (!string.IsNullOrWhiteSpace(s.Name))
                    activeName = s.Name;

                if (s.EnableHP)
                    hpSection = s;

                if (hasAnyFailRule(s))
                    activeFailSections.Add(s);

                double sectionEnd = s.EndTime < 0 ? timeline.LastObjectEndTime : s.EndTime;
                if (sectionEnd < earliestEnd)
                    earliestEnd = sectionEnd;
            }

            bool shouldShow = activeSections.Count > 0;
            if (shouldShow != panelVisible)
            {
                panelVisible = shouldShow;
                content.ClearTransforms(targetMember: nameof(Alpha));
                content.FadeTo(shouldShow ? 1 : 0, immediate ? 0 : panel_fade_duration, Easing.OutQuint);
            }

            if (!shouldShow)
                return;

            // 1. Gimmick difficulty / header line.
            var diff = timeline.GetDifficultyAt(time);
            int modIntervalIdx = timeline.GetModIntervalIndexAt(time);

            int csKey = quantiseDifficulty(diff.CircleSize, diff.IsGradual);
            int arKey = quantiseDifficulty(diff.ApproachRate, diff.IsGradual);
            int odKey = quantiseDifficulty(diff.OverallDifficulty, diff.IsGradual);
            int hpKey = quantiseDifficulty(diff.DrainRate, diff.IsGradual);
            int trKey = diff.ModifiesSliderTickRate ? quantiseDifficulty(diff.SliderTickRate, diff.IsGradual) : int.MinValue;
            int headerModIdx = diff.ModifiesDifficulty || activeName.Length > 0 ? -1 : modIntervalIdx;

            var headerKey = new GimmickHeaderKey(diff.ModifiesDifficulty, diff.ModifiesSliderTickRate, diff.IsGradual, csKey, arKey, odKey, hpKey, trKey, activeName, headerModIdx);
            if (!lastHeaderKey.HasValue || !lastHeaderKey.Value.Equals(headerKey))
            {
                lastHeaderKey = headerKey;
                gimmickText.Text = formatGimmickHeader(diff, activeName, modIntervalIdx);
            }

            // 2. HP Rules line (latest started active section with HP rules).
            if (!hasInitialHpCheck || !ReferenceEquals(hpSection, lastHpSection))
            {
                hasInitialHpCheck = true;
                lastHpSection = hpSection;

                string? hpText = hpSection != null ? formatHPRules(hpSection) : null;
                setOptionalLine(hpRulesText, hpText, ref hpRulesVisible);
            }

            // 3. Fail Rules line (union of all active sections with fail rules).
            if (!hasInitialFailCheck || !listsMatchByRef(activeFailSections, lastFailSections))
            {
                hasInitialFailCheck = true;
                lastFailSections.Clear();
                lastFailSections.AddRange(activeFailSections);

                string? failText = activeFailSections.Count > 0 ? formatFailRules(activeFailSections) : null;
                setOptionalLine(failRulesText, failText, ref failRulesVisible);
            }

            // 4. Ends in line (time left until earliest active section ends).
            double remainingRealMs = Math.Max(0, earliestEnd - time) / rate;
            int remainingSeconds = (int)Math.Ceiling(remainingRealMs / 1000.0);

            if (remainingSeconds != lastRemainingSeconds)
            {
                lastRemainingSeconds = remainingSeconds;
                int mins = remainingSeconds / 60;
                int secs = remainingSeconds % 60;
                endsInText.Text = $"Ends in: {mins}:{secs:D2}";
            }
        }

        private void updateModDisplay(double time, double rate, bool immediate)
        {
            double window = MOD_CHANGE_WINDOW_MS * rate;
            int idx = timeline.GetModIntervalIndexAt(time);
            if (idx < 0)
                return;

            var changeTimes = timeline.ModChangeTimes;
            bool upcoming = idx < changeTimes.Length && changeTimes[idx] > time && changeTimes[idx] - time <= window;
            bool recent = idx > 0 && time >= changeTimes[idx - 1] && time - changeTimes[idx - 1] <= window;
            bool inChangeWindow = upcoming || recent;

            if (!hasInitialModSync || idx != lastModIntervalIndex || upcoming != lastModUpcoming)
            {
                lastModIntervalIndex = idx;
                lastModUpcoming = upcoming;

                var currentMods = timeline.ModIntervals[idx].Mods;
                IReadOnlyList<Mod> targetMods;
                transitioningMods.Clear();

                if (upcoming)
                {
                    var nextMods = timeline.ModIntervals[idx + 1].Mods;
                    bool hasAdded = false;

                    for (int i = 0; i < nextMods.Count; i++)
                    {
                        if (!containsMod(currentMods, nextMods[i]))
                        {
                            transitioningMods.Add(nextMods[i]);
                            hasAdded = true;
                        }
                    }

                    if (hasAdded)
                    {
                        targetMods = nextMods;
                    }
                    else
                    {
                        targetMods = currentMods;

                        for (int i = 0; i < currentMods.Count; i++)
                        {
                            if (!containsMod(nextMods, currentMods[i]))
                                transitioningMods.Add(currentMods[i]);
                        }
                    }
                }
                else
                {
                    targetMods = currentMods;
                }

                currentDisplayedMods = targetMods;

                if (!ReferenceEquals(modDisplay.Current.Value, targetMods))
                    modDisplay.Current.Value = targetMods;

                modDisplay.SetTransitioningMods(transitioningMods.Count > 0 ? transitioningMods : null);
            }

            if (replayLoaded.Value)
            {
                if (!hasInitialModSync || !modDisplayVisible)
                {
                    modDisplayVisible = true;
                    modDisplay.ClearTransforms();
                    modDisplay.FadeIn(immediate ? 0 : mod_fade_duration, HUDOverlay.FADE_EASING);
                }

                modDisplay.ExpansionMode = inChangeWindow ? ExpansionMode.AlwaysExpanded : ExpansionMode.ExpandOnHover;
                hasInitialModSync = true;
                return;
            }

            bool inInitialShow = Clock.CurrentTime < initialShowUntilUiTime;
            bool shouldShow = (inInitialShow || inChangeWindow) && currentDisplayedMods.Count > 0;

            if (!hasInitialModSync || shouldShow != modDisplayVisible)
            {
                modDisplayVisible = shouldShow;
                modDisplay.ClearTransforms();

                if (shouldShow)
                {
                    modDisplay.FadeIn(immediate ? 0 : mod_fade_duration, HUDOverlay.FADE_EASING);
                    modDisplay.ExpansionMode = ExpansionMode.AlwaysExpanded;
                }
                else
                {
                    modDisplay.FadeOut(immediate ? 0 : mod_fade_duration, HUDOverlay.FADE_EASING);
                    modDisplay.ExpansionMode = ExpansionMode.ExpandOnHover;
                }
            }

            hasInitialModSync = true;
        }

        private string formatGimmickHeader(GimmickDifficultySnapshot diff, string activeName, int modIntervalIdx)
        {
            builder.Clear();

            if (diff.ModifiesDifficulty)
            {
                builder.Append(activeName.Length > 0 ? $"Gimmick ({activeName}): " : "Gimmick: ");
                builder.Append("CS");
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

            if (activeName.Length > 0)
                return $"Gimmick: {activeName}";

            if (modIntervalIdx >= 0 && modIntervalIdx < timeline.ModIntervals.Count)
            {
                var forced = timeline.ModIntervals[modIntervalIdx].ForcedMods;
                if (forced.Count > 0)
                {
                    builder.Append("Gimmick: ");
                    for (int i = 0; i < forced.Count; i++)
                    {
                        if (i > 0)
                            builder.Append(", ");
                        builder.Append(forced[i].Acronym);
                    }

                    return builder.ToString();
                }
            }

            return "Gimmick";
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

        private static void setOptionalLine(OsuSpriteText text, string? value, ref bool visible)
        {
            if (value != null)
            {
                text.Text = value;
                text.Alpha = 1;
                text.BypassAutoSizeAxes = Axes.None;
                visible = true;
            }
            else
            {
                text.Alpha = 0;
                text.BypassAutoSizeAxes = Axes.Both;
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

        private readonly record struct GimmickHeaderKey(
            bool ModifiesDifficulty,
            bool ModifiesSliderTickRate,
            bool IsGradual,
            int CS,
            int AR,
            int OD,
            int HP,
            int TR,
            string Name,
            int ForcedModIntervalIndex);
    }
}
