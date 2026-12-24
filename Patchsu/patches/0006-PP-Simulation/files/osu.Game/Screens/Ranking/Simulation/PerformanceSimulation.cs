//Created for Patchsu. Not affiliated with ppy Pty Ltd

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Logging;
using osu.Game.Database;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Scoring.Legacy;

namespace osu.Game.Screens.Ranking.Simulation
{
    /// <summary>
    /// Patchsu: the numbers behind the PP simulation screen.
    /// Every edit goes through here, which keeps the judgements consistent with each other and recomputes accuracy, rank, score and PP.
    /// </summary>
    /// <remarks>
    /// The rules (osu! ruleset):
    /// <list type="bullet">
    /// <item>Judgements (300 / 100 / 50 / miss) always add up to the number of objects. Changing one moves the difference to or from the 300s.</item>
    /// <item>Judgements never change the combo, the slider ticks or the slider ends, but every miss lowers the highest possible combo by 1.</item>
    /// <item>Every missed slider tick lowers the highest possible combo by 2, every missed slider end by 1.</item>
    /// <item>Once a change leaves no misses and no missed slider ticks, the combo becomes the highest possible
    /// (the max combo minus the dropped slider ends), so fixing a choke is one edit.</item>
    /// <item>Typing an accuracy or a PP value keeps slider ticks and slider ends and turns 300s into a mix of 100s and 50s
    /// (as few 50s as possible) until the value is reached. Misses and combo stay, unless the value can't be reached with
    /// those misses: then the fewest misses that reach it become 300s.</item>
    /// </list>
    /// </remarks>
    public class PerformanceSimulation
    {
        /// <summary>
        /// Raised after any value changed.
        /// </summary>
        public event Action? Changed;

        /// <summary>
        /// The simulated score. Its statistics, combo, accuracy, rank, total score and PP are kept up to date.
        /// </summary>
        public readonly ScoreInfo Score;

        /// <summary>
        /// The judgement counts of a perfect play on this beatmap with these mods.
        /// </summary>
        public readonly IReadOnlyDictionary<HitResult, int> Maximum;

        /// <summary>
        /// The highest combo the beatmap allows.
        /// </summary>
        public readonly int MaximumCombo;

        /// <summary>
        /// The number of basic judgements (300 / 100 / 50 / miss) in the beatmap.
        /// </summary>
        public readonly int BasicTotal;

        /// <summary>
        /// The basic judgements, best first (300, 100, 50, miss).
        /// </summary>
        public readonly IReadOnlyList<HitResult> BasicResults;

        /// <summary>
        /// The slider tick / slider end results present in this beatmap.
        /// </summary>
        public readonly IReadOnlyList<HitResult> TickResults;

        /// <summary>
        /// The calculated PP, or <see langword="null"/> if it can't be calculated (no difficulty attributes).
        /// </summary>
        public double? Performance { get; private set; }

        /// <summary>
        /// The full calculated performance attributes for the current simulated state, or <see langword="null"/> if unavailable.
        /// </summary>
        public PerformanceAttributes? PerformanceAttributes { get; private set; }

        public bool CanCalculatePerformance => performanceCalculator != null && attributes != null;

        private readonly ScoreProcessor processor;
        private readonly PerformanceCalculator? performanceCalculator;
        private readonly DifficultyAttributes? attributes;
        private readonly double scoreMultiplier;

        private readonly HitResult topResult;
        private readonly HitResult secondResult;
        private readonly HitResult thirdResult;

        private readonly Dictionary<HitResult, int> initialStatistics;
        private readonly int initialCombo;
        private readonly long initialTotalScore;
        private readonly long? initialLegacyTotalScore;
        private readonly double comboCalibration = 1;

