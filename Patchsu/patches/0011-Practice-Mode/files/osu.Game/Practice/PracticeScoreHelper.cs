//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using osu.Framework.Extensions.Color4Extensions;
using osu.Game.Online.Leaderboards;
using osu.Game.Rulesets.Mods;
using osu.Game.Scoring;
using osuTK.Graphics;

namespace osu.Game.Practice
{
    /// <summary>
    /// Patchsu: helpers and shared visual constants for Practice mode scores and ranks.
    /// </summary>
    public static class PracticeScoreHelper
    {
        /// <summary>
        /// Mint-teal accent for Practice rank badges, glow, and the Practice context menu item.
        /// </summary>
        public static readonly Color4 PRACTICE_COLOUR = Color4Extensions.FromHex(@"60DEAD");

        /// <summary>
        /// High-contrast dark teal text used on top of the light mint-teal badge background.
        /// </summary>
        public static readonly Color4 PRACTICE_BADGE_TEXT_COLOUR = Color4Extensions.FromHex(@"133d2d");

        private const string acronym_json_token = "\"acronym\":\"PR\"";

        /// <summary>
        /// Prefix of a Practice score's <see cref="ScoreInfo.BeatmapHash"/>. Vanilla lazer only matches scores with
        /// <c>BeatmapHash == beatmap.Hash</c>, so Practice scores saved with a variant hash never show in a shared realm.
        /// </summary>
        public const string VARIANT_HASH_PREFIX = @"practice:";

        public const string SETTINGS_SECTION = @"Practice";
        public const string SHOW_PRACTICE_SCORES_KEY = @"ShowPracticeScores";

        /// <summary>
        /// Splits <paramref name="unsorted"/> into normal and Practice scores, sorts each group with the requested
        /// leaderboard criteria and direction, and places all Practice scores after all normal scores.
        /// </summary>
        public static ScoreInfo[] OrderWithPracticeLast(ScoreInfo[] unsorted, LeaderboardSortMode sorting, bool reversed)
        {
            if (unsorted.Length == 0)
                return unsorted;

            bool hasPractice = false;

            for (int i = 0; i < unsorted.Length; i++)
            {
                if (IsPracticeScore(unsorted[i]))
                {
                    hasPractice = true;
                    break;
                }
            }

            if (!hasPractice)
                return sortGroup(unsorted, sorting, reversed).ToArray();

            var normal = new List<ScoreInfo>(unsorted.Length);
            var practice = new List<ScoreInfo>();

            for (int i = 0; i < unsorted.Length; i++)
            {
                var score = unsorted[i];

                if (IsPracticeScore(score))
                    practice.Add(score);
                else
                    normal.Add(score);
            }

            var result = new ScoreInfo[unsorted.Length];
            int index = 0;

            foreach (var s in sortGroup(normal, sorting, reversed))
                result[index++] = s;

            foreach (var s in sortGroup(practice, sorting, reversed))
                result[index++] = s;

            return result;
        }

        private static IEnumerable<ScoreInfo> sortGroup(IEnumerable<ScoreInfo> scores, LeaderboardSortMode sorting, bool reversed)
        {
            var ordered = scores.OrderByCriteria(sorting);
            return reversed ? ordered.Reverse() : ordered;
        }

        public static double GetPracticeRankWeight(ScoreRank rank) => rank switch
        {
            ScoreRank.XH or ScoreRank.X => 1.0,
            ScoreRank.SH or ScoreRank.S => 0.8,
            ScoreRank.A => 0.6,
            ScoreRank.B => 0.4,
            ScoreRank.C => 0.25,
            ScoreRank.D => 0.1,
            _ => 0.0,
        };

        /// <summary>
        /// Computes the Practice total score: <c>round(stars^4 * notesPlayed^0.4 * rankWeight * accuracy^4)</c>.
        /// </summary>
        public static long ComputePracticeTotalScore(double stars, int notesPlayed, ScoreRank rank, double accuracy = 1)
        {
            if (!double.IsFinite(stars) || stars <= 0 || notesPlayed <= 0)
                return 0;

            double weight = GetPracticeRankWeight(rank);
            if (weight <= 0)
                return 0;

            double acc = double.IsFinite(accuracy) ? Math.Clamp(accuracy, 0, 1) : 0;
            double raw = Math.Pow(stars, 4) * Math.Pow(notesPlayed, 0.4) * weight * Math.Pow(acc, 4);
            return double.IsFinite(raw) && raw > 0 ? (long)Math.Round(raw) : 0;
        }

        /// <summary>
        /// The <see cref="ScoreInfo.BeatmapHash"/> for a Practice score: <c>practice:{original hash}:{settings digest}</c>.
        /// Keeping the original hash lets Patchsu find (and re-link) the score with <see cref="GetVariantHashPrefix"/>.
        /// </summary>
        public static string GetVariantBeatmapHash(string originalHash, ModPractice mod)
            => string.Concat(GetVariantHashPrefix(originalHash), GetSettingsDigest(mod));

