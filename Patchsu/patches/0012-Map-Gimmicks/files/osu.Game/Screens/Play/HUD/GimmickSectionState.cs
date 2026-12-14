// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using osu.Game.Beatmaps.Gimmicks;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Screens.Play.HUD
{
    /// <summary>
    /// Patchsu (0012): the gimmick sections active at a point of gameplay and the texts shown for them,
    /// shared by <see cref="GameplayGimmickDisplay"/> and <see cref="Skinning.Components.BeatmapAttributeText"/>.
    /// </summary>
    public sealed class GimmickSectionState
    {
        /// <summary>
        /// Real time (ms) an ended section keeps being shown before the display goes idle, so small gaps between sections
        /// (e.g. sections bound to notes) don't make it flicker.
        /// </summary>
        public const double HOLD_DURATION = 1000;

        public readonly List<GimmickSection> ActiveSections = new List<GimmickSection>();
        public readonly List<GimmickSection> ActiveFailSections = new List<GimmickSection>();

        /// <summary>
        /// The latest started active section with HP rules.
        /// </summary>
        public GimmickSection? HPSection { get; private set; }

        public GimmickSection? NextSection { get; private set; }

        /// <summary>
        /// The name of the latest started active section with a name, or empty.
        /// </summary>
        public string ActiveName { get; private set; } = string.Empty;

        /// <summary>
        /// Start and end of the active section that ends first (its timer and progress are shown).
        /// </summary>
        public double EarliestStart { get; private set; }

        public double EarliestEnd { get; private set; }

        /// <summary>
        /// When the last section that ended before the current time ended.
        /// </summary>
        public double LastEndedTime { get; private set; }

        public bool IsActive => ActiveSections.Count > 0;

        public void Update(GimmickGameplayTimeline timeline, double time)
        {
            ActiveSections.Clear();
            ActiveFailSections.Clear();
            HPSection = null;
            NextSection = null;
            ActiveName = string.Empty;
            EarliestStart = 0;
            EarliestEnd = double.PositiveInfinity;
            LastEndedTime = double.NegativeInfinity;

            var sections = timeline.Gimmicks.Sections;

            for (int i = 0; i < sections.Count; i++)
            {
                var s = sections[i];
                if (!s.ForcesMods && !s.ChangesDifficulty && !s.HasHealthRules)
                    continue;

                if (s.StartTime > time)
                {
                    NextSection = s;
                    break;
                }

                double sectionEnd = s.EndTime < 0 ? timeline.LastObjectEndTime : s.EndTime;

                if (!s.Contains(time))
                {
                    LastEndedTime = Math.Max(LastEndedTime, sectionEnd);
                    continue;
                }

                ActiveSections.Add(s);

                if (!string.IsNullOrWhiteSpace(s.Name))
                    ActiveName = s.Name;

                if (s.EnableHP)
                    HPSection = s;

                if (HasAnyFailRule(s))
                    ActiveFailSections.Add(s);

                if (sectionEnd < EarliestEnd)
                {
                    EarliestStart = s.StartTime;
                    EarliestEnd = sectionEnd;
                }
            }
        }

        /// <summary>
        /// Whether no section is active but one ended less than <see cref="HOLD_DURATION"/> (real time) ago.
        /// </summary>
        public bool IsHolding(double time, double rate)
            => !IsActive && time >= LastEndedTime && time - LastEndedTime < HOLD_DURATION * rate;

        /// <summary>
        /// Real seconds (rounded up) until the first active section ends, or until the next section starts when none is active.
        /// </summary>
        public int RemainingSeconds(double time, double rate)
        {
            double target = IsActive ? EarliestEnd : NextSection?.StartTime ?? time;
            return (int)Math.Ceiling(Math.Max(0, target - time) / rate / 1000.0);
        }

        /// <summary>
        /// Progress (0 to 1) through the active section that ends first.
        /// </summary>
        public float Progress(double time)
        {
            if (!IsActive)
                return 0;

            double duration = EarliestEnd - EarliestStart;
            return duration > 0 ? (float)Math.Clamp((time - EarliestStart) / duration, 0, 1) : 1f;
        }

        /// <summary>
        /// Forced gimmick mods and removed selected mods ("-HD"), falling back to the sections' mod flags, or null if none.
        /// </summary>
        public static string? FormatMods(StringBuilder builder, GimmickGameplayTimeline timeline, int modIntervalIdx, List<GimmickSection> sections)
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
                return builder.ToString();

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
            if (at) add("AL");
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

            for (int i = 0; i < sections.Count; i++)
            {
                var extra = sections[i].ParsedMods;
                for (int j = 0; j < extra.Count; j++)
                    add(extra[j].Acronym);
            }

            return builder.Length > 0 ? builder.ToString() : null;
        }

        public static string FormatDifficulty(StringBuilder builder, GimmickDifficultySnapshot diff)
        {
            builder.Clear();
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

        public static string? FormatHPRules(StringBuilder builder, GimmickSection s)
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

            return builder.Length > 0 ? builder.ToString() : null;
        }

        public static string? FormatFailRules(StringBuilder builder, List<GimmickSection> sections)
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
                add("miss");

            if (noSliderBreak)
                add("SB");

            for (int i = 0; i < sections.Count; i++)
            {
                var s = sections[i];

                if (s.EnableAccuracy)
                {
                    if (!float.IsNaN(s.SectionAccuracy))
                        add($"sec acc <{formatNumber(s.SectionAccuracy)}%");
                    if (!float.IsNaN(s.PlayAccuracy))
                        add($"acc <{formatNumber(s.PlayAccuracy)}%");
                }

                if (s.EnableCountLimits)
                {
                    if (s.Max300s.Value.HasValue)
                        add($">{s.Max300s} 300s");
                    if (s.Max100s.Value.HasValue)
                        add($">{s.Max100s} 100s");
                    if (s.Max50s.Value.HasValue)
                        add($">{s.Max50s} 50s");
                    if (s.MaxMisses.Value.HasValue)
                        add($">{s.MaxMisses} misses");
                }
            }

            return builder.Length > 0 ? builder.ToString() : null;
        }

        public static bool HasAnyFailRule(GimmickSection s)
            => s.NoMiss
               || s.NoSliderBreak
               || (s.EnableAccuracy && (!float.IsNaN(s.SectionAccuracy) || !float.IsNaN(s.PlayAccuracy)))
               || (s.EnableCountLimits && (s.Max300s.Value.HasValue || s.Max100s.Value.HasValue || s.Max50s.Value.HasValue || s.MaxMisses.Value.HasValue));

        /// <summary>
        /// The <see cref="FormatDifficulty"/> precision: whole hundredths, or tenths while ramping gradually.
        /// </summary>
        public static int QuantiseDifficulty(float value, bool isGradual)
            => (int)MathF.Round(value * (isGradual ? 10f : 100f));

        public static string FormatTimer(int seconds) => $"{seconds / 60}:{seconds % 60:D2}";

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
    }
}