        /// <param name="template">The starting score (a saved score, or a perfect play). It is not modified.</param>
        /// <param name="maximum">The judgement counts of a perfect play.</param>
        /// <param name="attributes">The difficulty attributes for the beatmap and mods, used for PP.</param>
        /// <param name="calibrateScore">Whether <paramref name="template"/>'s total score is a real one that the score estimate can be calibrated against.</param>
        public PerformanceSimulation(ScoreInfo template, IReadOnlyDictionary<HitResult, int> maximum, DifficultyAttributes? attributes, bool calibrateScore)
        {
            Score = template.DeepClone();

            // Cloning drops the score's built mods: without this, every read of Score.Mods (the PP calculator alone reads them many times
            // per calculation) would build new mod instances.
            Score.Mods = Score.Mods;
            Maximum = new Dictionary<HitResult, int>(maximum);

            Ruleset ruleset = Score.Ruleset.CreateInstance();

            processor = ruleset.CreateScoreProcessor();
            performanceCalculator = ruleset.CreatePerformanceCalculator();
            this.attributes = attributes;

            scoreMultiplier = Score.BeatmapInfo == null
                ? 1
                : ruleset.CreateScoreMultiplierCalculator(new ScoreMultiplierContext(Score.BeatmapInfo.Difficulty)).CalculateFor(Score.Mods);

            MaximumCombo = Maximum.Where(kvp => kvp.Key.AffectsCombo()).Sum(kvp => kvp.Value);
            BasicTotal = Maximum.Where(kvp => kvp.Key.IsBasic()).Sum(kvp => kvp.Value);

            var displayResults = ruleset.GetHitResultsForDisplay().Select(r => r.result).ToArray();

            BasicResults = displayResults
                           .Where(r => r.IsBasic())
                           .OrderByDescending(r => r.IsHit())
                           .ThenByDescending(processor.GetBaseScoreForResult)
                           .ToArray();

            TickResults = displayResults
                          .Where(r => missResultFor(r) != null && Maximum.GetValueOrDefault(r) > 0)
                          .ToArray();

            var hits = BasicResults.Where(r => r.IsHit()).ToArray();
            topResult = hits.ElementAtOrDefault(0);
            secondResult = hits.ElementAtOrDefault(1);
            thirdResult = hits.ElementAtOrDefault(2);

            initialStatistics = new Dictionary<HitResult, int>(Score.Statistics);
            initialCombo = Score.MaxCombo;
            initialTotalScore = Score.TotalScore;
            initialLegacyTotalScore = Score.LegacyTotalScore;

            if (calibrateScore && !Score.IsLegacyScore && Score.TotalScore > 0 && scoreMultiplier > 0)
            {
                // Lazer's score depends on where in the map the combo breaks happened, which a list of counts can't tell.
                // The estimate below is calibrated so the score's own statistics give back its real total score.
                double accuracy = computeAccuracy();
                double realComboProgress = (Score.TotalScore / scoreMultiplier - bonusPortion() - 500000 * Math.Pow(accuracy, 5)) / (500000 * accuracy);
                double estimatedComboProgress = estimateComboProgress();

                if (accuracy > 0 && estimatedComboProgress > 0 && realComboProgress > 0)
                    comboCalibration = Math.Clamp(realComboProgress / estimatedComboProgress, 0.5, 2);
            }

            recalculate(notify: false);
        }

        public int Get(HitResult result) => Score.Statistics.GetValueOrDefault(result);

        public int GetMaximum(HitResult result) => Maximum.GetValueOrDefault(result);

        public int Combo => Score.MaxCombo;

        public double Accuracy => Score.Accuracy;

        public bool IsModified { get; private set; }

        /// <summary>
        /// The highest combo still possible with the current misses, slider tick misses and slider end misses.
        /// </summary>
        public int ComboCap
        {
            get
            {
                int loss = Get(HitResult.Miss);

                foreach (var tick in TickResults)
                    loss += (GetMaximum(tick) - Get(tick)) * (tick == HitResult.LargeTickHit ? 2 : 1);

                return Math.Max(0, MaximumCombo - loss);
            }
        }

        /// <summary>
        /// Whether nothing breaks the combo: no misses and no missed slider ticks (dropped slider ends don't break it).
        /// </summary>
        public bool HasNoComboBreaks => Get(HitResult.Miss) == 0 && Get(HitResult.LargeTickHit) >= GetMaximum(HitResult.LargeTickHit);

