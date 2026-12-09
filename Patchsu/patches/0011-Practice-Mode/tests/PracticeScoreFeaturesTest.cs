// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Database;
using osu.Game.IO.Legacy;
using osu.Game.Models;
using osu.Game.Online.Leaderboards;
using osu.Game.Practice;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Scoring.Legacy;
using osu.Game.Tests.Beatmaps;
using osuTK;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class PracticeScoreFeaturesTest
    {
        private static OsuModPractice createPracticeMod(double start = 1000, double end = 5000, int loops = 2) => new OsuModPractice
        {
            StartTime = { Value = start },
            EndTime = { Value = end },
            LoopCount = { Value = loops },
            PlayIntro = { Value = false },
            ContinueAfterLoop = { Value = false },
            TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION },
        };

        private static ScoreInfo createScore(long totalScore, double accuracy, int maxCombo, int misses, double? pp, DateTimeOffset date, bool practice)
        {
            var ruleset = new OsuRuleset().RulesetInfo;
            var beatmap = new BeatmapInfo { Ruleset = ruleset };
            var score = new ScoreInfo(beatmap, ruleset, new RealmUser())
            {
                TotalScore = totalScore,
                TotalScoreWithoutMods = totalScore,
                Accuracy = accuracy,
                MaxCombo = maxCombo,
                PP = pp,
                Date = date,
                Statistics = new Dictionary<HitResult, int>
                {
                    [HitResult.Great] = 100,
                    [HitResult.Miss] = misses,
                },
                MaximumStatistics = new Dictionary<HitResult, int>
                {
                    [HitResult.Great] = 100 + misses,
                },
            };

            if (practice)
                score.Mods = new Mod[] { createPracticeMod() };

            return score;
        }

        [Test]
        public void TestPracticeScoresAlwaysAfterNormalInEverySortAndDirection()
        {
            var t0 = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

            var normalLow = createScore(200_000, 0.85, 50, 10, 100, t0, practice: false);
            var normalHigh = createScore(800_000, 0.99, 200, 1, 300, t0.AddDays(2), practice: false);
            var practiceLow = createScore(100_000, 0.80, 30, 15, null, t0.AddDays(-1), practice: true);
            var practiceHigh = createScore(950_000, 1.00, 300, 0, null, t0.AddDays(5), practice: true);

            ScoreInfo[] mixed = { practiceHigh, normalLow, practiceLow, normalHigh };
            ScoreInfo[] normalOnly = { normalLow, normalHigh };
            ScoreInfo[] practiceOnly = { practiceHigh, practiceLow };

            foreach (LeaderboardSortMode mode in Enum.GetValues<LeaderboardSortMode>())
            {
                foreach (bool reversed in new[] { false, true })
                {
                    var ordered = PracticeScoreHelper.OrderWithPracticeLast(mixed, mode, reversed);

                    Assert.That(ordered.Length, Is.EqualTo(4), $"mode={mode}, reversed={reversed}");
                    Assert.That(PracticeScoreHelper.IsPracticeScore(ordered[0]), Is.False, $"index 0 must be normal ({mode}, rev={reversed})");
                    Assert.That(PracticeScoreHelper.IsPracticeScore(ordered[1]), Is.False, $"index 1 must be normal ({mode}, rev={reversed})");
                    Assert.That(PracticeScoreHelper.IsPracticeScore(ordered[2]), Is.True, $"index 2 must be practice ({mode}, rev={reversed})");
                    Assert.That(PracticeScoreHelper.IsPracticeScore(ordered[3]), Is.True, $"index 3 must be practice ({mode}, rev={reversed})");

                    var expectedNormal = normalOnly.OrderByCriteria(mode, reversed).ToArray();
                    var expectedPractice = practiceOnly.OrderByCriteria(mode, reversed).ToArray();

                    Assert.That(ordered.Take(2).ToArray(), Is.EqualTo(expectedNormal), $"normal order ({mode}, rev={reversed})");
                    Assert.That(ordered.Skip(2).ToArray(), Is.EqualTo(expectedPractice), $"practice order ({mode}, rev={reversed})");
                }
            }
        }

        [TestCase(ScoreRank.X, 1.0)]
        [TestCase(ScoreRank.XH, 1.0)]
        [TestCase(ScoreRank.S, 0.8)]
        [TestCase(ScoreRank.SH, 0.8)]
        [TestCase(ScoreRank.A, 0.6)]
        [TestCase(ScoreRank.B, 0.4)]
        [TestCase(ScoreRank.C, 0.25)]
        [TestCase(ScoreRank.D, 0.1)]
        [TestCase(ScoreRank.F, 0.0)]
        public void TestPracticeTotalScoreFormulaByRank(ScoreRank rank, double expectedWeight)
        {
            const double stars = 6.5;
            const int notes = 120;

            Assert.That(PracticeScoreHelper.GetPracticeRankWeight(rank), Is.EqualTo(expectedWeight));

            long expected = expectedWeight <= 0
                ? 0
                : (long)Math.Round(Math.Pow(stars, 4) * Math.Pow(notes, 0.4) * expectedWeight);

            Assert.That(PracticeScoreHelper.ComputePracticeTotalScore(stars, notes, rank), Is.EqualTo(expected));
        }

        [Test]
        public void TestPracticeTotalScoreAccuracyFactor()
        {
            // Same stars, notes and rank: accuracy^4 separates the scores.
            long high = PracticeScoreHelper.ComputePracticeTotalScore(5.39, 60, ScoreRank.A, 0.9615);
            long low = PracticeScoreHelper.ComputePracticeTotalScore(5.39, 60, ScoreRank.A, 0.9059);

            Assert.That(high, Is.EqualTo((long)Math.Round(Math.Pow(5.39, 4) * Math.Pow(60, 0.4) * 0.6 * Math.Pow(0.9615, 4))));
            Assert.That(high, Is.GreaterThan(low));
            Assert.That(PracticeScoreHelper.ComputePracticeTotalScore(5.39, 60, ScoreRank.A, 0), Is.EqualTo(0));
            Assert.That(PracticeScoreHelper.ComputePracticeTotalScore(5.39, 60, ScoreRank.A, double.NaN), Is.EqualTo(0));
        }

        [Test]
        public void TestPracticeTotalScoreEdgeCases()
        {
            Assert.That(PracticeScoreHelper.ComputePracticeTotalScore(0, 50, ScoreRank.X), Is.EqualTo(0));
            Assert.That(PracticeScoreHelper.ComputePracticeTotalScore(-3, 50, ScoreRank.X), Is.EqualTo(0));
            Assert.That(PracticeScoreHelper.ComputePracticeTotalScore(double.NaN, 50, ScoreRank.X), Is.EqualTo(0));
            Assert.That(PracticeScoreHelper.ComputePracticeTotalScore(double.PositiveInfinity, 50, ScoreRank.X), Is.EqualTo(0));
            Assert.That(PracticeScoreHelper.ComputePracticeTotalScore(5.0, 0, ScoreRank.X), Is.EqualTo(0));
            Assert.That(PracticeScoreHelper.ComputePracticeTotalScore(5.0, -1, ScoreRank.X), Is.EqualTo(0));
        }

        [Test]
        public void TestScoreProcessorPracticeLiveTotalCountsTopLevelObjectsAndReverts()
        {
            var ruleset = new OsuRuleset();
            var beatmap = new Beatmap
            {
                BeatmapInfo = { Ruleset = ruleset.RulesetInfo },
            };
            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });

            beatmap.HitObjects.Add(new HitCircle { StartTime = 1000, Position = new Vector2(100, 100) });
            beatmap.HitObjects.Add(new Slider
            {
                StartTime = 2000,
                Position = new Vector2(200, 100),
                Path = new SliderPath(PathType.LINEAR, new[] { Vector2.Zero, new Vector2(100, 0) }),
            });
            beatmap.HitObjects.Add(new HitCircle { StartTime = 3500, Position = new Vector2(300, 100) });

            var practiceMod = createPracticeMod(500, 4500, loops: 1);
            var working = new TestWorkingBeatmap(beatmap);
            var playable = working.GetPlayableBeatmap(ruleset.RulesetInfo, new Mod[] { practiceMod });

            const double stars = 5.25;
            practiceMod.ResolvedStarRating = stars;

            var scoreProcessor = ruleset.CreateScoreProcessor();
            scoreProcessor.Mods.Value = new Mod[] { practiceMod };
            scoreProcessor.ApplyBeatmap(playable);
            practiceMod.ApplyToScoreProcessor(scoreProcessor);

            Assert.That(scoreProcessor.TotalScore.Value, Is.EqualTo(0));

            // 1. Judge first top-level HitCircle (Great -> SS).
            var circle1 = playable.HitObjects[0];
            var circle1Result = new JudgementResult(circle1, circle1.Judgement) { Type = HitResult.Great };
            scoreProcessor.ApplyResult(circle1Result);

            Assert.That(scoreProcessor.TotalScore.Value, Is.EqualTo(PracticeScoreHelper.ComputePracticeTotalScore(stars, 1, ScoreRank.X)));
            Assert.That(scoreProcessor.TotalScoreWithoutMods.Value, Is.EqualTo(scoreProcessor.TotalScore.Value));

            // 2. Judge nested objects of the Slider -> notesPlayed must still be 1.
            var slider = playable.HitObjects[1];
            Assert.That(slider.NestedHitObjects.Count, Is.GreaterThan(0));

            foreach (var nested in slider.NestedHitObjects)
            {
                var nestedResult = new JudgementResult(nested, nested.Judgement) { Type = nested.Judgement.MaxResult };
                scoreProcessor.ApplyResult(nestedResult);
                Assert.That(scoreProcessor.TotalScore.Value, Is.EqualTo(PracticeScoreHelper.ComputePracticeTotalScore(stars, 1, ScoreRank.X)),
                    "Nested slider objects must not increment notesPlayed");
            }

            // 3. Judge the top-level Slider itself -> notesPlayed becomes 2.
            var sliderResult = new JudgementResult(slider, slider.Judgement) { Type = slider.Judgement.MaxResult };
            scoreProcessor.ApplyResult(sliderResult);

            Assert.That(scoreProcessor.TotalScore.Value, Is.EqualTo(PracticeScoreHelper.ComputePracticeTotalScore(stars, 2, ScoreRank.X)));

            // 4. Judge third top-level HitCircle as Miss -> notesPlayed becomes 3, rank drops from SS.
            var circle3 = playable.HitObjects[2];
            var circle3Miss = new JudgementResult(circle3, circle3.Judgement) { Type = HitResult.Miss };
            scoreProcessor.ApplyResult(circle3Miss);

            Assert.That(scoreProcessor.Rank.Value, Is.Not.EqualTo(ScoreRank.X));
            Assert.That(scoreProcessor.TotalScore.Value, Is.EqualTo(PracticeScoreHelper.ComputePracticeTotalScore(stars, 3, scoreProcessor.Rank.Value, scoreProcessor.Accuracy.Value)));

            // 5. Revert the miss -> back to 2 notes played, SS.
            scoreProcessor.RevertResult(circle3Miss);
            Assert.That(scoreProcessor.Rank.Value, Is.EqualTo(ScoreRank.X));
            Assert.That(scoreProcessor.TotalScore.Value, Is.EqualTo(PracticeScoreHelper.ComputePracticeTotalScore(stars, 2, ScoreRank.X)));
        }

        [Test]
        public void TestPracticeScoreNotRescaledInClassicMode()
        {
            var ruleset = new OsuRuleset();
            var beatmap = new Beatmap
            {
                BeatmapInfo = { Ruleset = ruleset.RulesetInfo },
            };
            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
            beatmap.HitObjects.Add(new HitCircle { StartTime = 1000, Position = new Vector2(100, 100) });
            beatmap.HitObjects.Add(new HitCircle { StartTime = 2000, Position = new Vector2(200, 100) });

            var practiceMod = createPracticeMod(500, 3000, loops: 1);
            var working = new TestWorkingBeatmap(beatmap);
            var playable = working.GetPlayableBeatmap(ruleset.RulesetInfo, new Mod[] { practiceMod });

            practiceMod.ResolvedStarRating = 4.5;

            var scoreProcessor = ruleset.CreateScoreProcessor();
            scoreProcessor.Mods.Value = new Mod[] { practiceMod, new OsuModNoFail() };
            scoreProcessor.ApplyBeatmap(playable);
            practiceMod.ApplyToScoreProcessor(scoreProcessor);

            var hit1 = playable.HitObjects[0];
            scoreProcessor.ApplyResult(new JudgementResult(hit1, hit1.Judgement) { Type = HitResult.Great });

            long expected = PracticeScoreHelper.ComputePracticeTotalScore(4.5, 1, ScoreRank.X);
            Assert.That(scoreProcessor.TotalScore.Value, Is.EqualTo(expected));
            Assert.That(scoreProcessor.GetDisplayScore(ScoringMode.Standardised), Is.EqualTo(expected));
            Assert.That(scoreProcessor.GetDisplayScore(ScoringMode.Classic), Is.EqualTo(expected));

            var practiceScoreInfo = createScore(expected, 1.0, 1, 0, null, DateTimeOffset.UtcNow, practice: true);
            Assert.That(practiceScoreInfo.GetDisplayScore(ScoringMode.Standardised), Is.EqualTo(expected));
            Assert.That(practiceScoreInfo.GetDisplayScore(ScoringMode.Classic), Is.EqualTo(expected));

            // Sanity check: normal score IS rescaled in Classic mode.
            var normalScoreInfo = createScore(500_000, 1.0, 100, 0, 100, DateTimeOffset.UtcNow, practice: false);
            Assert.That(normalScoreInfo.GetDisplayScore(ScoringMode.Classic), Is.Not.EqualTo(normalScoreInfo.TotalScore));
        }

        [Test]
        public void TestMigrationToolsDoNotOverwritePracticeScore()
        {
            var ruleset = new OsuRuleset();
            var beatmap = new Beatmap
            {
                BeatmapInfo = { Ruleset = ruleset.RulesetInfo },
            };
            beatmap.HitObjects.Add(new HitCircle { StartTime = 1000 });
            var working = new TestWorkingBeatmap(beatmap);

            var practiceScore = createScore(42_123, 0.95, 50, 2, null, DateTimeOffset.UtcNow, practice: true);
            practiceScore.TotalScoreVersion = 30000001;
            practiceScore.Mods = new Mod[] { createPracticeMod(), new OsuModDoubleTime() };

            StandardisedScoreMigrationTools.UpdateToLatestScoreMultipliers(practiceScore, beatmap.BeatmapInfo.Difficulty);
            Assert.That(practiceScore.TotalScore, Is.EqualTo(42_123));
            Assert.That(practiceScore.TotalScoreWithoutMods, Is.EqualTo(42_123));

            StandardisedScoreMigrationTools.UpdateToLatestScoring(practiceScore, working);
            Assert.That(practiceScore.TotalScore, Is.EqualTo(42_123));
            Assert.That(practiceScore.TotalScoreWithoutMods, Is.EqualTo(42_123));
            Assert.That(practiceScore.TotalScoreVersion, Is.EqualTo(LegacyScoreEncoder.LATEST_VERSION));
        }
    }
}
