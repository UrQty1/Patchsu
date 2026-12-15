//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using System.Globalization;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;

namespace osu.Game.Beatmaps.Gimmicks
{
    /// <summary>
    /// Imports DeltaLazer's two .osu sections into the native Patchsu gimmick format.
    /// </summary>
    internal static class DeltaLazerGimmicks
    {
        public static void ParseSectionLine(Beatmap beatmap, string line)
        {
            string[] parts = line.Split(',', 4);

            // A three-field line has no name or effects.
            if (parts.Length < 4 || parts[3].Length == 0
                || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) || !GimmickSection.IsValidTime(id)
                || !tryParseTime(parts[1], out double startTime) || !tryParseTime(parts[2], out double endTime))
                return;

            // Values can precede the flags that enable them.
            var values = new Dictionary<string, string>(StringComparer.Ordinal);

            foreach (string pair in parts[3].Split('|', StringSplitOptions.RemoveEmptyEntries))
            {
                int separator = pair.IndexOf('=');
                if (separator > 0)
                    values[pair[..separator].Trim()] = pair[(separator + 1)..].Trim();
            }

            string? get(string key) => values.GetValueOrDefault(key);
            bool flag(string key) => isTrue(get(key));
            float number(string key) => GimmickSection.ParseNumber(get(key));

            var section = new GimmickSection
            {
                Id = id,
                StartTime = startTime,
                EndTime = endTime < 0 ? -1 : endTime,
                Name = GimmickSection.SanitiseName(get("SectionName") ?? string.Empty),
                ForceHidden = flag("ForceHidden"),
                HideApproachCircles = flag("ForceNoApproachCircle"),
                ForceTraceable = flag("ForceTraceable"),
                ForceHardRock = flag("ForceHardRock"),
                ForceFlashlight = flag("ForceFlashlight"),
                Gradual = flag("EnableGradualFlashlightRadiusChange"),
                NoDrain = flag("NoDrain"),
                NoMiss = flag("EnableNoMiss"),
                NoSliderBreak = flag("EnableNoMissedSliderEnd"),
                EnableCountLimits = flag("EnableCountLimits"),
            };

            if (section.ForceFlashlight)
            {
                float radius = number("FlashlightRadius");
                if (radius > 0)
                    section.FlashlightSize = radius / 125f;
            }

            if (flag("EnableDifficultyOverrides"))
            {
                section.CircleSize = number("SectionCircleSize");
                section.ApproachRate = number("SectionApproachRate");
                section.OverallDifficulty = number("SectionOverallDifficulty");
                section.DrainRate = GimmickSection.ParseNumber(get("SectionDrainRate") ?? get("SectionHPDrainRate"));
                section.SliderTickRate = number("SectionTickRate");
                section.KeepDifficulty = flag("KeepDifficultyOverridesAfterSection");
                section.Gradual |= flag("EnableGradualDifficultyChange");

                if (section.Gradual && tryParseTime(get("GradualDifficultyChangeEndTimeMs"), out double gradualEnd) && gradualEnd > startTime)
                    section.GradualAt = GradualTarget.DurationMs((float)(gradualEnd - startTime));
            }

            if (flag("EnableHPGimmick") || section.NoDrain)
            {
                // DeltaLazer stores fractional loss, Patchsu stores percentage gain.
                section.HP300 = -number("HP300") * 100f;
                section.HP100 = -number("HP100") * 100f;
                section.HP50 = -number("HP50") * 100f;
                section.HPMiss = -number("HPMiss") * 100f;
            }

            if (section.EnableCountLimits)
            {
                section.Max300s = CountLimit.Parse(get("Max300s"));
                section.Max100s = CountLimit.Parse(get("Max100s"));
                section.Max50s = CountLimit.Parse(get("Max50s"));
                section.MaxMisses = CountLimit.Parse(get("MaxMisses"));
            }

            if (section.Name.Length > 0 || section.ForcesMods || section.ChangesDifficulty || section.HasHealthRules)
                (beatmap.Gimmicks ??= new BeatmapGimmicks()).Add(section);
        }