        /// <summary>
        /// Sets a judgement count (300 / 100 / 50 / miss) or a slider tick / slider end hit count.
        /// </summary>
        /// <returns>The value that was actually applied after clamping.</returns>
        public int SetCount(HitResult result, int value)
        {
            if (BasicResults.Contains(result))
                changeKeepingCombo(() => setBasic(result, value));
            else if (TickResults.Contains(result))
                changeKeepingCombo(() => setTick(result, value));

            return Get(result);
        }

        /// <returns>The value that was actually applied after clamping.</returns>
        public int SetCombo(int value)
        {
            Score.MaxCombo = Math.Clamp(value, 0, ComboCap);
            recalculate();
            return Score.MaxCombo;
        }

        /// <summary>
        /// Moves 300s / 100s / 50s (and removes misses if needed) until the accuracy is as close as possible to <paramref name="accuracy"/> (0..1).
        /// </summary>
        public void SetAccuracy(double accuracy)
        {
            accuracy = Math.Clamp(accuracy, 0, 1);
            distribute(() => Score.Accuracy, accuracy);
        }

        /// <summary>
        /// Moves 300s / 100s / 50s (and removes misses if needed) until the PP is as close as possible to <paramref name="performance"/>.
        /// </summary>
        public void SetPerformance(double performance)
        {
            if (!CanCalculatePerformance)
                return;

            distribute(() => computePerformance() ?? 0, Math.Max(0, performance));
        }

        /// <summary>
        /// Moves 300s / 100s / 50s (and removes misses if needed) until the displayed score in <paramref name="scoringMode"/>
        /// is as close as possible to <paramref name="displayScore"/>.
        /// </summary>
        public void SetTotalScore(long displayScore, ScoringMode scoringMode)
        {
            distribute(() =>
            {
                Score.TotalScore = estimateTotalScore();
                return Score.GetDisplayScore(scoringMode);
            }, Math.Max(0, displayScore));
        }

        /// <summary>
        /// Goes back to the starting values.
        /// </summary>
        public void Reset()
        {
            Score.Statistics = new Dictionary<HitResult, int>(initialStatistics);
            Score.MaxCombo = initialCombo;
            recalculate();
        }

        /// <summary>
        /// Whether every judgement, slider tick and slider end is perfect and the combo is full.
        /// </summary>
        public bool IsPerfect { get; private set; }

        /// <summary>
        /// Sets everything to a perfect play (spinner bonus is left as it is).
        /// </summary>
        public void SetPerfect()
        {
            foreach (var tick in TickResults)
                setTick(tick, GetMaximum(tick));

            if (topResult != default)
                setBasic(topResult, BasicTotal);

            Score.MaxCombo = MaximumCombo;
            recalculate();
        }

        /// <summary>
        /// Whether there is nothing left for <see cref="FixChoke"/> to fix: no misses, every slider tick hit and the combo at its limit.
        /// </summary>
        public bool IsChokeFixed { get; private set; }

        /// <summary>
        /// The play without its chokes: every miss becomes a 100 (or a 300 with <paramref name="missesBecomeGreat"/>),
        /// every slider tick is hit and the combo goes to its limit. 100s, 50s and slider ends stay as they are.
        /// </summary>
        public void FixChoke(bool missesBecomeGreat)
        {
            if (TickResults.Contains(HitResult.LargeTickHit))
                setTick(HitResult.LargeTickHit, GetMaximum(HitResult.LargeTickHit));

            int misses = Get(HitResult.Miss);

            if (topResult != default && misses > 0 && BasicResults.Contains(HitResult.Miss))
            {
                // the misses go to the 300s first; as 100s they're then taken back from there.
                setBasic(HitResult.Miss, 0);

                if (!missesBecomeGreat && secondResult != default)
                    setBasic(secondResult, Get(secondResult) + misses);
            }

            Score.MaxCombo = ComboCap;
            recalculate();
        }

