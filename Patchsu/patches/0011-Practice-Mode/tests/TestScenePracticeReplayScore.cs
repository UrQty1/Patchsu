// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Screens;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Practice;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring.Legacy;
using osu.Game.Tests.Beatmaps;
using osu.Game.Tests.Visual;
using osuTK;

namespace osu.Game.Tests.Visual.Gameplay
{
    public partial class TestScenePracticeReplayScore : ScreenTestScene
    {
        [Test]
        public void TestPracticeReplayMatchesFormulaAndClassicMode()
        {
            TestReplayPlayer player = null!;
            double expectedStars = 0;
            int expectedTopLevelObjects = 0;

            AddStep("load practice autoplay replay", () =>
            {
                var ruleset = new OsuRuleset();
                var beatmap = new Beatmap
                {
                    BeatmapInfo = { Ruleset = ruleset.RulesetInfo },
                };
                beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });

                for (int i = 0; i < 6; i++)
                {
                    beatmap.HitObjects.Add(new HitCircle
                    {
                        StartTime = 1000 + i * 250,
                        Position = new Vector2(100 + i * 50, 200),
                    });
                }

                var practiceMod = new OsuModPractice
                {
                    StartTime = { Value = 900 },
                    EndTime = { Value = 2600 },
                    LoopCount = { Value = 2 },
                    PlayIntro = { Value = false },
                    ContinueAfterLoop = { Value = false },
                    TransformationVersion = { Value = ModPractice.CURRENT_FORMAT_VERSION },
                };

                var mods = new Mod[] { practiceMod, new OsuModAutoplay() };
                var working = CreateWorkingBeatmap(beatmap);

                var playable = working.GetPlayableBeatmap(ruleset.RulesetInfo, mods.Select(m => m.DeepClone()).ToArray());
                expectedTopLevelObjects = playable.HitObjects.Count;
                expectedStars = ruleset.CreateDifficultyCalculator(working).Calculate(mods.Select(m => m.DeepClone()).ToArray()).StarRating;

                Beatmap.Value = working;
                Ruleset.Value = ruleset.RulesetInfo;
                SelectedMods.Value = mods;

                player = new TestReplayPlayer(showResults: false);
                LoadScreen(player);
            });

            AddUntilStep("wait for player loaded", () => player.IsCurrentScreen() && player.LoadedBeatmapSuccessfully);
            AddAssert("stars positive", () => expectedStars, () => Is.GreaterThan(0));
            AddUntilStep("wait for replay completion", () => player.ScoreProcessor.HasCompleted.Value);

            AddAssert("replay total matches practice formula", () =>
            {
                long expected = PracticeScoreHelper.ComputePracticeTotalScore(expectedStars, expectedTopLevelObjects, player.ScoreProcessor.Rank.Value, player.ScoreProcessor.Accuracy.Value);
                return player.ScoreProcessor.TotalScore.Value == expected
                       && player.Score.ScoreInfo.TotalScore == expected
                       && player.ScoreProcessor.GetDisplayScore(ScoringMode.Classic) == expected
                       && player.Score.ScoreInfo.GetDisplayScore(ScoringMode.Classic) == expected;
            });
        }
    }
}