        /// <summary>
        /// Short hex digest of the Practice settings (parts, toggles and transform version).
        /// </summary>
        public static string GetSettingsDigest(ModPractice mod)
        {
            var parts = mod.GetParts();
            var sb = new StringBuilder();
            bool smoothing = false;

            if (parts.Count > 0)
            {
                for (int i = 0; i < parts.Count; i++)
                {
                    if (i > 0)
                        sb.Append(';');

                    var p = parts[i];
                    sb.Append(p.StartTime.ToString(@"R", CultureInfo.InvariantCulture));
                    sb.Append('|');
                    sb.Append(p.EndTime.ToString(@"R", CultureInfo.InvariantCulture));
                    sb.Append('|');
                    sb.Append(p.LoopCount.ToString(CultureInfo.InvariantCulture));
                    sb.Append('|');
                    sb.Append(((int)ModPractice.NormalizeFadeStyle(p.FadeIn)).ToString(CultureInfo.InvariantCulture));

                    // Only added when set, so variant hashes of setups without a skip or seam blend stay the same.
                    if (p.EndSkip > 0)
                    {
                        sb.Append('|');
                        sb.Append('s');
                        sb.Append(p.EndSkip.ToString(CultureInfo.InvariantCulture));
                    }

                    if (p.Mirror != ModPractice.MirrorMode.Off)
                        sb.Append(p.Mirror == ModPractice.MirrorMode.Cycle ? @"|cycle" : @"|mirror");

                    if (p.BlendSeam)
                    {
                        smoothing = true;
                        sb.Append(@"|b1");
                        if (p.SmoothingStrength != 100)
                            sb.Append(@"|strength").Append(p.SmoothingStrength.ToString(CultureInfo.InvariantCulture));
                        if (p.AdjustObjects != ModPractice.AdjustmentSide.SectionStart)
                            sb.Append(@"|side").Append(((int)p.AdjustObjects).ToString(CultureInfo.InvariantCulture));
                    }
                }
            }
            else
            {
                sb.Append(mod.StartTime.Value.ToString(@"R", CultureInfo.InvariantCulture));
                sb.Append('|');
                sb.Append(mod.EndTime.Value.ToString(@"R", CultureInfo.InvariantCulture));
                sb.Append('|');
                sb.Append(mod.LoopCount.Value.ToString(CultureInfo.InvariantCulture));
                sb.Append('|');
                sb.Append(((int)ModPractice.NormalizeFadeStyle(mod.FadeIn.Value)).ToString(CultureInfo.InvariantCulture));
            }

            sb.Append('|');
            sb.Append(mod.PlayIntro.Value ? '1' : '0');
            sb.Append('|');
            sb.Append(parts.Count <= 1 || mod.PlayGaps.Value ? '1' : '0');
            sb.Append('|');
            sb.Append(mod.ContinueAfterLoop.Value ? '1' : '0');
            sb.Append('|');
            // Version 2 only changes smoothing. Keep existing scores together when it is off.
            int version = mod.TransformationVersion.Value;
            sb.Append((version == 2 && !smoothing ? 1 : version).ToString(CultureInfo.InvariantCulture));

            byte[] digest = SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
            return Convert.ToHexStringLower(digest.AsSpan(0, 8));
        }

        /// <summary>
        /// The start of every Practice variant hash for a beatmap with <paramref name="originalHash"/>.
        /// </summary>
        public static string GetVariantHashPrefix(string originalHash) => string.Concat(VARIANT_HASH_PREFIX, originalHash, @":");

        public static bool IsPracticeModsJson(string? modsJson) =>
            !string.IsNullOrEmpty(modsJson)
            && modsJson != "[]"
            && modsJson.Contains(acronym_json_token, StringComparison.OrdinalIgnoreCase);

        public static bool IsPracticeScore(IScoreInfo? score)
        {
            if (score == null)
                return false;

            if (score is ScoreInfo scoreInfo)
                return IsPracticeModsJson(scoreInfo.ModsJson);

            foreach (var mod in score.Mods)
            {
                if (string.Equals(mod.Acronym, ModPractice.ACRONYM, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Whether a score should render with the Practice <c>P</c>+subrank badge (passed Practice plays only; failed runs remain <c>F</c>).
        /// </summary>
        public static bool ShouldDisplayPracticeRank(IScoreInfo? score) =>
            score != null && score.Rank != ScoreRank.F && IsPracticeScore(score);

        /// <summary>
        /// Uppercase achieved-rank suffix shown beside the main <c>P</c> (e.g. <c>SS</c>, <c>S</c>, <c>A</c>, <c>B</c>, <c>C</c>, <c>D</c>).
        /// </summary>
        public static string GetSubRankLetter(ScoreRank rank) => rank switch
        {
            ScoreRank.XH or ScoreRank.X => @"SS",
            ScoreRank.SH or ScoreRank.S => @"S",
            ScoreRank.A => @"A",
            ScoreRank.B => @"B",
            ScoreRank.C => @"C",
            ScoreRank.D => @"D",
            _ => string.Empty,
        };

        /// <summary>
        /// High-contrast rank-hued text colour for the sub-rank letter(s) on top of the light mint-teal Practice badge (<see cref="PRACTICE_COLOUR"/>).
        /// </summary>
        public static Color4 GetPracticeBadgeSubRankColour(ScoreRank rank) => rank switch
        {
            ScoreRank.XH or ScoreRank.X => Color4Extensions.FromHex(@"8e0d6b"),
            ScoreRank.SH or ScoreRank.S => Color4Extensions.FromHex(@"004a78"),
            ScoreRank.A => Color4Extensions.FromHex(@"1e6600"),
            ScoreRank.B => Color4Extensions.FromHex(@"6b4c00"),
            ScoreRank.C => Color4Extensions.FromHex(@"853408"),
            ScoreRank.D => Color4Extensions.FromHex(@"8f1414"),
            _ => PRACTICE_BADGE_TEXT_COLOUR,
        };
    }
}