        /// <summary>
        /// Copies the judgements, slider ticks, slider ends and combo of another simulation of the same beatmap (with other mods),
        /// as far as they fit this one.
        /// </summary>
        public void CopyFrom(PerformanceSimulation other)
        {
            foreach (var tick in TickResults)
                setTick(tick, other.GetMaximum(tick) > 0 ? other.Get(tick) : GetMaximum(tick));

            foreach (var result in BasicResults.Where(r => r != topResult))
                setBasic(result, other.Get(result));

            Score.MaxCombo = other.Combo >= other.ComboCap ? ComboCap : Math.Clamp(other.Combo, 0, ComboCap);
            recalculate();
        }

        private void setBasic(HitResult result, int value)
        {
            var statistics = Score.Statistics;

            if (result == topResult)
            {
                value = Math.Clamp(value, 0, BasicTotal);
                int diff = value - Get(topResult);

                if (diff > 0)
                {
                    // More 300s: take them from the 100s first, then the 50s, then the misses.
                    foreach (var other in BasicResults.Where(r => r != topResult))
                    {
                        int take = Math.Min(diff, Get(other));
                        statistics[other] = Get(other) - take;
                        diff -= take;
                    }
                }
                else if (diff < 0)
                {
                    // Fewer 300s: they become 100s.
                    HitResult target = secondResult != default ? secondResult : BasicResults.Last();
                    statistics[target] = Get(target) - diff;
                }

                statistics[topResult] = value;
                return;
            }

            int others = BasicResults.Where(r => r != topResult && r != result).Sum(Get);
            value = Math.Clamp(value, 0, Math.Max(0, BasicTotal - others));

            statistics[result] = value;
            statistics[topResult] = BasicTotal - others - value;
        }

        private void setTick(HitResult result, int value)
        {
            int max = GetMaximum(result);
            value = Math.Clamp(value, 0, max);

            Score.Statistics[result] = value;

            HitResult? miss = missResultFor(result);

            if (miss != null && miss != HitResult.IgnoreMiss)
                Score.Statistics[miss.Value] = max - value;
        }

        /// <summary>
        /// Applies a change, then limits the combo to the new <see cref="ComboCap"/>.
        /// A combo that was at the cap follows it (so removing a miss again gives the combo back),
        /// and with nothing left that breaks the combo it goes to the cap (fixing a choke).
        /// </summary>
        private void changeKeepingCombo(Action change)
        {
            int capBefore = ComboCap;
            bool atCap = Score.MaxCombo >= capBefore;

            change();

            int cap = ComboCap;
            Score.MaxCombo = atCap || HasNoComboBreaks ? cap : Math.Min(Score.MaxCombo, cap);

            recalculate();
        }

