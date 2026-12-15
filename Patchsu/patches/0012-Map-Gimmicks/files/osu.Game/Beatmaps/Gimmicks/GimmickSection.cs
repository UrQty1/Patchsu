//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using osu.Game.Beatmaps.Formats;
using osu.Game.Online.API;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Beatmaps.Gimmicks
{
    /// <summary>
    /// Patchsu (0012): a time range of a beatmap that forces mods, difficulty or HP / fail rules on the player.
    /// Stored in the .osu file's <c>[Gimmicks]</c> section as <c>Id,StartTime,EndTime,Key=Value|Flag|...</c>.
    /// Percents are of full HP / accuracy (0-100), unset numbers are NaN.
    /// </summary>
    public class GimmickSection
    {
        public int Id { get; set; }
        public double StartTime { get; set; }

        /// <summary>
        /// The end time, or -1 for the end of the beatmap.
        /// </summary>
        public double EndTime { get; set; } = -1;

        public string Name { get; set; } = string.Empty;

        public bool ForceHidden { get; set; }

        /// <summary>
        /// Hidden with "Only fade approach circles".
        /// </summary>
        public bool HideApproachCircles { get; set; }

        public bool ForceTraceable { get; set; }
        public bool ForceHardRock { get; set; }
        public bool ForceFlashlight { get; set; }
        public bool ForceSingleTap { get; set; }
        public bool ForceAlternate { get; set; }
        public bool ForceOneEye { get; set; }
        public bool ForceClickControl { get; set; }
        public bool ForceMetronome { get; set; }
        public bool ForceHitSounder { get; set; }
        public bool ForceMafham { get; set; }

        /// <summary>
        /// The forced Mafham mod's not-active object brightness (0.1-1, NaN = default 1).
        /// </summary>
        public float MafhamFarBrightness { get; set; } = float.NaN;

        public bool MafhamFirstApproach { get; set; }
        public bool MafhamAfterBreakApproach { get; set; }
        public bool MafhamAfterPauseApproach { get; set; }

        /// <summary>
        /// Other mods forced by this section, as lazer's <see cref="APIMod"/> JSON (with their settings). The osu! ruleset decides which it can force.
        /// </summary>
        public string Mods
        {
            get => mods;
            set
            {
                mods = value;
                parsedMods = null;
            }
        }

        private string mods = string.Empty;
        private APIMod[]? parsedMods;

        /// <summary>
        /// <see cref="Mods"/> parsed. Don't change the returned mods.
        /// </summary>
        public IReadOnlyList<APIMod> ParsedMods => parsedMods ??= ParseMods(mods);

        /// <summary>
        /// Optional speed mod forced (or inverted) by this section: DT, NC, HT, DC, WU, or WD.
        /// </summary>
        public GimmickSpeedMod SpeedMod { get; set; }

        /// <summary>
        /// Custom speed rate for DT/NC/HT/DC sections, or NaN for the mod's default (1.5x / 0.75x).
        /// </summary>
        public float SpeedRate { get; set; } = float.NaN;

        /// <summary>
        /// Custom initial speed rate for Wind Up / Wind Down sections, or NaN for the mod's default (1.0x).
        /// </summary>
        public float SpeedInitialRate { get; set; } = float.NaN;

        /// <summary>
        /// Custom final speed rate for Wind Up / Wind Down sections, or NaN for the mod's default (1.5x / 0.75x).
        /// </summary>
        public float SpeedFinalRate { get; set; } = float.NaN;

        /// <summary>
        /// Custom AdjustPitch override for DT/HT/WU/WD sections, or null for the mod's default.
        /// </summary>
        public bool? SpeedAdjustPitch { get; set; }

        /// <summary>
        /// When true, multiplies this section's speed on top of the player's selected speed mod instead of overriding it.
        /// </summary>
        public bool MultiplySpeed { get; set; }

        /// <summary>
        /// Players who already selected a mod this section forces get it removed here instead.
        /// </summary>
        public bool RemoveSelectedMods { get; set; }

        /// <summary>
        /// Players who selected a mod that can't be combined with a mod this section forces get theirs removed here, so the forced one applies.
        /// Without it, such a forced mod is skipped in this section.
        /// </summary>
        public bool RemoveClashingMods { get; set; }

        /// <summary>
        /// The forced flashlight's size multiplier.
        /// </summary>
        public float FlashlightSize { get; set; } = float.NaN;

        /// <summary>
        /// The forced flashlight fades in over the whole section.
        /// </summary>
        public bool FlashlightFadeIn { get; set; }

        /// <summary>
        /// The forced metronome's tempo scale (1, 2, 4, 8, 12 in quarter-beat units; 0 = default 4 / 1x).
        /// </summary>
        public int MetronomeTempoScale { get; set; }

        /// <summary>
        /// The forced Hit Sounder sample bank ("Normal", "Soft", "Drum"; null or "Auto" = default Auto).
        /// </summary>
        public string? HitSounderBank { get; set; }

        /// <summary>
        /// Whether forced Hit Sounder borrows nearby note samples (null or true = default true).
        /// </summary>
        public bool? HitSounderUseNoteSamples { get; set; }

        public float CircleSize { get; set; } = float.NaN;
        public float ApproachRate { get; set; } = float.NaN;
        public float OverallDifficulty { get; set; } = float.NaN;
        public float DrainRate { get; set; } = float.NaN;
        public float SliderTickRate { get; set; } = float.NaN;

        /// <summary>
        /// Difficulty and flashlight size go from the values before the section to the section's over its duration.
        /// </summary>
        public bool Gradual { get; set; }

        /// <summary>
        /// When a <see cref="Gradual"/> section reaches its target value: a percent of its duration (1-100%) or a duration from its start (e.g. 20s, 500ms). Unset = 100%.
        /// </summary>
        public GradualTarget GradualAt { get; set; }

        /// <summary>
        /// Keeps this section's difficulty overrides active after <see cref="EndTime"/> until a later section overrides the same stat.
        /// </summary>
        public bool KeepDifficulty { get; set; }

        // changes in percent of full HP, positive gives HP.
        public float HP300 { get; set; } = float.NaN;
        public float HP100 { get; set; } = float.NaN;
        public float HP50 { get; set; } = float.NaN;
        public float HPMiss { get; set; } = float.NaN;

        /// <summary>
        /// The HP change on hits off by more than <see cref="OffBeatWindow"/> milliseconds, on top of the hit's own.
        /// </summary>
        public float OffBeatHP { get; set; } = float.NaN;

        public float OffBeatWindow { get; set; } = float.NaN;

        public float HPStart { get; set; } = float.NaN;
        public float HPCap { get; set; } = float.NaN;
        public bool NoDrain { get; set; }
        public SliderRouting HPSliders;

        public bool NoMiss { get; set; }

        /// <summary>
        /// Fails on a missed slider tick, repeat or end.
        /// </summary>
        public bool NoSliderBreak { get; set; }

        public bool EnableAccuracy { get; set; }

        /// <summary>
        /// The accuracy the section's notes have to be played with.
        /// </summary>
        public float SectionAccuracy { get; set; } = float.NaN;

        /// <summary>
        /// The accuracy the whole play so far has to have when the section ends.
        /// </summary>
        public float PlayAccuracy { get; set; } = float.NaN;

        public bool EnableCountLimits { get; set; }
        public CountLimit Max300s;
        public CountLimit Max100s;
        public CountLimit Max50s;
        public CountLimit MaxMisses;
        public SliderRouting CountSliders;

        public bool Contains(double time) => time >= StartTime && (EndTime < 0 || time <= EndTime);

        /// <summary>
        /// The time a <see cref="Gradual"/> section reaches its target value, using <paramref name="mapEnd"/> for open-ended sections.
        /// </summary>
        public double GradualEndTime(double mapEnd)
        {
            double end = EndTime < 0 ? mapEnd : EndTime;
            if (!Gradual || end <= StartTime || GradualAt.Value is not float value)
                return end;

            if (GradualAt.IsDuration)
                return Math.Clamp(StartTime + value, StartTime, end);

            float pct = Math.Clamp(value, 1, 100);
            return pct >= 100 ? end : StartTime + (end - StartTime) * (pct / 100.0);
        }

        /// <summary>
        /// The time a speed ramp (<see cref="GimmickSpeedMod.WindUp"/>, <see cref="GimmickSpeedMod.WindDown"/>, or <see cref="Gradual"/> speed) reaches its final value.
        /// </summary>
        public double SpeedRampEndTime(double mapEnd)
        {
            double end = EndTime < 0 ? mapEnd : EndTime;
            if (end <= StartTime || GradualAt.Value is not float value)
                return end;

            if (GradualAt.IsDuration)
                return Math.Clamp(StartTime + value, StartTime, end);

            float pct = Math.Clamp(value, 1, 100);
            return pct >= 100 ? end : StartTime + (end - StartTime) * (pct / 100.0);
        }

        public bool ForcesMods => ForceHidden || HideApproachCircles || ForceTraceable || ForceHardRock || ForceFlashlight || ForceSingleTap || ForceAlternate || ForceOneEye || ForceClickControl || ForceMetronome || ForceHitSounder || ForceMafham || SpeedMod != GimmickSpeedMod.None || Mods.Length > 0;

        /// <summary>
        /// Whether this section forces any mod that supports <see cref="RemoveSelectedMods"/> (Mafham does not).
        /// </summary>
        public bool ForcesInvertibleMods => ForceHidden || HideApproachCircles || ForceTraceable || ForceHardRock || ForceFlashlight || ForceSingleTap || ForceAlternate || ForceOneEye || ForceClickControl || ForceMetronome || ForceHitSounder || SpeedMod != GimmickSpeedMod.None || Mods.Length > 0;

        public GimmickSection Clone() => (GimmickSection)MemberwiseClone();

        /// <summary>
        /// A copy that forces none of the mods <see cref="RemoveSelectedMods"/> applies to.
        /// </summary>
        public GimmickSection WithoutInvertibleMods()
        {
            var copy = Clone();
            copy.ForceHidden = copy.HideApproachCircles = copy.ForceTraceable = copy.ForceHardRock = copy.ForceFlashlight = false;
            copy.ForceSingleTap = copy.ForceAlternate = copy.ForceOneEye = copy.ForceClickControl = copy.ForceMetronome = copy.ForceHitSounder = false;
            copy.SpeedMod = GimmickSpeedMod.None;
            copy.Mods = string.Empty;
            return copy;
        }

        public bool ChangesDifficulty => !float.IsNaN(CircleSize) || !float.IsNaN(ApproachRate) || !float.IsNaN(OverallDifficulty) || !float.IsNaN(DrainRate) || !float.IsNaN(SliderTickRate);

        public bool EnableHP => !float.IsNaN(HP300) || !float.IsNaN(HP100) || !float.IsNaN(HP50) || !float.IsNaN(HPMiss)
                                || !float.IsNaN(OffBeatHP) || !float.IsNaN(OffBeatWindow)
                                || !float.IsNaN(HPStart) || !float.IsNaN(HPCap)
                                || NoDrain || HPSliders.Hits != HitResult.None || HPSliders.Misses;

        public bool HasHealthRules => EnableHP || NoMiss || NoSliderBreak || EnableAccuracy || EnableCountLimits;

        #region .osu format

        /// <summary>
        /// Whether <paramref name="time"/> is in the range lazer parses .osu times in.
        /// </summary>
        public static bool IsValidTime(double time) => Math.Abs(time) <= Parsing.MAX_PARSE_VALUE;

        public static GimmickSection? Parse(string line)
        {
            string[] split = line.Split(',', 4);

            if (split.Length < 3
                || !int.TryParse(split[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int id)
                || !double.TryParse(split[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double startTime)
                || !double.TryParse(split[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double endTime)
                || !IsValidTime(startTime) || !IsValidTime(endTime))
                return null;

            var section = new GimmickSection { Id = id, StartTime = startTime, EndTime = endTime < 0 ? -1 : endTime };

            if (split.Length < 4)
                return section;

            foreach (string pair in split[3].Split('|', StringSplitOptions.RemoveEmptyEntries))
            {
                int separator = pair.IndexOf('=');
                string key = separator < 0 ? pair : pair[..separator];

                // unknown keys (newer versions) are dropped.
                foreach (var field in fields)
                {
                    if (field.Key == key)
                        field.Set(section, separator < 0 ? null : pair[(separator + 1)..]);
                }
            }

            return section;
        }

        public string ToLegacyString()
        {
            var line = new StringBuilder(FormattableString.Invariant($"{Id},{StartTime},{EndTime},"));
            bool first = true;

            foreach (var field in fields)
            {
                if (field.Get(this) is string value)
                    append(field.Key, value);
            }

            return line.ToString();

            void append(string key, string value)
            {
                if (!first)
                    line.Append('|');

                line.Append(key);
                if (value.Length > 0)
                    line.Append('=').Append(value);

                first = false;
            }
        }

        /// <summary>
        /// Removes characters a name can't have in the .osu format.
        /// </summary>
        public static string SanitiseName(string name) => new string(name.Where(c => c is not ('|' or '\r' or '\n')).ToArray()).Replace("//", "/").Trim();

        // Get returns null to skip a key, "" to write it without a value (flags). Set gets null for keys without a value.
        private static readonly (string Key, Func<GimmickSection, string?> Get, Action<GimmickSection, string?> Set)[] fields =
        {
            ("Name", s => s.Name.Length > 0 ? SanitiseName(s.Name) : null, (s, v) => s.Name = v ?? string.Empty),
            flag("HD", s => s.ForceHidden, (s, v) => s.ForceHidden = v),
            flag("NoApproach", s => s.HideApproachCircles, (s, v) => s.HideApproachCircles = v),
            flag("TC", s => s.ForceTraceable, (s, v) => s.ForceTraceable = v),
            flag("HR", s => s.ForceHardRock, (s, v) => s.ForceHardRock = v),
            flag("FL", s => s.ForceFlashlight, (s, v) => s.ForceFlashlight = v),
            flag("SG", s => s.ForceSingleTap, (s, v) => s.ForceSingleTap = v),
            flag("AL", s => s.ForceAlternate, (s, v) => s.ForceAlternate = v),
            flag("OE", s => s.ForceOneEye, (s, v) => s.ForceOneEye = v),
            flag("CC", s => s.ForceClickControl, (s, v) => s.ForceClickControl = v),
            flag("ME", s => s.ForceMetronome, (s, v) => s.ForceMetronome = v),
            ("METempo", s => s.MetronomeTempoScale is > 0 and not 4 ? s.MetronomeTempoScale.ToString(CultureInfo.InvariantCulture) : null, (s, v) => s.MetronomeTempoScale = parseMetronomeTempo(v)),
            flag("HS", s => s.ForceHitSounder, (s, v) => s.ForceHitSounder = v),
            ("HSBank", s => string.IsNullOrEmpty(s.HitSounderBank) || s.HitSounderBank == "Auto" ? null : s.HitSounderBank, (s, v) => s.HitSounderBank = parseHitSounderBank(v)),
            ("HSNoteSamples", s => s.HitSounderUseNoteSamples == false ? "0" : null, (s, v) => s.HitSounderUseNoteSamples = v == "0" ? false : v == "1" ? true : null),
            flag("MH", s => s.ForceMafham, (s, v) => s.ForceMafham = v),
            number("MHBrightness", s => s.MafhamFarBrightness, (s, v) => s.MafhamFarBrightness = float.IsNaN(v) ? float.NaN : Math.Clamp(v, 0.1f, 1f)),
            flag("MHFirstApproach", s => s.MafhamFirstApproach, (s, v) => s.MafhamFirstApproach = v),
            flag("MHBreakApproach", s => s.MafhamAfterBreakApproach, (s, v) => s.MafhamAfterBreakApproach = v),
            flag("MHPauseApproach", s => s.MafhamAfterPauseApproach, (s, v) => s.MafhamAfterPauseApproach = v),
            flag("DT", s => s.SpeedMod == GimmickSpeedMod.DoubleTime, (s, v) => { if (v) s.SpeedMod = GimmickSpeedMod.DoubleTime; }),
            flag("NC", s => s.SpeedMod == GimmickSpeedMod.Nightcore, (s, v) => { if (v) s.SpeedMod = GimmickSpeedMod.Nightcore; }),
            flag("HT", s => s.SpeedMod == GimmickSpeedMod.HalfTime, (s, v) => { if (v) s.SpeedMod = GimmickSpeedMod.HalfTime; }),
            flag("DC", s => s.SpeedMod == GimmickSpeedMod.Daycore, (s, v) => { if (v) s.SpeedMod = GimmickSpeedMod.Daycore; }),
            flag("WU", s => s.SpeedMod == GimmickSpeedMod.WindUp, (s, v) => { if (v) s.SpeedMod = GimmickSpeedMod.WindUp; }),
            flag("WD", s => s.SpeedMod == GimmickSpeedMod.WindDown, (s, v) => { if (v) s.SpeedMod = GimmickSpeedMod.WindDown; }),
            // JSON can only have '|' inside strings, where it can be escaped.
            ("Mods", s => s.Mods.Length > 0 ? s.Mods.Replace("|", "\\u007c") : null, (s, v) => s.Mods = v ?? string.Empty),
            number("SpeedRate", s => s.SpeedRate, (s, v) => s.SpeedRate = v),
            number("SpeedStart", s => s.SpeedInitialRate, (s, v) => s.SpeedInitialRate = v),
            number("SpeedEnd", s => s.SpeedFinalRate, (s, v) => s.SpeedFinalRate = v),
            ("SpeedPitch", s => s.SpeedAdjustPitch is bool p ? (p ? "1" : "0") : null, (s, v) => s.SpeedAdjustPitch = v == "1" ? true : v == "0" ? false : null),
            flag("SpeedMul", s => s.MultiplySpeed, (s, v) => s.MultiplySpeed = v),
            flag("Invert", s => s.RemoveSelectedMods, (s, v) => s.RemoveSelectedMods = v),
            flag("RemoveClashing", s => s.RemoveClashingMods, (s, v) => s.RemoveClashingMods = v),
            number("FLSize", s => s.FlashlightSize, (s, v) => s.FlashlightSize = v),
            flag("FLFadeIn", s => s.FlashlightFadeIn, (s, v) => s.FlashlightFadeIn = v),
            number("CS", s => s.CircleSize, (s, v) => s.CircleSize = v),
            number("AR", s => s.ApproachRate, (s, v) => s.ApproachRate = v),
            number("OD", s => s.OverallDifficulty, (s, v) => s.OverallDifficulty = v),
            number("HPDrain", s => s.DrainRate, (s, v) => s.DrainRate = v),
            number("TickRate", s => s.SliderTickRate, (s, v) => s.SliderTickRate = v),
            flag("Gradual", s => s.Gradual, (s, v) => s.Gradual = v),
            ("GradualAt", s => s.GradualAt.ToString(), (s, v) => s.GradualAt = GradualTarget.Parse(v)),
            flag("KeepDiff", s => s.KeepDifficulty, (s, v) => s.KeepDifficulty = v),
            number("HP300", s => s.HP300, (s, v) => s.HP300 = v),
            number("HP100", s => s.HP100, (s, v) => s.HP100 = v),
            number("HP50", s => s.HP50, (s, v) => s.HP50 = v),
            number("HPMiss", s => s.HPMiss, (s, v) => s.HPMiss = v),
            number("HPOffBeat", s => s.OffBeatHP, (s, v) => s.OffBeatHP = v),
            number("OffBeatWindow", s => s.OffBeatWindow, (s, v) => s.OffBeatWindow = v),
            number("HPStart", s => s.HPStart, (s, v) => s.HPStart = v),
            number("HPCap", s => s.HPCap, (s, v) => s.HPCap = v),
            flag("NoDrain", s => s.NoDrain, (s, v) => s.NoDrain = v),
            ("HPSliders", s => s.HPSliders.ToString(), (s, v) => s.HPSliders = SliderRouting.Parse(v)),
            flag("NoMiss", s => s.NoMiss, (s, v) => s.NoMiss = v),
            flag("NoSliderBreak", s => s.NoSliderBreak, (s, v) => s.NoSliderBreak = v),
            flag("Acc", s => s.EnableAccuracy, (s, v) => s.EnableAccuracy = v),
            number("SectionAcc", s => s.SectionAccuracy, (s, v) => s.SectionAccuracy = v),
            number("PlayAcc", s => s.PlayAccuracy, (s, v) => s.PlayAccuracy = v),
            flag("Limits", s => s.EnableCountLimits, (s, v) => s.EnableCountLimits = v),
            limit("Max300", s => s.Max300s, (s, v) => s.Max300s = v),
            limit("Max100", s => s.Max100s, (s, v) => s.Max100s = v),
            limit("Max50", s => s.Max50s, (s, v) => s.Max50s = v),
            limit("MaxMiss", s => s.MaxMisses, (s, v) => s.MaxMisses = v),
            ("LimitSliders", s => s.CountSliders.ToString(), (s, v) => s.CountSliders = SliderRouting.Parse(v)),
        };

        private static (string, Func<GimmickSection, string?>, Action<GimmickSection, string?>) flag(string key, Func<GimmickSection, bool> get, Action<GimmickSection, bool> set)
            => (key, s => get(s) ? string.Empty : null, (s, v) => set(s, v == null || v == "1"));

        private static (string, Func<GimmickSection, string?>, Action<GimmickSection, string?>) number(string key, Func<GimmickSection, float> get, Action<GimmickSection, float> set)
            => (key, s => float.IsNaN(get(s)) ? null : get(s).ToString(CultureInfo.InvariantCulture), (s, v) => set(s, ParseNumber(v)));

        private static (string, Func<GimmickSection, string?>, Action<GimmickSection, string?>) limit(string key, Func<GimmickSection, CountLimit> get, Action<GimmickSection, CountLimit> set)
            => (key, s => get(s).ToString(), (s, v) => set(s, CountLimit.Parse(v)));

        /// <summary>
        /// Parses a finite number with "." as the decimal separator, or returns NaN.
        /// </summary>
        public static float ParseNumber(string? text)
            => float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) && float.IsFinite(value) ? value : float.NaN;

        public static APIMod[] ParseMods(string json)
        {
            if (json.Length == 0)
                return Array.Empty<APIMod>();

            try
            {
                return JsonConvert.DeserializeObject<APIMod[]>(json)?.Where(m => !string.IsNullOrEmpty(m.Acronym)).ToArray() ?? Array.Empty<APIMod>();
            }
            catch (JsonException)
            {
                return Array.Empty<APIMod>();
            }
        }

        private static int parseMetronomeTempo(string? text)
            => int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) && value is 1 or 2 or 8 or 12 ? value : 0;

        private static string? parseHitSounderBank(string? text)
            => text is "Normal" or "Soft" or "Drum" ? text : null;

        #endregion
    }

    public enum GimmickSpeedMod
    {
        None,
        DoubleTime,
        Nightcore,
        HalfTime,
        Daycore,
        WindUp,
        WindDown,
    }

    /// <summary>
    /// When a <see cref="GimmickSection.Gradual"/> section reaches its target value: a percent of its duration (1-100%), or a duration from its start in ms. Unset by default (100%).
    /// </summary>
    public struct GradualTarget
    {
        public float? Value;
        public bool IsDuration;

        public GradualTarget(float value, bool isDuration)
        {
            IsDuration = isDuration;

            if (!float.IsFinite(value))
            {
                Value = null;
                return;
            }

            Value = isDuration
                ? (value >= 0 ? value : null)
                : Math.Clamp(value, 1, 100);
        }

        public static GradualTarget Percent(float percent) => new GradualTarget(percent, false);
        public static GradualTarget DurationMs(float ms) => new GradualTarget(ms, true);

        public static GradualTarget Parse(string? text)
        {
            text = text?.Trim() ?? string.Empty;
            if (text.Length == 0)
                return default;

            if (text.EndsWith("ms", StringComparison.OrdinalIgnoreCase))
                return new GradualTarget(GimmickSection.ParseNumber(text[..^2].Trim()), true);

            if (text.EndsWith("s", StringComparison.OrdinalIgnoreCase))
                return new GradualTarget(GimmickSection.ParseNumber(text[..^1].Trim()) * 1000f, true);

            if (text.EndsWith('%'))
                text = text[..^1].Trim();

            return new GradualTarget(GimmickSection.ParseNumber(text), false);
        }

        public override string? ToString()
        {
            if (Value is not float value)
                return null;

            if (!IsDuration)
                return MathF.Round(value, 3).ToString(CultureInfo.InvariantCulture) + "%";

            if (value == 0 || value >= 1000)
                return MathF.Round(value / 1000f, 3).ToString(CultureInfo.InvariantCulture) + "s";

            return MathF.Round(value, 3).ToString(CultureInfo.InvariantCulture) + "ms";
        }
    }

    /// <summary>
    /// A section's limit of a judgement: a count, or a percent of the section's notes. Unset by default.
    /// </summary>
    public struct CountLimit
    {
        public float? Value;
        public bool IsPercent;

        public CountLimit(float value, bool isPercent)
        {
            // NaN and negative (hand-edited files) are no limit.
            Value = value >= 0 ? value : null;
            IsPercent = isPercent;
        }

        public bool IsExceededBy(int count, int notes) => Value is float value && count > (IsPercent ? value / 100 * notes : value);

        public static CountLimit Parse(string? text)
        {
            text = text?.Trim() ?? string.Empty;
            bool percent = text.EndsWith('%');
            float value = GimmickSection.ParseNumber(percent ? text[..^1] : text);
            return new CountLimit(percent ? value : MathF.Floor(value), percent);
        }

        public override string? ToString()
        {
            if (Value is not float value)
                return null;

            return value.ToString(CultureInfo.InvariantCulture) + (IsPercent ? "%" : string.Empty);
        }
    }

    /// <summary>
    /// What slider ticks, repeats and ends count as for a section's HP values or count limits.
    /// </summary>
    public struct SliderRouting
    {
        /// <summary>
        /// <see cref="HitResult.Great"/>, <see cref="HitResult.Ok"/>, <see cref="HitResult.Meh"/>, or <see cref="HitResult.None"/> for nothing.
        /// </summary>
        public HitResult Hits;

        /// <summary>
        /// Missed ones count as misses.
        /// </summary>
        public bool Misses;

        public static SliderRouting Parse(string? text) => new SliderRouting
        {
            Hits = text?.TrimEnd('m') switch
            {
                "300" => HitResult.Great,
                "100" => HitResult.Ok,
                "50" => HitResult.Meh,
                _ => HitResult.None
            },
            Misses = text?.EndsWith('m') == true,
        };

        // e.g. "100m": hits count as 100s, misses as misses.
        public override string? ToString()
        {
            string hits = Hits switch
            {
                HitResult.Great => "300",
                HitResult.Ok => "100",
                HitResult.Meh => "50",
                _ => string.Empty
            };

            return hits.Length == 0 && !Misses ? null : hits + (Misses ? "m" : string.Empty);
        }
    }
}