        public static bool HasHitObjectGimmick(string line)
        {
            ReadOnlySpan<char> text = line;
            Span<Range> parts = stackalloc Range[3];

            if (text.Split(parts, ',') < 3 || !tryParseTime(text[parts[0]], out _)
                || !int.TryParse(text[parts[1]], NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
                return false;

            return !parseHitObjectGimmick(text[parts[2]], canBeDecoy: true).IsEmpty;
        }

        public static void ParseHitObjectLine(Beatmap beatmap, string line)
        {
            ReadOnlySpan<char> text = line;
            Span<Range> parts = stackalloc Range[3];

            if (text.Split(parts, ',') < 3 || !tryParseTime(text[parts[0]], out double startTime)
                || !int.TryParse(text[parts[1]], NumberStyles.Integer, CultureInfo.InvariantCulture, out int comboIndex))
                return;

            var target = findHitObject(beatmap.HitObjects, startTime, comboIndex);
            if (target == null)
                return;

            var gimmick = parseHitObjectGimmick(text[parts[2]], target is not IHasDuration);

            if (!gimmick.IsEmpty)
                target.Gimmick = gimmick;
        }

        private static HitObjectGimmick parseHitObjectGimmick(ReadOnlySpan<char> fields, bool canBeDecoy)
        {
            var gimmick = new HitObjectGimmick();
            bool difficulty = false;
            bool fake = false;
            bool punish = false;
            bool autoHit = false;
            bool? autoHitPlayHitsound = null;
            bool? fakePlayHitsound = null;
            float cs = float.NaN;
            float ar = float.NaN;
            float od = float.NaN;

            foreach (var range in fields.Split('|'))
            {
                var pair = fields[range];
                int separator = pair.IndexOf('=');
                if (separator <= 0)
                    continue;

                var value = pair[(separator + 1)..].Trim();

                switch (pair[..separator].Trim())
                {
                    case "ForceNoApproachCircle":
                        gimmick.HideApproachCircle = isTrue(value.ToString());
                        break;

                    case "ForceHidden":
                        gimmick.ForceHidden = isTrue(value.ToString());
                        break;

                    case "EnableDifficultyOverrides":
                        difficulty = isTrue(value.ToString());
                        break;

                    case "SectionCircleSize":
                        cs = GimmickSection.ParseNumber(value.ToString());
                        break;

                    case "SectionApproachRate":
                        ar = GimmickSection.ParseNumber(value.ToString());
                        break;

                    case "SectionOverallDifficulty":
                        od = GimmickSection.ParseNumber(value.ToString());
                        break;

                    case "IsFakeNote":
                        fake = isTrue(value.ToString());
                        break;

                    case "FakePunishMode":
                        punish = value.Equals("Miss", StringComparison.OrdinalIgnoreCase);
                        break;

                    case "FakeAutoHitOnApproachClose":
                        autoHit = isTrue(value.ToString());
                        break;

                    case "FakeAutoHitPlayHitsound":
                        autoHitPlayHitsound = isTrue(value.ToString());
                        break;

                    case "FakePlayHitsound":
                        fakePlayHitsound = isTrue(value.ToString());
                        break;
                }
            }

            if (difficulty)
            {
                gimmick.CircleSize = cs;
                gimmick.ApproachRate = ar;
                gimmick.OverallDifficulty = od;
            }

            if (fake)
            {
                gimmick.IsDecoy = punish && !autoHit && canBeDecoy;
                gimmick.IsFakeNote = !gimmick.IsDecoy;
                if (gimmick.IsFakeNote)
                    gimmick.PlayFakeHitsounds = autoHitPlayHitsound ?? fakePlayHitsound ?? true;
            }

            return gimmick;
        }

        private static HitObject? findHitObject(List<HitObject> objects, double time, int comboIndex)
        {
            int first = 0;
            int end = objects.Count;

            while (first < end)
            {
                int mid = first + (end - first) / 2;
                if (objects[mid].StartTime < time - 1)
                    first = mid + 1;
                else
                    end = mid;
            }

            // Only count earlier combos if the candidates straddle a combo boundary.
            bool multipleCombos = false;
            while (end < objects.Count && objects[end].StartTime <= time + 1)
            {
                multipleCombos |= end > first && objects[end] is IHasCombo { NewCombo: true };
                end++;
            }

            int combo = 1;
            if (multipleCombos)
            {
                for (int i = 1; i < first; i++)
                {
                    if (objects[i] is IHasCombo { NewCombo: true })
                        combo++;
                }
            }

            HitObject? best = null;
            bool matchedCombo = false;

            for (int i = first; i < end; i++)
            {
                var candidate = objects[i];
                if (i > 0 && candidate is IHasCombo { NewCombo: true })
                    combo++;

                if (candidate.Gimmick != null)
                    continue;

                bool matches = combo == comboIndex;
                if (best == null || (matches && !matchedCombo)
                    || (matches == matchedCombo && Math.Abs(candidate.StartTime - time) < Math.Abs(best.StartTime - time)))
                {
                    best = candidate;
                    matchedCombo = matches;
                }
            }

            return best;
        }

        private static bool isTrue(string? value) => string.Equals(value, "True", StringComparison.OrdinalIgnoreCase) || value == "1";

        private static bool tryParseTime(ReadOnlySpan<char> value, out double time)
            => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out time) && GimmickSection.IsValidTime(time);
    }
}