        /// <summary>
        /// Keeps slider ticks and slider ends, and finds the split of the judgements into 300s / 100s / 50s
        /// whose <paramref name="metric"/> is closest to <paramref name="target"/>.
        /// Misses stay, unless the target can't be reached with them: then the fewest misses that reach it become 300s
        /// (and the combo follows like after typing the miss count).
        /// </summary>
        /// <remarks>
        /// The 300s are lowered in steps of 50 points ("loss" L: a 100 costs 4, a 50 costs 5), using as few 50s as possible,
        /// which mixes 100s and 50s for a finer fit than 100s alone. The metric only goes down as L goes up, so a binary search finds it.
        /// </remarks>
        private void distribute(Func<double> metric, double target)
        {
            if (topResult == default)
                return;

            // the real-score slider break guess of stable scores doesn't apply to changed judgements.
            Score.LegacyTotalScore = null;

            bool hasMiss = BasicResults.Contains(HitResult.Miss);
            int misses = hasMiss ? Get(HitResult.Miss) : 0;
            int combo = Score.MaxCombo;
            bool comboAtCap = combo >= ComboCap;

            double valueAt(int missCount, int loss)
            {
                applyStep(missCount, loss, combo, comboAtCap);
                Score.Accuracy = computeAccuracy();
                return metric();
            }

            if (misses > 0 && valueAt(misses, 0) < target)
            {
                // fewest removed misses (largest miss count) that reach the target.
                int lo = 0, hi = misses; // valueAt(hi) < target; lo reaches it, or nothing does.

                if (valueAt(0, 0) >= target)
                {
                    while (hi - lo > 1)
                    {
                        int mid = (lo + hi) / 2;

                        if (valueAt(mid, 0) >= target)
                            lo = mid;
                        else
                            hi = mid;
                    }
                }

                misses = lo;
            }

            int n = BasicTotal - misses;
            int maxLoss = secondResult == default ? 0 : thirdResult == default ? n : 5 * n;

            int step;

            if (valueAt(misses, 0) <= target)
                step = 0;
            else if (valueAt(misses, maxLoss) >= target)
                step = maxLoss;
            else
            {
                // smallest L with value <= target.
                int lo = 0, hi = maxLoss;

                while (hi - lo > 1)
                {
                    int mid = (lo + hi) / 2;

                    if (valueAt(misses, mid) <= target)
                        hi = mid;
                    else
                        lo = mid;
                }

                step = Math.Abs(valueAt(misses, lo) - target) <= Math.Abs(valueAt(misses, hi) - target) ? lo : hi;
            }

            applyStep(misses, step, combo, comboAtCap);
            recalculate();
        }

        private void applyStep(int misses, int loss, int combo, bool comboAtCap)
        {
            if (BasicResults.Contains(HitResult.Miss))
                Score.Statistics[HitResult.Miss] = misses;

            int n = BasicTotal - misses;
            int ok, meh = 0;

            if (thirdResult == default)
                ok = loss;
            else
                (ok, meh) = splitLoss(loss, n);

            Score.Statistics[topResult] = n - ok - meh;

            if (secondResult != default)
                Score.Statistics[secondResult] = ok;

            if (thirdResult != default)
                Score.Statistics[thirdResult] = meh;

            int cap = ComboCap;
            Score.MaxCombo = comboAtCap || HasNoComboBreaks ? cap : Math.Min(combo, cap);
        }

        /// <summary>
        /// 100s (4 each) and 50s (5 each) that lose exactly <paramref name="loss"/> × 50 points with the fewest 50s,
        /// or the closest lower loss that can be made. Never more than <paramref name="n"/> judgements.
        /// </summary>
        private static (int ok, int meh) splitLoss(int loss, int n)
        {
            for (; loss > 0; loss--)
            {
                int meh = loss % 4;

                // too many 100s for the judgements left: every 4 more 50s replace 5 100s.
                if (meh < loss - 4 * n)
                    meh = loss - 4 * n;

                if (5 * meh <= loss)
                    return ((loss - 5 * meh) / 4, meh);
            }

            return (0, 0);
        }

        private void recalculate(bool notify = true)
        {
            IsModified = computeIsModified();
            IsChokeFixed = HasNoComboBreaks && Score.MaxCombo >= ComboCap;
            IsPerfect = computeIsPerfect();

            Score.Accuracy = computeAccuracy();
            Score.Rank = StandardisedScoreMigrationTools.ComputeRank(Score.Accuracy, Score.Statistics, Score.Mods, processor);
            Score.Passed = true;

            // A stable score's PP uses its real score to guess the slider breaks; that only fits while nothing was changed.
            Score.LegacyTotalScore = IsModified ? null : initialLegacyTotalScore;
            Score.TotalScore = IsModified || initialTotalScore <= 0 ? estimateTotalScore() : initialTotalScore;

            PerformanceAttributes = computePerformanceAttributes();
            Performance = PerformanceAttributes != null && double.IsFinite(PerformanceAttributes.Total) ? PerformanceAttributes.Total : null;
            Score.PP = Performance;

            if (notify)
                Changed?.Invoke();
        }

        private bool computeIsModified() => Score.MaxCombo != initialCombo || !statisticsEqual(Score.Statistics, initialStatistics);

        private bool computeIsPerfect()
        {
            if (Score.MaxCombo < MaximumCombo || (topResult != default && Get(topResult) < BasicTotal))
                return false;

            foreach (var t in TickResults)
            {
                if (Get(t) < GetMaximum(t))
                    return false;
            }

            return true;
        }

        private double computeAccuracy() => StandardisedScoreMigrationTools.ComputeAccuracy(Score.Statistics, Maximum, processor);

        private PerformanceAttributes? computePerformanceAttributes()
        {
            if (performanceCalculator == null || attributes == null)
                return null;

            try
            {
                var calculated = performanceCalculator.Calculate(Score, attributes);
                return double.IsFinite(calculated.Total) ? calculated : null;
            }
            catch (Exception e)
            {
                Logger.Log($"PP simulation: performance calculation failed ({e.Message})", LoggingTarget.Runtime, LogLevel.Debug);
                return null;
            }
        }

        private double? computePerformance() => computePerformanceAttributes()?.Total;

        private double bonusPortion() => Score.Statistics.Where(kvp => kvp.Key.IsBonus()).Sum(kvp => (double)kvp.Value * processor.GetBaseScoreForResult(kvp.Key));

        /// <summary>
        /// Lazer's standardised score: 500,000 × accuracy × combo progress + 500,000 × accuracy⁵ + bonus, times the mod multiplier.
        /// The combo progress is estimated from the max combo and the number of combo breaks.
        /// </summary>
        private long estimateTotalScore()
        {
            double accuracy = Score.Accuracy;
            double comboProgress = Math.Clamp(estimateComboProgress() * comboCalibration, 0, 1);

            if (Score.MaxCombo >= MaximumCombo)
                comboProgress = 1;

            double total = 500000 * accuracy * comboProgress + 500000 * Math.Pow(accuracy, 5) + bonusPortion();
            return (long)Math.Round(total * scoreMultiplier);
        }

        /// <summary>
        /// The combo part of the score is the sum of √combo over every object. This assumes one stretch at the max combo
        /// and the other objects split evenly between the combo breaks.
        /// </summary>
        private double estimateComboProgress()
        {
            int total = MaximumCombo;

            if (total <= 0)
                return 1;

            int maxCombo = Math.Clamp(Score.MaxCombo, 0, total);

            int breaks = Get(HitResult.Miss) + Get(HitResult.LargeTickMiss);
            int lost = MaximumCombo - ComboCap - Get(HitResult.LargeTickMiss); // objects that give no combo (a tick miss counts once here)
            int rest = Math.Max(0, total - maxCombo - Math.Max(0, lost));

            double sum = sqrtSum(maxCombo);

            if (rest > 0)
            {
                int segments = Math.Max(1, breaks);
                double length = Math.Max(1, Math.Min((double)rest / segments, Math.Max(1, maxCombo)));
                sum += sqrtSum(length) * (rest / length);
            }

            return Math.Clamp(sum / sqrtSum(total), 0, 1);
        }

        /// <summary>
        /// ≈ √1 + √2 + … + √n.
        /// </summary>
        private static double sqrtSum(double n) => n <= 0 ? 0 : Math.Max(0, 2.0 / 3 * Math.Pow(n, 1.5) + 0.5 * Math.Sqrt(n) - 0.2079);

        private static HitResult? missResultFor(HitResult result)
        {
            switch (result)
            {
                case HitResult.LargeTickHit:
                    return HitResult.LargeTickMiss;

                case HitResult.SmallTickHit:
                    return HitResult.SmallTickMiss;

                case HitResult.SliderTailHit:
                    return HitResult.IgnoreMiss;

                default:
                    return null;
            }
        }

        private static bool statisticsEqual(Dictionary<HitResult, int> a, Dictionary<HitResult, int> b)
        {
            foreach (var (key, value) in a)
            {
                if (b.GetValueOrDefault(key) != value)
                    return false;
            }

            foreach (var (key, value) in b)
            {
                if (a.GetValueOrDefault(key) != value)
                    return false;
            }

            return true;
        }
    }
}
